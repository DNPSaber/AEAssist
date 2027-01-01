# framework-thread-affinity Specification

## Purpose
规定全仓唯一的线程亲和契约：哪条线程拥有游戏状态、"异步续体不捕获调用方上下文"怎么被保证、跨线程回到框架线程有几条路以及各自的承诺、以及新增一处跨线程状态交接必须怎么做。目的是让"这段代码只跑在框架线程上"成为一句可以被逐条对照检查的话，而不是口头共识——因为违反它的代价不是崩溃或异常，是偶发、静默、单元测试测不出来的错误结果。

## Requirements

### Requirement: 框架线程是游戏状态的唯一所有者

宿主 SHALL 只有**一个**每帧入口：由持有 `IFramework.Update` 的那一处逐项调用全部每帧服务。Core 代码 SHALL NOT 自行订阅 `IFramework.Update`（这条由 AEAS0003 在编译期强制）。

每帧服务、模块、ACR 调度链（scheduler / plan / attempt / priority / 作者回调）SHALL 全部在框架线程上执行，且 SHALL NOT 在这一链上再开线程或投递到线程池。

`FrameworkDispatcher` SHALL 在框架线程上被显式标记（`MarkFrameworkThread()`），未标记时 `Post` / `SwitchToFrameworkThread` SHALL 同步抛异常，而不是等到某个 await 点上才异步失败。

#### Scenario: 未标记就投递

- **WHEN** 框架线程尚未被标记时调用 `FrameworkDispatcher.Post`
- **THEN** 当场抛 `InvalidOperationException`，错误信息指出标记方法未调用

#### Scenario: 唯一的每帧入口

- **WHEN** 除宿主那一处以外的任何代码写 `IFramework.Update += ...`
- **THEN** 编译失败（AEAS0003）

### Requirement: 异步续体不捕获调用方上下文

Core 与模拟器的每一处 `await` SHALL 显式 `ConfigureAwait(false)`，且这条 SHALL 由 CA2007 在**编译期**强制（严重性 Error），SHALL NOT 依赖人工检查。

Core 的公共异步出口 SHALL 返回 `ContextFreeTask` / `ContextFreeTask<T>`，SHALL NOT 返回裸 `Task` / `Task<T>`。对 `ContextFreeTask` 的 `await` 天然不捕获，所以这条保证 SHALL 落在**类型签名**上——调用方即使漏写 `ConfigureAwait(false)` 也不会被捕获，不必逐个调用点记得。

框架线程上 SHALL NOT 安装任何 ambient `SynchronizationContext`。

测试工程（`test/`）豁免 CA2007（xunit 自带的上下文是良性的）；生产工程一律受严格检查。

#### Scenario: 有人在 Core 里裸 await Task

- **WHEN** Core 代码写出不显式 `ConfigureAwait(false)` 的 `await someTask`
- **THEN** 编译失败，诊断指向 CA2007

#### Scenario: 调用方怎么写都不捕获

- **WHEN** 在框架线程上装一个"只入队、永不排空"的 `SynchronizationContext`，然后 `await` 一个返回 `ContextFreeTask` 的方法
- **THEN** 续体不被投入那个上下文

#### Scenario: 反例必须拦住整条释放链

- **WHEN** 一次 ACR 会话释放在框架线程上被同步等待（`GetAwaiter().GetResult()`），而释放链上存在在途的异步写入
- **THEN** 整个释放过程在有界时间内完成，不因为"续体在等一个永不排空、其排空线程正卡在等待里"而挂死

#### Scenario: 帧内一律取帧自带时间戳

- **WHEN** 同一帧内多处需要"现在"
- **THEN** 都取自该帧的 `Header.SampledAtMs`，不出现同一帧两个时间值（分工见 `framework-monotonic-clock`）

### Requirement: 回到框架线程只有两条已定义的路径，都不经过 Task

需要从非框架线程回到框架线程时，SHALL 且只 SHALL 使用以下两条路径之一，两条 SHALL NOT 用 `TaskCompletionSource` 实现（"TCS 会在完成线程上内联跑续体"只是默认、不是保证）。

**回调式**：`FrameworkDispatcher.Post(action)` SHALL 只入队、SHALL NOT 在调用线程上就地执行——否则"投递到框架线程"会在最需要它的场景下悄悄跑在当前线程上。

**await 式**：`FrameworkDispatcher.SwitchToFrameworkThread()` SHALL 返回自定义 awaiter 的可等待对象，其续体 SHALL 被直接投进队列、由框架线程排空时同步调用，因此"await 之后在框架线程上继续"SHALL 是机制保证。已经在该线程上时 SHALL 同步完成、零跳转。

排空投递队列时，单个回调抛异常 SHALL NOT 带走同一批里的其余回调（异常被隔离并记录）。

#### Scenario: 从别的线程投递不在调用线程上执行

- **WHEN** 一个非框架线程调用 `Post`
- **THEN** 回调不在此刻的调用线程上运行；只有在框架线程排空之后才运行

#### Scenario: 从别的线程 await 交接

- **WHEN** 一个非框架线程 `await SwitchToFrameworkThread()`
- **THEN** 续体在框架线程上继续，且这个结论在反复执行下稳定成立（不依赖续体调度器的默认行为）

#### Scenario: 已在线程上时零跳转

- **WHEN** 在框架线程上调用 `SwitchToFrameworkThread()`
- **THEN** 该等待对象在求值 `IsCompleted` 时即为已完成，不产生任何队列往返

#### Scenario: 一个回调抛异常不带走同批其余工作

- **WHEN** 排空队列时某个回调抛异常
- **THEN** 同一批里其余回调照常各被调用一次，异常被记录而不是冒泡出排空循环

