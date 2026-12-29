# 外部时间轴格式与受控阶段脚本（schemaVersion 4）

外部时间轴（副本轴 + 职业对策轴）归宿主管理，只从官方内容包 `Packs/_official/`（`duties/<dutyKey>/timeline/`）读取：`TimelineSessionCoordinator.EffectiveTimelinesDirectory` 指向 `RuntimePathLayout.OfficialPackDirectory`（开发 `Output/<Config>/Packs/_official/`，生产 `<installDir>/Packs/_official/` 或数据根 `Packs/_official/`），`EffectiveBundledTimelinesDirectory` 恒 `null`（旧 `OfficialTimelineDirectory` 已移除）。旧 `Timelines/` 根（`_baseline` 与第三方仓库）、`timeline-repo.json` 安装语义与 `ResolveTimelinesDirectory` 已退役；无用户/第三方仓库扫描、无旧根回退（历史契约见 [contracts/timeline-repository-v1.md](contracts/timeline-repository-v1.md)）。作者编辑/部署用 Studio 与 Pack v2 内容包布局（`--packs-dir <packsDir> --pack-id <id>`，默认用户包 `local`，`_official` 只读），见 [content-packs.md](content-packs.md)。

结构与字段由共享校验器 `TimelineDocumentValidator`（`src/AEAssist4.CombatRoutine.Contracts/Timeline/TimelineDocumentValidator.cs`）定义，副本轴 `schedule` 解析器为 `TimelineScheduleReader`，受控脚本编译与静态计划提取归 `AEAssist4.Scripting`，宿主运行时由 `EncounterTimelineLoader`、`TimelineSessionCoordinator`、`EncounterSensorHost`、`TimelineScriptHost`、`TimelineInterpreter` 与 `EncounterPhaseTracker` 驱动，行为契约见 `openspec/specs/combat-routine-trigger-timeline/spec.md` 与 `combat-routine-encounter-timeline/spec.md`。

文档为统一 schema 4（直切版本，拒绝 v3 及更早版本），分为纯副本轴（`.encounter.json`）与绑定它的受控 C# 职业对策轴（`.job.json` + `.cs` 脚本）。

## 目录与选中

- 包层：唯一运行时时间轴来源为官方内容包 `data/packs/_official/duties/<dutyKey>/timeline/`（运行时 `Packs/_official/duties/<dutyKey>/timeline/`）；第三方/用户时间轴仓库已退役，不再有 `<repo>/` 与 `@<仓库id>` 候选。
- 副本轴：`{PacksRoot}/_official/duties/<dutyKey>/timeline/encounter.json`，由索引 `encounterAxis` 条目登记（`root=bundle`、`path=duties/<dutyKey>/timeline/encounter.json`，`_official` 中 `id == dutyKey`）。
- 职业对策轴：`{PacksRoot}/_official/duties/<dutyKey>/timeline/jobs/<acrId>/<dutyKey>.job.json`，按 `encounterId` 经 `TryResolveEncounterAxis` 引用**同包**的 `encounter.json`，并校验 `encounterHash`（16 位小写 SHA-256）；平铺阶段脚本位于 `duties/<dutyKey>/timeline/jobs/<acrId>/P*.cs` 并折叠在 `jobAxis.files[{path,sha256,phaseIds}]` 中（不再有独立 `jobScript` 角色）。
- 归属由顶层 `acrId` 决定，不依赖文件名；候选来自官方包：`jobAxis` 条目（按 `acrId`/`territoryId` 过滤，候选名 = `<dutyKey>.job.json` 文件 stem）与未被职业轴覆盖的独立 `encounterAxis` 条目（encounter-only，按 `territoryId`，候选名 = `encounterId ?? dutyKey`）；标题取自文件，兼容内部来源标识 `_baseline`。同场景多份候选在面板下拉临时选择（不落盘）。
- 加载仅发生在换 rotation、换场景或用户切换候选时。副本轴 `schedule`（含脚本投影出的 `ProjectedBurstWindows`）发布为 `ICombatTimeline.Current`，阶段状态机快照发布为 `ICombatTimeline.PhaseState`，ACR 下一帧读取生效。
- 内容包索引与解析（Pack v2，三层惰性加载、无旧根回退）：官方 `data/packs/_official/pack.json`（L0，26,781 B）+ `index/`（293 份 L1/L2 索引文件）承载 **870** 条只读逻辑条目（9 角色，全部 `root=bundle`、`path=global|duties/...`，折叠 1,576 份职业脚本）。`EncounterTimelineLoader` 只从官方包按需加载命中的 L1/L2 分片列候选并经 `TryResolveEncounterAxis`/`TryResolveJobScriptByRelativePath` 校验路径与哈希；保留候选 `Name`/`Title`/`TitleI18n`/`TerritoryId`/内部 `RepositoryId=_baseline`；`NotFound` 原因含 `not-found`、`pack-entry-invalid:*`、`ambiguous-sources`、`overworld-legacy-only`；缓存写用户 `Packs/.cache`。`DutyFlow*`/`EncounterHost` 的消费点、三层解析与边界见 [content-packs.md](content-packs.md)；`global/overworld/` 不入索引（`NotFound("overworld-legacy-only")`），激活未验证。

