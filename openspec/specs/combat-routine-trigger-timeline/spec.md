# combat-routine-trigger-timeline Specification

## Purpose

规定阶段感知职业对策脚本（`ITimelineJobScript`）、确定性静态分析与计划提取（`TimelineScriptPlanExtractor`）、每帧重入的监听调度推进，以及归当次战斗 run 所有的运行期标志与整数状态。

## Requirements

### Requirement: 职业对策轴采用轻量清单与受控阶段脚本
职业对策轴 SHALL 以轻量元数据清单（仅声明 `schemaVersion`、`kind`、`id`、`title`、`territoryId`、`acrId`、`encounterId`、`encounterHash` 与非空相对 `.cs` 路径列表 `scripts[]` 等受控顶层字段）关联受控 C# 脚本，并由宿主在可回收隔离上下文中经 `ITimelineJobScript` 装载。脚本 SHALL 仅在 `Configure(ITimelineJobPlan)` 中使用以 `plan` 为根的平坦配置语句声明阶段（`Phases`）、运行期标志/整数（`DeclareFlag`/`DeclareInt`）、阶段爆发窗（`AllowBurstWindow`/`HoldBurstWindow`）与终端动作完整的监听链（`OnMechanic`/`OnPhaseEnter`/`AtPhaseTime`/`OnStatusApplied`/`OnBossCast`/`OnCombatEvent`/`OnPhaseFrame`）。

`.Run` 与 `.Poll` 传入的回调（`TimelineActionCallback` / `TimelinePollingCallback`）SHALL 仅引用当前编译程序集内的方法组，禁止内联 Lambda 或匿名方法；所有注册与上下文标识符（阶段、事件、命令、参数、设置变更、热键、确认动作键、命名事实、标志与整数名）SHALL 为编译期非空常量字符串。外部 JSON 包含遗留行为树字段、未知顶层字段或违反静态形状/安全规则的脚本时 SHALL 在加载期整份拒绝。

#### Scenario: 未知顶层字段或遗留节点树
- **WHEN** 外部职业 JSON 包含 `root`、`variables`、`rules`、`mitigationPlan`、`burstPlan`、`schedule` 或未在顶层白名单内的字段
- **THEN** 文档校验在加载期失败，回退到无职业对策轴，职业循环照常运行

#### Scenario: 脚本形状违规拒绝加载
- **WHEN** `Configure(ITimelineJobPlan)` 包含条件分支、循环、未终止的监听链、内联 Lambda 或非常量字符串标识符
- **THEN** 编译期静态分析报错并拒绝加载该脚本，不生成或污染运行时计划

#### Scenario: 热缓存命中保持静态元数据一致
- **WHEN** 同一份合法脚本在冷编译落盘后再次从内容哈希缓存加载
- **THEN** 提取得到的注册源码范围与处理函数副作用元数据与冷编译结果完全一致

### Requirement: 职业脚本动作与白名单静态校验
职业脚本触发的动作 SHALL 仅为命名命令（`UseCommand` / `InvokeCommand`，支持无参、单参数与多命名参数，且支持紧随 `UseCommand` 后的 `.Confirm(actionKey, timeoutMs, phaseBound)`）、设置变更（`ApplyMutation`）、热键（`UseHotkey` / `InvokeHotkey`）、爆发控制（`HoldBurst` / `ReleaseBurst`）、宿主选敌与背对控制（`SuspendAutoTarget` / `ResumeAutoTarget` / `SetTargetSelectorPriority` / `RequestTarget` / `FaceAway` / `StopFaceAway`）以及受控运行期标志/整数写入（`SetFlag` / `SetInt`）。NamedCommand SHALL 通过当前 rotation 会话的统一 named-flow dispatcher；`FrameworkHostCommands` 注册的宿主命令（如 `host.sprint`、`host.potion`、`host.face.away`）经同一派发路径由宿主直接消费，参数规格随能力清单进入加载期与 L3 校验；其中 `host.face.away` 只写朝向不提交动作，不得使用 `.Confirm`。宿主背对 SHALL 同时提供 `IFaceAwayControl` 直接接口与 `AEAssist4.TriggerFaceAway` / `AEAssist4.EndFaceAway` IPC 端点；换轴、重载时间轴、调试跳转或团灭时 SHALL 结束已有背对租约。手动背对租约 SHALL NOT 抑制面向目标的动作提交；需要保持背对时，调用方应避免同时提交面向目标的动作或另行约束动作。HotkeyInvocation SHALL 通过当前 rotation 会话的统一 `BindingDispatcher` 强制派发且不检查热键自身的 enabled/Conditions，运行期查不到对应 hotkey key 时 SHALL 安全跳过而不抛异常。

