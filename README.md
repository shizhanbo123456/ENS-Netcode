# EnsNetcode - Unity 网络框架

局域网 / 远程分房间联机。TCP、UDP 可替换；内置三种传输语义、时间同步、消息校验重传、位流压缩、Profiler 与微信小游戏适配。

**当前版本：静态函数 RPC。** 已移除 `[Rpc]` 标记、代码生成、物体级调用以及 `EnsBehaviour` / `EnsBehaviourCollection` / `EnsNetworkObjectManager` / `EnsSpawner`。所有网络调用统一走 `ClientRpc` 和 `ServerRpc` 的静态函数。

---

## 1. 最小接入

1. 场景建空物体，挂 `EnsCorrespondent`（不再需要 `EnsSpawner`）。
2. Inspector 配置 IP、Port、协议（TCP/UDP）、`NetworkMode`。
3. 主机端：`Corr.StartHost()` → `CreateRoom()`；客户端：`Corr.StartClient()` → `JoinRoom(roomId)`。
4. 业务侧不需要继承任何网络基类，不需要 `partial`，不需要生成代码。

示例：

```csharp
// 两端共用的函数声明：同一类名 + 同一函数名 + 同一业务参数类型
public static class GameRpc
{
    public static void ShowScore(int score) { }          // ClientRpc 用
    public static void ReportScore(int score) { }        // ServerRpc 用
}

// 客户端注册服务器发来的调用
ClientRpc.AddListener<int>(GameRpc.ShowScore);

// 服务器向指定房间广播（roomId 只有服务器调用时需要）
ClientRpc.Invoke(roomId, GameRpc.ShowScore, 100);

// 客户端调用服务器；服务器处理器首参是来源 clientId
ServerRpc.AddListener<short, int>(GameRpc.ReportScore); // 服务器侧注册
ServerRpc.Invoke<int>(GameRpc.ReportScore, 100);        // 客户端侧调用
```

---

## 2. ClientRpc（服务器 → 指定房间客户端）

| 调用侧 | API | 说明 |
|---|---|---|
| 服务器 | `ClientRpc.Invoke(roomId, func, ...)` | 广播给 `roomId` 房间内全部客户端；房间不存在则报错不发送 |
| 客户端 | `ClientRpc.Invoke(func, ...)` | 本地执行已注册监听器，不走网络、无 `roomId` |
| 客户端 | `ClientRpc.AddListener(func)` / `RemoveListener(func)` | 处理器参数与业务函数一致，无额外参数 |

服务器可通过 `roomId` 精确指定房间，不再依赖网络物体定位目标。

---

## 3. ServerRpc（客户端 → 服务器）

| 调用侧 | API | 说明 |
|---|---|---|
| 客户端 | `ServerRpc.Invoke(func, ...)` | 发送到服务器 |
| 服务器 | `ServerRpc.AddListener((short clientId, ...) => ...)` | 处理器首参为来源客户端 id |
| 服务器 | `ServerRpc.RemoveListener(...)` | 注销处理器 |

所有 `Invoke` / `AddListener` / `RemoveListener` 均支持 0–6 个业务参数，末位可选 `Delivery`（默认 `Delivery.Reliable`）。

---

## 4. 函数匹配规则

- `rpcId` 由「声明类型全名 + 函数名 + 业务参数类型」做 FNV-1a 哈希得到，两端无需代码生成也能一致。
- 因此 **客户端和服务器必须使用同名类、同名函数、相同业务参数类型**。
- `ServerRpc` 的服务器处理器首参固定是 `short clientId`，该参数不参与 `rpcId` 计算。
- 参数类型必须有对应的 `XxxSerializer`（已有：bool/byte/sbyte/char/short/ushort/int/uint/long/ulong/float/double/string，以及 Vector/Quaternion/Color/Color32）。
- 参数临时缓冲为 256 字节，单包参数区上限 255 字节；超长会抛异常且不发包。
- 不支持 lambda / 匿名函数跨端匹配，只使用具名静态函数。

---

## 5. 消息格式

RPC 复用消息头 `F`：

```text
(byte messageHeader)(ushort delivery)(ushort rpcId)(byte paramLen)(bytes param)
(ushort messageLength)   // 特殊编码，不含 0xFE
```

- `Fcs = 70`：客户端 → 服务器，进入 `ServerRpc` 分发。
- `Fsc = 70`：服务器 → 客户端，进入 `ClientRpc` 分发。
- 原来的 `f` 头（物体创建/重建）已删除。

---

## 6. 其它能力

- **传输语义**：`Delivery.Unreliable`（不校验）、`Delivery.Strive`（重复发送）、`Delivery.Reliable`（校验确认）。推荐 UDP + 按需可靠。
- **平台 / 协议扩展**：继承 `ProtocolBase` 并挂到 `EnsCorrespondent` 下即可替换传输；内置 TCP、UDP 与微信小游戏适配。
- **BitField**：按 `[min,max]` 区间位级压缩整数/bool，浮点按 `step` 就近取整；缓冲区外部提供。
- **时间同步**：心跳包回显服务器时间，客户端换算单程延迟到 `EnsInstance.LocalClientDelay`。
- **独立服务器**：把 `Netcode` 下除 `Unity` 以外的代码移到服务器项目，调用 `DedicateServerProgram.Start()` 与 `Loop()`。

---

## 7. 已移除内容

- `[Rpc]` 特性与 `Ens > GenerateCode` 菜单（生成器及相关 Roslyn DLL 可删除）。
- `EnsBehaviour`、`EnsBehaviourCollection`、`EnsNetworkObjectManager`、`EnsSpawner`、`EnsTemporaryBuffer`。
- `SendTo` 物体定向调用与 `f` 系列物体创建协议。
- 场景物体 `ManagedUpdate` / `FixedManagedUpdate` 调度。

---

## 8. 迁移清单

1. 删除场景中的 `EnsSpawner`，删除所有继承 `EnsBehaviour` 的脚本与 `EnsBehaviourCollection`。
2. 把 `[Rpc] void Foo(T p)` 改成静态函数 `static void Foo(T p)`。
3. 客户端发送改成 `ServerRpc.Invoke(Foo, p)`；服务器接收改成 `ServerRpc.AddListener((short clientId, T p) => ...)`。
4. 服务器发客户端改成 `ClientRpc.Invoke(roomId, Foo, p)`；客户端接收改成 `ClientRpc.AddListener<T>(Foo)`。
5. 不再需要执行代码生成；旧的 `Gen/*.Generated.cs` 可直接删除。
