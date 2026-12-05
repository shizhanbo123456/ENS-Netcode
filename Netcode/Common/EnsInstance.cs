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
    public static bool HasAuthority = false;
    public static int LocalClientDelay=20;

    public static bool DevelopmentDebug;

    public static float DisconnectThreshold = 3f;// 上次接收心跳检测时间超过此阈值会认为断开了连接
    public static float HeartbeatMsgInterval = 0.2f;// 发送心跳检测消息的间隔

    public static float ReliableKeyExistTime = 3f;//关键信息发送生效时长
    public static float UnconfirmedKeySendInterval = 0.05f;//未确认的关键信息发送间隔
    public static float ReceiverKeyExistTime = 2f;//对方对关键信息的忽略时长
    public static float StriveKeySendInterval = 0.01f;
    public static int StriveKeyResendCount = 3;

    public static int frameRate;

#if UNITY_2017_1_OR_NEWER
    public static Action OnConnectionRejected;
    public static Action OnServerConnect;
    public static Action OnServerDisconnect;
    public static Action<short> OnClientEnter;//有新用户连接到服务器时触发(新用户自身不调用)
    public static Action<short> OnClientExit;//有用户与服务器断开时调用(断开的用户自身不调用)
    public static Action OnAuthorityChanged;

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