从脚本注册及处理函数传递提取的全部静态引用（命令与常量参数名、设置变更键、热键键、命名事实名）SHALL 在加载期对照当前 rotation 声明的白名单校验，标志与整数读写 SHALL 对照本脚本 `DeclareFlag`/`DeclareInt` 校验；未命中 SHALL 在加载期拒绝该脚本，SHALL NOT 让 rotation 候选加载失败。

#### Scenario: 脚本引用未声明的变更键或命名事实
- **WHEN** 职业脚本的注册链或处理函数辅助方法中引用了 rotation 未声明的 `mutationKey` 或 `fact`
- **THEN** 静态提取或加载校验在加载期拒绝该策略并记诊断，而不是运行期静默无操作

#### Scenario: 脚本触发热键忽略热键自身启停条件
- **WHEN** 监听链或处理函数触发已声明的 `hotkeyKey`
- **THEN** 宿主经 `BindingDispatcher` 派发该热键绑定，不检查其自身 Conditions 或 enabled 状态

### Requirement: 职业脚本运行期标志与整数由本 run 拥有
通过 `DeclareFlag` 与 `DeclareInt` 声明、并在回调内通过 `ITimelineJobContext` 的 `GetFlag`/`SetFlag`/`GetInt`/`SetInt` 读写的运行期状态 SHALL 归属当次战斗 run，并在计划发布与 run 复位时回到声明默认值；只读帧查询扩展 `TimelineFrameQuery` SHALL 仅读取当前 `CombatFrame` 而不缓存跨帧状态。

#### Scenario: 战斗复位恢复声明默认值
- **WHEN** 宿主离开战斗上下文或切换运行时会话
- **THEN** 全部由 `DeclareFlag`/`DeclareInt` 声明的状态回到声明默认值

### Requirement: 发布时间点原子，失败保留上一份
计划提取与绑定 SHALL 在加载期一次性完成全部脚本配置干跑、阶段声明校验、`OnMechanic`（按 `eventId`、`(phaseId, eventId)` 或 `(phaseId, actionId, occurrence)`）解析、阶段爆发窗向参考战斗时间的投影以及静态标志/整数声明校验；**全部通过之后**才替换当前生效计划与爆发时段。任一阶段存在错误诊断时 SHALL 保持上一份发布与状态不变，调用方据此把"当前职业对策轴"退回空。

#### Scenario: 坏发布之后
- **WHEN** 一份结构非法的发布（如包含未声明阶段或无法解析的 `OnMechanic`）被拒绝
- **THEN** 运行时继续按上一份有效计划运行

#### Scenario: 陈旧发布
- **WHEN** publication 的 owner session key 与当前包会话不一致
- **THEN** 发布被拒绝并返回 `StaleOwner` 且不改变任何状态

### Requirement: Pause 与 stop 不重放
pause SHALL 抑制推进与派发，期间错过的 edge/event 与监听窗口不得在恢复后重放；恢复后仅按当前推进窗继续。

#### Scenario: Pause 中事件出现
- **WHEN** 暂停期间当前帧的事件批里出现匹配的事件
- **THEN** 不创建激活，恢复后也不重放

### Requirement: run 生命周期由战斗上下文界定
run SHALL 在"战斗相关"（`InCombat` 为真，或倒计时进行中）时激活一次；在离开战斗上下文、换运行时会话或重新发布时复位，下一次进入战斗上下文重新启动并复位全部声明标志与整数。两个事实都读不到时 SHALL 按"不相关"处理。

#### Scenario: 同一场战斗里不重跑已触发监听
- **WHEN** 当前阶段监听或单次时间点已触发，战斗仍在同一阶段继续
- **THEN** 不在同一阶段内重复触发同一监听

#### Scenario: 下一场重新开始
- **WHEN** 离开战斗后再次进入战斗
- **THEN** 计划复位重新推进，标志与整数回到声明默认值