## 顶层字段

### 纯副本轴（`.encounter.json`，`kind: "encounter"`）

| 字段 | 必填 | 说明 |
|---|---|---|
| `schemaVersion` | 是 | 必须为 `4` |
| `kind` | 否 | `"encounter"` |
| `schedule` | 是 | 副本环境轴（含可选 `phaseGraph`、`events` 与 `earlyPolicies`），格式见 [contracts/fight-schedule.md](contracts/fight-schedule.md) |
| `scripts` | 否 | 可选非空相对路径 `.cs` 副本感知脚本数组（须位于时间轴目录内，禁止 `..` 穿越与重复） |
| `id` / `title` / `territoryId` / `contentId` / `encounter` / `zone` / `patch` / `layout` / `evidence` / `unresolved` | 否 | 副本元数据与区号匹配字段 |

### 职业对策轴清单（`.job.json`，`kind: "job"`）

| 字段 | 必填 | 说明 |
|---|---|---|
| `schemaVersion` | 是 | 必须为 `4` |
| `kind` | 否 | `"job"` |
| `acrId` | 是 | 适用 rotation id（如 `"ai.bard"`） |
| `encounterId` | 是 | 关联的副本轴 `id` |
| `encounterHash` | 是 | 关联副本轴 `schedule` 的 16 位小写十六进制 SHA-256 指纹 |
| `scripts` | 是 | 非空相对路径 `.cs` 脚本数组（须位于时间轴目录内，禁止 `..` 穿越） |
| `id` / `title` / `territoryId` / `evidence` / `unresolved` | 否 | 文档元数据与可选正整数 `territoryId` |

> **说明**：旧式 JSON 行为树（`root` / `variables` / `rules` / `mitigationPlan` / `burstPlan`）与自由脚本接口已移除，出现未知顶层字段将在加载期被拒绝。

### 早期静态阶段策略（`schedule.earlyPolicies`）

