# Boss 时间轴文件契约（schema 4）

`test/AEAssist4.Simulation/Schedules/*.json` 描述实战标定的 Boss 时间轴数据：战斗总长、不可攻击/机制窗口、目标生命周期、DoT 黑名单、可选阶段图与站位轨迹、标定证据及未确认项。运行时战斗世界按 `FightSchedule` 执行，JSON 文件是其持久化输入格式，采用严格解析与全量校验。

## 类型与文件

| 路径 | 类型 | 职责 |
|---|---|---|
| `src/AEAssist4.CombatRoutine.Contracts/Timeline/TimelineSchedule.cs` | `TimelineSchedule` | 纯值时间轴：总长、全局窗口、DoT 黑名单、目标表、爆发时段与可选 `ResponsePayload` / `EarlyPolicies` |
| `src/AEAssist4.CombatRoutine.Contracts/Timeline/TimelineScheduleReader.cs` | `TimelineScheduleReader` | 解析 `schedule` 段（Core、Simulation 与离线校验器共用） |
| `src/AEAssist4.CombatRoutine.Contracts/Timeline/TimelineResponsePayload.cs` | `TimelineResponsePayload` | 职业无关原始应对轴载荷（`RawJson` / `ScheduleHash` / `Origin`） |
| `src/AEAssist4.CombatRoutine.Contracts/Timeline/TimelineResponseWindows.cs` | `TimelineResponseWindows` | 核对副本轴哈希、提取通用 `burstWindows` 并挂载 `ResponsePayload`（`SchemaVersion = 1`） |
| `src/AEAssist4.CombatRoutine.Contracts/Timeline/TimelineScheduleHash.cs` | `TimelineScheduleHash` | 计算副本轴内容指纹（16 位小写十六进制 SHA-256 前缀） |
| `src/AEAssist4.CombatRoutine.Contracts/Timeline/CombatTimeline.cs` | `CombatTimeline` | 通用时间轴查询面（`CombatTimeline.FromSchedule`）；ACR 可直接继承扩展或通过 `AcrTimelineView`（`AEAssist4.ACR.Common`）复用只读查询 |
| `src/AEAssist4.CombatRoutine.Contracts/Timeline/ICombatTimeline.cs` | `ICombatTimeline` | ACR 只读门面：`TimelineSchedule? Current` 与 `TimelinePhaseState PhaseState` |
| `src/AEAssist4.CombatRoutine.Contracts/CombatFrame/Events.cs` | `CombatEventKind` / `CombatEvent` | 战斗事件种类（含 `CastFinished`、`Headmarker`、`Tether`、`TetherBroken`、`MapEffect`、`DirectorUpdate`、`PlayActionTimeline`、`EventObjectState`、`EventObjectAnimation`、`NpcYell`）与可选 `AuxiliaryValue` |
| `src/AEAssist4.CombatRoutine.Contracts/Timeline/TimelinePhaseGraph.cs` | `TimelinePhaseGraph` | 阶段图模型：`TimelinePhase`（含可选 `ExpectedDurationMs`）、`TimelinePhaseScript`、`TimelinePhaseTrigger`（含 `TimelineCastStage` 与扩展触发器）、`TimelinePhaseTransition`、`TimelinePhaseSyncPoint` |
| `src/AEAssist4.CombatRoutine.Contracts/Timeline/TimelineEarlyPolicy.cs` | `TimelineEarlyPolicy*` | 早期静态阶段策略：`TimelineEarlyPolicyInputKind` / `EffectKind` / `TargetPreference`、`Condition` / `Effect` / `Declaration`、`RejectionReason` / `Diagnostic` |
| `src/AEAssist4.CombatRoutine.Contracts/Timeline/ForecastAnnotation.cs` | `ForecastAnnotation*` / `EncounterForecastAnnotation` / `EncounterForecastDocument` | 可选 `<slug>.forecast.json` v1 预报伴随文件的解析、绑定与内容修订 |
| `src/AEAssist4/Modules/CombatRoutine/Timeline/EncounterTimelineLoader.cs` | `EncounterTimelineLoader` | 宿主侧加载副本轴并经 `TimelineResponseWindows.Bind` 绑定应对轴 |
| `src/AEAssist4/Modules/CombatRoutine/Timeline/EncounterForecastLoader.cs`、`EncounterForecastProjector.cs`、`EncounterForecastSourceCollector.cs`、`EncounterForecastRuntime.cs` | `EncounterForecastLoader` / `EncounterForecastProjector` / `EncounterForecastSourceCollector` / `EncounterForecastRuntime` | 预报伴随发现/整份隔离、来源收集、只读投影与标量缓存运行时 |
| `src/AEAssist4/Modules/CombatRoutine/Timeline/EncounterSensorHost.cs` | `EncounterSensorHost` | 宿主侧独立托管可选副本感知脚本（`ITimelineEncounterScript`）并执行独立熔断隔离 |
| `src/AEAssist4/Modules/CombatRoutine/Timeline/CombatTimelineService.cs` | `CombatTimelineService` | Core 内当前快照的唯一写入面 |
| `src/AEAssist4/Modules/CombatRoutine/Timeline/CombatTimelineProvider.cs` | `CombatTimelineProvider` | 向 ACR 暴露 `ICombatTimeline` |
| `acr/src/AEAssist4.ACR.Common/AcrTimelineView.cs` | `AcrTimelineView` | ACR 共享只读时间轴视图：封装 `ICombatTimeline` 与 `CombatTimeline.FromSchedule`，按引用对比零分配刷新 |
| `test/AEAssist4.Simulation/Schedules/FightScheduleFile.cs` | `FightScheduleFile` | 解析整份文档（含 `layout`、`phaseGraph`、`evidence`、`unresolved`）并构建 `FightSchedule` |
| `test/AEAssist4.Simulation/FightSchedule.cs` | `FightSchedule` | 模拟世界窗口表与 `Timeline` 本体 |
| `test/AEAssist4.Simulation/FightSchedules.cs` | `FightSchedules` | 注册表：`LoadDirectory` / `Register` / `Resolve` / `TryGetFile` |
| `acr/tools/AEAssist4.Timeline.Validator/Program.cs` | `Program` | 离线校验 `--file` / `--dir`、生成/同步 `.encounter.json`/`.job.json` 与 `verify-acr`，退出码 0/1/2 |

