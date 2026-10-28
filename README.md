# EnsNetcode - unity网络框架

**·** 实现局域网 / 远程分房间联机，以动态代码生成实现高性能、低 GC 的游戏逻辑网络同步与远程函数调用

**·** 支持运行平台、通信协议替换。代码内已内置了微信小游戏平台的适配代码。支持房间持有信息

**·** 内置客户端和服务器延迟计算、时间同步、局域网广播工具、信息校验重传工具、序列化工具

------

## 概述

###  核心定位

EnsNetcode 是专为 Unity 打造的轻量级游戏网络框架，无需依赖其它库，支持**局域网联机**与**远程分房间联机**便捷切换，两套模式核心逻辑完全复用。因**本质为游戏逻辑和字节流的封装**，因此支持适配到任何能够传输字节的平台，允许协议拓展。

###  核心特性

1. **双模式无缝切换**：局域网联机、远程分房间联机一键切换，核心逻辑 100% 复用
2. **动态代码生成**：基于 Roslyn 语义分析 + 自动代码生成，简化开发、保障编译安全
3. **高性能传输**：实现不可靠、尽力交付、可靠三种传输语义，支持远程函数自定义传输策略
4. **低 GC 优化**：最小化缓冲区创建与复制，数据直接写入发送缓冲区，极致性能
5. **高扩展性**：支持通信协议自定义拓展，适配特殊平台（如微信小游戏）
6. **低延迟同步**：精准调度网络物体更新，最大化降低多客户端同步延迟

------

## 最小可行项目搭建

### 场景搭建

场景中新建一个空物体，挂载EnsSpawner和EnsCorrespondent组件。EnsCorrespondent在Inspector面板中有各种配置，按照实际需求进行调整，最小可行项目直接使用默认即可。

### 脚本

所有需要有网络行为的脚本都需要继承自EnsBehaviour组件，并且标记为partial。未标记partial将无法生成代码

### 管理器

对于创建后不会被销毁的各类管理器，直接将网络行为脚本放入场景，自动初始化时会自动分配网络标识。请确保在非管理器脚本创建之前按照固定的顺序加载管理器脚本，否则不同的客户端标识会错误。

### 网络物体

创建一个网络行为集合脚本，继承自EnsBehaviourCollection，可以重写Init和Respawn方法，在创建/检查存在时会在完成初始化后调用，方便自定义脚本初始化。创建一个预制体，或使用现有预制体，在根物体上添加你的网络集合。将物体中所有的网络脚本拖拽到Collection的Behaviours列表。之后将预制体放入EnsSpawner的预制体列表中。

### 开启联机模式

主机端：在Start之后，调用EnsInstance.Corr.StartHost()，开启Host模式。完成连接后会调用OnServerConnect事件，之后调用CreateRoom请求，创建房间后会调用OnCreateRoom事件。

客户端：在Start之后，调用EnsInstance.Corr.StartClient()，开启Client模式。完成连接后会调用OnServerConnect事件，同时其它客户端会调用OnClientEnter请求，之后调用JoinRoom请求，创建房间后会调用OnJoinRoom事件。

### 运行时创建网络物体

调用EnsInstance.EnsSpawner.CreateServerRpc/RespawnCheckServerRpc，Create会创建新的网络物体并自动分配网络标识，Respawn需要调用方传入网络物体，其它所有房间内客户端会检查物体是否存在，不存在则创建并同步网络标识。

### 运行时调用远程函数

被调用函数需要加[Rpc]标记，无命名要求。参数支持非泛型类型，内置支持0-4个参数，若需要更多参数则在EnsBehaviour中新增对应方法。对于参数T，需要有对应的TSerializer，在生成代码时实现T和bytes的转换。调用实例如下：

```c#
public void ShowScoreboardRpc(T param)
{
    CallFuncRpc(ShowScoreboardLocal, SendTo.Everyone, Delivery.Reliable,param);
}
[Rpc]
private void ShowScoreboardLocal(T param)
{
	
}
```

c#内置类型和unity常用类型的序列化器，插件内已提供。对于自定义的序列化器，需要包含如下的方法：

