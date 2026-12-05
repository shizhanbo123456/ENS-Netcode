using System;
using System.Collections.Generic;
using Utils;

// 位流：字节内从 bit0 起填，先写的占低位；缓冲由外部提供
public static class BitField
{
    private static byte[] buffer;
    private static int startBitPos;
    private static int writeBitPos;
    private static int readBitPos;

    // 越界不中断：夹取到 [min,max] 后照常写，并打错误日志（同一参数限流，避免高频包刷屏）
    private const int ClampLogInterval = 100;
    private static readonly Dictionary<string, int> clampCounts = new Dictionary<string, int>();

    // index 为字节下标，写读游标同时指到该字节开头
    public static void SetBuffer(byte[] target, int index)
    {
        buffer = target;
        startBitPos = index << 3;
        writeBitPos = startBitPos;
        readBitPos = startBitPos;
    }

    public static int BitLength => writeBitPos - startBitPos;
    public static int ByteLength => (writeBitPos - startBitPos + 7) >> 3;
    public static int ReadBitLength => readBitPos - startBitPos;
    public static int ReadByteLength => (readBitPos - startBitPos + 7) >> 3;
    public static int RemainingBits => buffer == null ? 0 : (buffer.Length << 3) - writeBitPos;

    // 返回本次写入占用的字节数；末字节高位清零，随后解绑缓冲等外部下次提供
    public static int Flush()
    {
        int bits = writeBitPos - startBitPos;
        int bytes = (bits + 7) >> 3;
        if (buffer != null)
        {
            if (bits > 0 && (bits & 7) != 0)
            {
                buffer[(writeBitPos - 1) >> 3] &= (byte)((1 << (bits & 7)) - 1);
            }
            int start = startBitPos >> 3;
            int remaining = buffer.Length - start - bytes;
            if (remaining <= 8)
            {
                Debug.LogError($"[BitField] 缓冲即将写满：起点 {start}，本次 {bytes} 字节，容量 {buffer.Length}，剩余 {remaining}");
            }
        }
        buffer = null;
        startBitPos = 0;
        writeBitPos = 0;
        readBitPos = 0;
        return bytes;
    }

    public static void WriteSByte(sbyte value, sbyte min, sbyte max)
    {
        sbyte v = (sbyte)ClampSigned(value, min, max, "WriteSByte");
        WriteBits((ulong)(v - min), BitsFor((ulong)(max - min)));
    }

    public static void WriteByte(byte value, byte min, byte max)
    {
        byte v = (byte)ClampSigned(value, min, max, "WriteByte");
        WriteBits((ulong)(v - min), BitsFor((ulong)(max - min)));
    }

    public static void WriteShort(short value, short min, short max)
    {
        short v = (short)ClampSigned(value, min, max, "WriteShort");
        WriteBits((ulong)(v - min), BitsFor((ulong)(max - min)));
    }

    public static void WriteUShort(ushort value, ushort min, ushort max)
    {
        ushort v = (ushort)ClampSigned(value, min, max, "WriteUShort");
        WriteBits((ulong)(v - min), BitsFor((ulong)(max - min)));
    }

    public static void WriteInt(int value, int min, int max)
    {
        int v = (int)ClampSigned(value, min, max, "WriteInt");
        WriteBits((ulong)(uint)(v - min), BitsFor((ulong)(uint)(max - min)));
    }

    public static void WriteUInt(uint value, uint min, uint max)
    {
        uint v = (uint)ClampUnsigned(value, min, max, "WriteUInt");
        WriteBits((ulong)(v - min), BitsFor((ulong)(max - min)));
    }

    public static void WriteLong(long value, long min, long max)
    {
        long v = ClampSigned(value, min, max, "WriteLong");
        WriteBits((ulong)(v - min), BitsFor((ulong)(max - min)));
    }

    public static void WriteULong(ulong value, ulong min, ulong max)
    {
        ulong v = ClampUnsigned(value, min, max, "WriteULong");
        WriteBits(v - min, BitsFor(max - min));
    }

    public static void WriteBool(bool value) => WriteBits(value ? 1UL : 0UL, 1);

