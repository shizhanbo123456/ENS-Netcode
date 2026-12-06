#if UNITY_2017_1_OR_NEWER
using System;
using System.Collections.Generic;

/// <summary>
/// ENCLocalClient和ENCHost一起使用<br></br>
/// 在调用StartHost时由ENCHost创建
/// 函数调用规则与ENCClient一致
/// </summary>
internal class ENCLocalClient : EnsClient
{
    internal Queue<byte[]> ReceivedData;
    private SendBuffer _buffer;
    private bool shutdownStarted;
    public ENCLocalClient()
    {
        _on = true;
        ReceivedData=new Queue<byte[]>();
        _buffer = new SendBuffer(OnSend);
        DeliverySource = DeliverySource.Get();
    }
    internal override SendBuffer GetSendBuffer()
    {
        if (!_on || _buffer == null || DeliverySource == null) return null;
        return _buffer;
    }
    private void OnSend(byte[] bytes, int length)
    {
        var b = BytesPool.GetBuffer(length, false);
        Buffer.BlockCopy(bytes, 0, b, 0, length);
        EnsInstance.Host.ReceivedData.Enqueue(b);
    }
    internal override void Update()
    {
        if (!_on || ReceivedData == null) return;
        if (Utils.Time.timeMs > hbSendTime) SendHeartbeat();
        var buffer = ReceivedData;
        while (buffer.Count > 0 && _on)
        {
            var data = buffer.Dequeue();
            ExtractData(data);
            foreach (var part in segments)
            {
                try
                {
                    MessageHandlerClient.Invoke(data, part);
                }
                catch(Exception e)
                {
                    Utils.Debug.ErrorCaught(e);
                }
                if (!_on) break;
            }
            segments.Clear();
            BytesPool.ReturnBuffer(data);
        }
    }
    internal override void FlushSendBuffer()
    {
        if (!_on || _buffer == null) return;
        _buffer.Flush();
    }
    internal override void ShutDown()
    {
        if (shutdownStarted) return;
        shutdownStarted = true;
        _on = false;
        while (ReceivedData != null && ReceivedData.Count > 0)
            BytesPool.ReturnBuffer(ReceivedData.Dequeue());
        _buffer?.Dispose();
        ReceivedData = null;
        _buffer = null;
        if (DeliverySource != null) DeliverySource.Return(DeliverySource);
        DeliverySource = null;
    }
}

#endif
