# EnsNetcode - Unity 网络框架

局域网 / 远程分房间联机。TCP、UDP 可替换；内置三种传输语义、时间同步、消息校验重传、位流压缩、Profiler 与微信小游戏适配。

**当前版本：静态函数 RPC + byte 标识 + 生成非泛型重载。** 已移除 `[Rpc]` 标记、物体级调用以及 `EnsBehaviour` / `EnsBehaviourCollection` / `EnsNetworkObjectManager` / `EnsSpawner`。所有网络调用统一走 `ClientRpc` 和 `ServerRpc` 的静态函数，并用显式 `byte id` 定位目标函数。调用点由生成器在 `Gen/` 产出同签名非泛型重载，编译器优先绑定；运行时不使用反射，未生成对应重载时打印错误日志。

---

## 1. 最小接入

1. 场景建空物体，挂 `EnsCorrespondent`（不再需要 `EnsSpawner`）。
2. Inspector 配置 IP、Port、协议（TCP/UDP）、`NetworkMode`。
3. 主机端：`Corr.StartHost()` → `CreateRoom()`；客户端：`Corr.StartClient()` → `JoinRoom(roomId)`。
4. 业务侧直接写 `ClientRpc.Invoke` / `ServerRpc.Invoke` / `AddListener`，然后执行菜单 `Ens > Generate Rpc Code`。生成后调用绑定到非泛型重载；未生成时运行时打印“代码未生成”。

示例：

```csharp
const byte ShowScore = 1;
const byte ReportScore = 2;

static void OnShowScore(int score) { /* 显示分数 */ }
static void OnReportScore(short clientId, int roomId, int score) { }

// 客户端注册服务器发来的调用（注册统一接受 Delegate）
ClientRpc.AddListener(ShowScore, (Action<int>)OnShowScore);

// 服务器向指定房间广播：服务器调用必须带 roomId，func 只作签名标记
ClientRpc.Invoke(roomId, ShowScore, (Action<int>)OnShowScore, 100);

// 服务器注册客户端发来的调用：首参 clientId，次参 roomId
ServerRpc.AddListener(ReportScore, (Action<short, int, int>)OnReportScore);

// 客户端调用服务器：不带 roomId，服务器按连接所在房间补全
ServerRpc.Invoke(ReportScore, (Action<int>)OnShowScore, 100);
```

---

## 2. 房间号规则

| 调用 / 处理器位置 | 是否带 roomId | 说明 |
|---|---|---|
| 服务器 `ClientRpc.Invoke(roomId, id, ...)` | 必须带 | 广播到指定房间；房间不存在则报错不发送 |
| 服务器 `ServerRpc.AddListener(id, (short clientId, int roomId, ...) => ...)` | 必须接收 | `roomId` 由服务器按连接所在房间补入，客户端不传 |
| 客户端 `ServerRpc.Invoke(id, ...)` | 不带 | 发往服务器，默认只能在自己所在房间 |
| 客户端 `ClientRpc.AddListener(id, ...)` | 不带 | 处理器只有业务参数 |

`ClientRpc.Invoke` 只由服务器调用，`ServerRpc.Invoke` 只由客户端调用；两侧的另一半只负责注册监听器。

---

## 3. ClientRpc（服务器 → 客户端）

| 调用侧 | API | 说明 |
|---|---|---|
| 服务器 | `ClientRpc.Invoke(roomId, id, ...)` | 广播给 `roomId` 房间内全部客户端 |
| 客户端 | `ClientRpc.AddListener(id, func)` / `RemoveListener(id)` | 按 `byte id` 注册 / 注销 |

---

## 4. ServerRpc（客户端 → 服务器）

| 调用侧 | API | 说明 |
|---|---|---|
| 客户端 | `ServerRpc.Invoke(id, ...)` | 发送到服务器，不带 `roomId` |
| 服务器 | `ServerRpc.AddListener(id, (short clientId, int roomId, ...) => ...)` | 首参来源客户端 id，次参房间号 |
| 服务器 | `ServerRpc.RemoveListener(id)` | 按 `byte id` 注销 |

所有 `Invoke` / `AddListener` 均支持 0–6 个业务参数，末位可选 `Delivery`（默认 `Delivery.Reliable`）。

---

## 5. 函数匹配规则

- `rpcId` 是显式 `byte`（0–255），由业务侧自行分配。
- **两端必须使用同一个 `byte id` 注册 / 调用同一个目标函数。**
- 不再按类名、函数名、参数类型做哈希；同名函数可用不同 id 区分。
- `ServerRpc` 服务器处理器固定首参 `short clientId`、次参 `int roomId`，这两个参数不写入包。
- 参数类型必须有对应的 `XxxSerializer`（已有：bool/byte/sbyte/char/short/ushort/int/uint/long/ulong/float/double/string，以及 Vector2/3/4、Vector2/3Int、Quaternion）。
- 参数临时缓冲 256 字节，单包参数区上限 255 字节；超长会抛异常且不发包。
- 建议把 id 集中定义在两端共享的常量类里，避免两端写错。

