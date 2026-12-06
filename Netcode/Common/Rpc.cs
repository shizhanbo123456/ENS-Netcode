using System;
using System.Collections.Generic;
using Ens.ProtoFormat;
using Utils;

// RPC 参数写入委托：Invoke 的非泛型生成重载捕获实参，写入 256 字节缓冲
internal delegate void RpcParamWriter(byte[] buffer, ref int index);

/// <summary>
/// ClientRpc / ServerRpc 的公共底层。
/// 不使用反射：参数序列化 / 反序列化全部由 Gen 目录生成的非泛型重载直接调用 *Serializer。
/// 未生成代码时公开的泛型 Invoke / Delegate 版 AddListener 只打印错误。
/// </summary>
internal static class RpcWire
{
    private sealed class ListenerEntry
    {
        internal Action<byte[], Segment> Run;
        internal ListenerEntry(Action<byte[], Segment> run) { Run = run; }
    }

    private sealed class ServerListenerEntry
    {
        internal Action<short, int, byte[], Segment> Run;
        internal ServerListenerEntry(Action<short, int, byte[], Segment> run) { Run = run; }
    }

    private static readonly Dictionary<byte, ListenerEntry> ClientListeners = new Dictionary<byte, ListenerEntry>();
    private static readonly Dictionary<byte, ServerListenerEntry> ServerListeners = new Dictionary<byte, ServerListenerEntry>();

    private const int ParamBufferSize = 256;

    internal static void NotGenerated(string api, byte id)
    {
        Debug.LogError($"RPC 代码未生成：{api} rpcId={id}。请在 Unity 菜单执行 Ens > Generate Rpc Code 后重试。");
    }

    #region 打包 / 发送

    private static byte[] BeginPack(byte rpcId, out int index)
    {
        byte[] buffer = BytesPool.GetBuffer(ParamBufferSize, false);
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
            Debug.LogError("当前状态不能发送 ServerRpc：客户端未启动");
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
        Debug.LogError("当前状态不能发送 ServerRpc：非 Unity 平台不支持客户端");
#endif
    }