### Requirement: 定时器是严格单线程的

`TimerManager.Wait` 的调用与续体登记 SHALL 分别检查框架线程，违规当场抛异常。`TimerManager`、其优先队列和等待条目只由框架线程访问，不使用锁、`Interlocked` 或 `volatile`。到期续体 SHALL 在当帧 `OnFrameworkUpdate` 内同步执行，避免阻塞后续阶段。单个等待不支持提前结束条件，需要条件判断的调用方自行注册 `IFrameworkUpdate`。仅 `Dispose` 免除线程检查，宿主须先摘除 `IFramework.Update` 订阅再释放容器。

#### Scenario: 跨线程调用 Wait

- **WHEN** 一个非框架线程调用 `TimerManager.Wait`
- **THEN** 当场抛 `InvalidOperationException`

#### Scenario: 跨线程登记续体

- **WHEN** 在框架线程上取得等待对象，却在别的线程上求值它的 awaiter 并登记续体
- **THEN** 登记这一步当场抛 `InvalidOperationException`，而不是让续体丢失（等待方永远挂起）

#### Scenario: 续体在到期那一帧内跑完

- **WHEN** 定时器到期，宿主在框架线程上调用一次到期检查
- **THEN** 该次调用返回时续体已经跑完，且运行在框架线程上

#### Scenario: deadline 从登记那一刻起算

- **WHEN** 等待时长为 N 毫秒，而经过的时间不足 N 毫秒
- **THEN** 不触发；走满 N 毫秒才触发

#### Scenario: 释放时取消未到期的等待

- **WHEN** 容器释放时堆里还有未到期的等待
- **THEN** 每个等待方都拿到取消（按 await 的常规语义抛出），不会有等待方既不完成也不失败

### Requirement: 后台工作有界退出并保留失败证据
宿主的后台工作 SHALL 在接收任务时登记归属。拥有者关闭时拒绝新任务，取消已有任务并限时等待，依赖资源须保留到工作和取消回调均已结束。

#### Scenario: 退出期间后台任务未完成
- **WHEN** 关闭服务时，后台操作或其取消回调超过等待上限
- **THEN** 调用方可以继续卸载，相关资源等操作和回调实际结束后仅释放一次，不再向已失效的会话发布结果

#### Scenario: 边界调用重复失败
- **WHEN** 同一处原生调用、IPC 或后台工作短时反复失败
- **THEN** 保留原有回退行为，按调用位置累计次数并限频记录异常类型，不将凭据、异常消息或完整路径写入采样事件，正常取消不计为失败

### Requirement: 每一处跨线程状态交接都有明确归属

跨线程访问框架状态 SHALL 明确登记归属。覆盖层位置回写与本地化重建投递回框架线程，日志接收器在任意线程可见。调试 RPC 在框架线程上读取帧、计划和调度状态，请求线程负责回复并设超时，禁止让框架线程等待发送。

#### Scenario: 同步窗口回调
- **WHEN** `WndProc` 需要立即决定是否吞掉消息
- **THEN** 保留同步返回，只使用原子可见的共享状态，不将决定投递到以后执行

#### Scenario: 命名管道消息
- **WHEN** 现有命名管道在对方的 RPC 线程回调
- **THEN** 各订阅方在访问框架状态前分别投递回框架线程

#### Scenario: 拖动覆盖层窗口

- **WHEN** 用户连续拖动覆盖层窗口
- **THEN** 覆盖层 STA 线程合并最新坐标，只保留一个待处理请求。投递到框架线程后再写 `Configuration` 并落盘

#### Scenario: 切换游戏语言

- **WHEN** Dalamud 触发语言切换
- **THEN** 在框架线程枚举外部翻译源并重建本地化字典，不与注册或注销并发。两个字典整体替换，读取方只看到完整版本

#### Scenario: 后台线程记一条日志

- **WHEN** 调试 RPC 的请求线程记一条日志
- **THEN** 它能读取框架线程一次性发布的日志接收器，日志不会因读到旧的空引用而消失

#### Scenario: 后台线程要读框架线程上的状态

- **WHEN** 一个调试请求在连接处理线程上到达，它要问到帧、plan 或调度器状态
- **THEN** 取值发生在框架线程上，而不是处理该请求的线程上

#### Scenario: 框架线程不推进时的调试请求

- **WHEN** 框架线程长时间不排空（游戏卡住），而处理线程已经把它要问的事排了进去
- **THEN** 处理线程在期限内拿到明确的失败答复，SHALL NOT 无限等待；框架线程 SHALL NOT 被等在这次回复上

### Requirement: 新增一处跨线程状态交接的做法

新增跨线程访问 SHALL 先确认调用是否只应发生在框架线程。若是，在入口检查并当场抛错。确需切换时用 `Post` 或 `SwitchToFrameworkThread`，不得用锁代替线程检查。新增的异步事件由发出方统一投递。同步钩子保留即时返回语义，只要求共享状态原子可见。每条交接 SHALL 有回归用例验证调用不会在错误线程上执行，或在越界时立即抛错。投递目标不得依赖框架线程上的 `SynchronizationContext`。

#### Scenario: 新增一处后台线程要改框架状态

- **WHEN** 一处后台完成的工作需要更新框架线程上的状态
- **THEN** 它显式投递回去，并在入口处检查框架线程；代码里不出现为跨线程而加的锁

#### Scenario: 有人提议装同步上下文来"防遗漏"

- **WHEN** 有人提议在框架线程上安装 `SynchronizationContext` 以捕获所有续体
- **THEN** 这条被拒绝，理由是它只覆盖 `await` 续体、不覆盖同步调用，且与框架线程上的同步等待相冲
