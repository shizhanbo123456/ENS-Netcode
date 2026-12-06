using System;
using System.Net;

namespace ProtocolWrapper.Protocols.Udp
{
    /// <summary>
    /// 内置 UDP 传输工厂。注册方式：Protocol.ClientFactory = TransportUdp.GetProtocolBase;
    /// （不注册时它就是默认值）
    /// </summary>
    public static class TransportUdp
    {
        public static ProtocolBase GetProtocolBase(string ip, int port)
        {
            ClientUdp udp;
            try
            {
                udp = new ClientUdp();
                udp.Init(ip, port);
            }
            catch (Exception e)
            {
                Utils.Debug.LogError(e.ToString());
                return null;
            }
            return udp;
        }
        public static ListenerBase GetListener(IPAddress ip, int port)
        {
            ListenerUdp udp;
            try
            {
                udp = new ListenerUdp(ip, port);
            }
            catch (Exception e)
            {
                Utils.Debug.LogError(e.ToString());
                return null;
            }
            return udp;
        }
    }
}