using System;
using UnityEngine;

namespace Ens.TestCases
{
    // ServerRpc：客户端调用 Invoke（不带 roomId），服务器注册 AddListener（首参 clientId、次参 roomId）
    public static class ServerRpcCases
    {
        // 0 参数
        public static void RegZero() => ServerRpc.AddListener(TestRpcIds.Zero, (Action<short, int>)OnZero);
        public static void CallZero() => ServerRpc.Invoke(TestRpcIds.Zero, SendZero);
        private static void SendZero() { }
        private static void OnZero(short clientId, int roomId) { }

        // 1 参数：全部基础类型
        public static void RegInt() => ServerRpc.AddListener(TestRpcIds.Int, (Action<short, int, int>)OnInt);
        public static void CallInt() => ServerRpc.Invoke(TestRpcIds.Int, SendInt, 42);
        private static void OnInt(short clientId, int roomId, int v) { }
        private static void SendInt(int v) { }

        public static void RegString() => ServerRpc.AddListener(TestRpcIds.String, (Action<short, int, string>)OnString);
        public static void CallString() => ServerRpc.Invoke(TestRpcIds.String, SendString, "hello");
        private static void OnString(short clientId, int roomId, string v) { }
        private static void SendString(string v) { }

        public static void RegBool() => ServerRpc.AddListener(TestRpcIds.Bool, (Action<short, int, bool>)OnBool);
        public static void CallBool() => ServerRpc.Invoke(TestRpcIds.Bool, SendBool, true);
        private static void OnBool(short clientId, int roomId, bool v) { }
        private static void SendBool(bool v) { }

        public static void RegFloat() => ServerRpc.AddListener(TestRpcIds.Float, (Action<short, int, float>)OnFloat);
        public static void CallFloat() => ServerRpc.Invoke(TestRpcIds.Float, SendFloat, 1.5f);
        private static void OnFloat(short clientId, int roomId, float v) { }
        private static void SendFloat(float v) { }

        public static void RegDouble() => ServerRpc.AddListener(TestRpcIds.Double, (Action<short, int, double>)OnDouble);
        public static void CallDouble() => ServerRpc.Invoke(TestRpcIds.Double, SendDouble, 2.5d);
        private static void OnDouble(short clientId, int roomId, double v) { }
        private static void SendDouble(double v) { }

        public static void RegLong() => ServerRpc.AddListener(TestRpcIds.Long, (Action<short, int, long>)OnLong);
        public static void CallLong() => ServerRpc.Invoke(TestRpcIds.Long, SendLong, 123L);
        private static void OnLong(short clientId, int roomId, long v) { }
        private static void SendLong(long v) { }

        public static void RegByte() => ServerRpc.AddListener(TestRpcIds.Byte, (Action<short, int, byte>)OnByte);
        public static void CallByte() => ServerRpc.Invoke(TestRpcIds.Byte, SendByte, (byte)7);
        private static void OnByte(short clientId, int roomId, byte v) { }
        private static void SendByte(byte v) { }

        public static void RegSbyte() => ServerRpc.AddListener(TestRpcIds.Sbyte, (Action<short, int, sbyte>)OnSbyte);
        public static void CallSbyte() => ServerRpc.Invoke(TestRpcIds.Sbyte, SendSbyte, (sbyte)-7);
        private static void OnSbyte(short clientId, int roomId, sbyte v) { }
        private static void SendSbyte(sbyte v) { }

        public static void RegShort() => ServerRpc.AddListener(TestRpcIds.Short, (Action<short, int, short>)OnShort);
        public static void CallShort() => ServerRpc.Invoke(TestRpcIds.Short, SendShort, (short)-9);
        private static void OnShort(short clientId, int roomId, short v) { }
        private static void SendShort(short v) { }

        public static void RegUshort() => ServerRpc.AddListener(TestRpcIds.Ushort, (Action<short, int, ushort>)OnUshort);
        public static void CallUshort() => ServerRpc.Invoke(TestRpcIds.Ushort, SendUshort, (ushort)9);
        private static void OnUshort(short clientId, int roomId, ushort v) { }
        private static void SendUshort(ushort v) { }

        public static void RegUint() => ServerRpc.AddListener(TestRpcIds.Uint, (Action<short, int, uint>)OnUint);
        public static void CallUint() => ServerRpc.Invoke(TestRpcIds.Uint, SendUint, 11u);
        private static void OnUint(short clientId, int roomId, uint v) { }
        private static void SendUint(uint v) { }

        public static void RegUlong() => ServerRpc.AddListener(TestRpcIds.Ulong, (Action<short, int, ulong>)OnUlong);
        public static void CallUlong() => ServerRpc.Invoke(TestRpcIds.Ulong, SendUlong, 12UL);
        private static void OnUlong(short clientId, int roomId, ulong v) { }
        private static void SendUlong(ulong v) { }

        public static void RegChar() => ServerRpc.AddListener(TestRpcIds.Char, (Action<short, int, char>)OnChar);
        public static void CallChar() => ServerRpc.Invoke(TestRpcIds.Char, SendChar, 'A');
        private static void OnChar(short clientId, int roomId, char v) { }
        private static void SendChar(char v) { }

