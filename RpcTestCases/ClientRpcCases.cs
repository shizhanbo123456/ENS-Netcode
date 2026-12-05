using System;
using UnityEngine;

namespace Ens.TestCases
{
    // ClientRpc：服务器调用 Invoke，客户端注册 AddListener
    // 全部使用类型推断写法，让生成的非泛型重载能被编译器优先绑定
    public static class ClientRpcCases
    {
        // 0 参数（已有非泛型重载，生成器应跳过）
        public static void RegZero() => ClientRpc.AddListener(TestRpcIds.Zero, (Action)OnZero);
        public static void CallZero(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Zero, OnZero);
        private static void OnZero() { }

        // 1 参数：全部基础序列化类型
        public static void RegInt() => ClientRpc.AddListener(TestRpcIds.Int, (Action<int>)OnInt);
        public static void CallInt(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Int, OnInt, 42);
        private static void OnInt(int v) { }

        public static void RegString() => ClientRpc.AddListener(TestRpcIds.String, (Action<string>)OnString);
        public static void CallString(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.String, OnString, "hello");
        private static void OnString(string v) { }

        public static void RegBool() => ClientRpc.AddListener(TestRpcIds.Bool, (Action<bool>)OnBool);
        public static void CallBool(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Bool, OnBool, true);
        private static void OnBool(bool v) { }

        public static void RegFloat() => ClientRpc.AddListener(TestRpcIds.Float, (Action<float>)OnFloat);
        public static void CallFloat(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Float, OnFloat, 1.5f);
        private static void OnFloat(float v) { }

        public static void RegDouble() => ClientRpc.AddListener(TestRpcIds.Double, (Action<double>)OnDouble);
        public static void CallDouble(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Double, OnDouble, 2.5d);
        private static void OnDouble(double v) { }

        public static void RegLong() => ClientRpc.AddListener(TestRpcIds.Long, (Action<long>)OnLong);
        public static void CallLong(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Long, OnLong, 123L);
        private static void OnLong(long v) { }

        public static void RegByte() => ClientRpc.AddListener(TestRpcIds.Byte, (Action<byte>)OnByte);
        public static void CallByte(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Byte, OnByte, (byte)7);
        private static void OnByte(byte v) { }

        public static void RegSbyte() => ClientRpc.AddListener(TestRpcIds.Sbyte, (Action<sbyte>)OnSbyte);
        public static void CallSbyte(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Sbyte, OnSbyte, (sbyte)-7);
        private static void OnSbyte(sbyte v) { }

        public static void RegShort() => ClientRpc.AddListener(TestRpcIds.Short, (Action<short>)OnShort);
        public static void CallShort(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Short, OnShort, (short)-9);
        private static void OnShort(short v) { }

        public static void RegUshort() => ClientRpc.AddListener(TestRpcIds.Ushort, (Action<ushort>)OnUshort);
        public static void CallUshort(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Ushort, OnUshort, (ushort)9);
        private static void OnUshort(ushort v) { }

        public static void RegUint() => ClientRpc.AddListener(TestRpcIds.Uint, (Action<uint>)OnUint);
        public static void CallUint(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Uint, OnUint, 11u);
        private static void OnUint(uint v) { }

        public static void RegUlong() => ClientRpc.AddListener(TestRpcIds.Ulong, (Action<ulong>)OnUlong);
        public static void CallUlong(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Ulong, OnUlong, 12UL);
        private static void OnUlong(ulong v) { }

        public static void RegChar() => ClientRpc.AddListener(TestRpcIds.Char, (Action<char>)OnChar);
        public static void CallChar(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Char, OnChar, 'A');
        private static void OnChar(char v) { }

        // 2~6 参数
        public static void RegTwo() => ClientRpc.AddListener(TestRpcIds.Two, (Action<int, string>)OnTwo);
        public static void CallTwo(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Two, OnTwo, 1, "a");
        private static void OnTwo(int a, string b) { }

        public static void RegThree() => ClientRpc.AddListener(TestRpcIds.Three, (Action<int, int, string>)OnThree);
        public static void CallThree(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Three, OnThree, 1, 2, "c");
        private static void OnThree(int a, int b, string c) { }

        public static void RegFour() => ClientRpc.AddListener(TestRpcIds.Four, (Action<bool, int, float, string>)OnFour);
        public static void CallFour(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Four, OnFour, true, 1, 2.5f, "d");
        private static void OnFour(bool a, int b, float c, string d) { }

        public static void RegFive() => ClientRpc.AddListener(TestRpcIds.Five, (Action<byte, short, long, double, string>)OnFive);
        public static void CallFive(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Five, OnFive, (byte)1, (short)2, 3L, 4.5d, "e");
        private static void OnFive(byte a, short b, long c, double d, string e) { }

