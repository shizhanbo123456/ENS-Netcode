using System;
using System.Collections.Generic;
using System.Reflection;
using Ens.ProtoFormat;
using Utils;

// RPC 参数写入委托：由 Invoke 的泛型重载捕获实参，统一写进 256 字节临时缓冲
internal delegate void RpcParamWriter(byte[] buffer, ref int index);

/// <summary>
/// ClientRpc / ServerRpc 的公共底层：
/// - 用显式 byte rpcId 标识远程函数，两端按同一 byte 查监听器
/// - 客户端调用不带 roomId；服务器调用和服务器侧处理器带 roomId
/// - 用现有 *Serializer 静态类做参数序列化（反射解析一次后缓存为强类型委托）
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

    private sealed class ServerListenerEntry
    {
        internal Delegate Original;
        internal Action<short, int, byte[], Segment> Run;
        internal ServerListenerEntry(Delegate original, Action<short, int, byte[], Segment> run)
        {
            Original = original;
            Run = run;
        }
    }

    private static readonly Dictionary<byte, ListenerEntry> ClientListeners = new Dictionary<byte, ListenerEntry>();
    private static readonly Dictionary<byte, ServerListenerEntry> ServerListeners = new Dictionary<byte, ServerListenerEntry>();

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

    #region 打包 / 发送 / 本地调用

    private static byte[] BeginPack(byte rpcId, out int index)
    {
        byte[] buffer = BytesPool.GetBuffer(ParamBufferSize);
        index = 0;
        ByteSerializer.Serialize(rpcId, buffer, ref index);
        return buffer;
    }

    private static Segment Pack(byte[] buffer, int index)
    {
        // index 从 0 开始，第 0 字节是 rpcId，参数区从第 1 字节开始
        return new Segment(1, index - 1);
    }

    private static void SendServerRpc(byte rpcId, Delivery delivery, RpcParamWriter writer)
    {
#if UNITY_2017_1_OR_NEWER
        if (EnsInstance.Client == null)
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
                param = (buffer, Pack(buffer, index))
            };
            EnsInstance.Client.Send(delivery, body, Pkt.csF);
        }
        finally
        {
            BytesPool.ReturnBuffer(buffer);
        }
#else
        Utils.Debug.LogError("当前状态不能发送 ServerRpc：非 Unity 平台不支持客户端");
