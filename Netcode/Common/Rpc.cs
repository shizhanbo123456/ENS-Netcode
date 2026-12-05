using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Ens.ProtoFormat;
using Utils;

// RPC 参数写入委托：由 Invoke 的泛型重载捕获实参，统一写进 256 字节临时缓冲
internal delegate void RpcParamWriter(byte[] buffer, ref int index);

/// <summary>
/// ClientRpc / ServerRpc 的公共底层：
/// - 用函数签名生成跨进程一致的 ushort rpcId，无需代码生成、无需 [Rpc] 标记
/// - 用现有 *Serializer 静态类做参数序列化（反射解析一次后缓存为强类型委托）
/// - 客户端监听无额外参数；服务器监听首参为来源 clientId
/// </summary>
internal static class RpcWire
{
    internal delegate bool SerializeDelegate<T>(T value, byte[] result, ref int indexStart);
    internal delegate T DeserializeDelegate<T>(byte[] data, ref int indexStart, int invalidIndex);

    private sealed class ListenerEntry
    {
        internal Delegate Original;
        internal Action<byte[], Segment> Run;
        internal ListenerEntry(Delegate original, Action<byte[], Segment> run)
        {
            Original = original;
            Run = run;
        }
    }

    // 服务器监听器需要额外携带来源 clientId，单独用带 clientId 的委托，避免全局上下文
    private sealed class ServerListenerEntry
    {
        internal Delegate Original;
        internal Action<short, byte[], Segment> Run;
        internal ServerListenerEntry(Delegate original, Action<short, byte[], Segment> run)
        {
            Original = original;
            Run = run;
        }
    }

    private static readonly Dictionary<ushort, ListenerEntry> ClientListeners = new Dictionary<ushort, ListenerEntry>();
    private static readonly Dictionary<ushort, ServerListenerEntry> ServerListeners = new Dictionary<ushort, ServerListenerEntry>();

    private static readonly Dictionary<Type, Type> SerializerTypes = new Dictionary<Type, Type>();
    private static readonly Dictionary<Type, object> Serializers = new Dictionary<Type, object>();
    private static readonly Dictionary<Type, object> Deserializers = new Dictionary<Type, object>();
    private static bool serializerTypesReady;

    private const int ParamBufferSize = 256;

    #region 序列化器解析

