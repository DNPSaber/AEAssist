# combat-routine-encounter-timeline Specification

## Purpose

规定外部 encounter 时间轴的数据格式、宿主的加载与校验流程、按 encounter 的绑定，以及热键触发动作。

## Requirements

### Requirement: 外部时间轴数据加载
宿主 SHALL 从 `Timelines/` 加载 schema v4 外部时间轴数据。`Timelines/` SHALL 按仓库分目录（`Timelines/<repo>/`，官方仓库固定 `_baseline`，规范见 `docs/contracts/timeline-repository-v1.md`），每个仓库内支持双布局：
1. 双文件职业轴：`<repo>/jobs/{territoryId|分类}/{acrId}/*.job.json`（回退 `<repo>/jobs/default/{acrId}/`）及其 `scripts[]` 引用的相对 `.cs` 脚本，按 `encounterId` 关联**同仓库**的 `<repo>/encounters/{territoryId|分类}/*.encounter.json`（回退 `encounters/default/`），找不到再回退官方 `_baseline/` 与旧式扁平布局，并校验 `encounterHash`；
2. 独立副本轴：`<repo>/encounters/{territoryId|分类}/*.encounter.json`（回退 `encounters/default/`），除必填 `schedule` 外 MAY 可选声明 `scripts[]` 指向受控副本机制感知 `.cs` 脚本。

宿主 SHALL 只加载带合法 `timeline-repo.json` 的仓库；`_baseline` 目录名 SHALL 仅限 `official: true` 且清单 `id == "_baseline"` 的官方仓库，第三方声明该 id 或占用该目录名 SHALL 整仓拒绝。候选显示名 SHALL 在跨仓库时唯一（第三方为 `<文件名>@<仓库id>`），官方候选 SHALL 排在最前。

时间轴数据 SHALL 归主工程所有，SHALL NOT 位于 ACR 包目录内，也 SHALL NOT 随包分发。

每份文档 SHALL 在顶层声明 `schemaVersion: 4`（拒绝 v3 及更早版本）；职业对策轴 `.job.json` SHALL 仅声明轻量元数据清单（`schemaVersion`、`kind`、`id`、`title`、`territoryId`、`acrId`、`encounterId`、`encounterHash` 与非空相对 `.cs` 路径列表 `scripts[]` 等受控顶层字段，并拒绝遗留节点树字段或未知顶层字段）；`schedule` 按 `docs/contracts/fight-schedule.md` 的 schema 4 校验。宿主 SHALL 按 **场景 → `acrId` → 用户选择** 的顺序挑一份：扫场景与分类目录、只读每份 JSON 的顶层身份字段、留下 `acrId` 匹配的作为候选并按显示名排序；候选为空则本场景没有职业对策轴，候选一份则用它，候选多份则用用户在本会话里的临时选择、没有临时选择就取排在最前的那份。**文件名 SHALL NOT 参与识别**（显示名只是给用户看的标签与临时选择的键）。

若文档声明了 `scripts[]` 相对 `.cs` 路径，宿主 SHALL 在加载期校验路径位于当前时间轴目录内（拒绝 `..` 路径穿越与绝对路径），经 `TimelineScriptCompiler`、`TimelineScriptSecurityAnalyzer` 与 `TimelineScriptShapeAnalyzer` 编译（开放完整 BCL 与宿主/插件已加载程序集，允许 `unsafe`、`async`、反射、IO 等任意 C# 能力，无安全沙箱限制）并校验入口类与静态注册形状（禁用内联 Lambda 与 `Configure` 内条件/循环分支以支持静态提取），按源码/契约/Roslyn/规则与形状规则 SHA-256 哈希在 `Timelines/.cache/{hash}.dll` 与 `{hash}.meta.json`（附 `.meta.json.sha256`）缓存，并通过 `LoadFromStream` 装入可回收 `TimelineScriptLoadContext`。