副本轴 `schedule.earlyPolicies[]` 为可选静态声明（`TimelineEarlyPolicyDeclaration`）：仅在选敌前按阶段、阶段时间窗、队内槽位与感知对象，产出目标偏好、暂缓自动选敌与可撤销预站位；**仅声明、不含任何脚本回调**。JSON 语法、允许的输入/输出、上限与完整拒绝原因见 [contracts/fight-schedule.md](contracts/fight-schedule.md#earlypolicies)。要点：

- 宿主在装载期（`TimelineInterpreter.Publish`）静态校验；非法声明只停用该策略并记 `TimelineEarlyPolicyDiagnostic`（`EarlyPolicyDiagnostics`），不拒绝整份时间轴，旧 `.cs` 监听与旧调度保持原样。运行期应用/撤销异常会停用该策略（`RuntimeFailure`）并撤销其输出，回退旧调度。
- 旧 `.cs` 监听仍在选后时点派发；早期策略不产生动作、命令、热键或设置写入，也不执行任意运行期回调。
- `earlyPolicies` 不参与 `TimelineScheduleHash`：新增或修改它不改变副本轴指纹与 `.job.json` 的 `encounterHash`。

### 可选预报伴随文件（`forecast.json` / `<slug>.forecast.json` v1）

副本轴可带同目录伴随文件：包内为 `duties/<dutyKey>/timeline/forecast.json`（与 `encounter.json` 同目录），外部独立 `<slug>.encounter.json` 为 `<slug>.forecast.json`。它仅为只读预报注解，不携带脚本/回调，不是时间轴候选，不参与 `TimelineScheduleHash`（不改变 `.job.json` 的 `encounterHash`）；缺失按旧轴运行。完整 schema、字段约束与 L1 错误码见 [contracts/fight-schedule.md](contracts/fight-schedule.md) 的「可选预报伴随文件」；内容包 `role=forecast` 条目/伴随注解/实际 `TimelineScheduleHash` 的三方绑定由 `validate --level=all --pack data/packs/_official` 校验，当前基线无真实 `forecast.json`（索引 `forecast=0`，仅合成夹具验证）。

- **Schema v1**：顶层仅 `schemaVersion: 1`、`dutyKey`、`encounterId`、`encounterHash`、`coverage[]`、`windows[]` 与可选 `strategyId`；未知顶层/嵌套字段、未知版本、类型/范围/重复 ID 错误均拒绝整份。`coverage`/`windows` 的 `Ms` 字段相对所在阶段入口、左闭右开；`slots` 为 `MT`/`ST`/`H1`/`H2`/`D1`–`D4` 或 `"*"`。
- **窗口类型**：`move`（`deadlineMs`、`distanceYalms`、`continuous`）、`disengage`（`minRangeYalms`、`maxRangeYalms`、`targetKey`）、`station`（`anchorKey`）；`coverage` 的 `kind` 同三类，声明计划需求已标注但**不代表几何安全**。
- **绑定与隔离**：`dutyKey`/`encounterId`/`encounterHash` 须匹配所选副本轴，`phaseId` 须存在于 `phaseGraph`；解析/读取/哈希/阶段失配或歧义 → 整份隔离（`Annotation = null`，记录来源与原因，宿主 Warning），v4 轴、脚本与旧调度/现场提示照常加载；`strategyId` 不匹配为不适用（非错误、非隔离）。运行时尚未传入所选 `strategyId`（带该字段的注解暂不适用，未验证）；`targetKey`/`anchorKey` 的宿主映射亦未接线，解析不到的 `disengage`/`station` 窗口不产生证据（未验证）。时间轴仓库清单的 `role=forecast` 候选未接入；内容包索引的 `role=forecast` 条目由 `--pack` 校验（见 [content-packs.md](content-packs.md)）。
- **L1**：`TimelineL1Validator` 自动发现同目录伴随文件，读取失败 `L1-FORECAST-READ`，解析/绑定错误为 `L1-FORECAST-*`（如 `-SCHEMA`、`-UNKNOWN-FIELD`、`-INVALID-SLOT`、`-DUPLICATE-ID`、`-HASH-MISMATCH`、`-UNKNOWN-PHASE`），`L1-FORECAST-STRATEGY-MISMATCH` 为 Warning；缺失伴随不产生 finding。
- **投影与读取**：`EncounterForecastRuntime` 在 `PublishObservation` 后按标量缓存键投影 `EncounterForecastView`/`ActionConstraintView` 并注入 `DecisionView.Forecast`/`Constraints`；支持按对象/代次/来源查询，未知不得当允许。31→30s 等移动预算边界在 `NextWakeAtMs` 唤醒重算（无新事件也重算）；换轴/团灭/run 变化/时钟回退清缓存。投影只读，不提交动作或减伤；`Damage` 归属仅只读信息，`Knockback` 才映射为 `Move`。预报窗口与 `MovementPlan` 等只表示**未来停步意图**/计划需求，不是当前运动约束，也不授权提交；当前可站/可读条另由 B08 当前运动约束（`WorldHints.MaxStationaryMs`/旧保守 `MaxCastTimeMs`、实测移动、800ms 起步锁存与提交门）裁决。

## 受控阶段脚本契约（`ITimelineJobScript`）

每个 `.job.json` 的 `scripts[]` 须声明至少一个带公共无参构造函数的公共非抽象非泛型类实现 `ITimelineJobScript`：

```csharp
public interface ITimelineJobScript
{
    void Configure(ITimelineJobPlan plan);
}
```

### `ITimelineJobPlan` 声明原语

- `Phases(params string[] phaseIds)`：声明本脚本覆盖的阶段 ID（无阶段图副本可使用 `"*"` 或 `"global"`）。
- `DeclareFlag(string name, bool defaultValue = false)` / `DeclareInt(string name, long defaultValue = 0)`：声明归属单次战斗 run 的强类型运行期状态（`ResetRun` 复位回默认值）。
- `AllowBurstWindow(string phaseId, long startMs, long endMs)` / `HoldBurstWindow(string phaseId, long startMs, long endMs)`：声明阶段本地坐标系的爆发允许/禁止时段 `[startMs, endMs)`；提取器同时按 `phaseGraph` 期望时长将其投影到参考战斗时间轴（`ProjectedBurstWindows`）。
- 监听注册链（返回 `ITimelineWatchBuilder`）：
  - `OnMechanic(eventId, anchor, leadMs, windowMs)` / `OnMechanic(phaseId, eventId, ...)` / `OnMechanic(phaseId, actionId, occurrence, ...)`：按副本事件语义解析机制时间窗 `[triggerOffsetMs, triggerOffsetMs + windowMs)`，半开区间、不迟到补放。
  - `OnPhaseEnter(phaseId)`：每次进入目标阶段（含进战斗初始阶段与重入阶段）触发一次。
  - `AtPhaseTime(phaseId, offsetMs, windowMs)`：阶段流逝时间进入 `[offsetMs, offsetMs + windowMs)` 触发。
  - `OnStatusApplied(phaseId, statusId, scope, minStacks, minRemainingMs)`：按 `TimelineStatusScope`（`Player` / `CurrentTarget` / `Boss` / `AnyParty`）进行 `false -> true` 上升沿监听。
  - `OnBossCast(phaseId, actionId, stage, occurrence)`：监听 Boss 开始/完成读条（`occurrence = 0` 每次触发，`>= 1` 按阶段内第 N 次触发）。
  - `OnCombatEvent(phaseId, kind, actionId, actorDataId, occurrence)`：监听实时战斗事件。
  - `OnPhaseFrame(phaseId)`：在目标阶段活跃期间每战斗帧执行。

### `ITimelineWatchBuilder` 终端动作

每条监听链可可选附加 `.Note(text)`，并以以下 7 种终端动作之一收尾：
- `UseCommand(commandName)` / `UseCommand(commandName, argName, value)` / `UseCommand(commandName, params (Name, Value)[])`：可紧跟 `.Confirm(actionKey, timeoutMs, phaseBound)` 追踪同一 `AttemptId` 的执行确认、超时（`UnconfirmedCommands`）、历史截断（`UndecidableConfirmations`）与阶段边界退出（`PhaseBoundScopeExits`）。窗口型监听（`OnMechanic` / `AtPhaseTime`）的命名命令被拒（冷却/资源/目标未就绪等）时在触发窗口内继续重试直至受理或窗口结束，`.RetryUntilWindowEnd()` 可显式声明同一语义（基线脚本统一显式写出）；被拒时按监听下标撤销本次刚挂上的 `.Confirm` 槽位（`job.confirm` 记 `cancelled` / `dispatch_rejected`），同帧同名命令互不误删，受理后重新挂确认。被 `mit.*` 命令监听接管的机制事件由脚本负责，宿主自动减伤不再重复响应同一机制：接管按机制事件粒度判定，脚本只写自保减伤时该事件的团伤通道同样归脚本，不再由自动减伤补其它技能。
- `ApplyMutation(mutationKey)`：触发已声明的设置变更（含框架全局 `burst.on` / `burst.off`）。
- `UseHotkey(hotkeyKey)`：强制触发已声明热键（不检查热键自身条件与开关）。
- `HoldBurst(maxDurationMs = 60_000, phaseBound = false)` / `ReleaseBurst()`：开启有限期爆发暂缓（绑定阶段边界或最大时长上限）或提前释放。
- `Run(TimelineActionCallback)`：绑定一次性方法组回调 `(in CombatFrame frame, ITimelineJobContext context)`。
- `Poll(TimelinePollingCallback)`：绑定持续轮询方法组回调，直至返回 `true`、窗口过期或退出阶段。

### 宿主共通命令（`FrameworkHostCommands`）

`UseCommand` / `InvokeCommand` 可直接调用 `FrameworkHostCommands` 中的宿主命令，无需 ACR 声明，自动进入能力清单、API 文档与 L3 参数校验：

- `host.face.away`（`FrameworkHostCommands.FaceAway`）：在持续时间内每帧把本地玩家转向触发时锁定的当前目标的反方向，只写朝向、不提交动作。参数 `durationMs`（`FrameworkHostCommands.FaceAwayDurationArgument`，传 `TimelineValue.FromDurationMs(...)`）缺省 `2000`、上限 `30000` 毫秒，`0` 立即停止；重叠触发只延长、不缩短。到期、脱战、死亡、循环停用或停止、换轴、重载时间轴、调试跳转或团灭时自动结束。该命令不产生动作尝试，不要接 `.Confirm(...)`。
- 直接接口：时间轴脚本回调可调用 `ITimelineJobContext.FaceAway(durationMs)` / `StopFaceAway()`；ACR 包可经宿主服务取得 `IFaceAwayControl` 直接调用；外部插件可使用 IPC 端点 `AEAssist4.TriggerFaceAway`（秒）与 `AEAssist4.EndFaceAway`。
- 手动背对租约只写朝向，不抑制面向目标的动作提交，也不修改游戏自身的「使用技能时自动面向目标」设置；租约期间若同时提交会面向目标的技能，发包瞬间可能被游戏转向目标。需要保持背对时，时间轴应避免同时提交面向目标的动作，或先用现有停手/暂停机制约束动作。

```csharp
plan.OnBossCast("p1", 12345, TimelineCastStage.Start, occurrence: 1)
    .Note("背对")
    .UseCommand(
        FrameworkHostCommands.FaceAway,
        FrameworkHostCommands.FaceAwayDurationArgument,
        TimelineValue.FromDurationMs(3000));
```

### `ITimelineJobContext` 与 `TimelineFrameQuery`

- 回调上下文提供只读帧辅助（`PhaseState`、`Schedule`、`CombatElapsedMs`、`TryGetFact`）与受控读写接口（`GetFlag`/`SetFlag`、`GetInt`/`SetInt`、`InvokeCommand` 3 重载、`ApplyMutation`、`InvokeHotkey`、`HoldBurst`/`ReleaseBurst`、限流 `LogInfo`/`LogWarning`）。
- `TimelineFrameQuery` 提供零分配只读扩展：`HasPlayerStatus`、`HasPartyStatus`、`HasBossStatus`、`HasTargetableEnemy`、`CountInjuredParty`。
- `frame.GetDistantCastRemainingMs(casterDataId, actionId, minDistanceYalms)` 返回唯一匹配施法者的剩余读条毫秒数。玩家到施法者中心的三维距离减去施法者判定圈半径须达到指定距离。允许不可选中的施法者。读条不匹配、距离不足、来源不唯一或数据缺失时返回 `null`。

## 可选副本感知脚本契约（`ITimelineEncounterScript`）

`.encounter.json` 可选通过 `scripts[]` 声明至少一个带公共无参构造函数的公共非抽象非泛型类实现 `ITimelineEncounterScript`（仅编译于 `TimelineScriptKind.Encounter` 模式，仅暴露副本感知契约）：

```csharp
public interface ITimelineEncounterScript
{
    void Configure(ITimelineEncounterPlan plan);
}
```

### `ITimelineEncounterPlan`、`ITimelineEncounterSensorBuilder` 与 `ITimelineEncounterContext`

- **状态与阶段声明**：`Phases(params string[] phaseIds)`、`DeclareVariable(string name, string defaultValue, params string[] allowedValues)`（`AllowedValues` 自动包含 `defaultValue` 并保序去重；`done_` 前缀保留给 `EncounterPhaseTracker`，禁止占用；`Variables + Flags + Ints <= 256`）、`DeclareFlag(string name, bool defaultValue = false)`、`DeclareInt(string name, long defaultValue = 0)`。
- **感知监听链**：`OnPhaseEnter`、`OnBossCast`、`OnStatusApplied`、`OnCombatEvent`、`OnPhaseFrame` 返回 `ITimelineEncounterSensorBuilder`；可附加 `.Note(text)`，并以 `.SetVariable(variableName, value)` 或 `.Observe(TimelineEncounterSensorCallback)` 两种终端动作之一收尾。
- **运行时上下文（`ITimelineEncounterContext`）**：仅暴露只读 `PhaseState`、`Schedule`、`CombatElapsedMs`，受控状态读写 `GetVariable`/`SetVariable`、`GetFlag`/`SetFlag`、`GetInt`/`SetInt`，以及限流日志 `LogInfo`/`LogWarning`。

### 编译、静态提取（`TLEN001`–`TLEN008`）与独立熔断器

- `TimelineScriptCompiler` 在 `TimelineScriptKind.Encounter` 模式下对源码哈希追加 `"kind:encounter"`（不影响 `Job` 缓存哈希），经 `TimelineScriptEntryAnalyzer`（`entry-v1` 入口发现）与 `TimelineScriptShapeAnalyzer`（`shape-v2`，`TLSC001`–`TLSC004`）校验，并由 `TimelineEncounterPlanExtractor` 干跑 `Configure` 校验 `TLEN001`–`TLEN008`：
  - `TLEN001`–`TLEN005`：脚本种类/实例/`Configure` 异常、`Phases` 非空唯一且与 `schedule.phaseGraph` 兼容、监听阶段与触发参数合法（`StatusId > 0`、`MinStacks >= 1`、`MinRemainingMs >= 0`、`CastActionId > 0`、`Occurrence >= 0`）。
  - `TLEN006`–`TLEN008`：状态名非空/不重名/禁用 `done_` 前缀/总数 `<= 256`、直连 `.SetVariable` 与传递 `HandlerEffects` 均仅读写已声明状态、且写入变量值必须属于声明时的 `AllowedValues`。
- **帧内顺序与熔断隔离**：每帧由 `EncounterSensorHost` 先于 `EncounterPhaseTracker.Tick` 求值并产出离散变量，使 `TimelinePhaseTriggerKind.Variable` 在当帧生效；`EncounterSensorHost` 独立持有异常（1 次初始化 / 连续 3 次回调）与耗时（连续 5 帧 `> 1.0ms`）熔断器，跳闸后仅停用副本感知脚本，副本 `TimelineSchedule`、`EncounterPhaseTracker` 与 `TimelineScriptHost` 职业对策脚本照常运行。

## 编译权限、静态形状规则与熔断器

- **编译权限与入口发现（`TimelineScriptEntryAnalyzer`，`entry-v1`）**：开放完整 BCL（`TRUSTED_PLATFORM_ASSEMBLIES`）、契约程序集及当前进程已加载的宿主/插件/游戏程序集，允许 `unsafe`/指针/`async`/反射/IO/网络/线程/互操作等任意 C# 能力，无编译期 API 拦截或语言改写；仅要求至少存在一个带公共无参构造函数的公共非抽象非泛型入口类实现目标脚本接口（`TLSC007`–`TLSC008`）。
- **形状分析（`TimelineScriptShapeAnalyzer`，`shape-v2`）**：
  - `TLSC001`：`Configure(ITimelineJobPlan)` 仅允许 `const` 局部变量与以 `plan` 为根的平坦链式配置语句，禁止分支、循环、`try`、Lambda 等控制流。
  - `TLSC002`：所有监听链必须以合法终端动作收尾。
  - `TLSC003`：`.Run(...)` 与 `.Poll(...)` 只接受本编译程序集内的方法组，拒绝 Lambda、匿名方法与显式委托构造。
  - `TLSC004`：所有注册及上下文标识符（含命令参数名）必须为编译期非空常量字符串。
- **计划提取与白名单校验（`TimelineScriptPlanExtractor` + `EncounterTimelineLoader`）**：
  - 干跑 `Configure` 配对源码范围与传递副作用，校验 `Phases`、`OnMechanic` 解析、`DeclareFlag`/`DeclareInt` 唯一性与 `phaseBound: true` 阶段图存在性（`TLPL001`–`TLPL014`）。
  - 缓存按内容 SHA-256 原子落盘为 `{hash}.dll` / `{hash}.pdb` / `{hash}.meta.json` 及各自 `.sha256` 校验文件。
  - 加载期对照 rotation 白名单校验监听链直连与处理函数传递提取的全部命令（含 `CommandSpec` 参数校验）、设置变更、热键、确认动作键与命名事实，任一未命中即返回 `EncounterTimelineLoadOutcome.InvalidReference`。
- **阶段图自动已访问追踪（`EncounterPhaseTracker`）**：每次进入阶段自动置位内部 `done_<phaseId> = true`（脱战复位），外部显式传入同名变量优先，使无序轮盘阶段池收敛无需手写样板规则。
- **运行时熔断器（`TimelineScriptHost`）**：1 次初始化异常、连续 3 次回调异常或连续 5 帧总耗时 `> 1.0ms` 自动跳闸停用脚本，副本时间轴与 ACR 照常执行。

## 容量上限与生命周期

- 上限（`TimelineLimits`）：单份计划监听项 `<= 1024`、动作派发槽位 `<= 1024`、Flags/Ints 总数 `<= 256`、同时在途确认槽位 `<= 64`。
- 仅在战斗中或倒计时期间启动；装载、脱战、换场景或换运行时会话时全部单次访问状态、Flags/Ints、爆发暂缓、在途确认与本轮 `Rotation.Facts` 自动复位。暂停期间不推进，恢复后不补放错过的窗口或事件。

## 离线五级校验工具

```powershell
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --encounter <fight.encounter.json> --job <fight.job.json>

# 内容包逻辑索引（只读；L1–L3 微索引/forecast + encounter L1–L2 + jobAxis L1，不编译 1,576 份职业脚本）
dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official
```

`--pack` 与 `--encounter/--job/--file` 互斥；`--json <report>` 写 `ValidationReport`。完整 L1–L5（含 job L2/L3 脚本能力与 L4/L5）仍用逐轴命令（路径为 `data/packs/_official/duties/<dutyKey>/timeline/{encounter.json,jobs/<acrId>/<dutyKey>.job.json}`）；宿主侧索引完整性用 `DutyDataGen validate-pack --pack data/packs/_official`。四个时间轴技能的 `SKILL.md` 已同步只读 `--pack` 入口与 Pack v2 路径（`index` 为仓库专用工具，standalone 技能包只带 Validator）。详见 [content-packs.md](content-packs.md)。