#endif
    }

    private static void InvokeServerLocal(int roomId, byte rpcId, RpcParamWriter writer)
    {
        byte[] buffer = BeginPack(rpcId, out int index);
        try
        {
            writer(buffer, ref index);
            var segment = Pack(buffer, index);
            if (ServerListeners.TryGetValue(rpcId, out ServerListenerEntry entry))
                entry.Run(-1, roomId, buffer, segment);
            else
                Utils.Debug.LogWarning($"ServerRpc 没有注册监听器：rpcId={rpcId}");
        }
        finally
        {
            BytesPool.ReturnBuffer(buffer);
        }
    }

    private static void SendClientRpc(int roomId, byte rpcId, Delivery delivery, RpcParamWriter writer)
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
                param = (buffer, Pack(buffer, index))
            };
            room.Broadcast(delivery, body, Pkt.scF);
        }
        finally
        {
            BytesPool.ReturnBuffer(buffer);
        }
    }

    private static void InvokeClientLocal(byte rpcId, RpcParamWriter writer)
    {
        byte[] buffer = BeginPack(rpcId, out int index);
        try
        {
            writer(buffer, ref index);
            var segment = Pack(buffer, index);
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

    internal static void DispatchClient(byte rpcId, byte[] data, Segment param)
    {
        if (!ClientListeners.TryGetValue(rpcId, out ListenerEntry entry))
        {
            Utils.Debug.LogWarning($"收到未注册的 ClientRpc：rpcId={rpcId}");
            return;
        }
        entry.Run(data, param);
    }

    internal static void DispatchServer(short clientId, int roomId, byte rpcId, byte[] data, Segment param)
    {
        if (!ServerListeners.TryGetValue(rpcId, out ServerListenerEntry entry))
        {
            Utils.Debug.LogWarning($"收到未注册的 ServerRpc：rpcId={rpcId}");
            return;
        }
        entry.Run(clientId, roomId, data, param);
    }

    #endregion

    #region 注册 / 注销

    private static void AddClient(byte id, Delegate original, Action<byte[], Segment> run)
    {
        ClientListeners[id] = new ListenerEntry(original, run);
    }

    internal static void RemoveClient(byte id)
    {
        ClientListeners.Remove(id);
    }

    private static void AddServer(byte id, Delegate original, Action<short, int, byte[], Segment> run)
    {
        ServerListeners[id] = new ServerListenerEntry(original, run);
    }

    internal static void RemoveServer(byte id)
    {
        ServerListeners.Remove(id);
    }

    #region 客户端监听（无 roomId）

    internal static void AddClient(byte id, Action func)
    {
        AddClient(id, func, (data, s) => { func(); });
    }

    internal static void AddClient<T1>(byte id, Action<T1> func)
    {
        AddClient(id, func, (data, s) =>
        {
            int i = s.StartIndex;
            func(Read<T1>(data, ref i, s.StartIndex + s.Length));
        });
    }

    internal static void AddClient<T1, T2>(byte id, Action<T1, T2> func)
    {
        AddClient(id, func, (data, s) =>
        {
            int i = s.StartIndex;
            int invalid = s.StartIndex + s.Length;
            T1 p1 = Read<T1>(data, ref i, invalid);
            T2 p2 = Read<T2>(data, ref i, invalid);
            func(p1, p2);
        });
    }

    internal static void AddClient<T1, T2, T3>(byte id, Action<T1, T2, T3> func)
    {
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

    internal static void AddClient<T1, T2, T3, T4>(byte id, Action<T1, T2, T3, T4> func)
    {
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

    internal static void AddClient<T1, T2, T3, T4, T5>(byte id, Action<T1, T2, T3, T4, T5> func)
    {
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

    internal static void AddClient<T1, T2, T3, T4, T5, T6>(byte id, Action<T1, T2, T3, T4, T5, T6> func)
    {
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

    #endregion

    #region 服务器监听（首参 clientId，次参 roomId）

    internal static void AddServer(byte id, Action<short, int> func)
    {
        AddServer(id, func, (clientId, roomId, data, s) => { func(clientId, roomId); });
    }

    internal static void AddServer<T1>(byte id, Action<short, int, T1> func)
    {
        AddServer(id, func, (clientId, roomId, data, s) =>
        {
            int i = s.StartIndex;
            func(clientId, roomId, Read<T1>(data, ref i, s.StartIndex + s.Length));
        });
    }

    internal static void AddServer<T1, T2>(byte id, Action<short, int, T1, T2> func)
    {
        AddServer(id, func, (clientId, roomId, data, s) =>
        {
            int i = s.StartIndex;
            int invalid = s.StartIndex + s.Length;
            T1 p1 = Read<T1>(data, ref i, invalid);
            T2 p2 = Read<T2>(data, ref i, invalid);
            func(clientId, roomId, p1, p2);
        });
    }

    internal static void AddServer<T1, T2, T3>(byte id, Action<short, int, T1, T2, T3> func)
    {
        AddServer(id, func, (clientId, roomId, data, s) =>
        {
            int i = s.StartIndex;
            int invalid = s.StartIndex + s.Length;
            T1 p1 = Read<T1>(data, ref i, invalid);
            T2 p2 = Read<T2>(data, ref i, invalid);
            T3 p3 = Read<T3>(data, ref i, invalid);
            func(clientId, roomId, p1, p2, p3);
        });
    }

    internal static void AddServer<T1, T2, T3, T4>(byte id, Action<short, int, T1, T2, T3, T4> func)
    {
        AddServer(id, func, (clientId, roomId, data, s) =>
        {
            int i = s.StartIndex;
            int invalid = s.StartIndex + s.Length;
            T1 p1 = Read<T1>(data, ref i, invalid);
            T2 p2 = Read<T2>(data, ref i, invalid);
            T3 p3 = Read<T3>(data, ref i, invalid);
            T4 p4 = Read<T4>(data, ref i, invalid);
            func(clientId, roomId, p1, p2, p3, p4);
        });
    }

    internal static void AddServer<T1, T2, T3, T4, T5>(byte id, Action<short, int, T1, T2, T3, T4, T5> func)
    {
        AddServer(id, func, (clientId, roomId, data, s) =>
        {
            int i = s.StartIndex;
            int invalid = s.StartIndex + s.Length;
            T1 p1 = Read<T1>(data, ref i, invalid);
            T2 p2 = Read<T2>(data, ref i, invalid);
            T3 p3 = Read<T3>(data, ref i, invalid);
            T4 p4 = Read<T4>(data, ref i, invalid);
            T5 p5 = Read<T5>(data, ref i, invalid);
            func(clientId, roomId, p1, p2, p3, p4, p5);
        });
    }

    internal static void AddServer<T1, T2, T3, T4, T5, T6>(byte id, Action<short, int, T1, T2, T3, T4, T5, T6> func)
    {
        AddServer(id, func, (clientId, roomId, data, s) =>
        {
            int i = s.StartIndex;
            int invalid = s.StartIndex + s.Length;
            T1 p1 = Read<T1>(data, ref i, invalid);
            T2 p2 = Read<T2>(data, ref i, invalid);
            T3 p3 = Read<T3>(data, ref i, invalid);
            T4 p4 = Read<T4>(data, ref i, invalid);
            T5 p5 = Read<T5>(data, ref i, invalid);
            T6 p6 = Read<T6>(data, ref i, invalid);
            func(clientId, roomId, p1, p2, p3, p4, p5, p6);
        });
    }

    #endregion

    #endregion

    #region Invoke 辅助

    internal static void CallServer(byte id, Action func, Delivery delivery)
        => SendServerRpc(id, delivery, delegate(byte[] b, ref int i) { });

    internal static void CallServer<T1>(byte id, Action<T1> func, T1 p1, Delivery delivery)
        => SendServerRpc(id, delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); });

    internal static void CallServer<T1, T2>(byte id, Action<T1, T2> func, T1 p1, T2 p2, Delivery delivery)
        => SendServerRpc(id, delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); });

    internal static void CallServer<T1, T2, T3>(byte id, Action<T1, T2, T3> func, T1 p1, T2 p2, T3 p3, Delivery delivery)
        => SendServerRpc(id, delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); });

    internal static void CallServer<T1, T2, T3, T4>(byte id, Action<T1, T2, T3, T4> func, T1 p1, T2 p2, T3 p3, T4 p4, Delivery delivery)
        => SendServerRpc(id, delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); });

    internal static void CallServer<T1, T2, T3, T4, T5>(byte id, Action<T1, T2, T3, T4, T5> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, Delivery delivery)
        => SendServerRpc(id, delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); Write(p5, b, ref i); });

    internal static void CallServer<T1, T2, T3, T4, T5, T6>(byte id, Action<T1, T2, T3, T4, T5, T6> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, T6 p6, Delivery delivery)
        => SendServerRpc(id, delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); Write(p5, b, ref i); Write(p6, b, ref i); });

    internal static void CallServerLocal(int roomId, byte id, Action func)
        => InvokeServerLocal(roomId, id, delegate(byte[] b, ref int i) { });

    internal static void CallServerLocal<T1>(int roomId, byte id, Action<T1> func, T1 p1)
        => InvokeServerLocal(roomId, id, delegate(byte[] b, ref int i) { Write(p1, b, ref i); });

    internal static void CallServerLocal<T1, T2>(int roomId, byte id, Action<T1, T2> func, T1 p1, T2 p2)
        => InvokeServerLocal(roomId, id, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); });

    internal static void CallServerLocal<T1, T2, T3>(int roomId, byte id, Action<T1, T2, T3> func, T1 p1, T2 p2, T3 p3)
        => InvokeServerLocal(roomId, id, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); });

    internal static void CallServerLocal<T1, T2, T3, T4>(int roomId, byte id, Action<T1, T2, T3, T4> func, T1 p1, T2 p2, T3 p3, T4 p4)
        => InvokeServerLocal(roomId, id, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); });

    internal static void CallServerLocal<T1, T2, T3, T4, T5>(int roomId, byte id, Action<T1, T2, T3, T4, T5> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5)
        => InvokeServerLocal(roomId, id, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); Write(p5, b, ref i); });

    internal static void CallServerLocal<T1, T2, T3, T4, T5, T6>(int roomId, byte id, Action<T1, T2, T3, T4, T5, T6> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, T6 p6)
        => InvokeServerLocal(roomId, id, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); Write(p5, b, ref i); Write(p6, b, ref i); });

    internal static void CallClient(int roomId, byte id, Action func, Delivery delivery)
        => SendClientRpc(roomId, id, delivery, delegate(byte[] b, ref int i) { });

    internal static void CallClient<T1>(int roomId, byte id, Action<T1> func, T1 p1, Delivery delivery)
        => SendClientRpc(roomId, id, delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); });

    internal static void CallClient<T1, T2>(int roomId, byte id, Action<T1, T2> func, T1 p1, T2 p2, Delivery delivery)
        => SendClientRpc(roomId, id, delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); });

    internal static void CallClient<T1, T2, T3>(int roomId, byte id, Action<T1, T2, T3> func, T1 p1, T2 p2, T3 p3, Delivery delivery)
        => SendClientRpc(roomId, id, delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); });

    internal static void CallClient<T1, T2, T3, T4>(int roomId, byte id, Action<T1, T2, T3, T4> func, T1 p1, T2 p2, T3 p3, T4 p4, Delivery delivery)
        => SendClientRpc(roomId, id, delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); });

    internal static void CallClient<T1, T2, T3, T4, T5>(int roomId, byte id, Action<T1, T2, T3, T4, T5> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, Delivery delivery)
        => SendClientRpc(roomId, id, delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); Write(p5, b, ref i); });

    internal static void CallClient<T1, T2, T3, T4, T5, T6>(int roomId, byte id, Action<T1, T2, T3, T4, T5, T6> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, T6 p6, Delivery delivery)
        => SendClientRpc(roomId, id, delivery, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); Write(p5, b, ref i); Write(p6, b, ref i); });

    internal static void CallClientLocal(byte id, Action func)
        => InvokeClientLocal(id, delegate(byte[] b, ref int i) { });

    internal static void CallClientLocal<T1>(byte id, Action<T1> func, T1 p1)
        => InvokeClientLocal(id, delegate(byte[] b, ref int i) { Write(p1, b, ref i); });

    internal static void CallClientLocal<T1, T2>(byte id, Action<T1, T2> func, T1 p1, T2 p2)
        => InvokeClientLocal(id, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); });

    internal static void CallClientLocal<T1, T2, T3>(byte id, Action<T1, T2, T3> func, T1 p1, T2 p2, T3 p3)
        => InvokeClientLocal(id, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); });

    internal static void CallClientLocal<T1, T2, T3, T4>(byte id, Action<T1, T2, T3, T4> func, T1 p1, T2 p2, T3 p3, T4 p4)
        => InvokeClientLocal(id, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); });

    internal static void CallClientLocal<T1, T2, T3, T4, T5>(byte id, Action<T1, T2, T3, T4, T5> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5)
        => InvokeClientLocal(id, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); Write(p5, b, ref i); });

    internal static void CallClientLocal<T1, T2, T3, T4, T5, T6>(byte id, Action<T1, T2, T3, T4, T5, T6> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, T6 p6)
        => InvokeClientLocal(id, delegate(byte[] b, ref int i) { Write(p1, b, ref i); Write(p2, b, ref i); Write(p3, b, ref i); Write(p4, b, ref i); Write(p5, b, ref i); Write(p6, b, ref i); });

    #endregion
}