### Requirement: 阶段状态机与受控 C# 脚本边界
当 `schedule.phaseGraph` 存在时，`EncounterPhaseTracker` SHALL 随每帧同步推进阶段状态机，在同优先级下按声明顺序竞争转移边（FirstWins），并在同步点窗口内校准阶段时钟；`ITimelineJobContext.PhaseState` 读取 `TimelinePhaseState`。状态机 SHALL 支持按当前帧已发布的 `CombatEvent` 批与实体快照求值阶段转移与校准点，包括：`AbilityCast` 的开始（`CastStarted` / 实体正在读条）与完成（`CastFinished`）时机、`VoiceLine` 的 `YellId`（`NpcYell`）匹配、`StatusChanged`（`StatusApplied` / `StatusRemoved` 与可选最低层数 `AuxiliaryValue`）、`ActorDespawn`（单个退场或 `AllCleared` 全部清除）、`Headmarker`、`Tether`（`Tether` / `TetherBroken`）、`MapEffect`、`DirectorUpdate` 与 `ActionTimeline`（`PlayActionTimeline`）。对全部计数型触发器，`Occurrence` SHALL 在当前阶段内每帧至多观测累加一次，离开或重入阶段时清零；稳态推进 SHALL 保持零托管分配。若阶段声明了 `ExpectedDurationMs` 且当前阶段已流逝时间超过该预期时长，状态机与验证/复盘诊断 SHALL 如实记录滞留或超时迹象，同时保持仅由真实转移边驱动阶段切换。

当文档声明了 `scripts[]` 时，宿主 SHALL 经完整 `MetadataReference`、`TimelineScriptEntryAnalyzer`（入口发现，无 API/语言沙箱限制）与 `TimelineScriptShapeAnalyzer` 在加载期编译并校验 `.cs` 脚本，将其装入可回收 `TimelineScriptLoadContext`；每次回调包裹异常计数（初始化 1 次或运行期连续 3 次异常跳闸）与单帧耗时检查（连续 5 帧 > 1.0ms 跳闸），熔断后仅停用脚本执行，声明式副本时间轴与 ACR 照常运行；所有脚本输出经 `ITimelineJobContext` 缓冲并在宿主按白名单校验后派发。

#### Scenario: 读条完成触发器区分开始与完成时机
- **WHEN** 阶段转移边使用 `AbilityCast` 且 `CastStage == TimelineCastStage.Finish`
- **THEN** 实体仅开始读条（`CastStarted`）时不触发该转移边，直到当前帧收到对应的 `CastFinished` 事件后才触发

#### Scenario: 计数型新触发器在阶段内按次计数并在切段后清零
- **WHEN** 阶段转移边使用 `Headmarker`、`MapEffect` 或 `StatusChanged` 且 `Occurrence == 2`，并在进入阶段后依次出现第 1 次与第 2 次匹配事件
- **THEN** 第 1 次出现时不转移，第 2 次出现时触发转移；进入新阶段或离开战斗复位后计数清零

#### Scenario: 阶段超过 ExpectedDurationMs 时记录诊断而不强行跳转
- **WHEN** 当前阶段声明了 `ExpectedDurationMs` 且滞留时间超过该值，但尚未满足任何转移边条件
- **THEN** 状态机不凭空强行切到下一阶段，并可在诊断或复盘中报告阶段超出预期时长

#### Scenario: 脚本异常触发熔断而不拖垮声明式时间轴
- **WHEN** 已加载的职业 C# 脚本在回调中连续 3 帧抛出异常
- **THEN** 宿主记录告警并跳闸停用脚本执行，声明式副本时间轴与 ACR 循环继续正常执行

