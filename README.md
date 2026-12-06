# ENS-Netcode

Unity 分房间联机框架。TCP / UDP 可替换；静态函数 RPC 以 `byte id` 寻址，由生成器产出非泛型重载，运行时无反射。

---

## 1. 接入

场景空物体挂 `EnsCorrespondent`，配置 IP、Port、`NetworkMode`、`recvMode`。传输不在 Inspector 里选。

```csharp
// 传输：抽象工厂两个委托，代码里注册；不注册就是 UDP
Protocol.ClientFactory   = TransportUdp.GetProtocolBase;   // 默认值，可不写
Protocol.ListenerFactory = TransportUdp.GetListener;       // 默认值，可不写
// 换 TCP：
// Protocol.ClientFactory   = TransportTcp.GetProtocolBase;
// Protocol.ListenerFactory = TransportTcp.GetListener;

// Host：本地立即触发 OnServerConnect；须显式开监听才接受外部连接
corr.StartHost();
corr.SetServerListening(true);      // false 停止监听
EnsCorrespondent.CreateRoom();

// Client：连接就绪回调里再进房间 / 发 RPC
EnsInstance.OnServerConnect += () => EnsCorrespondent.JoinRoom(roomId);
corr.StartClient();                 // 直接 JoinRoom 会被丢弃

// 退出
corr.ShutDown();                    // OnApplicationQuit 自动调用
```

`StartHost()` / `StartClient()` 只能在 `NetworkMode.None` 时调用；IP / Port 非法会直接返回。除接收线程外，所有调用与回调都在主线程。

关键 Inspector 项：

| 项 | 默认 | 说明 |
|---|---|---|
| `IP` / `Port` | `127.0.0.1` / `65432` | 两端一致 |
| `recvMode` | `Multithreading` | 或 `Asynchronous` |
| `DisconnectThreshold` / `HeartbeatMsgInterval` | `3000` / `200` 毫秒 | 超时未收包即断线 |
| `KeyExistTime` / `KeySendInterval` / `RKeyExistTime` | `5000` / `200` / `5000` 毫秒 | Reliable 去重与重传窗口 |
| `StriveKeySendInterval` / `StriveKeyResendCount` | `10` 毫秒 / `3` | Strive 重发 |
| `EnableBitTransform` | `false` | 位流压缩开关 |

---

## 2. 连接与房间

| 回调 | 时机 |
|---|---|
| `EnsInstance.OnServerConnect` | Host 启动时立即触发；客户端收到服务器 `Csc` 后触发（`LocalClientId` 已赋值） |
| `EnsInstance.OnConnectionRejected` | 连接被拒绝 / 未就绪即关闭 |
| `EnsInstance.OnServerDisconnect` | 断线 |
| `OnCreateRoom` / `OnJoinRoom` / `OnExitRoom` | 房间操作结果；失败时 `PresentRoomId = 0` |
| `OnClientJoin(short)` / `OnClientExit(short)` | 房间内其他成员进出；本人不触发 |

房间 API（静态）：`EnsCorrespondent.CreateRoom()` / `JoinRoom(int roomId)` / `ExitRoom()`。房号从 10000 递增；服务器失败回包为 `-1`，客户端 `PresentRoomId` 置 0。最后一个成员离开时房间自动关闭。

常用状态：`EnsInstance.LocalClientId`、`EnsInstance.PresentRoomId`、`EnsInstance.LocalClientDelay`（单程延迟，毫秒）、`EnsInstance.ServerTimeMs`（估算的服务器单调毫秒，已加单程延迟修正；服务器进程起算，非 UTC）。

自定义房间类型：`EnsServer.RoomFactory`、`EnsServer.RoomManagerFactory`（构造服务器前设置）。房间 / 房间管理器事件：服务器重写 `EnsRoom.RecvEvent` / `EnsRoomManager.RecvEvent`；客户端用 `ClientRoomEventCenter` / `ClientRoomManagerEventCenter` 的 `Register(int, Action<string>)` 与 `TrigRpcEvent(...)`。

---

## 3. RPC

RPC 只做单向调用：服务器发 `ClientRpc`，客户端发 `ServerRpc`；接收侧只注册监听器。

| 侧 | API |
|---|---|
| 服务器 | `ClientRpc.Invoke(roomId, id, func, 参数..., Delivery delivery = Reliable)` |
| 客户端 | `ClientRpc.AddListener(id, Action<...>)` / `RemoveListener(id)` |
| 客户端 | `ServerRpc.Invoke(id, func, 参数..., Delivery delivery = Reliable)` |
| 服务器 | `ServerRpc.AddListener(id, (short clientId, int roomId, 参数...) => ...)` / `RemoveListener(id)` |

