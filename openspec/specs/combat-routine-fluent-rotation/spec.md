# combat-routine-fluent-rotation Specification

## Purpose


规定契约侧那套流式 rotation API，以及它的组合方式、校验边界与作者可见的术语。读者应能据此判断一条 rotation 按什么次序被组合出来、在哪一刻被一次性校验、以及作者看到的那些名字各自指什么。
## Requirements

### Requirement: rotation 的各项能力用流式按需组合

契约 SHALL 提供一个封闭的流式 `Rotation`，它的创建不带参数并返回一个 builder；resolver、界面、静态或动态 Plan、Plan 绑定、命令、生命周期、事件与释放 SHALL 都是可选的链式操作；将来加一个可选操作 SHALL NOT 要求已有的 ACR 状态类去实现新的接口成员。**生命周期 SHALL 拆成三个按时机分开的链式操作 `OnEnter` / `OnExit` / `OnUpdate`，各自最多设置一次、互不牵连**：只声明其中一个 SHALL 合法，且每个时机对应一个独立的宿主回调注册单元。Enter/Exit 收不收帧的通知委托，Update 收带帧的委托——同一个委托同时服务多个时机（或要求作者按事件种类分支）的形状 SHALL NOT 出现。resolver SHALL 经 `Rotation.Resolver(ResolverLane lane, ResolverCallback handler)` 注册，不需要手写字符串键；同一 lane 内的声明序就是调用序（没有显式数字优先级）。这套 API SHALL NOT 接受 resolver key 参数、也不接受单独的声明列表、单串 switch 回调或数字优先级字段。handler 是具名方法时，宿主 SHALL 从该委托的 `Method.Name` 自动派生每个 resolver 的诊断名（例如 `"GcdBurst"`）；是 lambda 时 SHALL 退回成带 lane 前缀的序号（例如 `"Gcd:#3"`）。命令 SHALL 经 `Rotation.Command(NamedCommandCallback handler)` 注册，不需要手写名字参数；宿主 SHALL 用同一套办法自动派生诊断名。每个 `PlanDefinition` SHALL 自带一个 `PlanStepCallback`。这套 API SHALL 足够可组合，使一个诗人 rotation 能声明单目标与 AoE、DoT、歌曲、量谱消耗、爆发、药水、utility、起手序列、恢复、QT 与热键，而不需要拿宿主服务、不需要另一套提交回调、也不需要按能力分好的字符串 switch 派发器。时间轴行为 SHALL NOT 是 `Rotation` 的链式能力：时间轴由 ACR 目录下的 JSON 声明（见 `combat-routine-encounter-timeline`），不内嵌在 rotation 里。

#### Scenario: 最小 rotation
- **WHEN** 一个包返回 `Rotation.Create().Resolver(ResolverLane.Gcd, filler)`，不链任何可选操作
- **THEN** 宿主只加载那一个 resolver，给它自动派生的诊断名，不注册任何可选回调

#### Scenario: resolver 的诊断名取自方法名
- **WHEN** 某个 resolver 以 `rotation.Resolver(ResolverLane.Gcd, GcdBurst)` 注册
- **THEN** 宿主从 handler 的 `Method.Name` 派生出带 lane 前缀的诊断名（例如 `"Gcd:GcdBurst"`）

#### Scenario: lambda resolver 取序号兜底名
- **WHEN** 某个 resolver 以 `rotation.Resolver(ResolverLane.Gcd, (_, _) => ResolverResult.NoDecision)` 注册
- **THEN** 宿主派生出诊断名 `"Gcd:#0"`，因为 lambda 的编译器生成名不是人可读的

#### Scenario: 三个生命周期时机各自可选且互不牵连
- **WHEN** ACR 只链 `OnUpdate(...)`，完全不声明 `OnEnter` / `OnExit`
- **THEN** 冻结与加载都通过，宿主只为 Update 注册回调单元；反过来只声明 `OnExit` 也合法

#### Scenario: 同一时机声明两次
- **WHEN** ACR 对同一个时机链两次（例如两次 `OnExit(...)`）
- **THEN** 第二次声明当场抛，不等到冻结

### Requirement: 流式声明只冻结一次

宿主 SHALL 在候选准备阶段深拷贝、冻结并校验返回的 `Rotation`。冻结 SHALL 递归把 action catalog、resolver 声明（含自动派生的键、lane 与绑定的 handler，并保持声明序）、Plan 与步骤声明、控件选项、有序歌曲表与自定义起手表、热键、命名事实声明，以及每一层嵌套集合，都拷成契约侧的不可变值。出现下列任一情形时，冻结 SHALL 拒绝整个候选：任一 resolver 的 handler 为 null；冻结之后再发生改动；同一个单能力被发布两次；同一个 handler 委托在同一 lane 里注册了两次；跨引用无效（binding→plan、hotkey→binding/command/优先级请求模板）；保留了 package 自己的可变集合；或者回调与声明对不上。命名事实的名字 SHALL 非空白，且在同一个 rotation 内唯一。