### Requirement: 副本感知脚本编译提取与帧内求值顺序
当 `.encounter.json` 声明 `scripts[]` 时，编译器与静态分析器 SHALL 按 `TimelineScriptKind.Encounter` 模式执行：`TimelineScriptCompiler.ComputeSourceHash` 仅在 `Encounter` 模式下追加 `"kind:encounter"` 区分缓存哈希（保持既有 `Job` 源码哈希与 `.meta.json` 不变）；`TimelineScriptEntryAnalyzer`（`"entry-v1"`）校验至少存在一个带公共无参构造函数的公共非抽象非泛型类实现 `ITimelineEncounterScript`；`TimelineScriptShapeAnalyzer`（`shape-v2`）校验 `Configure(ITimelineEncounterPlan)` 平坦流式形状（`TLSC001`）、每条监听链以 `.SetVariable` 或 `.Observe` 收尾（`TLSC002`）、`.Observe` 仅接受同程序集内方法组（`TLSC003`），以及阶段、`DeclareVariable`（含 `defaultValue` 与全部 `allowedValues`）、`DeclareFlag`/`DeclareInt`、`.SetVariable` 与 `ITimelineEncounterContext` 读写标识均为编译期非空常量字符串（`TLSC004`）。

`TimelineEncounterPlanExtractor` SHALL 干跑 `Configure` 并校验 `TLEN001`–`TLEN008`：
- `TLEN001`：脚本非 `TimelineScriptKind.Encounter`、无实例或 `Configure` 抛出异常；
- `TLEN002` / `TLEN003`：`Phases(...)` 缺失/为空或含空白/重复阶段 ID；
- `TLEN004`：阶段 ID 与配套 `schedule.phaseGraph` 不兼容（无 `phaseGraph` 时仅允许 `*`/`global`，有 `phaseGraph` 时须为 `*` 或存在于 `phaseGraph.Phases`）；
- `TLEN005`：监听 `phaseId` 未在 `Phases(...)` 声明（除非已声明 `*`）、缺失终端动作或触发参数非法（如 `StatusId == 0`、`MinStacks < 1`、`MinRemainingMs < 0`、`CastActionId == 0`、`Occurrence < 0`）；
- `TLEN006`：状态声明非法（空名称、占用 `EncounterPhaseTracker` 保留前缀 `done_`、跨变量/标志/整数重名、`defaultValue` 或 `allowedValues` 含空白项、或总状态数 `> 256`）；
- `TLEN007`：直连 `.SetVariable` 或回调传递 `HandlerEffects` 读写未声明的变量、标志或整数；
- `TLEN008`：直连 `.SetVariable` 或回调传递 `HandlerEffects.VariablesWritten` 写入的值超出对应变量已声明的 `AllowedValues` 离散值域。

在运行时每战斗帧中，宿主 SHALL 按以下帧内顺序推进：先由 `EncounterSensorHost` 基于当前帧 `CombatFrame` 与上一刻阶段快照求值副本感知脚本并产出变量表，随后将变量表（与 `EncounterPhaseTracker` 自动维护的 `done_<phaseId>` 合并，外部显式变量优先）传入 `EncounterPhaseTracker.Tick` 求值 `TimelinePhaseTriggerKind.Variable` 等转移边，最后再由 `TimelineInterpreter` 与 `TimelineScriptHost` 基于更新后的 `TimelinePhaseState` 推进职业对策监听与回调。

#### Scenario: 副本感知脚本违反 TLEN 规则或占用保留前缀
- **WHEN** 副本感知脚本声明以 `done_` 开头的变量、总状态数超过 256、或通过 `.SetVariable` / `.Observe` 辅助方法写入未声明变量或超出 `AllowedValues` 的值
- **THEN** `TimelineEncounterPlanExtractor` 产出对应 `TLEN006` / `TLEN007` / `TLEN008` 错误并拒绝生成 `TimelineCompiledEncounterPlan`

#### Scenario: 帧内副本感知变量先于阶段状态机求值
- **WHEN** 同一战斗帧内副本感知脚本响应当前帧事件或读条并把已声明变量更新为目标值
- **THEN** `EncounterSensorHost` 在该帧 `EncounterPhaseTracker.Tick` 之前执行，使依赖 `TimelinePhaseTriggerKind.Variable` 的阶段转移在当帧立即生效而不滞后一帧

### Requirement: 职业策略意图与来源证据可区分
职业策略中每个针对机制的响应意图 SHALL 可追溯到需求来源、适用职业/场景、依赖的可观测事实、期望行为及证据置信状态；报告 SHALL 标明该意图属于已核实、类别级推断还是逐条复核。历史轴中的旧时间、动作、触发 ID 或阶段归属 SHALL NOT 自动成为现行策略事实。历史轴的需求分类 MAY 先采用已有聚合数据，但无法关联到具体旧轴节点的意图 SHALL 明确标为类别级推断；不得把聚合统计伪装为逐条机制佐证。来源信息缺失或证据相互冲突时，工具 SHALL 将该项标记为待验证，不得以推测值静默生成可发布策略。