宿主 SHALL 通过 `TimelineScriptPlanExtractor` 确定性提取受控计划并校验全部静态与传递（`HandlerEffects`）引用均命中当前 Rotation 声明的名单：mutation 的 key 命中 `RotationUi` 的 `Mutations`（含框架内建 `burst.*`/`interrupt.*`）、command 名（及常量参数名）命中已声明的 `Command`、热键 key 命中 `RotationUi` 的 `Hotkeys`、动作键（如确认目标）命中该 Rotation 的 `ActionCatalog`、命名事实命中 `Rotation.Facts`；标志与整数读写 SHALL 命中本脚本 `DeclareFlag`/`DeclareInt` 声明的名字。**外部数据 SHALL NOT 命名 plan**——没有 plan 名的声明名单，也不存在按名字请求 plan 的动作。未命中 SHALL 在加载期拒绝该时间轴并回退。场景变化、rotation 变化、用户临时选择变化或卸载时 SHALL 重新加载并 `Dispose()` 旧脚本上下文。

**加载失败 SHALL 留下可见的诊断**：宿主 SHALL 对非 `Loaded` 的结局记录一条含结局、诊断与文件路径的警告，并 SHALL NOT 丢弃运行时 `Publish` 的返回值。候选发现阶段对读不出身份字段的文件 MAY 静默跳过（那是每次扫目录都会发生的事，逐条告警会刷屏），但在真正加载该文件时 SHALL 给出具体诊断。

#### Scenario: 进入特定 Boss 战
- **WHEN** 玩家进入 territoryId=1122 且当前 rotation 为 `ai.bard`
- **THEN** 宿主扫描 `Timelines/1122/`，留下顶层 `acrId == "ai.bard"` 的文件作为候选

#### Scenario: 没有匹配的时间轴时回退
- **WHEN** territoryId=1122 没有对应目录且 `default/` 存在
- **THEN** 宿主在 `Timelines/default/` 下找候选

#### Scenario: 文件名与 rotation 不一致
- **WHEN** 一份 JSON 的 `acrId` 是当前 rotation，但文件名与该 rotation id 毫无关系
- **THEN** 它照常被列为候选并被加载——识别依据是 `acrId`，不是文件名

#### Scenario: 同一个场景有多份候选
- **WHEN** `Timelines/<repo>/1122/` 下有两份 `acrId` 都等于当前 rotation 的 JSON
- **THEN** 两份都是候选，宿主默认取排序最前的那份，用户可以临时换成另一份

#### Scenario: 第三方仓库引用官方副本轴
- **WHEN** `Timelines/my-repo/jobs/1122/ai.bard/m9s.job.json` 声明的 `encounterId` 只存在于 `Timelines/_baseline/encounters/1122/`
- **THEN** 同仓库找不到时回退官方 `_baseline`，职业轴正常加载

#### Scenario: 第三方仓库冒用官方目录
- **WHEN** `Timelines/_baseline/timeline-repo.json` 声明 `official: false`
- **THEN** 该仓库不被加载，宿主记一条告警，官方位置保持不可被第三方覆盖

#### Scenario: 用户的临时选择不落盘
- **WHEN** 用户选了一份候选，之后重载 rotation 或换到别的 rotation
- **THEN** 临时选择失效，回到自动取排序最前的那份

#### Scenario: 时间轴引用未声明的 mutation
- **WHEN** 职业脚本的注册链或处理函数引用 `ApplyMutation("unknown.key")` 但当前 Rotation 未声明该 mutation
- **THEN** 宿主在加载期拒绝该时间轴，记录诊断，回退到 `default/` 或没有职业对策轴

#### Scenario: 时间轴的动作或事实引用未声明
- **WHEN** 职业脚本中的 `.Confirm` 动作键或 `TryGetFact` 命名事实不在当前 Rotation 的 catalog 或 facts 声明内（含辅助处理方法内的传递引用）
- **THEN** 宿主在加载期拒绝该时间轴并记录诊断，而不是让它在运行期静默无操作

