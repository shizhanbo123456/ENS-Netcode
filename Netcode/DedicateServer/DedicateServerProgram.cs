using System.Net;
using System.Threading;

public class DedicateServerProgram
{
    public long DisconnectThreshold = 3000;// 毫秒
    public long HeartbeatMsgInterval = 200;// 毫秒
    public ProtocolWrapper.ProtocolType ProtocolType = ProtocolWrapper.ProtocolType.UDP;
    public bool PrintRoomData = true;

    //为空则视为IPAddress.Any
    public string IP;
    public int port = 65432;

    public void Start()
    {
        EnsInstance.DisconnectThreshold = DisconnectThreshold;
        EnsInstance.HeartbeatMsgInterval = HeartbeatMsgInterval;
        ProtocolWrapper.Protocol.defaultProtocol = ProtocolType;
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