    private static void EnsureSerializerTypes()
    {
        if (serializerTypesReady) return;
        serializerTypesReady = true;

        Type refInt = typeof(int).MakeByRefType();
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch { continue; }

            foreach (Type type in types)
            {
                if (!type.Name.EndsWith("Serializer", StringComparison.Ordinal)) continue;
                MethodInfo method = type.GetMethod("Serialize", BindingFlags.Public | BindingFlags.Static);
                if (method == null) continue;
                ParameterInfo[] ps = method.GetParameters();
                if (ps.Length != 3 || ps[1].ParameterType != typeof(byte[]) || ps[2].ParameterType != refInt) continue;
                SerializerTypes[ps[0].ParameterType] = type;
            }
        }
    }

    internal static SerializeDelegate<T> GetSerializer<T>()
    {
        EnsureSerializerTypes();
        Type type = typeof(T);
        if (!Serializers.TryGetValue(type, out object cached))
        {
            if (!SerializerTypes.TryGetValue(type, out Type serializerType))
                throw new Exception($"RPC 参数类型 {type.FullName} 没有对应的 {type.Name}Serializer");

            MethodInfo method = serializerType.GetMethod("Serialize",
                BindingFlags.Public | BindingFlags.Static, null,
                new[] { type, typeof(byte[]), typeof(int).MakeByRefType() }, null);
            if (method == null)
                throw new Exception($"序列化器 {serializerType.FullName} 缺少匹配的 Serialize 方法");

            cached = method.CreateDelegate(typeof(SerializeDelegate<T>));
            Serializers[type] = cached;
        }
        return (SerializeDelegate<T>)cached;
    }

    internal static DeserializeDelegate<T> GetDeserializer<T>()
    {
        EnsureSerializerTypes();
        Type type = typeof(T);
        if (!Deserializers.TryGetValue(type, out object cached))
        {
            if (!SerializerTypes.TryGetValue(type, out Type serializerType))
                throw new Exception($"RPC 参数类型 {type.FullName} 没有对应的 {type.Name}Serializer");

            MethodInfo method = serializerType.GetMethod("Deserialize",
                BindingFlags.Public | BindingFlags.Static, null,
                new[] { typeof(byte[]), typeof(int).MakeByRefType(), typeof(int) }, null);
            if (method == null)
                throw new Exception($"序列化器 {serializerType.FullName} 缺少匹配的 Deserialize 方法");

            cached = method.CreateDelegate(typeof(DeserializeDelegate<T>));
            Deserializers[type] = cached;
        }
        return (DeserializeDelegate<T>)cached;
    }

    private static void Write<T>(T value, byte[] buffer, ref int index)
    {
        if (!GetSerializer<T>()(value, buffer, ref index))
            throw new Exception($"RPC 参数序列化失败：{typeof(T).FullName}，缓冲区空间不足");
    }

    private static T Read<T>(byte[] data, ref int index, int invalidIndex)
    {
        return GetDeserializer<T>()(data, ref index, invalidIndex);
    }

    #endregion

    #region rpcId

    // 跨进程稳定：只依赖方法所在类型全名、方法名、参数类型全名
    internal static ushort GetId(Delegate func)
    {
        if (func == null) throw new ArgumentNullException(nameof(func));
        MethodInfo method = func.Method;
        Type declaring = method.DeclaringType;
        string key = (declaring == null ? "" : declaring.FullName + ".") + method.Name + "(";
        ParameterInfo[] ps = method.GetParameters();
        for (int i = 0; i < ps.Length; i++)
        {
            if (i > 0) key += ",";
            key += ps[i].ParameterType.FullName;
        }
        key += ")";

        uint hash = 2166136261;
        byte[] bytes = Encoding.UTF8.GetBytes(key);
        for (int i = 0; i < bytes.Length; i++)
        {
            hash ^= bytes[i];
            hash *= 16777619;
        }
        ushort id = (ushort)(hash ^ (hash >> 16));
        return id == 0 ? (ushort)1 : id;
    }

    // 服务器监听器首参固定是 short clientId，不参与 rpcId 计算；
    // 客户端 Invoke(func) 与服务器 AddListener((clientId, ...) => ...) 使用同名同参的业务函数即可匹配
    internal static ushort GetServerListenerId(Delegate func)
    {
        if (func == null) throw new ArgumentNullException(nameof(func));
        MethodInfo method = func.Method;
        Type declaring = method.DeclaringType;
        string key = (declaring == null ? "" : declaring.FullName + ".") + method.Name + "(";
        ParameterInfo[] ps = method.GetParameters();
        for (int i = 1; i < ps.Length; i++)//跳过首参 clientId
        {
            if (i > 1) key += ",";
            key += ps[i].ParameterType.FullName;
        }
        key += ")";

        uint hash = 2166136261;
        byte[] bytes = Encoding.UTF8.GetBytes(key);
        for (int i = 0; i < bytes.Length; i++)
        {
            hash ^= bytes[i];
            hash *= 16777619;
        }
        ushort id = (ushort)(hash ^ (hash >> 16));
        return id == 0 ? (ushort)1 : id;
    }

    #endregion

    #region 发送 / 本地调用

    private static byte[] BeginPack(ushort rpcId, out int index)
    {
        byte[] buffer = BytesPool.GetBuffer(ParamBufferSize);
        index = 0;
        UshortSerializer.Serialize(rpcId, buffer, ref index);
        return buffer;
    }

    private static void SendServerRpc(ushort rpcId, Delivery delivery, RpcParamWriter writer)
    {
        if (EnsInstance.Corr == null || EnsInstance.Corr.Client == null)
        {
            Utils.Debug.LogError("当前状态不能发送 ServerRpc：客户端未启动");
            return;
        }
        byte[] buffer = BeginPack(rpcId, out int index);
        try
        {
            writer(buffer, ref index);
            var body = new MessageBody_F_CS
            {
                rpcId = rpcId,
                param = (buffer, new Segment(2, index - 2))
            };
            EnsInstance.Corr.Client.Send(delivery, body, Pkt.csF);
        }
        finally
        {
            BytesPool.ReturnBuffer(buffer);
        }
    }

    private static void SendClientRpc(int roomId, ushort rpcId, Delivery delivery, RpcParamWriter writer)
    {
        SortedDictionary<int, EnsRoom> rooms = EnsRoomManager.Instance == null ? null : EnsRoomManager.Instance.rooms;
        if (rooms == null || !rooms.TryGetValue(roomId, out EnsRoom room))
        {
            Utils.Debug.LogError($"当前房间 {roomId} 不存在，ClientRpc 未发送");
            return;
        }
        byte[] buffer = BeginPack(rpcId, out int index);
        try
        {
            writer(buffer, ref index);
            var body = new MessageBody_F_SC
            {
                rpcId = rpcId,
                param = (buffer, new Segment(2, index - 2))
            };
            room.Broadcast(delivery, body, Pkt.scF);
        }
        finally
        {
            BytesPool.ReturnBuffer(buffer);
        }
    }

    private static void InvokeClientLocal(ushort rpcId, RpcParamWriter writer)
    {
        byte[] buffer = BeginPack(rpcId, out int index);
        try
        {
            writer(buffer, ref index);
            var segment = new Segment(2, index - 2);
            if (ClientListeners.TryGetValue(rpcId, out ListenerEntry entry)) entry.Run(buffer, segment);
            else Utils.Debug.LogWarning($"ClientRpc 没有注册监听器：rpcId={rpcId}");
        }
        finally
        {
            BytesPool.ReturnBuffer(buffer);
        }
    }

    #endregion

    #region 分发

    internal static void DispatchClient(ushort rpcId, byte[] data, Segment param)
    {
        if (!ClientListeners.TryGetValue(rpcId, out ListenerEntry entry))
        {
            Utils.Debug.LogWarning($"收到未注册的 ClientRpc：rpcId={rpcId}");
            return;
        }
        entry.Run(data, param);
    }

    internal static void DispatchServer(short clientId, ushort rpcId, byte[] data, Segment param)
    {
        if (!ServerListeners.TryGetValue(rpcId, out ServerListenerEntry entry))
        {
            Utils.Debug.LogWarning($"收到未注册的 ServerRpc：rpcId={rpcId}");
            return;
        }
        entry.Run(clientId, data, param);
    }

    #endregion

    #region 注册 / 注销

    private static void AddClient(ushort id, Delegate original, Action<byte[], Segment> run)
    {
        ClientListeners[id] = new ListenerEntry(original, run);
    }

    private static void RemoveClient(ushort id)
    {
        ClientListeners.Remove(id);
    }

    private static void AddServer(ushort id, Delegate original, Action<short, byte[], Segment> run)
    {
        ServerListeners[id] = new ServerListenerEntry(original, run);
    }

    private static void RemoveServer(ushort id)
    {
        ServerListeners.Remove(id);
    }

    #region 客户端监听（无额外参数）

    internal static void AddClient(Action func)
    {
        ushort id = GetId(func);
        AddClient(id, func, (data, s) => { func(); });
    }
    internal static void RemoveClient(Action func) => RemoveClient(GetId(func));

    internal static void AddClient<T1>(Action<T1> func)
    {
        ushort id = GetId(func);
        AddClient(id, func, (data, s) =>
        {
            int i = s.StartIndex;
            func(Read<T1>(data, ref i, s.StartIndex + s.Length));
        });
    }
    internal static void RemoveClient<T1>(Action<T1> func) => RemoveClient(GetId(func));

    internal static void AddClient<T1, T2>(Action<T1, T2> func)
    {
        ushort id = GetId(func);
        AddClient(id, func, (data, s) =>
        {
            int i = s.StartIndex;
            int invalid = s.StartIndex + s.Length;
            T1 p1 = Read<T1>(data, ref i, invalid);
            T2 p2 = Read<T2>(data, ref i, invalid);
            func(p1, p2);
        });
    }
    internal static void RemoveClient<T1, T2>(Action<T1, T2> func) => RemoveClient(GetId(func));

    internal static void AddClient<T1, T2, T3>(Action<T1, T2, T3> func)
    {
        ushort id = GetId(func);
        AddClient(id, func, (data, s) =>
        {
            int i = s.StartIndex;
            int invalid = s.StartIndex + s.Length;
            T1 p1 = Read<T1>(data, ref i, invalid);
            T2 p2 = Read<T2>(data, ref i, invalid);
            T3 p3 = Read<T3>(data, ref i, invalid);
            func(p1, p2, p3);
        });
    }
    internal static void RemoveClient<T1, T2, T3>(Action<T1, T2, T3> func) => RemoveClient(GetId(func));

    internal static void AddClient<T1, T2, T3, T4>(Action<T1, T2, T3, T4> func)
    {
        ushort id = GetId(func);
        AddClient(id, func, (data, s) =>
        {
            int i = s.StartIndex;
            int invalid = s.StartIndex + s.Length;
            T1 p1 = Read<T1>(data, ref i, invalid);
            T2 p2 = Read<T2>(data, ref i, invalid);
            T3 p3 = Read<T3>(data, ref i, invalid);
            T4 p4 = Read<T4>(data, ref i, invalid);
            func(p1, p2, p3, p4);
        });
    }
    internal static void RemoveClient<T1, T2, T3, T4>(Action<T1, T2, T3, T4> func) => RemoveClient(GetId(func));

    internal static void AddClient<T1, T2, T3, T4, T5>(Action<T1, T2, T3, T4, T5> func)
    {
        ushort id = GetId(func);
        AddClient(id, func, (data, s) =>
        {
            int i = s.StartIndex;
            int invalid = s.StartIndex + s.Length;
            T1 p1 = Read<T1>(data, ref i, invalid);
            T2 p2 = Read<T2>(data, ref i, invalid);
            T3 p3 = Read<T3>(data, ref i, invalid);
            T4 p4 = Read<T4>(data, ref i, invalid);
            T5 p5 = Read<T5>(data, ref i, invalid);
            func(p1, p2, p3, p4, p5);
        });
    }
    internal static void RemoveClient<T1, T2, T3, T4, T5>(Action<T1, T2, T3, T4, T5> func) => RemoveClient(GetId(func));

    internal static void AddClient<T1, T2, T3, T4, T5, T6>(Action<T1, T2, T3, T4, T5, T6> func)
    {
        ushort id = GetId(func);
        AddClient(id, func, (data, s) =>
        {
            int i = s.StartIndex;
            int invalid = s.StartIndex + s.Length;
            T1 p1 = Read<T1>(data, ref i, invalid);
            T2 p2 = Read<T2>(data, ref i, invalid);
            T3 p3 = Read<T3>(data, ref i, invalid);
            T4 p4 = Read<T4>(data, ref i, invalid);
            T5 p5 = Read<T5>(data, ref i, invalid);
            T6 p6 = Read<T6>(data, ref i, invalid);
            func(p1, p2, p3, p4, p5, p6);
        });
    }
    internal static void RemoveClient<T1, T2, T3, T4, T5, T6>(Action<T1, T2, T3, T4, T5, T6> func) => RemoveClient(GetId(func));

    #endregion

    #region 服务器监听（首参 clientId）

    internal static void AddServer(Action<short> func)
    {
        ushort id = GetServerListenerId(func);
        AddServer(id, func, (clientId, data, s) => { func(clientId); });
    }
    internal static void RemoveServer(Action<short> func) => RemoveServer(GetServerListenerId(func));

    internal static void AddServer<T1>(Action<short, T1> func)
    {
        ushort id = GetServerListenerId(func);
        AddServer(id, func, (clientId, data, s) =>
        {
            int i = s.StartIndex;
            func(clientId, Read<T1>(data, ref i, s.StartIndex + s.Length));
        });
    }
    internal static void RemoveServer<T1>(Action<short, T1> func) => RemoveServer(GetServerListenerId(func));

    internal static void AddServer<T1, T2>(Action<short, T1, T2> func)
    {
        ushort id = GetServerListenerId(func);
        AddServer(id, func, (clientId, data, s) =>
        {
            int i = s.StartIndex;
            int invalid = s.StartIndex + s.Length;
            T1 p1 = Read<T1>(data, ref i, invalid);
            T2 p2 = Read<T2>(data, ref i, invalid);
            func(clientId, p1, p2);
        });
    }
    internal static void RemoveServer<T1, T2>(Action<short, T1, T2> func) => RemoveServer(GetServerListenerId(func));

    internal static void AddServer<T1, T2, T3>(Action<short, T1, T2, T3> func)
    {
        ushort id = GetServerListenerId(func);
        AddServer(id, func, (clientId, data, s) =>
        {
            int i = s.StartIndex;
            int invalid = s.StartIndex + s.Length;
            T1 p1 = Read<T1>(data, ref i, invalid);
            T2 p2 = Read<T2>(data, ref i, invalid);
            T3 p3 = Read<T3>(data, ref i, invalid);
            func(clientId, p1, p2, p3);
        });
    }
    internal static void RemoveServer<T1, T2, T3>(Action<short, T1, T2, T3> func) => RemoveServer(GetServerListenerId(func));

    internal static void AddServer<T1, T2, T3, T4>(Action<short, T1, T2, T3, T4> func)
    {
        ushort id = GetServerListenerId(func);
        AddServer(id, func, (clientId, data, s) =>
        {
            int i = s.StartIndex;
            int invalid = s.StartIndex + s.Length;
            T1 p1 = Read<T1>(data, ref i, invalid);
            T2 p2 = Read<T2>(data, ref i, invalid);
            T3 p3 = Read<T3>(data, ref i, invalid);
            T4 p4 = Read<T4>(data, ref i, invalid);
            func(clientId, p1, p2, p3, p4);
        });
    }
    internal static void RemoveServer<T1, T2, T3, T4>(Action<short, T1, T2, T3, T4> func) => RemoveServer(GetServerListenerId(func));

    internal static void AddServer<T1, T2, T3, T4, T5>(Action<short, T1, T2, T3, T4, T5> func)
    {
        ushort id = GetServerListenerId(func);
        AddServer(id, func, (clientId, data, s) =>
        {
            int i = s.StartIndex;
            int invalid = s.StartIndex + s.Length;
            T1 p1 = Read<T1>(data, ref i, invalid);
            T2 p2 = Read<T2>(data, ref i, invalid);
            T3 p3 = Read<T3>(data, ref i, invalid);
            T4 p4 = Read<T4>(data, ref i, invalid);
            T5 p5 = Read<T5>(data, ref i, invalid);
            func(clientId, p1, p2, p3, p4, p5);
        });
    }
    internal static void RemoveServer<T1, T2, T3, T4, T5>(Action<short, T1, T2, T3, T4, T5> func) => RemoveServer(GetServerListenerId(func));

    internal static void AddServer<T1, T2, T3, T4, T5, T6>(Action<short, T1, T2, T3, T4, T5, T6> func)
    {
        ushort id = GetServerListenerId(func);
        AddServer(id, func, (clientId, data, s) =>
        {
            int i = s.StartIndex;
            int invalid = s.StartIndex + s.Length;
            T1 p1 = Read<T1>(data, ref i, invalid);
            T2 p2 = Read<T2>(data, ref i, invalid);
            T3 p3 = Read<T3>(data, ref i, invalid);
            T4 p4 = Read<T4>(data, ref i, invalid);
            T5 p5 = Read<T5>(data, ref i, invalid);
            T6 p6 = Read<T6>(data, ref i, invalid);
            func(clientId, p1, p2, p3, p4, p5, p6);
        });
    }
    internal static void RemoveServer<T1, T2, T3, T4, T5, T6>(Action<short, T1, T2, T3, T4, T5, T6> func) => RemoveServer(GetServerListenerId(func));

    #endregion

    #endregion

    #region Invoke 辅助

    internal static void CallServer(Action func, Delivery delivery)
        => SendServerRpc(GetId(func), delivery, delegate(byte[] b, ref int i) { });

    internal static void CallServer<T1>(Action<T1> func, T1 p1, Delivery delivery)
        => SendServerRpc(GetId(func), delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); });

    internal static void CallServer<T1, T2>(Action<T1, T2> func, T1 p1, T2 p2, Delivery delivery)
        => SendServerRpc(GetId(func), delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); });

    internal static void CallServer<T1, T2, T3>(Action<T1, T2, T3> func, T1 p1, T2 p2, T3 p3, Delivery delivery)
        => SendServerRpc(GetId(func), delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); });

    internal static void CallServer<T1, T2, T3, T4>(Action<T1, T2, T3, T4> func, T1 p1, T2 p2, T3 p3, T4 p4, Delivery delivery)
        => SendServerRpc(GetId(func), delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); });

    internal static void CallServer<T1, T2, T3, T4, T5>(Action<T1, T2, T3, T4, T5> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, Delivery delivery)
        => SendServerRpc(GetId(func), delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); Write(p5, b, ref i); });

    internal static void CallServer<T1, T2, T3, T4, T5, T6>(Action<T1, T2, T3, T4, T5, T6> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, T6 p6, Delivery delivery)
        => SendServerRpc(GetId(func), delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); Write(p5, b, ref i); Write(p6, b, ref i); });

    internal static void CallClient(int roomId, Action func, Delivery delivery)
        => SendClientRpc(roomId, GetId(func), delivery, delegate(byte[] b, ref int i) { });

    internal static void CallClient<T1>(int roomId, Action<T1> func, T1 p1, Delivery delivery)
        => SendClientRpc(roomId, GetId(func), delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); });

    internal static void CallClient<T1, T2>(int roomId, Action<T1, T2> func, T1 p1, T2 p2, Delivery delivery)
        => SendClientRpc(roomId, GetId(func), delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); });

    internal static void CallClient<T1, T2, T3>(int roomId, Action<T1, T2, T3> func, T1 p1, T2 p2, T3 p3, Delivery delivery)
        => SendClientRpc(roomId, GetId(func), delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); });

    internal static void CallClient<T1, T2, T3, T4>(int roomId, Action<T1, T2, T3, T4> func, T1 p1, T2 p2, T3 p3, T4 p4, Delivery delivery)
        => SendClientRpc(roomId, GetId(func), delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); });

    internal static void CallClient<T1, T2, T3, T4, T5>(int roomId, Action<T1, T2, T3, T4, T5> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, Delivery delivery)
        => SendClientRpc(roomId, GetId(func), delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); Write(p5, b, ref i); });

    internal static void CallClient<T1, T2, T3, T4, T5, T6>(int roomId, Action<T1, T2, T3, T4, T5, T6> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, T6 p6, Delivery delivery)
        => SendClientRpc(roomId, GetId(func), delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); Write(p5, b, ref i); Write(p6, b, ref i); });

    internal static void CallClientLocal(Action func)
        => InvokeClientLocal(GetId(func), delegate(byte[] b, ref int i) { });

    internal static void CallClientLocal<T1>(Action<T1> func, T1 p1)
        => InvokeClientLocal(GetId(func), delegate(byte[] b, ref int i) { Write(p1, b, ref i); });

    internal static void CallClientLocal<T1, T2>(Action<T1, T2> func, T1 p1, T2 p2)
        => InvokeClientLocal(GetId(func), delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); });

    internal static void CallClientLocal<T1, T2, T3>(Action<T1, T2, T3> func, T1 p1, T2 p2, T3 p3)
        => InvokeClientLocal(GetId(func), delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); });

    internal static void CallClientLocal<T1, T2, T3, T4>(Action<T1, T2, T3, T4> func, T1 p1, T2 p2, T3 p3, T4 p4)
        => InvokeClientLocal(GetId(func), delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); });

    internal static void CallClientLocal<T1, T2, T3, T4, T5>(Action<T1, T2, T3, T4, T5> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5)
        => InvokeClientLocal(GetId(func), delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); Write(p5, b, ref i); });

    internal static void CallClientLocal<T1, T2, T3, T4, T5, T6>(Action<T1, T2, T3, T4, T5, T6> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, T6 p6)
        => InvokeClientLocal(GetId(func), delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); Write(p5, b, ref i); Write(p6, b, ref i); });

    #endregion
}