#### Scenario: 引用未声明的脚本路径穿越、形状违规或危险 API
- **WHEN** `scripts[]` 包含 `../outside.cs`，或脚本源码在 `Configure` 中使用条件分支/内联 Lambda，或使用了 `System.IO.File` / `unsafe` / `Task.Run` / `DllImport`
- **THEN** 宿主在加载期拒绝该时间轴并记录诊断，不加载不安全或违规程序集，职业循环照常运行

#### Scenario: JSON 声明不支持的 schemaVersion
- **WHEN** 外部 JSON 顶层 `schemaVersion` 为不受支持的取值
- **THEN** 宿主以非法 JSON 拒绝该时间轴，回退到 `default/` 或没有时间轴

#### Scenario: 独立副本轴只有 schedule 段
- **WHEN** 外部 `.encounter.json` 含合法 `schedule`（无 `scripts[]`）
- **THEN** 宿主加载副本 schedule 环境数据（供阶段追踪与防击退/减伤预测），职业脚本计划为空，职业循环照常运行

#### Scenario: schedule 发布给 ACR
- **WHEN** 当前生效的时间轴文档带有合法 `schedule`
- **THEN** 宿主 SHALL 把同一份不可变 `TimelineSchedule`（含阶段脚本投影出的 `BurstWindows`）暴露为 `ICombatTimeline.Current`，ACR SHALL 能读到窗口、`lengthMs`（`FightEndMs`）、目标表与 DoT 黑名单
- **AND** 换 rotation、场景或用户选择后，ACR 下一帧读到的 SHALL 是新快照；没有 `schedule` 时 `Current` SHALL 为 null

#### Scenario: 职业轴清单缺少 scripts 或包含遗留节点树字段
- **WHEN** `.job.json` 缺少非空 `scripts[]`，或包含 `root`、`variables`、`rules`、`mitigationPlan`、`burstPlan`、`jobResponse` 等遗留字段
- **THEN** 宿主在加载期拒绝该职业轴清单，回退到无职业对策轴，职业循环照常运行

#### Scenario: ACR 包里不再有时间轴数据
- **WHEN** 检查任一个 ACR 包目录
- **THEN** 其中没有 `Timelines/` 目录；时间轴数据只存在于运行根的 `Timelines/<repo>/` 下（旧安装兼容读取插件配置目录的 `Timelines/`）

#### Scenario: 时间轴想直接触发 plan
- **WHEN** 一份外部 JSON 试图声明"请求某个命名 plan"
- **THEN** 它没有可用的动作形式：加载期无法解析而被拒绝，退出机制是写一个已声明的 mutation（偏好），由 ACR 自行决定是否请求 plan

### Requirement: 时间轴热键触发动作
Contracts SHALL 提供 `HotkeyInvocationAction(string HotkeyKey)` 这一触发动作。加载期 SHALL 校验 `HotkeyKey` 命中 `RotationUi` 的 `Hotkeys` 已声明的热键 key 集合，未命中 SHALL 拒绝该时间轴并回退。执行时 SHALL 取该热键已声明的绑定，走与物理热键相同的派发路径（`BindingDispatcher`），SHALL NOT 检查热键的 `Conditions`、启用状态或 `CombatOnly`——时间轴触发视为强制执行。运行期查不到对应热键 key 时 SHALL 安全跳过该次派发，SHALL NOT 抛异常或中断本帧。

#### Scenario: 时间轴触发热键绑定
- **WHEN** 时间轴走到携带 `HotkeyInvocationAction("hotkey.potion")` 的动作节点
- **THEN** 宿主通过 `BindingDispatcher` 派发该热键的绑定（Command/Mutation/PriorityRequest），效果等同于物理热键按下

#### Scenario: 引用未声明的热键
- **WHEN** 时间轴动作引用 `"hotkey.unknown"`，但 Rotation 未声明该热键
- **THEN** 该时间轴在加载期被拒绝，回退到 `default/` 或没有时间轴

