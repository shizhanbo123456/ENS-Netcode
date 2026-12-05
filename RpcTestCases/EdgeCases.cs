using System;
using UnityEngine;

namespace Ens.TestCases.Nested
{
    // 嵌套命名空间中的调用
    public static class NestedCalls
    {
        public static void Call(int roomId)
        {
            ClientRpc.Invoke(roomId, TestRpcIds.Nested, OnInt, 7);
            ClientRpc.AddListener(TestRpcIds.Nested, (Action<int>)OnInt);
            ServerRpc.Invoke(TestRpcIds.Nested, SendInt, 8);
            ServerRpc.AddListener(TestRpcIds.Nested, (Action<short, int, int>)OnServerInt);
        }

        private static void OnInt(int v) { }
        private static void SendInt(int v) { }
        private static void OnServerInt(short c, int r, int v) { }
    }

    // 泛型类中的调用：类型参数不参与 RPC 参数，仍应识别
    public class GenericHolder<T>
    {
        public void Call(int roomId, T unrelated)
        {
            ClientRpc.Invoke(roomId, TestRpcIds.Generic, OnInt, 1);
            ClientRpc.AddListener(TestRpcIds.Generic, (Action<int>)OnInt);
            ServerRpc.Invoke(TestRpcIds.Generic, SendInt, 2);
            ServerRpc.AddListener(TestRpcIds.Generic, (Action<short, int, int>)OnServerInt);
        }

        private void OnInt(int v) { }
        private void SendInt(int v) { }
        private void OnServerInt(short c, int r, int v) { }
    }

    // global:: 前缀写法：生成器应能识别 owner
    public static class GlobalPrefixCalls
    {
        public static void Call(int roomId)
        {
            global::ClientRpc.Invoke(roomId, TestRpcIds.GlobalPrefix, OnInt, 3);
            global::ClientRpc.AddListener(TestRpcIds.GlobalPrefix, (Action<int>)OnInt);
            global::ServerRpc.Invoke(TestRpcIds.GlobalPrefix, SendInt, 4);
            global::ServerRpc.AddListener(TestRpcIds.GlobalPrefix, (Action<short, int, int>)OnServerInt);
        }

        private static void OnInt(int v) { }
        private static void SendInt(int v) { }
        private static void OnServerInt(short c, int r, int v) { }
    }

    // 委托变量、表达式实参、变量 rpcId
    public static class DynamicCalls
    {
        private static Action<int> clientHandler = OnInt;
        private static Action<int> serverSend = SendInt;
        private static Action<short, int, int> serverHandler = OnServerInt;

        public static void Call(int roomId)
        {
            // 委托变量作为 func
            ClientRpc.AddListener(TestRpcIds.DelegateVar, clientHandler);
            ClientRpc.Invoke(roomId, TestRpcIds.DelegateVar, clientHandler, 5);

            ServerRpc.Invoke(TestRpcIds.DelegateVar, serverSend, 6);
            ServerRpc.AddListener(TestRpcIds.DelegateVar, serverHandler);

            // rpcId 用表达式 / 局部变量
            byte id = (byte)(TestRpcIds.ExpressionId + 1);
            ClientRpc.Invoke(roomId, id, OnInt, 1 + 2);
            ClientRpc.Invoke(roomId, id, OnString, "a" + "b");
            ServerRpc.Invoke((byte)(id + 1), SendInt, 3 * 3);

            // 复杂表达式实参
            ClientRpc.Invoke(roomId, TestRpcIds.Mixed, OnMixed, 1 + 1, new Vector3(1, 2, 3), string.Concat("x", "y"));
            ServerRpc.Invoke(TestRpcIds.Mixed, SendMixed, 2 + 2, new Vector3(4, 5, 6), string.Concat("a", "b"));
        }

        private static void OnInt(int v) { }
        private static void OnString(string v) { }
        private static void SendInt(int v) { }
        private static void OnServerInt(short c, int r, int v) { }
        private static void OnMixed(int a, Vector3 b, string c) { }
        private static void SendMixed(int a, Vector3 b, string c) { }
    }
}
