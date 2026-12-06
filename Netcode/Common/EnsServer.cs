using ProtocolWrapper;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using Utils;

public class EnsServer
{
    internal static EnsServer Instance;

    public static Func<EnsRoomManager> RoomManagerFactory;
    public static Func<int,EnsRoom> RoomFactory;

    internal Dictionary<int, EnsConnection> ClientConnections;
    // 待移除集合只在主线程读写，按需增长，不预分配最大连接数
    private readonly List<int> ToRemove = new List<int>();
    private readonly ConcurrentQueue<ProtocolBase> PendingConnections = new ConcurrentQueue<ProtocolBase>();
    private readonly Action<ProtocolBase> connectionReceiver;
    internal EnsRoomManager RoomManager;
    internal ListenerBase Listener;

    private short connectionIndex=0;

    public bool On;

    public EnsServer(IPAddress ip, int port)
    {
        Instance = this;

        ClientConnections = new Dictionary<int, EnsConnection>();
        // 自定义传输即使从工作线程报告连接，也只会在这里记录；
        // EnsConnection 和 ClientConnections 始终由主循环创建、修改。
        connectionReceiver = conn =>
        {
            if (conn != null) PendingConnections.Enqueue(conn);
        };
        Protocol.OnRecvConnection = connectionReceiver;

        Listener = Protocol.GetListener(ip, port);
        RoomManager =RoomManagerFactory==null? 
            new EnsRoomManager():
            RoomManagerFactory.Invoke();
        On = true;
    }
    internal virtual void OnRecvConnection(ProtocolBase conn)
    {
        do
        {
            connectionIndex++;
            if (connectionIndex == short.MaxValue)
            {
                connectionIndex = 0;
            }
        } 
        while (ClientConnections.ContainsKey(connectionIndex));
        short index = connectionIndex;
        EnsConnection connection = new EnsConnection(conn, index,OnConnectionShutDown);
        ClientConnections.Add(index, connection);
    }
    private void AcceptPendingConnections()
    {
        while (PendingConnections.TryDequeue(out var connection))
        {
            if (!On)
            {
                connection.ShutDown();
                connection.Dispose();
                continue;
            }
            OnRecvConnection(connection);
        }
    }
    internal void OnConnectionShutDown(EnsConnection conn)
    {
        if (!On) return;
        if (conn.room != null) conn.room.Exit(conn);
        ToRemove.Add(conn.ClientId);
    }
    public void StartListening()
    {
        if (!On || Listener == null)
        {
            Utils.Debug.LogError("服务器未启动，无法开始监听");
            return;
        }
        if (!Listener.Listening) Listener.StartListening();
    }
    public void EndListening()
    {
        if (!On || Listener == null) return;
        if (Listener.Listening) Listener.EndListening();
    }
    internal void Update()
    {
        if (!On) return;
        Listener?.Update();
        AcceptPendingConnections();
        RoomManager.Update();
        foreach (var r in RoomManager.rooms) r.Value.Update();

        foreach (var kvp in ClientConnections)
        {
            var i=kvp.Value;
            if (Time.timeMs > i.hbRecvTime)
            {
                ToRemove.Add(kvp.Key);
                continue;
            }
            i.Update();
        }
        if (ToRemove.Count > 0)
        {
            // ShutDown 回调可能再次加入 id，用索引遍历避免枚举器失效
            for (int i = 0; i < ToRemove.Count; i++)
            {
                int connectionIndex = ToRemove[i];
                if (!ClientConnections.TryGetValue(connectionIndex, out var connection)) continue;
                connection.ShutDown();
                ClientConnections.Remove(connectionIndex);
            }
            ToRemove.Clear();
        }
    }
    internal void FlushSendBuffer()
    {
        if (!On) return;
        foreach (var i in ClientConnections.Values) i.FlushSendBuffer();
    }
    public virtual void ShutDown()
    {
        if (!On) return;
        On = false;
        EndListening();
        Listener?.ShutDown();
        Listener?.Dispose();
        if (Protocol.OnRecvConnection == connectionReceiver)
            Protocol.OnRecvConnection = null;
        AcceptPendingConnections();
        RoomManager.ShutDown();
        foreach (var i in ClientConnections.Values) i.ShutDown();
        ClientConnections.Clear();
        ToRemove.Clear();
        ClientConnections = null;
        Listener = null;
        RoomManager = null;
        Instance = null;
    }
}
