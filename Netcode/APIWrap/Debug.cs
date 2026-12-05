using System;

namespace Utils
{
    public static class Debug
    {
        // Unity Editor 与 Unity Player（打包版）都输出到 UnityEngine.Debug；
        // Player 中这些日志会进入 Player.log，Editor 中进入 Console。
        // 独立服务器（非 Unity）输出到控制台。
        public static void Log(string msg)
        {
#if UNITY_2017_1_OR_NEWER
            UnityEngine.Debug.Log(msg);
#else
            Console.WriteLine("Log:" + msg);
#endif
        }
        public static void LogWarning(string msg)
        {
#if UNITY_2017_1_OR_NEWER
            UnityEngine.Debug.LogWarning(msg);
#else
            Console.WriteLine("Warning:" + msg);
#endif
        }
        public static void LogError(string msg)
        {
#if UNITY_2017_1_OR_NEWER
            UnityEngine.Debug.LogError(msg);
#else
            Console.WriteLine("Error:" + msg);
#endif
        }
        private static System.Text.StringBuilder sb=new System.Text.StringBuilder();
        public static void PrintBytes(byte[] bytes,Segment segment)
        {
            for(int i = segment.StartIndex;i<segment.StartIndex+segment.Length;i++)sb.Append(bytes[i]).Append(' ');
#if UNITY_2017_1_OR_NEWER
            UnityEngine.Debug.Log(sb.ToString());
#else
            Console.WriteLine(sb.ToString());
#endif
            sb.Clear();
        }
        public static void PrintBytes(byte[] bytes)
        {
            for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i]).Append(' ');
#if UNITY_2017_1_OR_NEWER
            UnityEngine.Debug.Log(sb.ToString());
#else
            Console.WriteLine(sb.ToString());
#endif
            sb.Clear();
        }
        public static void ErrorCaught(System.Exception ex)
        {
#if UNITY_2017_1_OR_NEWER
            UnityEngine.Debug.LogException(ex);
#else
            Console.WriteLine("Exception:" + (ex == null ? "null" : ex.ToString()));
#endif
        }
    }
}