#### Scenario: 旧轴动作没有可验证事实依据
- **WHEN** 从历史轴提取出的响应动作无法映射到当前职业能力或其前置事实无证据支持
- **THEN** 需求审计将其标记为待验证或不可支持，策略生成不把它写成确定动作

#### Scenario: 多个来源对响应窗口有冲突
- **WHEN** 历史轴与战斗日志或当前机制文档对同一响应窗口给出冲突证据
- **THEN** 工具保留各来源及冲突状态，要求人工裁决后才允许发布策略

#### Scenario: 类别级聚合被写成逐条佐证
- **WHEN** 某条需求依据只有聚合计数或类型统计，无法关联到具体旧轴节点
- **THEN** 报告把该意图标为类别级推断并说明未做逐条复核，不据此生成确定动作

### Requirement: 策略运行状态区分触发、提交、确认与未知
策略执行 SHALL 区分监听条件成立、命令尝试提交、执行被确认和结果不可判定。`Confirm(actionKey, timeoutMs, phaseBound)` SHALL 只能紧跟在 `UseCommand` 之后调用，由静态接口契约（`ITimelineCommandConfirmBuilder`）保证无法脱离命令独立存在。只有可关联至当前策略运行与同一动作尝试的确认才能满足确认条件；旧尝试、迟到确认或不同运行代次的确认 SHALL NOT 推进当前策略。若宿主不能观察到动作因果或最终效果，包括执行历史窗口已被截断、覆盖等待起点的情况，状态 SHALL 保持未知，不得将时间经过或命令提交等同于成功。

#### Scenario: 确认属于当前动作尝试
- **WHEN** 当前运行中的 `UseCommand(...).Confirm(...)` 产生可关联的提交和确认记录
- **THEN** 仅该动作尝试进入已确认状态，不再重复等待或误报超时

#### Scenario: 迟到确认来自已结束运行
- **WHEN** 新运行已经开始后收到旧运行中动作尝试的确认
- **THEN** 新运行状态不改变，诊断可识别该确认属于陈旧尝试

#### Scenario: 确认节点无法归属到具体尝试
- **WHEN** 职业脚本尝试在未调用 `UseCommand` 的监听链上使用 `Confirm` 或传入空 `actionKey`
- **THEN** 编译期类型约束或静态分析拒绝该脚本，而不是让确认在运行期永远无法满足

#### Scenario: 确认窗口被历史截断
- **WHEN** 命令已提交，但执行历史窗口的截断已覆盖本次等待的起点，无法证明是否存在对应确认
- **THEN** 该等待报告为无法判定（未知），既不折算为已确认，也不当作普通未确认

#### Scenario: 命令提交但执行结果不可观测
- **WHEN** 命令已提交但宿主没有能关联该尝试的确认事实
- **THEN** 策略将结果保持为未确认或未知，不推断动作成功

### Requirement: 策略分支终止与运行复位语义明确
阶段监听、持续轮询（`Poll`）以及与 `UseCommand` 或 `HoldBurst` 绑定的超时与阶段绑定窗口 SHALL 表达何时因超时、阶段代次改变或运行结束而终止；终止 SHALL 阻止尚未派发的后续动作，并释放其 burst hold。可证明的阶段边界 SHALL 按阶段代次（`TransitionCount`）变化判定，退出原因 SHALL 能与超时区分；因阶段边界退出 SHALL 与超时分别计数（`PhaseBoundScopeExits`）。声明 `phaseBound: true` 的 `Confirm` 或 `HoldBurst` SHALL 只在配套副本轴存在 `phaseGraph` 时可发布；已知配套副本轴没有 `phaseGraph` 时，声明 `phaseBound: true` SHALL 被拒绝。

手动暂停期间不得补发错过的事件或监听窗口。战斗上下文结束、死亡/复活、场景切换、策略重载或所属 ACR 会话变化对策略状态的影响 SHALL 由显式生命周期策略定义；未声明为可延续的运行期状态 SHALL 在所属运行复位时清除，旧运行的等待与确认不得泄漏到新运行。

