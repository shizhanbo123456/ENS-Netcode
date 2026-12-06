#if UNITY_2017_1_OR_NEWER
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 用于在服务器端也启动一个客户端<br></br>
/// 函数调用规则与ENCConnection一致
/// </summary>
internal class EnsHost : EnsConnection
{
    internal Queue<byte[]> ReceivedData;
    private ENCLocalClient _client;
    private SendBuffer _buffer;
    private bool shutdownStarted;

    internal static void Create(out EnsHost host,out ENCLocalClient client)
    {
        if (EnsInstance.Client != null)
        {
            Debug.LogError("[E]客户端已经启动");
            host = null;
            client = null;
            return;
        }
        client=new ENCLocalClient();
        EnsInstance.Client = client;
        host = new EnsHost(client);
        EnsInstance.Host = host;
    }
    internal EnsHost(ENCLocalClient client)
    {
        _client = client;
        ReceivedData=new Queue<byte[]>();
        _buffer=new SendBuffer(OnSend);
        DeliverySource = DeliverySource.Get();
        ClientId = 0;
        EnsInstance.LocalClientId = ClientId;
        _on = true;
    }
    internal override SendBuffer GetSendBuffer()
    {
        if (!_on || _buffer == null || DeliverySource == null) return null;
        return _buffer;
    }
    private void OnSend(byte[] bytes,int length)
    {
        var b=BytesPool.GetBuffer(length, false);
        Buffer.BlockCopy(bytes,0,b,0, length);
        _client.ReceivedData.Enqueue(b);
    }
    internal override void Update()
    {
        if (!_on || ReceivedData == null) return;
        var buffer = ReceivedData;
        while (buffer.Count > 0 && _on)
        {
            var data = buffer.Dequeue();
            ExtractData(data);
            foreach (var part in segments)
            {
                try
                {
                    MessageHandlerServer.Invoke(this, data, part);
                }
                catch (Exception e)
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
        // 先走 EnsConnection.ShutDown：退房通知 + OnShutDown 回调 + 归还 DeliverySource
        base.ShutDown();
        _on = false;
        while (ReceivedData != null && ReceivedData.Count > 0)
            BytesPool.ReturnBuffer(ReceivedData.Dequeue());
        _buffer?.Dispose();
        ReceivedData= null;
        _client = null;
        _buffer = null;
    }
}

#endif
