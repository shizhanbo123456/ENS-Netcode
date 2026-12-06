namespace Utils
{
    public static class FrameCounter
    {
        private static long timeCounter = -1;
        public static int count = 0;
        public static void Update()
        {
            if (timeCounter < 0) timeCounter = Time.timeMs;
            else if (Time.timeMs - timeCounter < 1000) count++;
            else
            {
                EnsInstance.frameRate = count;
                //Debug.Log("frame=" + count);
                count = 0;
                timeCounter = Time.timeMs;
            }
        }
    }
}