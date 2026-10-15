using System;

namespace Ens.ProtoFormat
{
    //R 客户端接收
    public struct MessageBody_R_SC
    {
        public byte messageHeader => Header.Rsc;
        public ushort delivery;
        public byte type;
        public int? param;//创建房间(type=0)、加入房间(type=2)带回房间号，-1为失败
    }
    public struct MessageBody_R_SCSerializer
    {
        //创建房间与加入房间都带回房间号，离开房间无参数
        private static bool HasParam(byte type)
        {
            return type == 0 || type == 2;
        }

        public static bool Serialize(MessageBody_R_SC value, byte[] result, ref int indexStart)
        {
            int paramLength = HasParam(value.type) ? 4 : 0;
            if (result.Length - indexStart < 3 + 1 + paramLength) return false;
            ByteSerializer.Serialize(value.messageHeader, result, ref indexStart);
            UshortSerializer.Serialize(value.delivery, result, ref indexStart);
            ByteSerializer.Serialize(value.type, result, ref indexStart);
            if (paramLength > 0)
            {
                if (value.param == null) throw new ArgumentException($"房间消息(type={value.type})缺少房间号参数");
                IntSerializer.Serialize(value.param.Value, result, ref indexStart);
            }
            return true;
        }

        public static MessageBody_R_SC Deserialize(byte[] data, ref int indexStart, int invalidIndex)
        {
            if (data.Length - indexStart < 3 + 1) throw new Exception("反序列化失败：剩余数据字节数不足");
            byte msgHeader = ByteSerializer.Deserialize(data, ref indexStart, invalidIndex);
            if (msgHeader != Header.Rsc) throw new Exception($"消息类型不匹配：期望{Header.Rsc}，实际{msgHeader}");
            ushort delivery = UshortSerializer.Deserialize(data, ref indexStart, invalidIndex);
            byte type = ByteSerializer.Deserialize(data, ref indexStart, invalidIndex);
            int? param = null;
            if (HasParam(type)) param = IntSerializer.Deserialize(data, ref indexStart, invalidIndex);
            if (indexStart > invalidIndex) throw new Exception("下标越界");
            return new MessageBody_R_SC { delivery = delivery, type = type, param = param };
        }

        public static int GetLength(MessageBody_R_SC value)
        {
            return 3 + 1 + (HasParam(value.type) ? 4 : 0);
        }
    }
}
