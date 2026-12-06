using ProtocolWrapper;
using System;
using System.Net;
using System.Threading;

public class DedicateServerProgram
{
    public long DisconnectThreshold = 3000;// 毫秒
    public long HeartbeatMsgInterval = 200;// 毫秒

    /// <summary>
    /// 服务器监听器工厂；为空则走 UDP。
    /// 例：ListenerFactory = TransportTcp.GetListener;
    /// </summary>
    public Func<IPAddress, int, ListenerBase> ListenerFactory;

    public bool PrintRoomData = true;

    //为空则视为IPAddress.Any
    public string IP;
    public int port = 65432;

    public void Start()
    {
        EnsInstance.DisconnectThreshold = DisconnectThreshold;
        EnsInstance.HeartbeatMsgInterval = HeartbeatMsgInterval;
        Protocol.ListenerFactory = ListenerFactory;
        IPAddress ip = string.IsNullOrEmpty(IP) ? IPAddress.Any : IPAddress.Parse(IP);
        EnsRoomManager.PrintRoomData = PrintRoomData;

        EnsServerEventRegister.RegistDedicateServer();

        global::Loop.InitServer();
        global::Loop.InitCommon();

        EnsInstance.Server = new EnsServer(ip,port);
        EnsInstance.Server.StartListening();
    }
    public void Loop()
    {
        global::Loop.LoopCommon();
        global::Loop.LoopServer();

        EnsInstance.Server.Update();
        EnsInstance.Server.FlushSendBuffer();

        Thread.Sleep(1);
    }
}