/// <summary>
/// 服务器 → 客户端。用 byte id 标识目标函数。
/// 客户端 Invoke 不带 roomId，只本地执行；服务器 Invoke 必须带 roomId。
/// 客户端 AddListener/RemoveListener 按 byte id 注册，处理器只有业务参数。
/// </summary>
public static class ClientRpc
{
    public static void AddListener(byte id, Action func) => RpcWire.AddClient(id, func);
    public static void RemoveListener(byte id) => RpcWire.RemoveClient(id);
    public static void Invoke(byte id, Action func, Delivery delivery = Delivery.Reliable) => RpcWire.CallClientLocal(id, func);
    public static void Invoke(int roomId, byte id, Action func, Delivery delivery = Delivery.Reliable) => RpcWire.CallClient(roomId, id, func, delivery);

    public static void AddListener<T1>(byte id, Action<T1> func) => RpcWire.AddClient(id, func);
    public static void Invoke<T1>(byte id, Action<T1> func, T1 p1, Delivery delivery = Delivery.Reliable) => RpcWire.CallClientLocal(id, func, p1);
    public static void Invoke<T1>(int roomId, byte id, Action<T1> func, T1 p1, Delivery delivery = Delivery.Reliable) => RpcWire.CallClient(roomId, id, func, p1, delivery);

