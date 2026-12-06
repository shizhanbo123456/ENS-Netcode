namespace Utils
{
    public class ReachTime
    {
        public bool Reached => Time.timeMs >= targetTime;

        // 单位：毫秒（单调时钟）
        private long targetTime;

        public enum InitTimeFlagType
        {
            ReachAt, ReachAfter
        }

        public ReachTime() { }
        public ReachTime(long time, InitTimeFlagType flagtype)
        {
            switch (flagtype)
            {
                case InitTimeFlagType.ReachAt: ReachAt(time); break;
                case InitTimeFlagType.ReachAfter: ReachAfter(time); break;
            }
        }
        public void ReachAt(long time) => targetTime = time;
        public void ReachAfter(long time) => targetTime = Time.timeMs + time;
    }
}