顶层 `evidence` 与 `unresolved` 复用 `test/AEAssist4.Simulation/Profiles/` 下的 `MechanicsEvidence` 与 `MechanicsUnresolved`。

## 顶层与 `schedule` 字段

| 字段 | 类型 | 约束 |
|---|---|---|
| `id` | string | 必填，kebab-case `[a-z0-9]+(-[a-z0-9]+)*`；等于去扩展名后的文件名及 `--schedule=` 键；不得与内置预设重名 |
| `schemaVersion` | int | 必填，必须等于 `4`（其他版本直接拒绝，不做兼容猜测） |
| `title` | string | 可选，人类可读说明 |
| `encounter` / `zone` | int | 可选，FFLogs 元数据 |
| `patch` | string | 可选，标定游戏版本 |
| `schedule.lengthMs` | long | 必填，`> 0`，战斗总长（毫秒） |
| `schedule.segments[]` | object[] | 可选，全局窗口；`startMs ≥ 0`、`endMs > startMs`、`endMs ≤ lengthMs`，升序不重叠；`window` 为 `untargetable\|invulnerable\|action-locked\|player-dead` 的 `+` 组合 |
| `schedule.dotBlacklist[]` | object[] | 可选，`{ dataId, name? }`，`dataId > 0` 且唯一；禁止施加 DoT 的单位 |
| `schedule.targets[]` | object[] | 可选，目标生命周期表；任意时刻最多 2 个可选中的 `focus` 目标，`aoe` 不限 |
| `schedule.burstWindows` | — | **禁止出现**；爆发时段属于应对轴，副本轴声明该字段直接报错 |
| `schedule.events[]` | object[] | 可选，全局机制事件表（`TimelineEncounterEvent`），按 `offsetMs` 升序 |
| `schedule.phaseGraph` | object | 可选，阶段图定义（`{ initialPhaseId, phases[] }`，运行时由 `EncounterPhaseTracker` 推进并校准时钟）；缺省解析为 `null` |
| `schedule.earlyPolicies[]` | object[] | 可选，早期静态阶段策略（`TimelineEarlyPolicyDeclaration`）：仅声明、无回调；装载期由宿主静态校验，非法策略停用并记 `TimelineEarlyPolicyDiagnostic`，不影响整轴；不参与 `TimelineScheduleHash`。语法与规则见 [earlyPolicies](#earlypolicies) |
| `scripts[]` | string[] | 可选（`.encounter.json` 专用），受控副本感知 `.cs` 相对路径列表，格式与限制见 [combat-routine-timeline-format.md](../combat-routine-timeline-format.md) |
| `layout` | object | 可选，仅 Simulation 侧使用：`{ dummyHost?, tracks[] }`。每条 track 为 `{ targetId, keyframes: [[atMs, x, z], ...] }`，`targetId` 与 `dummyHost` 必须在 `schedule.targets` 中声明，`atMs ≥ 0` 严格升序，阶梯保持（早于首帧取首帧）；缺省保持原点 |
| `evidence[]` | object[] | 必填且至少 1 条；`kind` ∈ `fflogs\|code\|probe\|external` |
| `unresolved[]` | object[] | 必填（可为空数组）；每条 `id` 唯一，`question`/`currentDefault`/`probe` 非空 |

### `targets[]`

| 字段 | 类型 | 约束 |
|---|---|---|
| `id` | string | 必填，非空标识 |
| `dataId` | uint | 必填，`> 0`，绑定实时实体的稳定键 |
| `bnpcNameId` | uint? | 可选，辅助绑定键 |
| `name` | string? | 可选，仅人读 |
| `role` | string | `focus`（需维护 DoT，同刻可选中上限 2 个）或 `aoe`（仅 AoE 覆盖） |
| `spawnMs` | long | 必填，`0 ≤ spawnMs < lengthMs` |
| `despawnMs` | long? | 可选，`≤ lengthMs`；`null` 表示持续至战斗结束 |
| `targetable` | `[[startMs, endMs], ...]` | 可选，须落在 `[spawnMs, despawnMs ?? lengthMs]` 内且升序不重叠；空表示整个存活期可选中 |

有效可选中判定：`!全局 untargetable && spawnMs ≤ t < despawnMs && (targetable 为空 || t ∈ targetable)`。`action-locked` 只限制玩家行动，不改变目标可选中；`invulnerable` 仅使伤害不结算，不改变可选中。

### `phaseGraph` 与 `phases[]`

阶段图（`TimelinePhaseGraph`）包含 `initialPhaseId`（string，必填，须存在于 `phases[]`）与非空 `phases[]`（`TimelinePhase`），按触发器激活阶段、推进转移并在当前阶段内展开相对时间窗口（`TimelinePhaseScript`）：

- `id`（string，必填）：阶段唯一标识；`name`（string?，可选）：显示名；`reentrant`（bool，可选，默认 `false`）：是否允许重复进入；`expectedDurationMs`（long?，可选；非空时必须 `> 0`）：阶段期望持续时间（毫秒）。
- `entryTrigger`（object?，可选 `TimelinePhaseTrigger`）：入口触发器；`transitions[]`（object[]，可选 `TimelinePhaseTransition`）：含 `targetPhaseId`、`trigger`、可选 `priority`（int，默认 `0`）与 `entryOffsetMs`（long，`0 ≤ entryOffsetMs ≤ int.MaxValue`）。
- `syncPoints[]`（object[]，可选 `TimelinePhaseSyncPoint`）：阶段内时钟校准点，含 `expectedOffsetMs`（long，`≥ 0`）、可选 `windowBeforeMs` / `windowAfterMs`（long，`≥ 0`）与 `trigger`。
- `trigger` / `entryTrigger` 按 `kind` 校验参数键：
  - `time`：`atMs`（long，`≥ 0`）
  - `hp-below`：`hpPercent`（float，`0 < hpPercent ≤ 100`），可选 `entityDataId` / `bnpcNameId`
  - `ability-cast`：`actionId`（uint，`> 0`），可选 `entityDataId` / `bnpcNameId` / `occurrence`（int，`[1, 64]`，默认 `1`）与 `stage`（`"start"` | `"finish"`，对应 `TimelineCastStage`，默认 `"start"`）
  - `action-effect`：`actionId`（uint，`> 0`），可选 `entityDataId` / `bnpcNameId` / `occurrence`（int，`[1, 64]`，默认 `1`）
  - `actor-spawn`：`nameId`（uint）与 `entityDataId`（uint?，`> 0`）至少声明一个非零值
  - `actor-despawn`：`nameId`（uint）与 `entityDataId`（uint?，`> 0`）至少声明一个非零值，可选 `allCleared`（bool，默认 `false`）
  - `targetable-changed`：`targetable`（bool），可选 `entityDataId` / `bnpcNameId`
  - `voice-line`：`text`（string?，非空）与 `yellId`（uint?，`> 0`）至少声明其一
  - `status-changed`：`statusId`（uint，`> 0`），可选 `gained`（bool，默认 `true`）、`minStacks`（uint?，`> 0`）、`entityDataId` / `bnpcNameId` / `occurrence`（int，`[1, 64]`，默认 `1`）
  - `headmarker`：`iconId`（uint，`> 0`），可选 `entityDataId` / `bnpcNameId` / `occurrence`（int，`[1, 64]`，默认 `1`）
  - `tether`：`tetherId`（uint，`> 0`），可选 `active`（bool，默认 `true`）、`entityDataId` / `bnpcNameId` / `occurrence`（int，`[1, 64]`，默认 `1`）
  - `map-effect`：`index`（byte，`0..255`）与 `state`（uint，`≥ 0`），可选 `occurrence`（int，`[1, 64]`，默认 `1`）
  - `director-update`：`updateId`（uint，`> 0`），可选 `param1`（uint?，`≥ 0`）与 `occurrence`（int，`[1, 64]`，默认 `1`）
  - `action-timeline`：`timelineId`（ushort，`> 0`），可选 `entityDataId` / `bnpcNameId` / `occurrence`（int，`[1, 64]`，默认 `1`）
  - `variable`：`variableName`（string，非空），可选 `variableValue`（标量转文本）
  - `any` / `all`：`children` 或 `triggers`（非空子触发器数组，最大嵌套深度 16）
- 哈希向后兼容：`TimelineScheduleHash.Of` 仅在显式提供非默认值（`expectedDurationMs != null`、`stage != "start"`、`yellId != null`）或新增触发器种类时追加对应指纹段落；未使用的旧格式副本轴哈希保持不变。
- `windows[]`（object[]，可选，对应 `TimelinePhase.Windows` / `TimelinePhaseScript[]`）：每项含 `offsetMs`（long，`≥ 0`）、`durationMs`（long，`> 0`）、`window`（`+` 组合标志）、可选 `targetId`（string?，缺省为全局窗口）；同 `targetId` 下须按 `offsetMs` 升序不重叠。
- `events[]`（object[]，可选，对应 `TimelinePhase.Events`）：阶段内机制事件表（`TimelineEncounterEvent[]`）。

### `earlyPolicies[]`

`schedule.earlyPolicies` 可选，声明选敌前生效的静态阶段策略（`TimelineEarlyPolicyDeclaration`）。它只声明数据、不携带任何脚本回调，由宿主在自动选敌前求值并应用；旧 `.cs` 监听仍在原时点（选后）派发。

- 每个策略为 `{ id, phaseId, conditions[], effects[] }`：`id` 非空且唯一；`phaseId` 非空且必须存在于 `phaseGraph.phases`；`conditions` 全部成立（AND）时策略生效，缺省为空表示仅按阶段生效；`effects` 至少声明 1 条。整轴最多 `64` 条策略，每条最多 `16` 个条件与 `8` 个效果；同一输出种类每条策略只可声明一次。
- 装载期行为：`TimelineScheduleReader` 宽松解析并保留结构错误（`ParseError`）；宿主 `TimelineInterpreter.Publish` 做静态校验，非法声明只停用该策略并把原因写入 `EarlyPolicyDiagnostics`（`TimelineEarlyPolicyDiagnostic`，`Reason == None` 表示启用），不拒绝整份时间轴，旧监听与旧调度保持原样。运行期应用/撤销异常会停用该策略（`RuntimeFailure`）并撤销其输出，回退旧调度。

JSON 示例：

```json
"earlyPolicies": [
  {
    "id": "p2-nearest-add",
    "phaseId": "p2",
    "conditions": [
      { "kind": "phaseTimeWindow", "offsetMs": 3000, "windowMs": 5000 },
      { "kind": "partySlot", "slots": ["MT", "ST"] },
      { "kind": "perceivedObject", "dataId": 273, "targetable": true, "isBoss": false }
    ],
    "effects": [
      { "kind": "targetPreference", "preference": "nearest" },
      { "kind": "prePosition", "x": 100.0, "z": 100.0, "toleranceYalms": 1.5, "ttlMs": 10000, "phaseBound": true }
    ]
  }
]
```

#### 条件（`conditions[]`）

| `kind`（别名） | 参数 | 语义 |
|---|---|---|
| `phase` | 可选 `phaseId`（须等于策略 `phaseId`） | 当前阶段与策略阶段匹配；条件 `phaseId` 与策略不同即 `InvalidCondition` |
| `phaseTimeWindow`（`phaseTime` / `timeWindow` / `window`） | `offsetMs`（long，`≥ 0`，默认 `0`）、`windowMs`（long，`> 0`，默认 `1`） | 阶段流逝时间落在 `[offsetMs, offsetMs + windowMs)` |
| `partySlot`（`partySlots` / `slot` / `slots`） | `slots` 或 `partySlots`：`MT`/`ST`/`H1`/`H2`/`D1`/`D2`/`D3`/`D4` 数组，或 `|`、`,`、空格分隔字符串（可写 `all`） | 本地玩家当前队内位置命中掩码；不允许空集合（`InvalidCondition`） |
| `perceivedObject`（`perceivedObjects` / `perceivedEnemy` / `object`） | `dataId`（uint?）、`bnpcNameId`（uint?）、`objectId`（ulong?）、`targetable`（bool，默认 `true`）、`isBoss`（bool，缺省不限） | 当前帧存在匹配的感知对象；跳过自己/死亡/无敌/1HP；未给出标识过滤时仅接受可攻击的敌对目标 |

禁止输入（`ForbiddenInput`）：`selectedTarget`（`postSelectionTarget` / `targetAfterSelection` / `selected-target`）、`jobFact`、`command`、`hotkey`、`settingWrite`（`mutation`）、`runtimeCallback`（`callback` / `run` / `poll`），即选后目标、职业事实、命令、热键、设置写入与任意运行期回调；未知输入为 `UnsupportedInput`。

#### 效果（`effects[]`）

| `kind`（别名） | 参数 | 语义 |
|---|---|---|
| `targetPreference`（`targetPriority` / `preferTarget`） | `preference`（必填非默认）：`nearest` / `highestMaxHp` / `lowestMaxHp` / `highestCurrentHp` / `lowestCurrentHp` | 选敌优先级偏好；选前生效并阶段绑定 |
| `suppressAutoTarget`（`suspendAutoTarget` / `holdAutoTarget`） | `suppress` 或 `suppressAutoTarget`（bool，默认 `true`） | 暂缓自动选敌；只能为 `true`（`false` 为 `InvalidEffect`），条件解除即恢复 |
| `prePosition`（`preposition`） | `x` / `z`（有限坐标，yalms）、`toleranceYalms`（默认 `1.5`，`> 0`）、`maxDetourYalms`（默认 `0`，`≥ 0`）、`ttlMs`（默认 `10000`，`> 0`）、`phaseBound`（默认 `true`，必须为 `true`）、`anchorAtPerceivedObject`（默认 `false`，为真时须有 `perceivedObject` 条件） | 向炮台引导通道写入可撤销预站位；TTL 到期、条件解除或切阶段即撤销 |

禁止输出（`ForbiddenOutput`）：`command`、`hotkey`、`settingWrite`（`mutation`）、`runtimeCallback`（`callback` / `run` / `poll`）；未知输出为 `UnsupportedOutput`。拒绝原因还包括 `ParseError`、`MissingId`、`DuplicateId`、`MissingPhase`、`PhaseNotDeclared`、`InvalidCondition`、`InvalidEffect`、`TooManyPolicies` / `TooManyConditions` / `TooManyEffects`、`EmptyPolicy`、`RuntimeFailure`。

> `earlyPolicies` 不参与 `TimelineScheduleHash.Of`：新增或修改该字段不改变副本轴指纹与 `.job.json` 的 `encounterHash`。

## 副本轴与应对轴分离

副本轴只描述 Boss 与怪物事实；爆发时段与职业专属排班存放在同目录 `responses/<id>.json`（通用信封 `schemaVersion = 1`）。

```text
Schedules/m1s.json                       副本轴（schema 4，不含 burstWindows）
Schedules/responses/m1s.json             应对轴（通用信封 burstWindows/scheduleHash + 职业专属字段）
Packs/_official/duties/<dutyKey>/timeline/encounter.json                 官方副本轴（schema 4；唯一运行时内容根）
Packs/_official/duties/<dutyKey>/timeline/jobs/<acrId>/<dutyKey>.job.json 职业对策轴（通过 encounterId + encounterHash 绑定）+ 平铺 P*.cs
data/packs/_official/duties/<dutyKey>/timeline/...                       仓库源码布局（运行时 Packs/_official/）
```

1. **宿主与加载方（职业无关）**：`FightScheduleFile.Load`、`EncounterTimelineLoader.Load` 等调用 `TimelineResponseWindows.Bind(schedule, json, origin)`：
   - 校验 `schemaVersion == 1`、`lengthMs > 0`、`burstWindows` 升序不重叠且不越界；
   - 校验 `scheduleHash == TimelineScheduleHash.Of(schedule)`（仅基于副本轴本体计算），不匹配当场抛 `FormatException`；
   - 将 `burstWindows` 写入 `TimelineSchedule.BurstWindows`，原始 JSON 与哈希封装为 `TimelineResponsePayload` 挂到 `TimelineSchedule.ResponsePayload`。
   - 无对应应对轴文件时正常加载，仅爆发时段为空且 `ResponsePayload == null`。
2. **ACR 策略消费**：宿主负责读文件，ACR 包只读内存快照 `ICombatTimeline.Current`。需要通用爆发时段、DoT 黑名单与停手窗口时通过 `AcrTimelineView`（`AEAssist4.ACR.Common`，内部经 `CombatTimeline.FromSchedule(schedule)` 构建查询）或直接调用 `CombatTimeline.FromSchedule(schedule)` 查询；需要职业专属原始载荷的包可自行读取 `schedule.ResponsePayload` 并复核副本轴哈希。
3. **随库应对轴同步**：`test/AEAssist4.Simulation/Schedules/responses/` 下六份文件与模拟测试锁定的副本轴哈希保持一致；副本轴未变时 `scheduleHash` 保持不变。

## 运行时消费

- **模拟世界（`SimulatedCombatWorld.SetSchedule`）**：
  - 目标按 `Advance` 在 `spawnMs` 出现、`despawnMs` 消失；绑定优先复用场景中相同 `dataId` 实体，未命中则新建（对象 ID 自 `0x40000000` 起）。
  - 每目标 DoT 按 `(targetObjectId, statusId)` 存储，切目标不清除状态，目标消失时清理该目标状态并清空当前目标；`PlayerDead` 只清玩家状态与量谱，不影响目标。
  - DoT 黑名单在 `TryUseAction` 修改状态前按实体 `dataId` 拒绝（`TargetResolutionFailed`），不影响自身 buff 与纯 debuff。
  - `TimelineScheduleReader` 与 `SetSchedule` 双重校验同刻可选中 `focus` 数量不超过 2。
- **宿主与 ACR**：`CombatRoutineService` 在帧中换轴后将不可变 `TimelineSchedule` 写入 `CombatTimelineService`，ACR 通过 `AcrTimelineView.Refresh(ICombatTimeline)` 按 `ICombatTimeline.Current` 引用变化惰性重建内部 `CombatTimeline`（或自行包装 `CombatTimeline.FromSchedule(schedule)`），下一帧生效，不重建 rotation。

## 可选预报伴随文件（`<slug>.forecast.json` v1）

副本轴 `encounter.json` 对应同目录 `forecast.json`，`<slug>.encounter.json` 对应 `<slug>.forecast.json`。`EncounterForecastAnnotation` 只补充只读预报证据与覆盖声明，不参与 `TimelineScheduleHash`，不改变职业轴的 `encounterHash`。缺失时按原轴运行。

### 发现、绑定与隔离

- `EncounterForecastLoader.LoadCompanion` 合并同目录伴随文件与索引 `role=forecast` 候选。同路径只读一次，同内容按 `ContentRevision` 去重，内容有歧义时隔离。第三方运行时轴只接受同源且已授权的预报。预报文件不作为时间轴候选。
- 官方包有 428 份预报。13 份使用实际阶段和事件，415 份仅按现场读条分类，后者以 `ecs-<dutyKey>` 为标识，`encounterHash` 取脚本组 SHA-256 的前 16 位，`coverage` 和 `windows` 为空。未选轴时 `ScriptForecastSource` 按当前区域、来源、包及脚本组校验预报，切区或换包时清空。详见 [content-packs.md](../content-packs.md)。
- 绑定口径（`EncounterForecastDocument.Bind`）：`dutyKey` 须匹配所选副本键（运行时解析为规范副本键）、`encounterId` 须匹配、`encounterHash` 须等于 `TimelineScheduleHash.Of(schedule)`；`coverage[]`/`windows[]` 的 `phaseId` 必须存在于 `phaseGraph.phases`；`slots` 在解析期校验。
- `strategyId`（可选、非空字符串）仅在 `AppliesToStrategy(strategyId)` 时生效。当前运行时装载器未传入所选攻略 ID，带 `strategyId` 的注解按不适用处理（非错误、非隔离，`Annotation = null`）；运行时攻略选择接线未验证。L1 校验同样以 `strategyId: null` 绑定，给出 `L1-FORECAST-STRATEGY-MISMATCH` 警告（非 Error）。
- 解析失败、文件不可读或超过 2 MB、哈希/身份/阶段失配、歧义 → **整份隔离**：`Annotation` 置空并保留来源与 `ForecastIsolationReason`（宿主记 Warning）；v4 轴、脚本与旧调度/现场提示照常加载，不被拒绝。
- 内容修订 `ForecastContentRevision` 由副本轴哈希与注解内容 SHA-256 稳定混合（无注解时仍由副本轴哈希派生），与帧/代次无关，用于投影缓存键。
- 只读：注解不声明脚本/命令/热键/设置写入或任何回调；`EncounterForecastView` 的查询与投影**不提交动作、不提交减伤、不修改帧**。时间轴事件的伤害/减伤归属仅投影为只读 `Damage` 窗口（仅 `Knockback` 映射为 `Move`），不产生减伤请求。v3 `WithOutlook` 的只读停步预告（`OutlookCastPreview`/`IOutlookCastPreviewChannel`）独立于本预报注解：不改变预报/`CanHardcastAt` 语义与提交授权，不证明停稳、不建冻结、不授滑步信用；详见 [combat-routine-package-authoring.md](../combat-routine-package-authoring.md)。

### Schema

顶层对象仅允许：`schemaVersion`（必填，必须为 `1`）、`dutyKey`（必填非空）、`encounterId`（必填非空）、`encounterHash`（必填非空，16 位小写 SHA-256）、`coverage`（必填数组）、`windows`（必填数组）、`strategyId`（可选非空）、`liveCasts`（可选）。未知顶层字段、未知嵌套字段或未知版本直接报错；任何字段类型/范围/重复错误整份拒绝。

```json
{
  "schemaVersion": 1,
  "dutyKey": "m10s",
  "encounterId": "m10s",
  "encounterHash": "0123456789abcdef",
  "coverage": [
    { "phaseId": "p1", "kind": "move", "slots": ["D4"], "startMs": 0, "endMs": 60000 }
  ],
  "windows": [
    { "id": "cross", "phaseId": "p1", "kind": "move", "slots": ["D4"], "startMs": 16000, "endMs": 21000, "deadlineMs": 19000, "distanceYalms": 8, "continuous": true },
    { "id": "leave", "phaseId": "p1", "kind": "disengage", "slots": ["D4"], "startMs": 25000, "endMs": 28000, "minRangeYalms": 4, "maxRangeYalms": 8, "targetKey": "boss" },
    { "id": "stay", "phaseId": "p1", "kind": "station", "slots": ["*"], "startMs": 30000, "endMs": 34000, "anchorKey": "safe" }
  ]
}
```

`startMs` / `endMs` / `deadlineMs` 为相对**所在阶段入口**的毫秒偏移，窗口与覆盖区间均左闭右开。`slots` 为非空字符串数组，元素为 `MT` / `ST` / `H1` / `H2` / `D1`–`D4` 或 `"*"`（全部槽位）。

#### `coverage[]`

声明“该阶段/槽位/时间段的计划需求已有注解”，**不代表几何安全**。允许字段：`id`（白名单接受但未使用）、`phaseId`、`kind`、`slots`、`startMs`、`endMs`；必填 `phaseId` / `kind` / `slots` / `startMs` / `endMs`。`kind` 为 `move` / `disengage` / `station`；`station` 映射 `Station` 分区，其余映射 `Movement` 分区。只有覆盖区间在查询时点已生效（`StartOffsetMs <= 0 < EndOffsetMs`）才使分区 `Known`；证据期限截到投影视界。

#### `windows[]`

公共字段：`id`（阶段内唯一非空）、`phaseId`（须存在）、`kind`（`move` / `disengage` / `station` / `damage`）、`slots`、`startMs`、`endMs`（`0 ≤ startMs < endMs`）。按 `kind` 附加字段：

| kind | 必填附加字段 | 约束与语义 |
|---|---|---|
| `move` | `deadlineMs`（long）、`distanceYalms`（float）、`continuous`（bool） | `startMs ≤ deadlineMs < endMs`；`distanceYalms` 有限且 `≥ 0` |
| `disengage` | `minRangeYalms`、`maxRangeYalms`（float）、`targetKey`（string） | 两距离有限、`≥ 0` 且 `minRangeYalms ≤ maxRangeYalms`；`targetKey` 非空 |
| `station` | `anchorKey`（string） | `anchorKey` 非空 |
| `damage` | 无 | 只读伤害时刻，不提交减伤，不构成移动指令 |

`targetKey` / `anchorKey` 是不透明映射键，需宿主解析为目标/锚点稳定 ID；当前 `EncounterForecastRuntime.Resolve` 的 `targetKeys` / `anchorKeys` 由调用方提供，但 `CombatRoutineService.ResolveDecisionForecast` 尚未传入（未接线/未验证）→ 解析不到的 `disengage` / `station` 窗口被跳过（不产生正向或否定证据）。

### ECS 读条预报

`liveCasts` 是可选对象。`contentHash` 为 `{"cast":[...],"area":[...],"damage":[...],"knockback":[...]}` 规范 JSON（四数组去重、过滤 0、升序）的 SHA-256（64 位小写十六进制）。已登记预报的摘要错误时，不再将同一文件作为散装伴随文件读取。`cast`、`area`、`damage`、`knockback` 是互斥的正整数动作编号数组。`cast` 与未分类动作只报告观测到的敌方读条时间。`area` 标示潜在范围伤害，`damage` 标示伤害，`knockback` 提供移动时限。打断、取消、消失或读条结束后撤销相应窗口。

`ScriptForecastSource` 按地区和当前角色的授权快照读取同来源脚本与预报。无轴条目使用 `encounterId = ecs-<dutyKey>` 和 `liveCasts.contentHash` 前 16 位，禁止声明固定阶段或覆盖时间窗。带轴条目保留轴的 `encounterHash`，同时校验 `liveCasts.contentHash`。无确定技能编号的脚本只提供实测读条时机。

区域编号优先来自副本轴、清单或流程。缺少编号的脚本包只能沿用已确认的同名副本映射。更换区域、角色授权或内容包后，先清除原预报，再接收本次加载结果。自定义副本目录绕过内容包校验，启用时停用包内脚本预报。PvP 也不使用脚本预报。

同一次读条可以同时造成伤害和击退。时间轴与脚本分别提供两种依据时，两条窗口使用同一事件编号，按类型分别合并。没有伤害分类的普通机制只在实际出现读条时记录。范围提示不会单独禁止读条，危险覆盖不足时 `CanHardcastAt` 仍返回 `Unknown`。

### L1 校验错误（`TimelineL1Validator.ValidateForecastCompanion`）

L1 自动发现同目录 `forecast.json` 或 `<slug>.forecast.json` 并按同一 `EncounterForecastDocument` 口径校验；`L1-` 前缀加下列 issue code。缺失伴随文件不产生 finding；不改 `TimelineScheduleHash`，不把注解当候选。

| 阶段 | code | 说明 |
|---|---|---|
| 读取 | `L1-FORECAST-READ` | 文件不可读或超过 2 MB |
| 解析 | `L1-FORECAST-EMPTY`、`L1-FORECAST-JSON`、`L1-FORECAST-SCHEMA`、`L1-FORECAST-UNKNOWN-FIELD`、`L1-FORECAST-UNKNOWN-VERSION`、`L1-FORECAST-RANGE`、`L1-FORECAST-INVALID-SLOT`、`L1-FORECAST-DUPLICATE-ID` | Error；重复 `id` 按 `(phaseId, id)` 判定 |
| 绑定 | `L1-FORECAST-DUTY-MISMATCH`、`L1-FORECAST-ENCOUNTER-MISMATCH`、`L1-FORECAST-HASH-MISMATCH`、`L1-FORECAST-UNKNOWN-PHASE` | Error |
| 攻略 | `L1-FORECAST-STRATEGY-MISMATCH` | Warning（不适用，非 Error）；L1 以 `strategyId: null` 绑定 |

### 运行时投影、缓存与唤醒

- `EncounterForecastRuntime`（配 `EncounterForecastSourceCollector` 与 `EncounterForecastProjector`）在 `PublishObservation` 之后由 `CombatRoutineService.IEncounterForecastSource.ResolveDecisionForecast` 以 `CombatTimelineService` 快照（轴/阶段/停手预报/注解/内容修订）按需投影；`PackageRotationProxy` 把结果注入 `DecisionView.Forecast` / `Constraints`。无可投影来源或会话故障时保留未知默认（`IsAvailable=false`）；视图/约束只读，不得跨回调保存。
- 收集器把 v4 阶段窗口/事件、现场读条、`WorldHints`（含 `MovementPlan` / 停手 / 特殊模式 / 机动提示）、HP 退场边、当前目标不可选中与注解合成输入，并保持停手、目标无敌、行动锁与普通危险分类；`Mechanics` / `SiteBranch` 来源枚举保留但当前采集器未产出（未验证）。投影器按事件键（`dutyKey` / run / 阶段访问代次 / 事件 ID / occurrence / kind / affectedSubject）去重（现场/显式来源优先），窗口上限 64、每组现场分支 8；溢出只截断投影并把受影响分区标 `Truncated`，不截断原护栏输入。
- 视界：短期几何 6s、计划 60s、移动/驻留默认预算 30s。`ForecastLimits` 常量与 `EncounterForecastView.Query` / `CanHardcastAt` / `IsTargetableAt` 的未知/允许/受限语义见 `ForecastViews`；**未知不得当允许**；命中硬禁止窗口优先返回 `Blocked`（即使覆盖未知）。当前采集器未产出 `Hazard` 覆盖声明（注解只声明 Movement/Station，Targetable 由 `MovementPlan.HorizonMs` 提供），因此 `HazardCoverage` 保守保持 `Unknown` / `Truncated`；`CanHardcastAt` 仅当 Hazard 完整 `Known` 覆盖读条结束且 `≤ 6s` 时才可 `Allowed`（保守实现，未验证边界）。
- **与当前运动约束的边界**：`coverage`/`windows`（`move`/`disengage`/`station`）、`MovementPlan` 与 `MovementPlanIntent` 都是未来停步意图/计划需求，不构成当前运动约束，也不授权提交；当前读条/定身预算与实测停稳由 `MotionConstraintBudget`/`WorldHints.MaxStationaryMs`（纯驻留、无滑步信用；`MaxCastTimeMs` 保守）、800ms `MovementStartLatch` 与 `CastSubmissionGate` 裁决。滑步信用仅对确认可滑步的动作单独计算（求解器默认 450ms 窗口），位置锁/引导不享信用；`CanHardcastAt` 只回答预报视界内的可读条性，不等于提交许可。
- 缓存使用 `ContentRevision`、`RunGeneration`、`PhaseVisit`、目标、资源签名和下次唤醒时间。读条取消、目标和移动计划变化会使结果失效。缺少时间轴和现场预报、战斗代次改变或时钟回退时重置缓存。
- **31→30s 唤醒**：`Move` / `Disengage` / `Station` 窗口起点超过 `MovementBudgetMs`（30s）时，`NextWakeAtMs` 取 `StartOffsetMs − 30s`；并同时考虑窗口起止、证据到期与短期视界兜底。即使没有新事件，到达 `NextWakeAtMs` 后缓存必然失效并重算（如 31s 处需求在 1s 后唤醒进入 30s 预算）。

## 校验与注册规则

- 格式、schema 版本、字段越界或未知字段均抛出 `InvalidDataException` / `FormatException`（带 `origin`），不返回部分解析结果；非 `4` 版本直接拒绝。例外：`schedule.earlyPolicies` 宽松解析，结构错误保留在 `TimelineEarlyPolicyDeclaration.ParseError`，由宿主装载期静态校验逐条停用并报告（不拒绝整轴）。
- `FightSchedules.LoadDirectory(path)` 按文件名 ordinal 顺序加载 `*.json` 并注册。
- `FightSchedules.Register` 幂等：同 `id` 且总长、窗口、目标、黑名单、爆发时段完全一致为 no-op，内容不同或与内置预设名（`free`/`none`/`demo`/`immune`/`mix1..mix8`/`death-burst`/`death-song`/`death-empty`）冲突时抛异常。
- `FightSchedules.Resolve` 优先匹配内置名，再查小写化后的文件注册表；`TryGetFile` 仅查文件注册表。

## 离线阶段规格 DSL、副本感知边界与级联同步

- **离线阶段规格 C# DSL（`compose-encounter --phase-script`）**：`AEAssist4.Timeline.Validator` 支持使用强类型 C# 阶段规格脚本（`*.phases.cs`）替代手写 `*.phases.json`。`PhaseSpecScriptCompiler` 编译并执行实现 `IEncounterPhaseSpecScript` 的脚本，通过 `EncounterPhaseSpecBuilder` 声明阶段与锚点，并借助 `TriggerSpec` 工厂方法（如 `TriggerSpec.Retire`、`TriggerSpec.GuardedRetire`、`TriggerSpec.PacketWithFallback` 等）构建防漏退场组合与带技能回退的封包触发器，由 `compose-encounter` 结合 `analyze-encounter` 分析结果机械合成为 `.encounter.json` 并执行 L1+L2 校验。
- **可选副本感知脚本边界（`scripts[]`）**：`.encounter.json` 可选携带 `scripts[]` 指向受控 `ITimelineEncounterScript` 脚本（仅编译于 `TimelineScriptKind.Encounter` 模式）。脚本严格职业无关，仅用于声明有限离散变量（`DeclareVariable`）并在 `EncounterSensorHost` 中响应战斗帧更新变量供 `TimelinePhaseTriggerKind.Variable` 求值；不得包含职业技能、命令、设置变更、热键或爆发时段。
- **级联哈希同步（`sync-encounter`）**：修改 `.encounter.json` 的 `schedule` 中参与哈希的字段（如 `phaseGraph`、`events`、`positionalLocks`；`earlyPolicies` 除外）后，`TimelineScheduleHash.Of(schedule)` 随之改变。通过 `AEAssist4.Timeline.Validator` 的 `sync-encounter` 子命令（`SyncEncounterCommand`）可级联更新引用该 `encounterId` 的 `.job.json` 中的 `encounterHash`，并执行 L1–L3 校验拦截失效的阶段或机制引用。

## 相关测试

- `test/AEAssist4.CombatRoutine.Tests/Contracts/TimelineDocumentValidatorTests.cs` — schema v4 校验、双格式、条件与阶段图解析规则。
- `test/AEAssist4.CombatRoutine.Tests/Mechanics/EncounterForecastFusionTests.cs` — forecast v1 解析/绑定/隔离、阶段访问与原子观测、多来源融合、容量截断、缓存唤醒与 `DecisionView` 注入。
- `test/AEAssist4.CombatRoutine.Tests/SimulatedCombatWorldTimelineTests.cs` — 目标生命周期、逐目标可选中、双 `focus` DoT、DoT 黑名单与 `dataId` 绑定。
- `test/AEAssist4.CombatRoutine.Tests/SimulatedAoeSplashAndLayoutTests.cs` — 站位轨迹 `layout` 与 AoE 命中几何。
