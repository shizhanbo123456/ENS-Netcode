#if UNITY_2017_1_OR_NEWER
#if UNITY_WEBGL
using ProtocolWrapper.Protocols.WeChatTcp;
using WeChatWASM;
#endif
using System;
using System.Net;

namespace ProtocolWrapper.Protocols.WeChat
{
    /// <summary>
    /// 微信小游戏 TCP 传输工厂（仅 WebGL）。注册方式：
    /// Protocol.ClientFactory = WeChatTcpTransport.CreateClient;
    /// </summary>
    public static class WeChatTcpTransport
    {
#if UNITY_WEBGL
        private static bool sdkInitialized;
#endif

        /// <summary>
        /// 微信小游戏必须先初始化 SDK 才能建 Socket。CreateClient 会自动补一次，
        /// 也可以在启动时手动调用以保证时机更早。
        /// </summary>
        public static void InitSdk()
        {
#if UNITY_WEBGL
            if (sdkInitialized) return;
            sdkInitialized = true;
            WX.InitSDK(_ => Utils.Debug.Log("[WeChatTcp] SDK 初始化完成"));
#else
            Utils.Debug.LogError("[WeChatTcp] WeChatTcpTransport 只支持 UNITY_WEBGL");
#endif
        }

        public static ProtocolWrapper.ProtocolBase CreateClient(string ip, int port)
        {
#if UNITY_WEBGL
            InitSdk();
            try
            {
                ClientWeChatTcp client = new ClientWeChatTcp();
                client.Init(ip, port);
                return client;
            }
            catch (Exception e)
            {
                Utils.Debug.LogError($"[WeChatTcp] 创建客户端失败：{e}");
                return null;
            }
#else
            InitSdk();
            return null;
#endif
        }

        public static ProtocolWrapper.ListenerBase CreateListener(IPAddress ip, int port)
        {
            Utils.Debug.LogError("[WeChatTcp] 微信小游戏不支持监听，只能作为客户端");
            return null;
        }
    }
}

#endif