    // 按 step 就近取整量化，读回 min+下标*step；截断会让量化值单向偏小，接收端表现成来回晃
    public static void WriteFloat(float value, float min, float max, float step)
    {
        float v = ClampFloat(value, min, max, step, "WriteFloat");
        long index = (long)Math.Round((v - min) / step, MidpointRounding.AwayFromZero);
        WriteBits((ulong)index, BitsFor(Steps(min, max, step)));
    }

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
    public static bool ReadBool() => ReadBits(1) != 0;
    public static float ReadFloat(float min, float max, float step)
        => min + (int)ReadBits(BitsFor(Steps(min, max, step))) * step;

    // 只有一个取值时占 0 位，写读都直接跳过
    private static void WriteBits(ulong value, int bits)
    {
        if (bits == 0) return;

        byte[] buf = buffer;
        int byteIndex = writeBitPos >> 3;
        int bitOffset = writeBitPos & 7;
        int remaining = bits;

        if (bitOffset + bits <= 8)
        {
            uint single = (1u << bits) - 1;
            buf[byteIndex] = (byte)((buf[byteIndex] & ~(single << bitOffset)) | (((uint)value & single) << bitOffset));
            writeBitPos += bits;
            return;
        }

        do
        {
            int take = 8 - bitOffset;
            if (take > remaining) take = remaining;
            uint mask = (1u << take) - 1;
            buf[byteIndex] = (byte)((buf[byteIndex] & ~(mask << bitOffset)) | (((uint)value & mask) << bitOffset));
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

        byte[] buf = buffer;
        int byteIndex = readBitPos >> 3;
        int bitOffset = readBitPos & 7;
        int remaining = bits;

        if (bitOffset + bits <= 8)
        {
            uint single = (1u << bits) - 1;
            ulong value = (uint)((buf[byteIndex] >> bitOffset) & single);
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
            result |= (ulong)((buf[byteIndex] >> bitOffset) & mask) << shift;
            shift += take;
            remaining -= take;
            byteIndex++;
            bitOffset = 0;
        } while (remaining > 0);

        readBitPos += bits;
        return result;
    }

    // 区间内 step 的份数，跨度不足一个 step 时返回 0
    private static ulong Steps(float min, float max, float step)
    {
        double span = ((double)max - min) / step;
        return span >= 1.0 ? (ulong)Math.Ceiling(span) : 0UL;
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

    // min>max 属序列化器自身的写法错误，夹取无意义，仍抛异常；值越界一律夹取，不中断发包
    private static long ClampSigned(long value, long min, long max, string name)
    {
        if (min > max) throw new ArgumentException($"BitField.{name} 范围非法：min={min} > max={max}");
        if (value >= min && value <= max) return value;
        LogClamped(name, min, max, value, value < min ? min : max);
        return value < min ? min : max;
    }

    private static ulong ClampUnsigned(ulong value, ulong min, ulong max, string name)
    {
        if (min > max) throw new ArgumentException($"BitField.{name} 范围非法：min={min} > max={max}");
        if (value >= min && value <= max) return value;
        LogClamped(name, min, max, value, value < min ? min : max);
        return value < min ? min : max;
    }

    // NaN 无法比较大小，按区间下限处理
    private static float ClampFloat(float value, float min, float max, float step, string name)
    {
        if (min > max) throw new ArgumentException($"BitField.{name} 范围非法：min={min} > max={max}");
        if (step <= 0f) throw new ArgumentException($"BitField.{name} 步长必须为正：step={step}");
        if (float.IsNaN(value))
        {
            LogClamped(name, min, max, double.NaN, min);
            return min;
        }
        if (value >= min && value <= max) return value;
        LogClamped(name, min, max, value, value < min ? min : max);
        return value < min ? min : max;
    }

    private static string ClampKey(string name, double min, double max) => name + "|" + min + "|" + max;

    private static void LogClamped(string name, double min, double max, double value, double clamped)
    {
        string key = ClampKey(name, min, max);
        clampCounts.TryGetValue(key, out int count);
        count++;
        clampCounts[key] = count;
        if (count != 1 && count % ClampLogInterval != 0) return;
        Debug.LogError($"[BitField.{name}] 值 {value} 超出 [{min},{max}]，已夹取为 {clamped}（同范围累计第 {count} 次）");
    }
}