#### Scenario: 运行期热键查找缺失
- **WHEN** 时间轴的热键动作在运行期找不到对应的已声明热键 key
- **THEN** 宿主用默认绑定安全跳过该次派发，不抛空引用异常、不中断本帧

### Requirement: 时间轴动作支持批量
一个动作节点 SHALL 可携带多个 `TimelineTriggerAction`，在一次推进里按声明顺序全部入队。批量动作的典型组合包括：多个 `SettingMutationAction`（批量设置偏好与 QT）+ `HotkeyInvocationAction`（触发一个热键行为）。**按名字请求 plan 的动作不存在**：外部想影响 plan 激活，只能写偏好，由 ACR 读偏好后自行决定。

#### Scenario: 一起批量设置多个 QT 并通过脚本派发动作
- **WHEN** 同一监听链或处理回调在同一次推进中连续调用 `ApplyMutation("burst.on")`、`ApplyMutation("songs.on")` 与 `UseHotkey("hotkey.opener")`
- **THEN** 这些动作在同一次推进里全部入队，下一帧同时生效：设置写入偏好，热键按它自己的绑定派发

#### Scenario: 写偏好影响 ACR 的 plan 决策
- **WHEN** 一个动作节点只写入表示"要打恢复流程"的已声明 mutation
- **THEN** ACR 在后续决策里读到该偏好，并由自己的 resolver/生命周期逻辑决定是否请求对应 plan

### Requirement: 职业策略绑定副本机制时保留可审计身份
职业策略 SHALL 把副本机制引用（阶段标识 + 机制标识 + 可选的阶段内序号）解析为唯一的副本事件，并 SHALL 在合成证据中记录所依据的阶段、机制标识、候选事件、解析出的阶段内窗口及副本轴内容哈希。`occurrence` 是当前轴内按时间排序的候选位置，SHALL NOT 单独证明跨版本语义身份稳定。作者提供的合成证据、副本轴内容哈希或内联副本轴 SHALL 被视为派生数据并拒绝为输入。

若更新后的副本轴使引用不再解析为唯一事件（目标消失、候选多于一个、序号越界、同刻不可区分、事件归属矛盾），合成 SHALL 失败并报告可机器识别的失败分类与候选范围；SHALL NOT 按时间或次序猜测替代事件。若缺少能证明语义连续的证据，系统 SHALL 标记无法证明语义连续，不得宣称存在自动的稳定身份判定或未定义的用户确认载体。

#### Scenario: 副本轴插入事件
- **WHEN** 副本轴插入事件，已有引用仍可解析到唯一候选
- **THEN** 合成报告呈现解析出的事件、窗口与副本轴哈希，并明确该结果只证明当前轴内可解析；证据不足时标记无法证明，不静默宣称跨版本稳定

#### Scenario: 机制绑定变成多义
- **WHEN** 更新副本轴后，原策略引用可匹配多个机制事件
- **THEN** 策略合成失败并报告全部候选与失败分类，不自动选取其中一个

#### Scenario: 机制绑定目标消失或含义不明
- **WHEN** 更新副本轴后原机制标识不再存在，或只有 `occurrence` 相同而无法证明语义相同
- **THEN** 报告目标消失或无法证明语义连续，不按时间或次序猜测替代目标

#### Scenario: 合成证据不接受作者输入
- **WHEN** 作者提供的策略自带证据、副本轴内容哈希或内联副本轴
- **THEN** 合成拒绝该策略，要求这些字段由当前副本轴重新解析生成

### Requirement: 副本轴更新呈现关联职业策略的影响
执行副本轴机制审计时，报告 SHALL 基于本次提供的副本轴逐项记录机制事件、逐条引用解析结果（可解析时给出事件与时刻，不可解析时给出失败分类与说明）、无法形成阶段引用的缺口，以及可解析与不可解析的数量；审计 SHALL NOT 修改职业策略文件，也 SHALL NOT 发布新副本轴。

