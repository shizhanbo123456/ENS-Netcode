using Ens.ProtoFormat;
using System;
using System.Collections.Generic;
using Utils;
public class EnsServerEventRegister
{
    private static bool registered;
    public static void RegistDedicateServer()
    {
        if (registered) return;
        registered = true;
        Server_A();
        Server_H();
        Server_D();
        Server_F();
        Server_R();
        Server_M();
        Server_N();
        Server_Any();
    }
    protected static void Server_Any()
    {
        MessageHandlerServer.RegistAny((conn,b,s) =>
        {
            conn.hbRecvTime=Time.time+EnsInstance.DisconnectThreshold;
        });
    }
    protected static void Server_H()
    {
        //回显客户端时间戳，由客户端自行换算延迟
        MessageHandlerServer.Regist(Header.Hcs,(conn, b, s) =>
        {
            var body = Pkt.csH.FromSegment(b, s);
            conn.Send(Delivery.Unreliable, new MessageBody_H_SC { clientMillisecond = body.clientMillisecond }, Pkt.scH);
        });
    }
    protected static void Server_D()
    {
        MessageHandlerServer.Regist(Header.Dcs,(conn, b, s) =>
        {
            conn.ShutDown();
        });
    }

    protected static void Server_A()
    {
        MessageHandlerServer.Regist(Header.Acs,(conn, b, s) =>
        {
            if (conn.room == null) return;
            conn.room.SetAuthority(Pkt.csA.FromSegment(b, s).clientId);
        });
    }
    protected static void Server_F()
    {
        // 客户端 → 服务器：静态 ServerRpc。服务器监听器首参自动补来源 clientId
        MessageHandlerServer.Regist(Header.Fcs, (conn, b, s) =>
        {
            var body = Pkt.csF.FromSegment(b, s);
            int roomId = conn.room == null ? 0 : conn.room.RoomId;
            RpcWire.DispatchServer(conn.ClientId, roomId, body.rpcId, body.param.data, body.param.segment);
        });
    }
    protected static void Server_R()
    {
        MessageHandlerServer.Regist(Header.Rcs,(conn, b, s) =>
        {
            var body = Pkt.csR.FromSegment(b, s);
            switch (body.type)
            {
                case 0:
                {
                    bool created = EnsRoomManager.Instance.CreateRoom(conn, out int code);
                    conn.Send(Delivery.Reliable, new MessageBody_R_SC { type = 0, param = created ? code : -1 }, Pkt.scR);
                    break;
                }
                case 1:
                {
                    EnsRoomManager.Instance.ExitRoom(conn, out int _);
                    conn.Send(Delivery.Reliable, new MessageBody_R_SC { type = 1 }, Pkt.scR);
                    break;
                }
                case 2:
                {
                    if (body.param == null) throw new Exception("加入房间缺少房间号");
                    bool joined = EnsRoomManager.Instance.JoinRoom(conn, body.param.Value, out int code);
                    conn.Send(Delivery.Reliable, new MessageBody_R_SC { type = 2, param = joined ? code : -1 }, Pkt.scR);
                    break;
                }
                default:
                    throw new Exception($"未知的R消息type：{body.type}");
            }
        });
    }
    protected static void Server_M()
    {
        MessageHandlerServer.Regist(Header.Mcs, (conn,b, s) =>
        {
            var body = Pkt.csM.FromSegment(b, s);
            EnsRoomManager.Instance.RecvEvent(conn, body.type, body.content);
        });
    }
    protected static void Server_N()
    {
        MessageHandlerServer.Regist(Header.Ncs,(conn,b, s) =>
        {
            if (conn.room == null) return;
            var body = Pkt.csN.FromSegment(b, s);
            conn.room.RecvEvent(body.type, body.content);
        });
    }
}
