using Ens.ProtoFormat;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using UnityEngine;

public class EnsCorrespondent :MonoBehaviour
{
    [Tooltip("The ip of the server which you gonna connect")]
    public string IP = "127.0.0.1";
    [Tooltip("The port of connections, for both server and clients")]
    public int Port = 65432;
    public enum NetworkMode
    {
        None, Client, Host, Server
    }
    [Tooltip("Which character the current game is at")]
    public NetworkMode networkMode;

    [Tooltip("In which way the client would receive data multithreading or asynchronous")]
    public ProtocolWrapper.ConcurrentType recvMode;

    [Space]
    [Tooltip("关键信息的生效时长（毫秒），含发送与忽略回应")]
    public int KeyExistTime = 5000;
    [Tooltip("未确认的关键信息重发间隔（毫秒）")]
    public int KeySendInterval = 200;
    [Tooltip("接收端对关键信息的去重时长（毫秒）")]
    public int RKeyExistTime = 5000;

    [Tooltip("Strive 重发间隔（毫秒）")]
    public int StriveKeySendInterval = 10;
    [Tooltip("How many times to resend strive keys")]
    public int StriveKeyResendCount = 3;

    [Space]
    public bool EnableBitTransform = false;
    public bool DevelopmentDebug = true;

    [Space]
    /// <summary>
    /// 上次接收心跳检测时间超过此阈值会认为断开了连接
    /// </summary>
    [Tooltip("超过该时间（毫秒）未收到消息即断线")]
    public int DisconnectThreshold = 3000;
    /// <summary>
    /// 发送心跳检测消息的间隔（毫秒）
    /// </summary>
    [Tooltip("心跳发送间隔（毫秒）")]
    public int HeartbeatMsgInterval = 200;


    private bool shutdownStarted;

    private void Awake()
    {
        if (DisconnectThreshold <= HeartbeatMsgInterval+100) DisconnectThreshold = HeartbeatMsgInterval + 100;

        EnsInstance.Corr = this;

        EnsInstance.enableBitTransform = EnableBitTransform;
        EnsInstance.DevelopmentDebug = DevelopmentDebug;

        EnsInstance.ReliableKeyExistTime = KeyExistTime;
        EnsInstance.UnconfirmedKeySendInterval = KeySendInterval;
        EnsInstance.ReceiverKeyExistTime = RKeyExistTime;

        EnsInstance.DisconnectThreshold = DisconnectThreshold;
        EnsInstance.HeartbeatMsgInterval = HeartbeatMsgInterval;
        EnsInstance.StriveKeySendInterval = StriveKeySendInterval;
        EnsInstance.StriveKeyResendCount = StriveKeyResendCount;

        ProtocolWrapper.Protocol.mode = recvMode;

        EnsServerEventRegister.RegistDedicateServer();
        EnsClientEventRegister.RegistUnity();

        Loop.InitCommon();
        if (networkMode == NetworkMode.Host || networkMode == NetworkMode.Server)
        {
            EnsInstance.Server?.Update();
            EnsInstance.Server?.FlushSendBuffer();
            Loop.InitServer();
        }
        if (networkMode == NetworkMode.Host || networkMode == NetworkMode.Client)
        {
            EnsInstance.Client?.Update();
            EnsInstance.Client?.FlushSendBuffer();
            Loop.InitClient();
        }
    }
    public void FlushSendBufferNow()
    {
        if (networkMode == NetworkMode.Host||networkMode==NetworkMode.Server)
        {
            EnsInstance.Server?.FlushSendBuffer();
        }
        if (networkMode == NetworkMode.Host || networkMode == NetworkMode.Client)
        {
            EnsInstance.Client?.FlushSendBuffer();
        }
    }
    private void Update()
    {
        Loop.LoopCommon();
        if (networkMode == NetworkMode.Host || networkMode == NetworkMode.Server)//Clear send buffer and handle recv buffer
        {
            EnsInstance.Server?.Update();
            EnsInstance.Server?.FlushSendBuffer();
            Loop.LoopServer();
        }
        if (networkMode == NetworkMode.Host || networkMode == NetworkMode.Client)
        {
            EnsInstance.Client?.Update();
            EnsInstance.Client?.FlushSendBuffer();
            Loop.LoopClient();
        }
    }
    public void StartHost()
    {
        if (networkMode != NetworkMode.None)
        {
            Debug.LogWarning("已启动，关闭后才可调用");
            return;
        }
        if (!IPAddress.TryParse(IP, out _) || Port < 0 || Port > 65535)
        {
            Debug.Log("输入的IP或端口有误");
            return;
        }

        shutdownStarted = false;
        networkMode = NetworkMode.Host;
        EnsHost.Create(out var host, out var client);
        EnsInstance.Server = new EnsServer(IPAddress.Any,Port);
        EnsInstance.Server.ClientConnections.Add(host.ClientId,host);
        EnsInstance.OnServerConnect.Invoke();
    }
    public void StartClient()
    {
        if (networkMode != NetworkMode.None)
        {
            Debug.LogWarning("已启动，关闭后才可调用");
            return;
        }
        if (!IPAddress.TryParse(IP, out _) || Port < 0 || Port > 65535)
        {
            Debug.Log("输入的IP或端口有误");
            return;
        }

        try
        {
            EnsInstance.ClientConnectRejected = true;
            shutdownStarted = false;
            networkMode = NetworkMode.Client;
            EnsInstance.Client = new EnsClient(IP, Port);
        }
        catch (Exception e)
        {
            Debug.LogError("客户端启动失败，IP=" + IP + " Port=" + Port + " Log:" + e.ToString());
            ShutDown();
        }
    }
    public void StartServer()
    {
        if (networkMode != NetworkMode.None)
        {
            Debug.LogWarning("已启动，关闭后才可调用");
            return;
        }
        if (!IPAddress.TryParse(IP, out _) || Port < 0 || Port > 65535)
        {
            Debug.Log("输入的IP或端口有误");
            return;
        }

        networkMode = NetworkMode.Server;
        EnsInstance.Server = new EnsServer(ip, port);
    }
    public void SetServerListening(bool listening)
    {
        if (EnsInstance.Server == null)
        {
            Debug.LogError("未启动服务器");
            return;
        }
        if(listening)EnsInstance.Server.StartListening();
        else EnsInstance.Server.EndListening();
    }