        // 2~6 参数
        public static void RegTwo() => ServerRpc.AddListener(TestRpcIds.Two, (Action<short, int, int, string>)OnTwo);
        public static void CallTwo() => ServerRpc.Invoke(TestRpcIds.Two, SendTwo, 1, "a");
        private static void OnTwo(short c, int r, int a, string b) { }
        private static void SendTwo(int a, string b) { }

        public static void RegThree() => ServerRpc.AddListener(TestRpcIds.Three, (Action<short, int, int, int, string>)OnThree);
        public static void CallThree() => ServerRpc.Invoke(TestRpcIds.Three, SendThree, 1, 2, "c");
        private static void OnThree(short c, int r, int a, int b, string d) { }
        private static void SendThree(int a, int b, string d) { }

        public static void RegFour() => ServerRpc.AddListener(TestRpcIds.Four, (Action<short, int, bool, int, float, string>)OnFour);
        public static void CallFour() => ServerRpc.Invoke(TestRpcIds.Four, SendFour, true, 1, 2.5f, "d");
        private static void OnFour(short c, int r, bool a, int b, float d, string e) { }
        private static void SendFour(bool a, int b, float d, string e) { }

        public static void RegFive() => ServerRpc.AddListener(TestRpcIds.Five, (Action<short, int, byte, short, long, double, string>)OnFive);
        public static void CallFive() => ServerRpc.Invoke(TestRpcIds.Five, SendFive, (byte)1, (short)2, 3L, 4.5d, "e");
        private static void OnFive(short c, int r, byte a, short b, long d, double e, string f) { }
        private static void SendFive(byte a, short b, long d, double e, string f) { }

        public static void RegSix() => ServerRpc.AddListener(TestRpcIds.Six, (Action<short, int, int, string, bool, float, long, char>)OnSix);
        public static void CallSix() => ServerRpc.Invoke(TestRpcIds.Six, SendSix, 1, "b", true, 4.5f, 6L, 'g');
        private static void OnSix(short c, int r, int a, string b, bool d, float e, long f, char g) { }
        private static void SendSix(int a, string b, bool d, float e, long f, char g) { }

        // Unity 类型
        public static void RegVector3() => ServerRpc.AddListener(TestRpcIds.Vector3, (Action<short, int, Vector3>)OnVector3);
        public static void CallVector3() => ServerRpc.Invoke(TestRpcIds.Vector3, SendVector3, new Vector3(1, 2, 3));
        private static void OnVector3(short c, int r, Vector3 v) { }
        private static void SendVector3(Vector3 v) { }

        public static void RegQuaternion() => ServerRpc.AddListener(TestRpcIds.Quaternion, (Action<short, int, Quaternion>)OnQuaternion);
        public static void CallQuaternion() => ServerRpc.Invoke(TestRpcIds.Quaternion, SendQuaternion, new Quaternion(0, 0, 0, 1));
        private static void OnQuaternion(short c, int r, Quaternion v) { }
        private static void SendQuaternion(Quaternion v) { }

        // lambda 监听器：显式声明 clientId / roomId
        public static void RegLambda()
        {
            ServerRpc.AddListener(TestRpcIds.Lambda, (Action<short, int, int>)((short clientId, int roomId, int score) => { }));
            ServerRpc.Invoke(TestRpcIds.Lambda, (int score) => { }, 9);
        }

        // 显式 Delivery
        public static void CallDelivery()
        {
            ServerRpc.Invoke(TestRpcIds.Delivery, SendInt, 1, Delivery.Unreliable);
            ServerRpc.Invoke(TestRpcIds.Delivery, SendTwo, 1, "a", Delivery.Strive);
            ServerRpc.Invoke(TestRpcIds.Delivery, SendInt, 2, Delivery.Reliable);
        }

        // 重复签名去重
        public static void CallDuplicate()
        {
            ServerRpc.Invoke(TestRpcIds.Duplicate, SendInt, 100);
            ServerRpc.Invoke(TestRpcIds.Duplicate, SendInt, 200);
            ServerRpc.AddListener(TestRpcIds.Duplicate, (Action<short, int, int>)OnInt);
        }

        // 相同类型不同顺序：两个 rpcId 各自生成一份重载
        public static void RegReversed()
        {
            ServerRpc.AddListener(TestRpcIds.Reversed, (Action<short, int, int, string>)OnIntString);
            ServerRpc.AddListener(TestRpcIds.Reversed2, (Action<short, int, string, int>)OnStringInt);
        }
        private static void OnIntString(short c, int r, int a, string b) { }
        private static void OnStringInt(short c, int r, string a, int b) { }

        // 显式泛型 Invoke：走泛型兜底（运行时打印“代码未生成”）
        public static void CallExplicitGeneric()
        {
            ServerRpc.Invoke<int>(TestRpcIds.ExplicitGeneric, (Action<int>)SendInt, 1);
            ServerRpc.AddListener(TestRpcIds.ExplicitGeneric, (Action<short, int, int>)OnInt);
        }
    }
}