    public static void AddListener<T1, T2>(byte id, Action<T1, T2> func) => RpcWire.AddClient(id, func);
    public static void Invoke<T1, T2>(byte id, Action<T1, T2> func, T1 p1, T2 p2, Delivery delivery = Delivery.Reliable) => RpcWire.CallClientLocal(id, func, p1, p2);
    public static void Invoke<T1, T2>(int roomId, byte id, Action<T1, T2> func, T1 p1, T2 p2, Delivery delivery = Delivery.Reliable) => RpcWire.CallClient(roomId, id, func, p1, p2, delivery);

    public static void AddListener<T1, T2, T3>(byte id, Action<T1, T2, T3> func) => RpcWire.AddClient(id, func);
    public static void Invoke<T1, T2, T3>(byte id, Action<T1, T2, T3> func, T1 p1, T2 p2, T3 p3, Delivery delivery = Delivery.Reliable) => RpcWire.CallClientLocal(id, func, p1, p2, p3);
    public static void Invoke<T1, T2, T3>(int roomId, byte id, Action<T1, T2, T3> func, T1 p1, T2 p2, T3 p3, Delivery delivery = Delivery.Reliable) => RpcWire.CallClient(roomId, id, func, p1, p2, p3, delivery);

    public static void AddListener<T1, T2, T3, T4>(byte id, Action<T1, T2, T3, T4> func) => RpcWire.AddClient(id, func);
    public static void Invoke<T1, T2, T3, T4>(byte id, Action<T1, T2, T3, T4> func, T1 p1, T2 p2, T3 p3, T4 p4, Delivery delivery = Delivery.Reliable) => RpcWire.CallClientLocal(id, func, p1, p2, p3, p4);
    public static void Invoke<T1, T2, T3, T4>(int roomId, byte id, Action<T1, T2, T3, T4> func, T1 p1, T2 p2, T3 p3, T4 p4, Delivery delivery = Delivery.Reliable) => RpcWire.CallClient(roomId, id, func, p1, p2, p3, p4, delivery);

