using System;
using System.Collections.Generic;

public class EnsInstance
{
    public static bool enableBitTransform=false;

#if UNITY_2017_1_OR_NEWER
    public static EnsCorrespondent Corr;
#endif

    public static EnsServer Server;
#if UNITY_2017_1_OR_NEWER
    internal static EnsClient Client;
    internal static EnsHost Host;
#endif

    public static short LocalClientId = -1;
    public static int PresentRoomId = 0;
    public static int LocalClientDelay=20;          // 单程延迟（毫秒）
    public static long ServerTimeMs;                // 估算的服务器单调毫秒，已加单程延迟修正

    public static bool DevelopmentDebug;

    public static long DisconnectThreshold = 3000;// 毫秒：超过此时间未收到消息即断线
    public static long HeartbeatMsgInterval = 200;// 毫秒：心跳发送间隔

    public static long ReliableKeyExistTime = 3000;// 毫秒：关键信息发送生效时长
    public static long UnconfirmedKeySendInterval = 50;// 毫秒：未确认消息重发间隔
    public static long ReceiverKeyExistTime = 2000;// 毫秒：接收端对关键信息的去重时长
    public static long StriveKeySendInterval = 10;// 毫秒：Strive 重发间隔
    public static int StriveKeyResendCount = 3;

    public static int frameRate;

#if UNITY_2017_1_OR_NEWER
    public static Action OnConnectionRejected;
    public static Action OnServerConnect;
    public static Action OnServerDisconnect;
    public static Action<short> OnClientJoin;//有新成员加入房间时触发(新成员自身不调用)
    public static Action<short> OnClientExit;//有用户与服务器断开时调用(断开的用户自身不调用)

    public static Action OnCreateRoom;
    public static Action OnJoinRoom;
    public static Action OnExitRoom;


    //确保断开连接事件只会触发一次(避免多次调用ShutDown)
    //用户不需要注意此参数
    internal static bool RoomExitInvoke = true;
    internal static bool ServerDisconnectInvoke = true;
    internal static bool ClientConnectRejected = false;
#endif
}