- `id` 是两端共用的 `byte` 常量；不按函数名哈希。`func` **只标记参数签名，不执行**。
- `clientId`、`roomId` 不入包：客户端调用不带 `roomId`，服务器按连接所在房间补全后传给监听器。
- 支持 0–6 个业务参数。类型须有序列化器：`bool/byte/sbyte/char/short/ushort/int/uint/long/ulong/float/double/string`、`Vector2/3/4`、`Vector2Int/3Int`、`Quaternion`。
- 参数区上限 255 字节（临时缓冲 256）；单包 body 上限 1400 字节；超限报错不发包。

示例：

```csharp
static class RpcId { public const byte Score = 1; }

// 客户端（连接就绪后）
ClientRpc.AddListener(RpcId.Score, (Action<int>)ShowScore);
ServerRpc.Invoke(RpcId.Score, (Action<int>)ShowScore, 100);   // func 仅签名标记

// 服务器
ServerRpc.AddListener(RpcId.Score, (Action<short, int, int>)OnScore);
ClientRpc.Invoke(roomId, RpcId.Score, (Action<int>)ShowScore, 100);
```

---

## 4. 代码生成

Unity 菜单 `Ens > Generate Rpc Code`：扫描 `Assets` 下所有 `.cs`，为实际使用的参数签名在 `Gen/` 生成 `ClientRpc.Gen.cs` / `ServerRpc.Gen.cs`。

- 生成文件是 `partial` 类的非泛型重载，通过 `Gen/ENS.asmref` 并入 `ENS` 程序集；不要手改。
- 改了调用参数签名后必须重新生成。同一 `id` 注册了不同参数签名的监听器会报错且不写文件。
- 未生成重载时，泛型桩只打印 `RPC 代码未生成`，不发包也不注册。
- 独立服务器项目必须一起编译 `Gen/`，否则 RPC 不可用。

---

## 5. 传输与扩展

| `Delivery` | 行为 |
|---|---|
| `Unreliable` | 不编号、不校验、不重传 |
| `Strive` | 重复发送固定次数 |
| `Reliable` | 编号 + 应答 + 超时重传 + 去重 |

- 传输是抽象工厂 + 两个委托，只在代码里注册，不挂组件、没有 TCP/UDP 枚举：

| 委托 | 默认 | 语义 |
|---|---|---|
| `Protocol.ClientFactory` | `TransportUdp.GetProtocolBase` | `(string ip, int port) => ProtocolBase`，客户端传输 |
| `Protocol.ListenerFactory` | `TransportUdp.GetListener` | `(IPAddress ip, int port) => ListenerBase`，服务器监听器 |

```csharp
Protocol.ClientFactory   = TransportTcp.GetProtocolBase;   // 换 TCP
Protocol.ListenerFactory = TransportTcp.GetListener;
Protocol.ClientFactory   = null;                            // 两个委托赋 null 即回到 UDP
```

- 注册只影响之后新建的连接：客户端在 `StartClient()`、服务器在 `new EnsServer(...)` 时取用；已建立的连接不受影响。工厂返回 `null` 视为创建失败（客户端启动失败 / 服务器不开监听）。
- 自定义传输：实现 `ProtocolWrapper.ProtocolBase`（客户端）与 `ListenerBase`（服务器），把两个创建方法挂到上面两个委托即可。
- 微信小游戏（仅 WebGL 客户端）：`Protocol.ClientFactory = WeChatUdpTransport.CreateClient;`（或 `WeChatTcpTransport`）。SDK 由 `CreateClient` 首次调用时自动初始化，也可提前手动调 `InitSdk()`。
- 位流压缩：`BitField.SetBuffer(byte[],index)` → `WriteXxx(value,min,max)` → `Flush()`；越界值夹取到区间并记日志。
- Profiler：Unity Profiler 的 `ENS 网络统计` 模块显示每帧收发字节（仅编辑器统计）。
- 独立服务器：服务器项目引用 `Netcode` 下除 `Client` 外的代码 + `Gen/`；`new DedicateServerProgram { ListenerFactory = ... }.Start()`（`ListenerFactory` 为空即 UDP）后循环调用 `Loop()`，内部已注册处理器并开始监听。`ServerLauncher` 是 Unity 内的示例宿主。

---

## 6. 约束

- 除接收线程外全部在主线程运行；不要在子线程调用框架 API。
- 分帧用连续 3 个 `0xFE` 作分隔符：body 含连续 3 个 `0xFE` 会被误切分；一次读取被切断的帧不会跨读重组，会被丢弃。
- 同步 / 异步接收循环对持续异常做退避与一次告警；`ProtocolBase.ReceiveBuffer` 积压超过 512 包后丢弃新包并告警一次。
- 内部时间统一用 `long` 毫秒（`Utils.Time.timeMs`/`NowMilliseconds`），基于 `Stopwatch` 单调时钟，不受 NTP / 用户改系统时间影响；心跳 C→S 携带客户端单调毫秒低 32 位，S→C 回显该值并附带服务器单调毫秒；客户端按无符号差值算单程延迟，并用它修正服务器时间。两端单调时钟起点各自独立，不可直接相减。
- 房间号由服务器分配，客户端不可自行指定房间号创建。
