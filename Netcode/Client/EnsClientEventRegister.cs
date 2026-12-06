#if UNITY_2017_1_OR_NEWER
using Ens.ProtoFormat;
using System;
using Utils;
public class EnsClientEventRegister
{
    private static bool registered;
    public static void RegistUnity()
    {
        if (registered) return;
        registered = true;
        EnsServerEventRegister.RegistDedicateServer();

        Client_C();
        Client_E();

        Client_H();
        Client_D();
        Client_F();
        Client_R();
        Client_M();
        Client_N();
        Client_Any();

        ForceInvokeOnce_Server();
        ForceInvokeOnce_Room();
    }
    protected static void Client_Any()
    {
        MessageHandlerClient.RegistAny((datb,s) =>
        {
            EnsInstance.Client.hbRecvTime = Time.timeMs + EnsInstance.DisconnectThreshold;
        });
    }
    protected static void Client_C()
    {
        //成功连接
        MessageHandlerClient.Regist(Header.Csc,(b,s) =>
        {
            EnsInstance.LocalClientId = Pkt.scC.FromSegment(b, s).clientId;
            EnsInstance.OnServerConnect.Invoke();
        });
    }
    protected static void Client_E()
    {
        //事件
        MessageHandlerClient.Regist(Header.Esc, (b,s) =>
        {
            var body = Pkt.scE.FromSegment(b, s);
            if (body.eventId == 1) EnsInstance.OnClientJoin?.Invoke(body.clientId);
            else if (body.eventId == 2) EnsInstance.OnClientExit?.Invoke(body.clientId);
            else Debug.LogError("[E]存在错误的事件消息");
        });
    }
    protected static void Client_H()
    {
        MessageHandlerClient.Regist(Header.Hsc,(b,s) =>
        {
            //回包回显的是本机发送时刻的低 32 位单调毫秒；按无符号差值换算单程延迟
            var body = Pkt.scH.FromSegment(b, s);
            long now = Time.NowMilliseconds & 0xFFFFFFFFL;
            long sent = (uint)body.clientMillisecond;
            long elapsed = now - sent;
            if (elapsed < 0) elapsed += 1L << 32;
            long oneWay = elapsed >> 1;
            EnsInstance.LocalClientDelay = (int)oneWay;
            // 服务器发出时的时间 + 单程延迟 ≈ 客户端收到时的服务器时间
            EnsInstance.ServerTimeMs = body.serverMillisecond + oneWay;
        });
    }
    protected static void Client_D()
    {
        MessageHandlerClient.Regist(Header.Dsc,(b,s) =>
        {
            EnsInstance.Corr.ShutDown();
        });
    }
    protected static void Client_F()
    {
        // 服务器 → 客户端：静态 ClientRpc
        MessageHandlerClient.Regist(Header.Fsc, (b, s) =>
        {
            var body = Pkt.scF.FromSegment(b, s);
            RpcWire.DispatchClient(body.rpcId, body.param.data, body.param.segment);
        });
    }
    protected static void Client_R()
    {
        MessageHandlerClient.Regist(Header.Rsc, (b,s) =>
        {
            var body = Pkt.scR.FromSegment(b, s);
            //创建/加入失败时服务器回 -1，PresentRoomId 归 0，订阅方据此判断
            switch (body.type)
            {
                case 0:
                    EnsInstance.PresentRoomId = body.param > 0 ? body.param.Value : 0;
                    EnsInstance.OnCreateRoom?.Invoke();
                    break;
                case 1:
                    EnsInstance.PresentRoomId = 0;
                    EnsInstance.OnExitRoom?.Invoke();
                    break;
                case 2:
                    EnsInstance.PresentRoomId = body.param > 0 ? body.param.Value : 0;
                    EnsInstance.OnJoinRoom?.Invoke();
                    break;
                default:
                    throw new Exception($"未知的R消息type：{body.type}");
            }
        });
    }
    protected static void Client_M()
    {
        MessageHandlerClient.Regist(Header.Msc, (b, s) =>
        {
            var body = Pkt.scM.FromSegment(b, s);
            ClientRoomManagerEventCenter.TrigEvent(body.type, body.content);
        });
    }
    protected static void Client_N()
    {
        MessageHandlerClient.Regist(Header.Nsc, (b, s) =>
        {
            var body = Pkt.scN.FromSegment(b, s);
            ClientRoomEventCenter.TrigEvent(body.type, body.content);
        });
    }

    protected static void ForceInvokeOnce_Server()
    {
        EnsInstance.OnServerConnect += () =>
        {
            EnsInstance.ServerDisconnectInvoke = false;
            EnsInstance.ClientConnectRejected = false;
        };
        EnsInstance.OnServerDisconnect += () =>
        {
            EnsInstance.ServerDisconnectInvoke = true;
        };
    }
    protected static void ForceInvokeOnce_Room()
    {
        EnsInstance.OnCreateRoom += () =>
        {
            if (EnsInstance.PresentRoomId > 0) EnsInstance.RoomExitInvoke = false;
        };
        EnsInstance.OnJoinRoom += () =>
        {
            if (EnsInstance.PresentRoomId > 0) EnsInstance.RoomExitInvoke = false;
        };
        EnsInstance.OnExitRoom += () =>
        {
            EnsInstance.RoomExitInvoke = true;
        };
    }
}

#endif