```
public struct TSerializer
{
	//返回值表示缓冲区是否有足够的空间
    public static bool Serialize(T value, byte[] result, ref int indexStart);
    
    //index越过invalidIndex时，无法从缓冲区提取出足够的byte来还原T，会报错
    public static T Deserialize(byte[] data, ref int indexStart,int invalidIndex);
}
```

生成的 `CallFuncRpc` 会把每个参数 `Serialize` 的返回值串起来（`serializeSucceeded = serializeSucceeded && ...`），全部成功后写入方法 id 并发送；任一参数写入失败则抛异常、不发送，避免发出被截断的半截参数。

### 代码生成

运行前，需要点击菜单的Ens - Generate Code，会在Scripts/EnsNetcode/Gen中创建生成的代码。若未生成代码即运行会导致无法调用远程函数，导致报错

### 远程服务器

将Netcode下除了Unity以外的文件夹的所有代码移至服务器项目，项目中需要创建EnsDedicateServer，初始化并循环调用即可实现服务器。

------



## 核心模块

###  EnsInstance

#### 核心功能

EnsInstance是框架**唯一全局访问点**，所有字段均为static，核心模块均通过它调用，统一管理全局网络状态、配置、事件回调与异常处理。

#### 参数配置

```c#
short LocalClientId = -1;//当前客户端id
int PresentRoomId = 0;//当前所在房间id
bool HasAuthority = false;//是否有房主权限
int LocalClientDelay=20;//客户端相对于服务器的延迟(ms)

bool DevelopmentDebug;//日志中输出更多内容
bool enableBitTransform = true;//协议序列化是否走位级路径，由各工程自己的序列化器读取

float DisconnectThreshold = 3f;// 上次接收心跳检测时间超过此阈值会认为断开了连接
float HeartbeatMsgInterval = 0.2f;// 发送心跳检测消息的间隔

float ReliableKeyExistTime = 3f;//关键信息发送生效时长
float UnconfirmedKeySendInterval = 0.05f;//未确认的关键信息发送间隔
float ReceiverKeyExistTime = 2f;//对方对关键信息的忽略时长
float StriveKeySendInterval = 0.05f;
int StriveKeyResendCount = 3;//尽力传输的

int frameRate;//帧率，需要在Loop中开启
```

#### 连接事件

```c#
public static Action OnConnectionRejected;//连接失败/被拒绝
public static Action OnServerConnect;//本地连接到了Server
public static Action OnServerDisconnect;//本地和Server断开连接
public static Action<short> OnClientEnter;//有新用户连接到服务器时触发(新用户自身不调用)
public static Action<short> OnClientExit;//有用户与服务器断开时调用(断开的用户自身不调用)
public static Action OnAuthorityChanged;
```

#### 房间请求事件

通过请求，能够创建房间/加入房间/离开房间/设置房间规则/设置房间信息/获取房间规则/获取房间信息。对应的超时事件报错事件不在此处赘述

```
Action OnCreateRoom
Action SetRuleSucceed
Action OnJoinRoom
Action<Dictionary<int,string>> OnGetRule
Action OnExitRoom
Action<int, List<int>> OnGetRoomList
Action SetInfoSucceed
Action<Dictionary<int, string>> OnGetInfo
```

------

### EnsCorrespondent

#### 核心功能

客户端网络状态管理，Instpector中可配置参数，初始化和更新各模块。

#### 核心方法

- `StartHost()`：启动主机模式（房主）
- `StartClient()`：启动客户端模式（加入房间）
- `ShutDown()`：关闭网络连接，重置全局状态

------

### EnsSpawner

#### 核心功能

负责所有网络同步物体的**创建、检查**管理，统一调度物体实例化逻辑。

#### 核心能力

1. 管理网络物体预制体集合，分配唯一标识
2. 物体创建
3. 物体检查，不存在则自动创建
4. 网络物体初始化/重新创建事件。创建时提供了string类型的参数可传入，**初始化/重新创建事件在Start之前被调用**

------

###  EnsBehaviour

#### 核心功能

所有需要网络同步的游戏物体**必须继承的基类**，管理网络物体生命周期、RPC 调用、同步更新。

#### 核心特性

