using System;
using System.Net;

namespace ProtocolWrapper.Protocols.Tcp
{
    /// <summary>
    /// 内置 TCP 传输工厂。注册方式：Protocol.ClientFactory = TransportTcp.GetProtocolBase;
    /// Protocol.ListenerFactory = TransportTcp.GetListener;
    /// </summary>
    public static class TransportTcp
    {
        public static ProtocolBase GetProtocolBase(string ip, int port)
        {
            ClientTcp tcp = null;
            try
            {
                tcp = new ClientTcp();
                tcp.Init(ip, port);
            }
            catch (Exception e)
            {
                Utils.Debug.LogError(e.ToString());
                return null;
            }
            return tcp;
        }
        public static ListenerBase GetListener(IPAddress ip, int port)
        {
            ListenerTcp tcp;
            try
            {
                tcp = new ListenerTcp(ip, port);
            }
            catch (Exception e)
            {
                Utils.Debug.LogError(e.ToString());
                return null;
            }
            return tcp;
        }
    }
}