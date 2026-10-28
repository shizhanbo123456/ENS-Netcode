// 位流：字节内从 bit0 起填，先写的占低位；范围与取值是否合法由调用方保证，内部不校验
public static class BitField
{
    public const int Capacity = 256;
    public const int CapacityBits = Capacity * 8;

    private static readonly byte[] Bytes = new byte[Capacity];
    private static int writeBitPos;
    private static int readBitPos;

    public static byte[] Buffer => Bytes;
    public static int BitLength => writeBitPos;
    public static int ByteLength => (writeBitPos + 7) >> 3;
    public static int RemainingBits => CapacityBits - writeBitPos;

    // 写入时按掩码先清目标位，缓冲不必清零
    public static void Clear()
    {
        writeBitPos = 0;
        readBitPos = 0;
    }

    public static void Rewind() => readBitPos = 0;

    public static void WriteSByte(sbyte value, sbyte min, sbyte max)
        => WriteBits((ulong)(value - min), BitsFor((ulong)(max - min)));
    public static void WriteByte(byte value, byte min, byte max)
        => WriteBits((ulong)(value - min), BitsFor((ulong)(max - min)));
    public static void WriteShort(short value, short min, short max)
        => WriteBits((ulong)(value - min), BitsFor((ulong)(max - min)));
    public static void WriteUShort(ushort value, ushort min, ushort max)
        => WriteBits((ulong)(value - min), BitsFor((ulong)(max - min)));
    public static void WriteInt(int value, int min, int max)
        => WriteBits((ulong)(uint)(value - min), BitsFor((ulong)(uint)(max - min)));
    public static void WriteUInt(uint value, uint min, uint max)
        => WriteBits((ulong)(value - min), BitsFor((ulong)(max - min)));
    public static void WriteLong(long value, long min, long max)
        => WriteBits((ulong)(value - min), BitsFor((ulong)(max - min)));
    public static void WriteULong(ulong value, ulong min, ulong max)
        => WriteBits(value - min, BitsFor(max - min));

    public static sbyte ReadSByte(sbyte min, sbyte max)
        => (sbyte)(min + (int)ReadBits(BitsFor((ulong)(max - min))));
    public static byte ReadByte(byte min, byte max)
        => (byte)(min + (int)ReadBits(BitsFor((ulong)(max - min))));
    public static short ReadShort(short min, short max)
        => (short)(min + (int)ReadBits(BitsFor((ulong)(max - min))));
    public static ushort ReadUShort(ushort min, ushort max)
        => (ushort)(min + (int)ReadBits(BitsFor((ulong)(max - min))));
    public static int ReadInt(int min, int max)
        => (int)((long)min + (long)ReadBits(BitsFor((ulong)(uint)(max - min))));
    public static uint ReadUInt(uint min, uint max)
        => (uint)(min + (uint)ReadBits(BitsFor((ulong)(max - min))));
    public static long ReadLong(long min, long max)
        => (long)((ulong)min + ReadBits(BitsFor((ulong)(max - min))));
    public static ulong ReadULong(ulong min, ulong max)
        => min + ReadBits(BitsFor(max - min));

    // 只有一个取值时占 0 位，写读都直接跳过
    private static void WriteBits(ulong value, int bits)
    {
        if (bits == 0) return;

        int byteIndex = writeBitPos >> 3;
        int bitOffset = writeBitPos & 7;
        int remaining = bits;

        if (bitOffset + bits <= 8)
        {
            uint single = (1u << bits) - 1;
            Bytes[byteIndex] = (byte)((Bytes[byteIndex] & ~(single << bitOffset)) | (((uint)value & single) << bitOffset));
            writeBitPos += bits;
            return;
        }

        do
        {
            int take = 8 - bitOffset;
            if (take > remaining) take = remaining;
            uint mask = (1u << take) - 1;
            Bytes[byteIndex] = (byte)((Bytes[byteIndex] & ~(mask << bitOffset)) | (((uint)value & mask) << bitOffset));
            value >>= take;
            remaining -= take;
            byteIndex++;
            bitOffset = 0;
        } while (remaining > 0);

        writeBitPos += bits;
    }

    private static ulong ReadBits(int bits)
    {
        if (bits == 0) return 0;

        int byteIndex = readBitPos >> 3;
        int bitOffset = readBitPos & 7;
        int remaining = bits;

        if (bitOffset + bits <= 8)
        {
            uint single = (1u << bits) - 1;
            ulong value = (uint)((Bytes[byteIndex] >> bitOffset) & single);
            readBitPos += bits;
            return value;
        }

        ulong result = 0;
        int shift = 0;
        do
        {
            int take = 8 - bitOffset;
            if (take > remaining) take = remaining;
            uint mask = (1u << take) - 1;
            result |= (ulong)((Bytes[byteIndex] >> bitOffset) & mask) << shift;
            shift += take;
            remaining -= take;
            byteIndex++;
            bitOffset = 0;
        } while (remaining > 0);

        readBitPos += bits;
        return result;
    }

    // delta 需要的位数，delta 为 0 时返回 0
    private static int BitsFor(ulong delta)
    {
        if (delta == 0) return 0;
        int bits = 1;
        if (delta >> 32 != 0) { bits += 32; delta >>= 32; }
        if (delta >> 16 != 0) { bits += 16; delta >>= 16; }
        if (delta >> 8 != 0) { bits += 8; delta >>= 8; }
        if (delta >> 4 != 0) { bits += 4; delta >>= 4; }
        if (delta >> 2 != 0) { bits += 2; delta >>= 2; }
        if (delta >> 1 != 0) { bits += 1; }
        return bits;
    }
}
