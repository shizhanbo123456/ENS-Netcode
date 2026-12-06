using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Utils;
using System.Threading;

namespace ProtocolWrapper
{
    public abstract class ProtocolBase : Disposable
    {
        public string IP;
        public int Port;
        internal SendBuffer SendBuffer;
        /// <summary>
        /// 接收线程写入、主线程取出；按需增长，取出后无需放回字节数组池。
        /// </summary>
        public ConcurrentQueue<byte[]> ReceiveBuffer;
        /// <summary>
        /// 积压软上限。超过后丢弃新包并告警一次，避免主线程卡顿时无限增长。
        /// </summary>
        public const int ReceiveBufferSoftLimit = 512;
        private int receiveBufferCount;
        private int receiveBufferOverflowLogged;

        internal bool ReceiveBufferBacklogExceeded => Volatile.Read(ref receiveBufferCount) >= ReceiveBufferSoftLimit;

        internal bool TryEnqueueReceive(byte[] data)
        {
            if (ReceiveBuffer == null || Cancelled) return false;
            if (Volatile.Read(ref receiveBufferCount) >= ReceiveBufferSoftLimit)
            {
                if (Interlocked.Exchange(ref receiveBufferOverflowLogged, 1) == 0)
                    Utils.Debug.LogWarning($"[W]接收缓冲积压超过 {ReceiveBufferSoftLimit} 包，开始丢弃新包");
                return false;
            }
            Interlocked.Increment(ref receiveBufferCount);
            ReceiveBuffer.Enqueue(data);
            Interlocked.Exchange(ref receiveBufferOverflowLogged, 0);
            return true;
        }

        internal bool TryDequeueReceive(out byte[] data)
        {
            if (ReceiveBuffer != null && ReceiveBuffer.TryDequeue(out data))
            {
                Interlocked.Decrement(ref receiveBufferCount);
                return true;
            }
            data = null;
            return false;
        }

        public volatile bool Initialized = false;
        public volatile bool Cancelled = false;
        private int transportClosed;
        /// <summary>
        /// 由传输线程记录，由 ENS 主线程读取并执行上层断联清理。
        /// UDP 等无法直接检测远端关闭的传输可保持默认值。
        /// </summary>
        public bool TransportClosed => Volatile.Read(ref transportClosed) != 0;
        public bool On
        {
            get
            {
                return Initialized && !Cancelled;
            }
        }

        public int Id;

        /// <summary>
        /// Fill data only
        /// </summary>
        protected void Init(string ip, int port)
        {
            SendBuffer = new SendBuffer(Send);
            ReceiveBuffer = new ConcurrentQueue<byte[]>();
            IP = ip;
            Port = port;

            Id = Protocol.id++;
        }


        //直接对外暴露SendBuffer方便直接写入，省去复制
        public abstract void Send(byte[] bytes, int length);

        public virtual void ShutDown()
        {
            Cancelled = true;
        }

        protected void MarkTransportClosed()
        {
            Volatile.Write(ref transportClosed, 1);
        }



        public static void BytesToLength(byte left, byte right, out int value)
        {
            value = left * 200 + right;
        }
        public static void LengthToBytes(int value, out byte left, out byte right)
        {
            left = (byte)(value / 200);
            right = (byte)(value % 200);
        }

        protected override void ReleaseUnmanagedMenory()
        {
            SendBuffer?.Dispose();
            base.ReleaseUnmanagedMenory();
        }
        protected override void ReleaseManagedMenory()
        {
            SendBuffer = null;
            ReceiveBuffer = null;
            base.ReleaseManagedMenory();
        }
    }
}