当本次输入只有一份副本轴时，报告 SHALL 明确它只证明“按当前轴内容可解析到该事件”，不能证明跨版本绑定稳定；输出 SHALL NOT 声称工具已自动比较更新前后的版本或已自动完成迁移。跨版本的稳定性结论 SHALL 保留为未证明，直到另有可复核的前后对照证据，并 SHALL 区分当前轴内可解析与跨版本语义未经证明的部分。

#### Scenario: 更新副本轴后审计依赖策略
- **WHEN** 用户用更新后的副本轴执行机制审计，仓库中存在引用该轴的职业策略
- **THEN** 报告逐项给出当前轴内的解析结果与未决缺口，策略文件保持不变；跨版本结论保持未证明，除非另有前后对照证据

#### Scenario: 无策略引用时审计副本轴
- **WHEN** 当前仓库没有职业策略引用该副本轴
- **THEN** 报告副本轴自身的事件、引用与缺口，并明确没有策略证据可供比较

#### Scenario: 单版本输入不能证明跨版稳定
- **WHEN** 审计只收到一份副本轴，没有更新前后的对照
- **THEN** 报告说明该结果不足以证明跨版本绑定稳定，不输出“已自动比较”或“已自动迁移”的结论

### Requirement: 机制事实只在存在可用观测来源时作为运行时事实
时间轴 SHALL 仅把宿主在当前帧实际采集并发布的事实作为可观测条件。Contracts 扩展了 `CombatEventKind`（含 `CastFinished`、`Headmarker`、`Tether`、`TetherBroken`、`MapEffect`、`DirectorUpdate`、`PlayActionTimeline`、`EventObjectState`、`EventObjectAnimation`、`NpcYell`）与 `TimelinePhaseTriggerKind`（含 `StatusChanged`、`ActorDespawn`、`Headmarker`、`Tether`、`MapEffect`、`DirectorUpdate`、`ActionTimeline`、`AbilityCast` 的 `TimelineCastStage`、`VoiceLine` 的 `YellId`）；定义了这些事件或触发器种类本身 SHALL NOT 被视为在所有运行环境中都具备对应采集源。当前帧或当前环境（如未接线的真机钩子降级期或离线仿真器）没有可用观测来源时，相关条件 SHALL 求值为 `Unknown` 或未触发，验证与能力审计 SHALL 如实报告缺少运行时采集源或未支持，不得伪装成可命中的事实条件或退化为按时间猜跳。

#### Scenario: 事实类型存在但采集源未接线
- **WHEN** 时间轴使用一个已定义、但当前帧事件源不会产生的机制事件条件
- **THEN** 验证或能力审计报告该事实缺少运行时采集源，不将其列为已支持的触发能力

#### Scenario: 历史轴使用宿主未观测信号
- **WHEN** 需求审计发现 MapEffect、TargetIcon 或 Tether 等信号，但宿主没有可靠采集源
- **THEN** 该需求保留为未支持或待证据状态，且不新增可执行的假条件

#### Scenario: 新增信号采集源未接线或降级
- **WHEN** 时间轴使用一个已定义的新增事件信号（如 `MapEffect`、`Headmarker` 或 `Tether`），但当前运行的帧事件源未启用或未采集到该信号
- **THEN** 条件求值保持 `Unknown`、阶段触发器不误触发，且能力审计或验证报告标注该信号在当前环境缺少实时采集源

#### Scenario: 运行时采集源接线后可发布结构化事件
- **WHEN** 宿主帧事件源为某个事件种类（如 `CastFinished`、`StatusApplied`/`StatusRemoved`、`Headmarker`、`Tether`、`MapEffect`、`DirectorUpdate`、`PlayActionTimeline`、`NpcYell`）接入结构化采集并在当前帧发布 `CombatEvent`
- **THEN** 仅该已接线信号作为可观测运行时事实参与帧条件与阶段转移求值，无需通过文本日志猜测代替