    public static void AddListener<T1, T2, T3, T4, T5>(byte id, Action<T1, T2, T3, T4, T5> func) => RpcWire.AddClient(id, func);
    public static void Invoke<T1, T2, T3, T4, T5>(byte id, Action<T1, T2, T3, T4, T5> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, Delivery delivery = Delivery.Reliable) => RpcWire.CallClientLocal(id, func, p1, p2, p3, p4, p5);
    public static void Invoke<T1, T2, T3, T4, T5>(int roomId, byte id, Action<T1, T2, T3, T4, T5> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, Delivery delivery = Delivery.Reliable) => RpcWire.CallClient(roomId, id, func, p1, p2, p3, p4, p5, delivery);

    public static void AddListener<T1, T2, T3, T4, T5, T6>(byte id, Action<T1, T2, T3, T4, T5, T6> func) => RpcWire.AddClient(id, func);
    public static void Invoke<T1, T2, T3, T4, T5, T6>(byte id, Action<T1, T2, T3, T4, T5, T6> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, T6 p6, Delivery delivery = Delivery.Reliable) => RpcWire.CallClientLocal(id, func, p1, p2, p3, p4, p5, p6);
    public static void Invoke<T1, T2, T3, T4, T5, T6>(int roomId, byte id, Action<T1, T2, T3, T4, T5, T6> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, T6 p6, Delivery delivery = Delivery.Reliable) => RpcWire.CallClient(roomId, id, func, p1, p2, p3, p4, p5, p6, delivery);
}

/// <summary>
/// 客户端 → 服务器。用 byte id 标识目标函数。
/// 客户端 Invoke 不带 roomId，服务器按连接所在房间补 roomId；服务器 Invoke 必须带 roomId。
/// 服务器 AddListener/RemoveListener 按 byte id 注册，处理器首参 clientId、次参 roomId。
/// </summary>
public static class ServerRpc
{
    public static void AddListener(byte id, Action<short, int> func) => RpcWire.AddServer(id, func);
    public static void RemoveListener(byte id) => RpcWire.RemoveServer(id);
    public static void Invoke(byte id, Action func, Delivery delivery = Delivery.Reliable) => RpcWire.CallServer(id, func, delivery);
    public static void Invoke(int roomId, byte id, Action func, Delivery delivery = Delivery.Reliable) => RpcWire.CallServerLocal(roomId, id, func);