/// <summary>
/// 服务器 → 指定房间的客户端。
/// 客户端调用 Invoke(func, ...) 时只在本地执行监听器（无 roomId）；
/// 服务器调用 Invoke(roomId, func, ...) 时广播给该房间全部客户端。
/// AddListener/RemoveListener 在客户端调用，处理器不额外带参数。
/// </summary>
public static class ClientRpc
{
    public static void AddListener(Action func) => RpcWire.AddClient(func);
    public static void RemoveListener(Action func) => RpcWire.RemoveClient(func);
    public static void Invoke(Action func, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallClientLocal(func);
    public static void Invoke(int roomId, Action func, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallClient(roomId, func, delivery);

    public static void AddListener<T1>(Action<T1> func) => RpcWire.AddClient(func);
    public static void RemoveListener<T1>(Action<T1> func) => RpcWire.RemoveClient(func);
    public static void Invoke<T1>(Action<T1> func, T1 p1, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallClientLocal(func, p1);
    public static void Invoke<T1>(int roomId, Action<T1> func, T1 p1, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallClient(roomId, func, p1, delivery);

    public static void AddListener<T1, T2>(Action<T1, T2> func) => RpcWire.AddClient(func);
    public static void RemoveListener<T1, T2>(Action<T1, T2> func) => RpcWire.RemoveClient(func);
    public static void Invoke<T1, T2>(Action<T1, T2> func, T1 p1, T2 p2, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallClientLocal(func, p1, p2);
    public static void Invoke<T1, T2>(int roomId, Action<T1, T2> func, T1 p1, T2 p2, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallClient(roomId, func, p1, p2, delivery);

    public static void AddListener<T1, T2, T3>(Action<T1, T2, T3> func) => RpcWire.AddClient(func);
    public static void RemoveListener<T1, T2, T3>(Action<T1, T2, T3> func) => RpcWire.RemoveClient(func);
    public static void Invoke<T1, T2, T3>(Action<T1, T2, T3> func, T1 p1, T2 p2, T3 p3, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallClientLocal(func, p1, p2, p3);
    public static void Invoke<T1, T2, T3>(int roomId, Action<T1, T2, T3> func, T1 p1, T2 p2, T3 p3, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallClient(roomId, func, p1, p2, p3, delivery);

    public static void AddListener<T1, T2, T3, T4>(Action<T1, T2, T3, T4> func) => RpcWire.AddClient(func);
    public static void RemoveListener<T1, T2, T3, T4>(Action<T1, T2, T3, T4> func) => RpcWire.RemoveClient(func);
    public static void Invoke<T1, T2, T3, T4>(Action<T1, T2, T3, T4> func, T1 p1, T2 p2, T3 p3, T4 p4, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallClientLocal(func, p1, p2, p3, p4);
    public static void Invoke<T1, T2, T3, T4>(int roomId, Action<T1, T2, T3, T4> func, T1 p1, T2 p2, T3 p3, T4 p4, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallClient(roomId, func, p1, p2, p3, p4, delivery);

    public static void AddListener<T1, T2, T3, T4, T5>(Action<T1, T2, T3, T4, T5> func) => RpcWire.AddClient(func);
    public static void RemoveListener<T1, T2, T3, T4, T5>(Action<T1, T2, T3, T4, T5> func) => RpcWire.RemoveClient(func);
    public static void Invoke<T1, T2, T3, T4, T5>(Action<T1, T2, T3, T4, T5> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallClientLocal(func, p1, p2, p3, p4, p5);
    public static void Invoke<T1, T2, T3, T4, T5>(int roomId, Action<T1, T2, T3, T4, T5> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallClient(roomId, func, p1, p2, p3, p4, p5, delivery);

    public static void AddListener<T1, T2, T3, T4, T5, T6>(Action<T1, T2, T3, T4, T5, T6> func) => RpcWire.AddClient(func);
    public static void RemoveListener<T1, T2, T3, T4, T5, T6>(Action<T1, T2, T3, T4, T5, T6> func) => RpcWire.RemoveClient(func);
    public static void Invoke<T1, T2, T3, T4, T5, T6>(Action<T1, T2, T3, T4, T5, T6> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, T6 p6, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallClientLocal(func, p1, p2, p3, p4, p5, p6);
    public static void Invoke<T1, T2, T3, T4, T5, T6>(int roomId, Action<T1, T2, T3, T4, T5, T6> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, T6 p6, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallClient(roomId, func, p1, p2, p3, p4, p5, p6, delivery);
}

/// <summary>
/// 客户端 → 服务器。
/// Invoke 在客户端调用；AddListener/RemoveListener 在服务器调用，
/// 处理器首参为来源客户端 id（short），比 ClientRpc 的处理器多一个参数。
/// </summary>
public static class ServerRpc
{
    public static void AddListener(Action<short> func) => RpcWire.AddServer(func);
    public static void RemoveListener(Action<short> func) => RpcWire.RemoveServer(func);
    public static void Invoke(Action func, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallServer(func, delivery);

    public static void AddListener<T1>(Action<short, T1> func) => RpcWire.AddServer(func);
    public static void RemoveListener<T1>(Action<short, T1> func) => RpcWire.RemoveServer(func);
    public static void Invoke<T1>(Action<T1> func, T1 p1, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallServer(func, p1, delivery);

    public static void AddListener<T1, T2>(Action<short, T1, T2> func) => RpcWire.AddServer(func);
    public static void RemoveListener<T1, T2>(Action<short, T1, T2> func) => RpcWire.RemoveServer(func);
    public static void Invoke<T1, T2>(Action<T1, T2> func, T1 p1, T2 p2, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallServer(func, p1, p2, delivery);

    public static void AddListener<T1, T2, T3>(Action<short, T1, T2, T3> func) => RpcWire.AddServer(func);
    public static void RemoveListener<T1, T2, T3>(Action<short, T1, T2, T3> func) => RpcWire.RemoveServer(func);
    public static void Invoke<T1, T2, T3>(Action<T1, T2, T3> func, T1 p1, T2 p2, T3 p3, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallServer(func, p1, p2, p3, delivery);

    public static void AddListener<T1, T2, T3, T4>(Action<short, T1, T2, T3, T4> func) => RpcWire.AddServer(func);
    public static void RemoveListener<T1, T2, T3, T4>(Action<short, T1, T2, T3, T4> func) => RpcWire.RemoveServer(func);
    public static void Invoke<T1, T2, T3, T4>(Action<T1, T2, T3, T4> func, T1 p1, T2 p2, T3 p3, T4 p4, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallServer(func, p1, p2, p3, p4, delivery);

    public static void AddListener<T1, T2, T3, T4, T5>(Action<short, T1, T2, T3, T4, T5> func) => RpcWire.AddServer(func);
    public static void RemoveListener<T1, T2, T3, T4, T5>(Action<short, T1, T2, T3, T4, T5> func) => RpcWire.RemoveServer(func);
    public static void Invoke<T1, T2, T3, T4, T5>(Action<T1, T2, T3, T4, T5> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallServer(func, p1, p2, p3, p4, p5, delivery);

    public static void AddListener<T1, T2, T3, T4, T5, T6>(Action<short, T1, T2, T3, T4, T5, T6> func) => RpcWire.AddServer(func);
    public static void RemoveListener<T1, T2, T3, T4, T5, T6>(Action<short, T1, T2, T3, T4, T5, T6> func) => RpcWire.RemoveServer(func);
    public static void Invoke<T1, T2, T3, T4, T5, T6>(Action<T1, T2, T3, T4, T5, T6> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, T6 p6, Delivery delivery = Delivery.Reliable)
        => RpcWire.CallServer(func, p1, p2, p3, p4, p5, p6, delivery);
}
