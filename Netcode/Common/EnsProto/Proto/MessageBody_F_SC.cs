using System;

namespace Ens.ProtoFormat
{
    //F 客户端接收：静态 ClientRpc 调用
    //格式：(byte header)(ushort delivery)(ushort rpcId)(byte paramLen)(bytes param)
    public struct MessageBody_F_SC
    {
        public byte messageHeader => Header.Fsc;
        public ushort delivery;
        public ushort rpcId;
        public (byte[] data, Segment segment) param;
    }
    public struct MessageBody_F_SCSerializer
    {
        private const int FixedLength = 3 + 2 + 2 + 1;

        public static bool Serialize(MessageBody_F_SC value, byte[] result, ref int indexStart)
        {
            int paramLength = value.param.segment.Length;
            if (paramLength > byte.MaxValue) throw new ArgumentException($"参数字节过长：{paramLength}，上限 255");
            if (result.Length - indexStart < FixedLength + paramLength) return false;
            ByteSerializer.Serialize(value.messageHeader, result, ref indexStart);
            UshortSerializer.Serialize(value.delivery, result, ref indexStart);
            UshortSerializer.Serialize(value.rpcId, result, ref indexStart);
            ByteSerializer.Serialize((byte)paramLength, result, ref indexStart);
            if (paramLength > 0) Buffer.BlockCopy(value.param.data, value.param.segment.StartIndex, result, indexStart, paramLength);
            indexStart += paramLength;
            return true;
        }

        public static MessageBody_F_SC Deserialize(byte[] data, ref int indexStart, int invalidIndex)
        {
            if (data.Length - indexStart < FixedLength) throw new Exception("反序列化失败：剩余数据字节数不足");
            byte msgHeader = ByteSerializer.Deserialize(data, ref indexStart, invalidIndex);
            if (msgHeader != Header.Fsc) throw new Exception($"消息类型不匹配：期望{Header.Fsc}，实际{msgHeader}");
            ushort delivery = UshortSerializer.Deserialize(data, ref indexStart, invalidIndex);
            ushort rpcId = UshortSerializer.Deserialize(data, ref indexStart, invalidIndex);
            int paramLength = ByteSerializer.Deserialize(data, ref indexStart, invalidIndex);
            if (paramLength > invalidIndex - indexStart)
                throw new Exception($"反序列化失败：参数字节数({paramLength})超出剩余数据");
            var param = (data, segment: new Segment(indexStart, paramLength));
            indexStart += paramLength;
            if (indexStart > invalidIndex) throw new Exception("下标越界");
            return new MessageBody_F_SC { delivery = delivery, rpcId = rpcId, param = param };
        }

        public static int GetLength(MessageBody_F_SC value)
        {
            return FixedLength + value.param.segment.Length;
        }
    }
}