时间轴 action 目标的引用 SHALL NOT 在冻结期校验（冻结只看 rotation 自己声明的名字集合）；那层交叉校验发生在时间轴从磁盘加载时。

#### Scenario: 重复声明同一个能力
- **WHEN** 一个包把同一个单能力链了两次
- **THEN** 候选准备失败，且发生在快照被替换之前

#### Scenario: 同一 lane 里同一个 handler 注册两次
- **WHEN** 一个包用同一个 handler 调了两次 `rotation.Resolver(ResolverLane.Gcd, GcdBurst)`
- **THEN** 冻结抛 `InvalidOperationException`，候选回滚

#### Scenario: 作者在返回之后改动源列表
- **WHEN** 包在返回 Rotation 之后改动自己的歌序表或自定义起手表
- **THEN** 已冻结的候选保持不变，且不暴露任何对包内列表的引用

### Requirement: 作者 API 用按用途命名的术语

包 ABI SHALL 用 rotation UI、UI control、setting、settings snapshot、action catalog、sequence、request 与 binding 这些术语来描述运行期的作者控件与值。它 SHALL NOT 暴露宿主侧的包会话 key（`PackageSessionKey`）、Core 的运行时类型、renderer 对象、宿主服务、可变队列或槽位类型，也 SHALL NOT 暴露任意 ImGui 回调。

#### Scenario: 回调读一个设置
- **WHEN** resolver 读一个运行期开关或有序歌曲设置
- **THEN** 它经带类型的读取扩展方法读到不可变强类型值，例如 `context.ReadBool("...")` 或 `context.ReadStringList("...")`

### Requirement: 外部时间轴加载与 rotation 声明名单交叉校验

外部时间轴的 action 目标与 condition 引用 SHALL 在加载期对照当前 rotation 的声明名单校验（加载期指：从官方内容包 `Packs/_official/timeline/` 的索引 `pack.json` 中取出属于当前 rotation 的 `jobAxis` 条目及未被其覆盖的独立 `encounterAxis` 条目，经包内路径解析并核对哈希之后）：`NamedCommandInvocationAction` 的目标 SHALL 命中已声明的 Command；`SettingMutationAction` 的目标 SHALL 命中已声明的 `NamedSettingMutation`；`TimelineVariableMutationAction` 的目标 SHALL 命中同一次 publication 声明的 timeline 变量；`HotkeyInvocationAction` 的目标 SHALL 命中 `RotationUi.Hotkeys` 的 key 集合；`TimelineActionCondition` 的目标 SHALL 命中当前 rotation 的 action catalog 键（含 `not`/`all`/`any` 的整棵条件树）；`TimelineFactCondition` 的目标 SHALL 命中当前 rotation 用 `Rotation.Facts` 声明的命名事实名。任一未命中 SHALL 使该次加载以 `InvalidReference` 失败，且不发布该时间轴。

`TimelineInterpreter.Publish(TimelinePublication, PackageSessionKey)` SHALL 校验 publication 的归属会话键与传入的当前包会话键一致，不一致 SHALL 以"归属已过期"拒绝（`TimelineRejectionReason.StaleOwner`）。时间轴里的 `HotkeyInvocationAction` SHALL 在该帧的求值里被取走，并由 `IBindingDispatcher` 当场派发——**不经过该热键自身的条件与开关**，与物理热键按同一个口径派发；同一帧里的 `SettingMutationAction` SHALL 经控件会话的 `ApplyMutation` 应用。宿主 SHALL NOT 为时间轴触发保留独立的待派发队列，也 SHALL NOT 把它顺延到下一帧。

#### Scenario: 求值时取出 HotkeyInvocation action
- **WHEN** 该帧的时间轴求值给出了 `HotkeyInvocationAction("hotkey.potion")`
- **THEN** 宿主在同一帧经 `IBindingDispatcher` 派发该热键，不等到下一个 Update

#### Scenario: 引用了未声明的热键键
- **WHEN** 时间轴里的 `HotkeyInvocationAction` 指向的键不在 `RotationUi.Hotkeys` 里
- **THEN** 这次派发被丢弃并记一条 Warning（带 `hotkeyKey` 与原因），循环继续，不静默吞掉