        public static void RegSix() => ClientRpc.AddListener(TestRpcIds.Six, (Action<int, string, bool, float, long, char>)OnSix);
        public static void CallSix(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Six, OnSix, 1, "b", true, 4.5f, 6L, 'g');
        private static void OnSix(int a, string b, bool c, float d, long e, char f) { }

        // Unity 向量/四元数类型
        public static void RegVector2() => ClientRpc.AddListener(TestRpcIds.Vector2, (Action<Vector2>)OnVector2);
        public static void CallVector2(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Vector2, OnVector2, new Vector2(1, 2));
        private static void OnVector2(Vector2 v) { }

        public static void RegVector3() => ClientRpc.AddListener(TestRpcIds.Vector3, (Action<Vector3>)OnVector3);
        public static void CallVector3(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Vector3, OnVector3, new Vector3(1, 2, 3));
        private static void OnVector3(Vector3 v) { }

        public static void RegVector4() => ClientRpc.AddListener(TestRpcIds.Vector4, (Action<Vector4>)OnVector4);
        public static void CallVector4(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Vector4, OnVector4, new Vector4(1, 2, 3, 4));
        private static void OnVector4(Vector4 v) { }

        public static void RegVector2Int() => ClientRpc.AddListener(TestRpcIds.Vector2Int, (Action<Vector2Int>)OnVector2Int);
        public static void CallVector2Int(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Vector2Int, OnVector2Int, new Vector2Int(1, 2));
        private static void OnVector2Int(Vector2Int v) { }

        public static void RegVector3Int() => ClientRpc.AddListener(TestRpcIds.Vector3Int, (Action<Vector3Int>)OnVector3Int);
        public static void CallVector3Int(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Vector3Int, OnVector3Int, new Vector3Int(1, 2, 3));
        private static void OnVector3Int(Vector3Int v) { }

        public static void RegQuaternion() => ClientRpc.AddListener(TestRpcIds.Quaternion, (Action<Quaternion>)OnQuaternion);
        public static void CallQuaternion(int roomId) => ClientRpc.Invoke(roomId, TestRpcIds.Quaternion, OnQuaternion, new Quaternion(0, 0, 0, 1));
        private static void OnQuaternion(Quaternion v) { }

        // 混合类型 + lambda（显式参数类型）
        public static void RegMixed(int roomId)
        {
            ClientRpc.AddListener(TestRpcIds.Mixed, (Action<int, Vector3, string>)((int a, Vector3 b, string c) => { }));
            ClientRpc.Invoke(roomId, TestRpcIds.Mixed, (int a, Vector3 b, string c) => { }, 1, new Vector3(1, 2, 3), "x");
        }

        public static void RegLambda(int roomId)
        {
            ClientRpc.AddListener(TestRpcIds.Lambda, (Action<bool>)((bool value) => { }));
            ClientRpc.Invoke(roomId, TestRpcIds.Lambda, (bool value) => { }, false);
        }

        // 显式 Delivery 参数
        public static void CallDelivery(int roomId)
        {
            ClientRpc.Invoke(roomId, TestRpcIds.Delivery, OnInt, 1, Delivery.Unreliable);
            ClientRpc.Invoke(roomId, TestRpcIds.Delivery, OnTwo, 1, "a", Delivery.Strive);
            ClientRpc.Invoke(roomId, TestRpcIds.Delivery, OnZero, Delivery.Reliable);
        }

        // 重复签名：生成器应去重，只产一份重载
        public static void CallDuplicate(int roomId)
        {
            ClientRpc.Invoke(roomId, TestRpcIds.Duplicate, OnInt, 100);
            ClientRpc.Invoke(roomId, TestRpcIds.Duplicate, OnInt, 200);
            ClientRpc.AddListener(TestRpcIds.Duplicate, (Action<int>)OnInt);
        }

        // 相同类型集合、不同顺序：两个 rpcId 各自生成一份重载
        public static void RegReversed()
        {
            ClientRpc.AddListener(TestRpcIds.Reversed, (Action<int, string>)OnIntString);
            ClientRpc.AddListener(TestRpcIds.Reversed2, (Action<string, int>)OnStringInt);
        }
        private static void OnIntString(int a, string b) { }
        private static void OnStringInt(string a, int b) { }

        // 显式泛型 Invoke：走泛型兜底（运行时打印“代码未生成”）
        public static void CallExplicitGeneric(int roomId)
        {
            ClientRpc.Invoke<int>(roomId, TestRpcIds.ExplicitGeneric, (Action<int>)OnInt, 1);
            ClientRpc.AddListener(TestRpcIds.ExplicitGeneric, (Action<int>)OnInt);
        }
    }
}
