using ProtocolWrapper.Protocols.Udp;
using System;
using System.Net;

namespace ProtocolWrapper
{
    public enum ConcurrentType
    {
        Multithreading, Asynchronous
    }

    /// <summary>
    /// 传输抽象工厂。客户端传输与服务器监听器各由一个委托负责创建，
    /// 不注册（或赋 null）时一律走 UDP。注册只影响之后新建的连接，已建立的连接不受影响。
    /// </summary>
    public static class Protocol
    {
        /// <summary>
        /// 标识，所有的Listener和Protocol的id都不一样
        /// </summary>
        internal static int id = 0;

        internal static Action<ProtocolBase> OnRecvConnection;
        // 保留给自定义传输的兼容通知；ENS 核心通过主线程轮询 Initialized，
        // 不再依赖该回调执行关键初始化。
        internal static Action OnClientInitialized = delegate { };

        public static ConcurrentType mode=ConcurrentType.Multithreading;

        private static Func<string, int, ProtocolBase> clientFactory = TransportUdp.GetProtocolBase;
        private static Func<IPAddress, int, ListenerBase> listenerFactory = TransportUdp.GetListener;

        /// <summary>
        /// 客户端传输工厂。默认 UDP；赋 null 等价于恢复默认 UDP。
        /// 例：Protocol.ClientFactory = TransportTcp.GetProtocolBase;
        /// </summary>
        public static Func<string, int, ProtocolBase> ClientFactory
        {
            get => clientFactory;
            set => clientFactory = value ?? TransportUdp.GetProtocolBase;
        }

        /// <summary>
        /// 服务器监听器工厂。默认 UDP；赋 null 等价于恢复默认 UDP。
        /// 例：Protocol.ListenerFactory = TransportTcp.GetListener;
        /// </summary>
        public static Func<IPAddress, int, ListenerBase> ListenerFactory
        {
            get => listenerFactory;
            set => listenerFactory = value ?? TransportUdp.GetListener;
        }

        /// <summary>
        /// 失败会返回null
        /// </summary>
        internal static ProtocolBase GetClient(string ip,int port)
        {
            try
            {
                return clientFactory(ip, port);
            }
            catch (Exception e)
            {
                Utils.Debug.ErrorCaught(e);
                return null;
            }
        }
        /// <summary>
        /// 失败会返回null
        /// </summary>
        internal static ListenerBase GetListener(IPAddress ip,int port)
        {
            try
            {
                return listenerFactory(ip, port);
            }
            catch (Exception e)
            {
                Utils.Debug.ErrorCaught(e);
                return null;
            }
        }
    }
}