    public virtual void ShutDown()
    {
        if (shutdownStarted) return;
        shutdownStarted = true;
        try
        {
            if (networkMode == NetworkMode.Client)
            {
                if (EnsInstance.Client != null)
                {
                    EnsInstance.Client.ShutDown();
                }
            }
            else if (networkMode == NetworkMode.Host)
            {
                if (EnsInstance.Server != null)//关闭Server->关闭Host
                {
                    try
                    {
                        EnsInstance.Server.ShutDown();
                    }
                    catch (Exception e)
                    {
                        Debug.LogException(e);
                    }
                }
                if (EnsInstance.Client != null)
                {
                    try
                    {
                        EnsInstance.Client.ShutDown();
                    }
                    catch (Exception e)
                    {
                        Debug.LogException(e);
                    }
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }
        finally
        {
            EnsInstance.Server = null;
            EnsInstance.Client = null;
            EnsInstance.Host = null;
        }
        networkMode = NetworkMode.None;
        if (EnsInstance.ClientConnectRejected)
        {
            EnsInstance.OnConnectionRejected?.Invoke();
            EnsInstance.ClientConnectRejected = false;
        }
        if (!EnsInstance.RoomExitInvoke)
        {
            EnsInstance.OnExitRoom.Invoke();
        }
        if (!EnsInstance.ServerDisconnectInvoke)
        {
            EnsInstance.LocalClientId = -1;
            EnsInstance.OnServerDisconnect?.Invoke();
        }
        EnsInstance.PresentRoomId = 0;
        EnsInstance.ServerTimeMs = 0;
    }

    private void OnApplicationQuit()
    {
        ShutDown();
    }




    public static void CreateRoom()
    {
        SendRoomMessage(0, null);
    }
    public static void ExitRoom()
    {
        SendRoomMessage(1, null);
    }
    public static void JoinRoom(int roomId)
    {
        SendRoomMessage(2, roomId);
    }
    private static void SendRoomMessage(byte type, int? param)
    {
        if (EnsInstance.Client == null)
        {
            Debug.LogError("当前状态不能发送房间消息");
            return;
        }
        EnsInstance.Client.Send(Delivery.Reliable, new MessageBody_R_CS { type = type, param = param }, Pkt.csR);
    }
}