---

## 6. 消息格式

RPC 复用消息头 `F`：

```text
(byte messageHeader)(ushort delivery)(byte rpcId)(byte paramLen)(bytes param)
(ushort messageLength)   // 特殊编码，不含 0xFE
```

- `Fcs = 70`：客户端 → 服务器，进入 `ServerRpc` 分发；包内**不含** `roomId`，服务器按连接补入。
- `Fsc = 70`：服务器 → 客户端，进入 `ClientRpc` 分发；包内**不含** `roomId`，由服务器发往目标房间。
- 原来的 `f` 头（物体创建/重建）已删除。

---

## 7. 代码生成（无运行时反射）

菜单 `Ens > Generate Rpc Code` 扫描工程里所有 `ClientRpc` / `ServerRpc` 调用点，在 `Gen/` 生成：

- `ClientRpc.Gen.cs`：`public static partial class ClientRpc` 的非泛型 `Invoke` / `AddListener` 重载
- `ServerRpc.Gen.cs`：同上，`AddListener` 首参固定 `short clientId`、次参 `int roomId`

生成代码：

- `Invoke`：把消息片段按业务参数类型序列化，直接调用 `IntSerializer.Serialize` 等具体序列化器；`func` 只用于标记签名，不执行。
- `AddListener`：把消息片段反序列化为强类型局部变量，将传入的 `Delegate` 转成对应的 `Action<...>` 后调用。
- 同一个 `rpcId` 注册了参数类型不一致的回调时，生成器直接报错，不写生成文件。

运行时不存在 `Type -> 序列化器` 字典，也不使用反射兜底。未生成对应重载时调用泛型 `Invoke` / `Delegate` 版 `AddListener`，只打印“RPC 代码未生成”的错误日志。

注意：

- 新增或修改调用参数签名后要重新执行菜单；生成文件头有 `auto-generated`，不要手改。
- `Gen/ENS.asmref` 把生成文件并入 `ENS` 程序集，`partial` 类才能跨目录合并。
- 生成器只用 Roslyn 扫描语法/语义，不改动业务源码；无法解析的调用会在 Console 报告数量。
- 独立服务器项目必须把 `Gen/` 一起编译，否则相关 RPC 不可用。

---

## 8. 其它能力

- **传输语义**：`Delivery.Unreliable`（不校验）、`Delivery.Strive`（重复发送）、`Delivery.Reliable`（校验确认）。推荐 UDP + 按需可靠。
- **平台 / 协议扩展**：继承 `ProtocolBase` 并挂到 `EnsCorrespondent` 下即可替换传输；内置 TCP、UDP 与微信小游戏适配。
- **BitField**：按 `[min,max]` 区间位级压缩整数/bool，浮点按 `step` 就近取整；缓冲区外部提供。
- **时间同步**：心跳包回显服务器时间，客户端换算单程延迟到 `EnsInstance.LocalClientDelay`。
- **独立服务器**：把 `Netcode` 下除 `Unity` 以外的代码移到服务器项目，调用 `DedicateServerProgram.Start()` 与 `Loop()`。

---

## 9. 已移除内容

- `[Rpc]` 特性与旧的 `Ens > GenerateCode` 菜单（旧的按标记生成 partial 业务类的生成器已删除）。
- `EnsBehaviour`、`EnsBehaviourCollection`、`EnsNetworkObjectManager`、`EnsSpawner`、`EnsTemporaryBuffer`。
- `SendTo` 物体定向调用与 `f` 系列物体创建协议。
- `A` 系列房主/权威协议、`EnsInstance.HasAuthority` / `OnAuthorityChanged` 与 `EnsRoom.CurrentAuthorityAt` / `SetAuthority`。房间现在在最后一个成员离开时关闭。
- 场景物体 `ManagedUpdate` / `FixedManagedUpdate` 调度。
- 按类型 / 函数名 / 参数类型哈希生成 `rpcId` 的机制。

---

## 10. 迁移清单

1. 给每个远程函数分配一个 `byte id`，两端共用同一常量定义。
2. `ClientRpc.AddListener(func)` → `ClientRpc.AddListener(id, func)`。
3. `ClientRpc.Invoke(func, ...)` → `ClientRpc.Invoke(roomId, id, ...)`（仅服务器）。
4. `ServerRpc.AddListener((short clientId, ...) => ...)` → `ServerRpc.AddListener(id, (short clientId, int roomId, ...) => ...)`。
5. `ServerRpc.Invoke(func, ...)` → `ServerRpc.Invoke(id, ...)`（仅客户端）。
6. `RemoveListener(func)` → `RemoveListener(id)`。
