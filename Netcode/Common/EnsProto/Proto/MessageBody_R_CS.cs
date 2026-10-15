using System;

namespace Ens.ProtoFormat
{
    //R 服务器接收
    public struct MessageBody_R_CS
    {
        public byte messageHeader => Header.Rcs;
        public ushort delivery;
        public byte type;
        public int? param;//仅加入房间(type=2)携带房间号
    }
    public struct MessageBody_R_CSSerializer
    {
        //只有加入房间需要参数
        private static bool HasParam(byte type)
        {
            return type == 2;
        }

        public static bool Serialize(MessageBody_R_CS value, byte[] result, ref int indexStart)
        {
            int paramLength = HasParam(value.type) ? 4 : 0;
            if (result.Length - indexStart < 3 + 1 + paramLength) return false;
            ByteSerializer.Serialize(value.messageHeader, result, ref indexStart);
            UshortSerializer.Serialize(value.delivery, result, ref indexStart);
            ByteSerializer.Serialize(value.type, result, ref indexStart);
            if (paramLength > 0)
            {
                if (value.param == null) throw new ArgumentException("加入房间(type=2)缺少房间号参数");
                IntSerializer.Serialize(value.param.Value, result, ref indexStart);
            }
            return true;
        }

        public static MessageBody_R_CS Deserialize(byte[] data, ref int indexStart, int invalidIndex)
        {
            if (data.Length - indexStart < 3 + 1) throw new Exception("反序列化失败：剩余数据字节数不足");
            byte msgHeader = ByteSerializer.Deserialize(data, ref indexStart, invalidIndex);
            if (msgHeader != Header.Rcs) throw new Exception($"消息类型不匹配：期望{Header.Rcs}，实际{msgHeader}");
            ushort delivery = UshortSerializer.Deserialize(data, ref indexStart, invalidIndex);
            byte type = ByteSerializer.Deserialize(data, ref indexStart, invalidIndex);
            int? param = null;
            if (HasParam(type)) param = IntSerializer.Deserialize(data, ref indexStart, invalidIndex);
            if (indexStart > invalidIndex) throw new Exception("下标越界");
            return new MessageBody_R_CS { delivery = delivery, type = type, param = param };
        }

        public static int GetLength(MessageBody_R_CS value)
        {
            return 3 + 1 + (HasParam(value.type) ? 4 : 0);
        }
    }
}