    public static void AddListener<T1>(byte id, Action<short, int, T1> func) => RpcWire.AddServer(id, func);
    public static void Invoke<T1>(byte id, Action<T1> func, T1 p1, Delivery delivery = Delivery.Reliable) => RpcWire.CallServer(id, func, p1, delivery);
    public static void Invoke<T1>(int roomId, byte id, Action<T1> func, T1 p1, Delivery delivery = Delivery.Reliable) => RpcWire.CallServerLocal(roomId, id, func, p1);

    public static void AddListener<T1, T2>(byte id, Action<short, int, T1, T2> func) => RpcWire.AddServer(id, func);
    public static void Invoke<T1, T2>(byte id, Action<T1, T2> func, T1 p1, T2 p2, Delivery delivery = Delivery.Reliable) => RpcWire.CallServer(id, func, p1, p2, delivery);
    public static void Invoke<T1, T2>(int roomId, byte id, Action<T1, T2> func, T1 p1, T2 p2, Delivery delivery = Delivery.Reliable) => RpcWire.CallServerLocal(roomId, id, func, p1, p2);

    public static void AddListener<T1, T2, T3>(byte id, Action<short, int, T1, T2, T3> func) => RpcWire.AddServer(id, func);
    public static void Invoke<T1, T2, T3>(byte id, Action<T1, T2, T3> func, T1 p1, T2 p2, T3 p3, Delivery delivery = Delivery.Reliable) => RpcWire.CallServer(id, func, p1, p2, p3, delivery);
    public static void Invoke<T1, T2, T3>(int roomId, byte id, Action<T1, T2, T3> func, T1 p1, T2 p2, T3 p3, Delivery delivery = Delivery.Reliable) => RpcWire.CallServerLocal(roomId, id, func, p1, p2, p3);

    public static void AddListener<T1, T2, T3, T4>(byte id, Action<short, int, T1, T2, T3, T4> func) => RpcWire.AddServer(id, func);
    public static void Invoke<T1, T2, T3, T4>(byte id, Action<T1, T2, T3, T4> func, T1 p1, T2 p2, T3 p3, T4 p4, Delivery delivery = Delivery.Reliable) => RpcWire.CallServer(id, func, p1, p2, p3, p4, delivery);
    public static void Invoke<T1, T2, T3, T4>(int roomId, byte id, Action<T1, T2, T3, T4> func, T1 p1, T2 p2, T3 p3, T4 p4, Delivery delivery = Delivery.Reliable) => RpcWire.CallServerLocal(roomId, id, func, p1, p2, p3, p4);

    public static void AddListener<T1, T2, T3, T4, T5>(byte id, Action<short, int, T1, T2, T3, T4, T5> func) => RpcWire.AddServer(id, func);
    public static void Invoke<T1, T2, T3, T4, T5>(byte id, Action<T1, T2, T3, T4, T5> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, Delivery delivery = Delivery.Reliable) => RpcWire.CallServer(id, func, p1, p2, p3, p4, p5, delivery);
    public static void Invoke<T1, T2, T3, T4, T5>(int roomId, byte id, Action<T1, T2, T3, T4, T5> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, Delivery delivery = Delivery.Reliable) => RpcWire.CallServerLocal(roomId, id, func, p1, p2, p3, p4, p5);

    public static void AddListener<T1, T2, T3, T4, T5, T6>(byte id, Action<short, int, T1, T2, T3, T4, T5, T6> func) => RpcWire.AddServer(id, func);
    public static void Invoke<T1, T2, T3, T4, T5, T6>(byte id, Action<T1, T2, T3, T4, T5, T6> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, T6 p6, Delivery delivery = Delivery.Reliable) => RpcWire.CallServer(id, func, p1, p2, p3, p4, p5, p6, delivery);
    public static void Invoke<T1, T2, T3, T4, T5, T6>(int roomId, byte id, Action<T1, T2, T3, T4, T5, T6> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, T6 p6, Delivery delivery = Delivery.Reliable) => RpcWire.CallServerLocal(roomId, id, func, p1, p2, p3, p4, p5, p6);
}