### Requirement: 副本轴阶段图支持扩展边界触发器、期望时长与向后兼容指纹
副本轴 `schedule.phaseGraph` 的 `TimelinePhase` SHALL 支持可选的 `ExpectedDurationMs`（JSON 字段 `expectedDurationMs`）；若声明，值 MUST 为正整数毫秒（`> 0`），非正值 SHALL 在构造或读取阶段被拒绝。阶段触发器 SHALL 支持以下声明与往返读取，且所有计数型触发器 `Occurrence` SHALL 受 `[1, 64]` 上界约束：
- `AbilityCast`（`ability-cast`）可选 `CastStage`（`Start` / `Finish`，默认 `Start`）；
- `VoiceLine`（`voice-line`）支持文本 `Text` 与正整数 `YellId`（`yellId`）至少声明其一；
- `StatusChanged`（`status-changed`）支持 `StatusId`（`> 0`）、`StatusGained`（默认 `true`）、可选 `MinStacks`（`> 0`）与实体过滤；
- `ActorDespawn`（`actor-despawn`）支持 `NameId` / `EntityDataId`（至少声明其一）与 `AllCleared`（默认 `false`）；
- `Headmarker`（`headmarker`）支持 `IconId`（`> 0`）与实体过滤；
- `Tether`（`tether`）支持 `TetherId`（`> 0`）、`Active`（默认 `true`）与实体过滤；
- `MapEffect`（`map-effect`）支持 `MapIndex`（`byte` `0..255`）与 `MapState`（`uint`）；
- `DirectorUpdate`（`director-update`）支持 `DirectorUpdateId`（`> 0`）与可选 `DirectorParam1`（`uint?`）；
- `ActionTimeline`（`action-timeline`）支持 `ActionTimelineId`（`ushort > 0`）与实体过滤。

`TimelineScheduleHash` SHALL 保持既有副本轴的指纹向后兼容：未声明 `ExpectedDurationMs`、使用默认 `CastStage.Start`、未声明 `YellId` 且未使用新增触发器种类的副本轴，其计算出的内容哈希 MUST 与变更前完全一致；显式启用新字段或新触发器种类时，哈希 MUST 随内容确定性变化。

#### Scenario: 旧版副本轴与显式默认值保持相同哈希
- **WHEN** 一份副本轴省略 `expectedDurationMs`、`stage` 与 `yellId`，另一份等价副本轴显式声明 `ability-cast` 的 `stage: "start"`
- **THEN** 两份副本轴均可正常解析，且 `TimelineScheduleHash.Of` 产出完全相同的 16 位十六进制指纹

#### Scenario: 启用新增阶段约束或触发器字段改变指纹并拒绝非法载荷
- **WHEN** 副本轴声明正数 `expectedDurationMs`、`stage: "finish"`、`yellId` 或 `status-changed` / `actor-despawn` / `headmarker` / `tether` / `map-effect` / `director-update` / `action-timeline`
- **THEN** `TimelineScheduleReader` 与 `TimelineDocumentValidator` 接受合法文档并产出区别于旧轴的确定性哈希；若关键 ID 为零、`expectedDurationMs <= 0` 或必填组合缺失，则抛 `FormatException` 拒绝加载

### Requirement: 副本轴可选受控感知脚本与独立熔断隔离
独立副本机制轴 `.encounter.json` MAY 可选声明非空相对 `.cs` 路径列表 `scripts[]`（路径安全性由 `TimelineDocumentValidator` 按当前时间轴目录约束校验，禁止 `..` 穿越、绝对路径与重复项）。副本感知脚本 SHALL 实现 `ITimelineEncounterScript`（`Configure(ITimelineEncounterPlan)`）并保持严格职业无关：`ITimelineEncounterPlan` 与 `ITimelineEncounterContext` SHALL NOT 暴露任何命令（`Command`）、设置变更（`Mutation`）、热键（`Hotkey`）、命名事实（`Fact`）或爆发控制（`Burst`）接口。

