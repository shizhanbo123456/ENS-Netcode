using System.Diagnostics;

namespace Utils
{
    public class Time
    {
        // 单调时钟：基于 Stopwatch，不受 NTP 校时 / 用户修改系统时间影响
        private static long startTimestamp = Stopwatch.GetTimestamp();
        private static long lastTimestamp = startTimestamp;
        private static long m_deltaTimeMs;

        private static long TicksToMilliseconds(long ticks)
        {
            long frequency = Stopwatch.Frequency;
            // 先除后乘，避免长时间运行时乘法溢出
            return ticks / frequency * 1000 + ticks % frequency * 1000 / frequency;
        }

        /// <summary>进程启动后的单调毫秒数</summary>
        public static long NowMilliseconds => TicksToMilliseconds(Stopwatch.GetTimestamp() - startTimestamp);

        /// <summary>单调毫秒，等价于 NowMilliseconds</summary>
        public static long timeMs => NowMilliseconds;

        /// <summary>本帧间隔（毫秒）</summary>
        public static long deltaTimeMs => m_deltaTimeMs;

        public static void Init()
        {
            startTimestamp = Stopwatch.GetTimestamp();
            lastTimestamp = startTimestamp;
            m_deltaTimeMs = 0;
        }
        public static void Update()
        {
            long now = Stopwatch.GetTimestamp();
            m_deltaTimeMs = TicksToMilliseconds(now - lastTimestamp);
            lastTimestamp = now;
        }
    }
}