    private static void SendClientRpc(int roomId, byte rpcId, Delivery delivery, RpcParamWriter writer)
    {
        SortedDictionary<int, EnsRoom> rooms = EnsRoomManager.Instance == null ? null : EnsRoomManager.Instance.rooms;
        if (rooms == null || !rooms.TryGetValue(roomId, out EnsRoom room))
        {
            Debug.LogError($"当前房间 {roomId} 不存在，ClientRpc 未发送");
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

    #endregion

    #region 分发

    internal static void DispatchClient(byte rpcId, byte[] data, Segment param)
    {
        if (!ClientListeners.TryGetValue(rpcId, out ListenerEntry entry))
        {
            Debug.LogWarning($"收到未注册的 ClientRpc：rpcId={rpcId}");
            return;
        }
        entry.Run(data, param);
    }

    internal static void DispatchServer(short clientId, int roomId, byte rpcId, byte[] data, Segment param)
    {
        if (!ServerListeners.TryGetValue(rpcId, out ServerListenerEntry entry))
        {
            Debug.LogWarning($"收到未注册的 ServerRpc：rpcId={rpcId}");
            return;
        }
        entry.Run(clientId, roomId, data, param);
    }

    #endregion

    #region 注册 / 注销

    private static void AddClient(byte id, Action<byte[], Segment> run)
    {
        ClientListeners[id] = new ListenerEntry(run);
    }

    internal static void RemoveClient(byte id)
    {
        ClientListeners.Remove(id);
    }

    private static void AddServer(byte id, Action<short, int, byte[], Segment> run)
    {
        ServerListeners[id] = new ServerListenerEntry(run);
    }

    internal static void RemoveServer(byte id)
    {
        ServerListeners.Remove(id);
    }

    #endregion

    #region 生成代码专用入口

    internal static void CallClientDirect(int roomId, byte id, Delivery delivery, RpcParamWriter writer)
        => SendClientRpc(roomId, id, delivery, writer);

    internal static void CallServerDirect(byte id, Delivery delivery, RpcParamWriter writer)
        => SendServerRpc(id, delivery, writer);

    internal static void AddClientDirect(byte id, Action<byte[], Segment> run)
        => AddClient(id, run);

    internal static void AddServerDirect(byte id, Action<short, int, byte[], Segment> run)
        => AddServer(id, run);

    #endregion
}

/// <summary>
/// 服务器 → 客户端。用 byte id 标识目标函数。
/// 仅服务器可调用 Invoke（带 roomId，广播到指定房间）。
/// AddListener 统一接受 Delegate；实际解析 / 调用由生成的非泛型重载完成。
/// </summary>
public static partial class ClientRpc
{
    public static void AddListener(byte id, Delegate func)
        => RpcWire.NotGenerated("ClientRpc.AddListener", id);

    public static void RemoveListener(byte id) => RpcWire.RemoveClient(id);

    public static void Invoke(int roomId, byte id, Delegate func, Delivery delivery = Delivery.Reliable)
        => RpcWire.NotGenerated("ClientRpc.Invoke", id);

    public static void Invoke<T1>(int roomId, byte id, Action<T1> func, T1 p1, Delivery delivery = Delivery.Reliable)
        => RpcWire.NotGenerated("ClientRpc.Invoke", id);

    public static void Invoke<T1, T2>(int roomId, byte id, Action<T1, T2> func, T1 p1, T2 p2, Delivery delivery = Delivery.Reliable)
        => RpcWire.NotGenerated("ClientRpc.Invoke", id);

    public static void Invoke<T1, T2, T3>(int roomId, byte id, Action<T1, T2, T3> func, T1 p1, T2 p2, T3 p3, Delivery delivery = Delivery.Reliable)
        => RpcWire.NotGenerated("ClientRpc.Invoke", id);

    public static void Invoke<T1, T2, T3, T4>(int roomId, byte id, Action<T1, T2, T3, T4> func, T1 p1, T2 p2, T3 p3, T4 p4, Delivery delivery = Delivery.Reliable)
        => RpcWire.NotGenerated("ClientRpc.Invoke", id);

    public static void Invoke<T1, T2, T3, T4, T5>(int roomId, byte id, Action<T1, T2, T3, T4, T5> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, Delivery delivery = Delivery.Reliable)
        => RpcWire.NotGenerated("ClientRpc.Invoke", id);

    public static void Invoke<T1, T2, T3, T4, T5, T6>(int roomId, byte id, Action<T1, T2, T3, T4, T5, T6> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, T6 p6, Delivery delivery = Delivery.Reliable)
        => RpcWire.NotGenerated("ClientRpc.Invoke", id);
}

/// <summary>
/// 客户端 → 服务器。用 byte id 标识目标函数。
/// 仅客户端可调用 Invoke（不带 roomId，服务器按连接补 roomId）。
/// AddListener 统一接受 Delegate；服务器监听器前两参固定为 clientId、roomId。
/// </summary>
public static partial class ServerRpc
{
    public static void AddListener(byte id, Delegate func)
        => RpcWire.NotGenerated("ServerRpc.AddListener", id);

    public static void RemoveListener(byte id) => RpcWire.RemoveServer(id);

    public static void Invoke(byte id, Delegate func, Delivery delivery = Delivery.Reliable)
        => RpcWire.NotGenerated("ServerRpc.Invoke", id);

    public static void Invoke<T1>(byte id, Action<T1> func, T1 p1, Delivery delivery = Delivery.Reliable)
        => RpcWire.NotGenerated("ServerRpc.Invoke", id);

    public static void Invoke<T1, T2>(byte id, Action<T1, T2> func, T1 p1, T2 p2, Delivery delivery = Delivery.Reliable)
        => RpcWire.NotGenerated("ServerRpc.Invoke", id);

    public static void Invoke<T1, T2, T3>(byte id, Action<T1, T2, T3> func, T1 p1, T2 p2, T3 p3, Delivery delivery = Delivery.Reliable)
        => RpcWire.NotGenerated("ServerRpc.Invoke", id);

    public static void Invoke<T1, T2, T3, T4>(byte id, Action<T1, T2, T3, T4> func, T1 p1, T2 p2, T3 p3, T4 p4, Delivery delivery = Delivery.Reliable)
        => RpcWire.NotGenerated("ServerRpc.Invoke", id);

    public static void Invoke<T1, T2, T3, T4, T5>(byte id, Action<T1, T2, T3, T4, T5> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, Delivery delivery = Delivery.Reliable)
        => RpcWire.NotGenerated("ServerRpc.Invoke", id);

    public static void Invoke<T1, T2, T3, T4, T5, T6>(byte id, Action<T1, T2, T3, T4, T5, T6> func, T1 p1, T2 p2, T3 p3, T4 p4, T5 p5, T6 p6, Delivery delivery = Delivery.Reliable)
        => RpcWire.NotGenerated("ServerRpc.Invoke", id);
}