脚本通过 `DeclareVariable(name, defaultValue, params allowedValues)` 声明归属单次战斗 run 的离散有限字符串变量（`AllowedValues` 保留 `defaultValue` 首位并按声明顺序去重；`done_` 前缀保留给 `EncounterPhaseTracker` 内部已访问阶段标记，不得占用；变量、标志与整数状态总数上限为 256），并可通过 `DeclareFlag` / `DeclareInt` 声明辅助运行期状态。当 `.encounter.json` 的 `schedule.phaseGraph` 使用 `TimelinePhaseTriggerKind.Variable` 触发器时，非 `done_` 前缀的外部变量引用 SHALL 命中本副本感知脚本已声明的 `DeclareVariable` 变量名且目标值命中其 `AllowedValues`；引用未声明变量或越界值时，加载/离线校验 SHALL 拒绝并报告 `L2-UNDECLARED-ENCOUNTER-VARIABLE` 或 `L2-INVALID-ENCOUNTER-VARIABLE-VALUE`。

运行时宿主 SHALL 在独立于职业脚本宿主（`TimelineScriptHost`）的 `EncounterSensorHost` 中托管副本感知脚本并配置独立异常（初始化 1 次 / 回调连续 3 次）与耗时（连续 5 帧 `> 1.0ms`）熔断器。`EncounterSensorHost` 跳闸时 SHALL 仅停用副本感知脚本回调执行（已声明变量停止由脚本更新）；`TimelineSchedule`、`EncounterPhaseTracker` 以及当前生效的职业对策轴脚本（`TimelineScriptHost`）SHALL 继续正常执行。

#### Scenario: 副本轴可选受控感知脚本驱动变量阶段转移
- **WHEN** `.encounter.json` 声明 `scripts[]` 指向合法 `ITimelineEncounterScript`，脚本通过 `DeclareVariable("pattern", "unknown", "in", "out")` 声明离散变量并在监听链中经 `.SetVariable` 或 `.Observe` 写入 `"in"`，且 `schedule.phaseGraph` 存在匹配 `Variable("pattern", "in")` 的转移边
- **THEN** 宿主以 `TimelineScriptKind.Encounter` 编译并提取 `TimelineCompiledEncounterPlan`，帧内由 `EncounterSensorHost` 更新变量后驱动 `EncounterPhaseTracker` 触发对应阶段转移

#### Scenario: 阶段图 Variable 触发器引用未声明变量或越界值
- **WHEN** `schedule.phaseGraph` 中的 `TimelinePhaseTriggerKind.Variable` 引用了副本感知脚本未声明的变量名，或目标值不在该变量 `AllowedValues` 内
- **THEN** 校验/加载阶段拒绝该配置并报告 `L2-UNDECLARED-ENCOUNTER-VARIABLE` 或 `L2-INVALID-ENCOUNTER-VARIABLE-VALUE`

#### Scenario: EncounterSensorHost 熔断不影响副本轴与职业对策脚本
- **WHEN** 已加载的副本感知脚本因回调连续异常或连续超帧预算导致 `EncounterSensorHost` 熔断跳闸
- **THEN** 宿主记录告警并仅停用副本感知脚本回调，`TimelineSchedule`、`EncounterPhaseTracker` 与 `TimelineScriptHost` 中的职业对策脚本继续正常运行

#### Scenario: 副本感知脚本缺少合法入口类或存在编译错误
- **WHEN** 副本感知脚本未声明合法的公共 `ITimelineEncounterScript` 入口类或存在编译错误
- **THEN** 契约编译期或 `TimelineScriptSecurityAnalyzer` 拒绝加载该脚本，副本机制轴其余部分与职业循环不受影响