1. **泛型方法兼容**：代码生成前使用泛型方法通过编译，生成代码后自动替换为对应参数类型的方法
2. **低延迟更新**：推荐使用 `ManagedUpdate` 实现同步逻辑，在刷新发送缓冲区前一刻进行更新来降低延迟
3. **RPC 基础封装**：提供远程函数调用底层支持，配合代码生成自动实现
4. **生命周期管理**：自动分配唯一 ID、注册到网络管理器、销毁时自动注销

------

###  BitField（位流读写）

#### 用途

协议字段按 `[min,max]` 区间映射成下标后按位写入，替代整字节存储以压缩带宽。缓冲区由外部提供，内部不分配。

#### 接口

```
BitField.SetBuffer(byte[] buffer, int index)   // 绑定外部缓冲与字节起点，同时重置读写游标
BitField.WriteXxx(value, min, max)             // 整数/bool：按区间换算下标写入
BitField.WriteFloat(value, min, max, step)     // 浮点：按 step 量化后写入
int bytes = BitField.Flush()                   // 返回本次占用字节数，末字节高位清零，随后解绑
BitField.ReadXxx(min, max) / ReadFloat(min, max, step)
```

#### 规则

1. 位序：字节内从 bit0 起填，先写的占低位。
2. 位宽：由 `[min,max]` 的跨度决定（`min==max` 占 0 位，读写都直接跳过）。
3. 写入按掩码清目标位，`index` 之前和写入范围之后的字节不受影响，可与其他数据共用同一缓冲。
4. 补齐：每次 `Flush` 把本次写入补齐到字节边界，末字节多余的高位清零。
5. `Flush` 时若缓冲区剩余不足 9 字节，输出 error 提示接近写满；写入过程中不做容量检查。
6. `UNITY_EDITOR` 下写入前校验值是否在 `[min,max]` 内、`min<=max`、`step>0`，违规抛异常；非编辑器构建无此校验，由调用方保证。
7. 变长内容（列表等）反序列化后用 `ReadByteLength` 推进外部字节游标。

#### 精度

`WriteFloat` 用 `(value-min)/step` 截断取下标，不做四舍五入。落在量化网格上的值可能因浮点误差少 1 个量化单位，需要更高精度时减小 `step`。

------

###  自动代码生成模块

#### 生成路径

默认固定生成路径：Assets/Scripts/EnsNetcode/Gen

#### 核心作用

1. 基于 EnsBehaviour 中的泛型方法，自动生成对应参数类型的实体方法
2. 自动生成 RPC 调用、序列化 / 反序列化代码，无需手动编写
4. 开发者无需修改生成代码，仅需关注业务逻辑

------

## 开发流程

### 远程函数调用

暂不支持调用静态函数，调用带泛型的函数。需要为需要远程调用的函数添加[Rpc]标记。

对于创建数量不可知的网络物体，需要创建

###  双模式联机：局域网 / 远程分房间

1. **便捷切换**：无需修改业务逻辑，仅修改连接配置即可切换模式。通信、同步、RPC、物体生成等核心逻辑完全复用
3. **分房间机制**：分房间联机时，向所有人发送消息时也只会在房间内广播。
4. **局域网房间**：**局域网模式下也需要和远程联机一样连接后加入房间**，而不能向有些框架那样局域网直接连接目标Host

###  信息校验重传

框架应用层实现三种高性能传输方式，远程调用可自由选择：

1.**不可靠传输**：不进行数据校验，传输速度最快

2.**尽力交付传输**：不进行数据校验，直接重发多次

3.**可靠传输**：不保证执行顺序，消息必达

调用远程函数时，可自由指定使用的传输模式

###  平台、协议扩展

插件本身相当于将游戏逻辑和字节流的转换，连接GamePlay和消息传输模块。因而它支持用任意通信协议，替换底层传输方式，也支持特殊平台适配（如微信小游戏等平台）。内置了TCP和UDP协议，可在EnsCorrespondent中配置。

插件本身**不包含任何异步、多线程代码**，已有的异步、多线程代码只集中在可替换的消息传输模块的TCP、UDP样例。

如果需要自定义消息传输模块，则需要将对应的工厂模式组件挂载在EnsCorrespondent下。开发参考微信小游戏平台的适配。

**由于插件内置了信息传输、校验模块，因而更推荐使用不可靠传输**，使用可靠传输时，会产生重复的消息校验，导致性能和网络不必要的消耗。

------

## FAQ

