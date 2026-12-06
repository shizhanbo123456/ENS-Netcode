using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Utils;

namespace ProtocolWrapper.Protocols.Udp
{
    internal class ClientUdp : WrapperUdp
    {
        private IPAddress ipAddress;
        public new void Init(string ip,int port)
        {
            ipAddress=IPAddress.Parse(ip);
            Init(new UdpClient(), new IPEndPoint(ipAddress, port));
            Initialized = true;
            Protocol.OnClientInitialized?.Invoke();

            if (Protocol.mode == ConcurrentType.Multithreading)
            {
                Thread t = new Thread(new ThreadStart(Recv));
                t.Start();
            }
            else
            {
                _ = RecvAsync();
            }
        }
        public void Recv()
        {
            IPEndPoint remoteEp = new IPEndPoint(IPAddress.Any, 0);
            bool errorLogged = false;
            while (!Cancelled)
            {
                try
                {
                    var b = Client.Receive(ref remoteEp);
                    errorLogged = false;
                    if (Cancelled)
                    {
                        Debug.LogError("[W]已被取消");
                        return;
                    }
                    TryEnqueueReceive(b);
                }
                catch
                {
                    if (Cancelled) return;
                    if (!errorLogged)
                    {
                        Debug.LogWarning("[W]UDP 接收异常，已退避；后续同类异常不再重复打印");
                        errorLogged = true;
                    }
                    Thread.Sleep(1);
                }
            }
        }
        public async Task RecvAsync()
        {
            bool errorLogged = false;
            while (!Cancelled)
            {
                try
                {
                    var r = await Client.ReceiveAsync();
                    errorLogged = false;
                    if (Cancelled)
                    {
                        Debug.LogError("[W]已被取消");
                        return;
                    }
                    TryEnqueueReceive(r.Buffer);
                }
                catch
                {
                    if (Cancelled) return;
                    if (!errorLogged)
                    {
                        Debug.LogWarning("[W]UDP 接收异常，已退避；后续同类异常不再重复打印");
                        errorLogged = true;
                    }
                    await Task.Delay(1);
                }
            }
        }
        protected override void ReleaseManagedMenory()
        {
            ipAddress = null;
            base.ReleaseManagedMenory();
        }
    }
}