#### Scenario: 作用域超时
- **WHEN** 带有超时时间的等待或 `HoldBurst` 达到声明超时时间仍未完成
- **THEN** 该等待进入超时终态，释放关联的爆发暂缓并提供可诊断原因

#### Scenario: 阶段切换使绑定失效
- **WHEN** 带有 `phaseBound: true` 的确认、轮询或 `HoldBurst` 所处阶段结束或当前阶段身份切换
- **THEN** 该绑定按定义取消并释放爆发暂缓，不沿用旧阶段的剩余计时，退出原因记为阶段边界而不是超时

#### Scenario: 阶段绑定缺少阶段图
- **WHEN** 职业脚本声明 `phaseBound: true`，但配套副本轴没有 `phaseGraph`
- **THEN** 计划提取或加载期拒绝该脚本，而不是让阶段边界在运行期永远无法成立

#### Scenario: 新战斗运行隔离旧等待
- **WHEN** 运行生命周期事件要求复位并启动新的策略运行
- **THEN** 新运行不继承旧运行的轮询状态、标志/整数、爆发暂缓或待确认动作

### Requirement: 策略验收按证据层级报告覆盖与边界
策略发布或评估 SHALL 分开报告结构/契约校验、阶段与机制绑定、历史日志回放、策略分支覆盖（含派发、确认、超时、阶段换段、抑制帧与运行复位）及真实游戏观测证据；每一层 SHALL 记录来源、覆盖范围与局限。离线通过 SHALL NOT 被表述为真实游戏有效。未覆盖的取消、超时、缺失事实和运行复位分支 SHALL 显示为未验收。缺乏真实游戏证据时，策略 SHALL 保持明确的试点或待验证状态。

#### Scenario: 离线回放通过但没有实战证据
- **WHEN** 策略通过静态校验和历史日志回放，但没有真实游戏观测记录
- **THEN** 报告展示离线通过与实战未验证，策略状态不得标记为实战验收

#### Scenario: 重要取消分支未覆盖
- **WHEN** 策略存在阶段切换、超时或事实不可用分支，但测试集未覆盖该路径
- **THEN** 评估报告列出未覆盖路径，不能仅凭成功路径通过宣称策略已完整验收

#### Scenario: 无法判定的确认不折算为成功
- **WHEN** 仿真中的确认窗口被历史截断或其余证据不足，结果无法判定
- **THEN** 评估报告把该结果展示为未知并单独计数，既不计为已确认，也不当作已证明的失败

### Requirement: 选敌前策略与旧职业监听分时生效
宿主 SHALL 只允许显式静态声明、仅依赖当前阶段、时间、槽位和感知对象的目标偏好、自动选敌抑制或预站位偏好在选敌前生效。不得提前执行旧职业回调、命令或依赖选后目标及职业事实的工作。策略不得越过用户手锁或禁打条件。

#### Scenario: 本次感知出现优先目标
- **WHEN** 当前感知首次出现满足已声明早期策略的可攻击对象，且未手锁或禁打
- **THEN** 本次选敌即可考虑该对象，职业脚本的原有回调不因策略提前而多执行一次

#### Scenario: 旧监听申请切换目标
- **WHEN** 原有职业回调在本次选敌后才发出目标请求
- **THEN** 在有效期内从下一次可用选敌开始考虑，不在同帧重新运行选敌或职业决策

#### Scenario: 早期声明依赖职业事实
- **WHEN** 作者把读取本次选后事实、执行命令或任意代码的指令声明为早期策略
- **THEN** 装载时拒绝该非法声明并报告原因，不通过提前运行职业回调来获取输入

#### Scenario: 切阶段与零偏移监听同帧
- **WHEN** 旧阶段有目标覆写与租约，新阶段在进入时立即声明新的策略和请求
- **THEN** 先撤销旧阶段作用域，只派发一次新阶段工作，不将新请求一同取消

#### Scenario: 一个旧回调同时读事实并发命令
- **WHEN** 选敌前目标为 A，选敌后为 B，旧回调读取上次已发布事实并对当前目标发出命令
- **THEN** 整个回调仍在原时点至多执行一次，命令只可冻结 B；若机制导致本次暂停，则不提前排入针对 A 或 B 的命令