### 局域网模式下，客户端连接后未能检测到客户端加入房间

为了减少局域网和远程联机的差异，即使在局域网模式下，也需要加入房间。不仅能减少两种模式的差异，也可以让局域网内有多个房间。模块内提供了广播功能，可以进行局域网房间广播。

### 不使用消息校验，使用TCP协议，可以稳定传输吗

不可以且不推荐。实际测试中，TCP协议并不能实现完全可靠的传输，不能达到作为游戏的通信协议的要求。而且TCP会对所有信息进行校验，无法区分重要消息和不重要消息，延迟也会相应的更高。推荐使用UDP协议，对玩家位置等不重要消息不进行校验，而玩家数据等重要消息需要进行校验。

------



## 未来功能拓展

实现服务器权威的计算。现在只能使用客户端权威或是傀儡客户端来计算。后续计划借助代码生成来自动生成需要在服务器上运行的代码。

将代码生成改为织入IL指令表，降低代码侵入性并提高性能。

兼容对长信息的分片。当前遇到超出1400字节的消息，为了防止传输时发生分片，会拒绝传输。

------



## 技术说明

### 消息格式

发送的各种数据大部分都是较短的数据片段，比如一次远程函数调用、一次网络事件，且大部分无顺序要求。为了减少消息的发送次数，需要将短的数据片段拼成长数据片段。

具体格式：

1 byte	消息类型

2 byte	消息校验标识

n byte	消息体

2 byte	消息长度

消息在拼接时，会在消息间插入三个连续的0xFE，每个消息片段中，最前面的消息类型不包含0xFE，最后面的**消息长度经过特殊编码，不会包含0xFE**，从而实现了消息片段拼接后仍可被划分。这种设计，即使拼接后的数据片段在传输时被切割、首/尾部丢失，也可以划分出可用片段。中间被切割的小片段会在消息重传中再次传输，尝试避免被划分或部分丢失

### 消息重传

消息重传划分了三种消息重要性的级别：

不可靠传输：不进行校验，适用于实时性要求高且发送次数多的消息，如玩家位置同步

尽力交付传输：不进行校验，会发送多次，适用于重要且有实时性要求的消息，如玩家可大量使用的道具

可靠传输：进行校验，网络正常时绝大部分情况下可成功传输。适用于实时性要求不高且非常重要的消息，如战斗开始

### 插件功能结构

Transport：信息传输模块，被设计成了可替换的模块，从而适配更多的平台

**E**vents：对信息传输进行封装，提供基础的连接事件，如连接到服务器、客户端加入连接等

**N**et Object：网络物体管理，对每个网络物体在所有客户端中分配相同的标识，实现远程函数调用、物体生成、物体检测重建

**S**erver Room：服务器创建多个房间，将来自客户端的广播只发送至同房间的其它客户端，便于玩法上划分房间

Game Play：绑定事件、配置信息、录入网络物体，即可实现可划分房间且高适配性的游戏

### Server-Connection-Client结构

服务器本身为Server，服务器会持有多个Connection，每个对应一个客户端。Connection位于服务器端，封装了和Client的消息收发。

### 代码生成

借助Roslyn语义分析，找到所有需要进行代码生成的类。之后扫描每个函数，找到有Rpc标记的函数，记录并生成对应的代码。

### 时间同步

来自服务器的心跳检测数据包中，会包含服务器的时间。客户端收到该数据包时，可以截取出服务器时间，之后发送一个回应数据包，将服务器时间放入数据包。服务器接收到回应后，比较发送和接收数据包的时间，即为一次数据往返的时间。×0.5后即为延迟，随下一次心跳检测数据包一起发给客户端。客户端接收后记录延迟。

### 网络物体管理

对于服务器中的每一个房间，会有一个循环的物体id源。新客户端加入时会立即将该源同步至新客户端。创建物体时，服务器和同房间的客户端都会将id源进行偏移，偏移量为物体的网络行为脚本数。

对于各类管理器，推荐直接放入场景，且不重复加载

特别的，当物体id到达上限后，id不会重置为0而是100。因为可能有网络游戏管理器不会被摧毁或长期存在，为了防止id发生重复，id被重置成了100。这里的假设是管理器不会占用超过100个id，且非管理器不会长期存在导致id增量了32767个后发生重复。
