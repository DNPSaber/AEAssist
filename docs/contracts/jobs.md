# 内置职业契约

宿主纯库 `src/AEAssist4.Jobs/` 同时定义公共接口和 23 个职业的实现（含青魔法师、驯兽师）。它不引用 Core、Simulation 或 Dalamud。以诗人为例，`Bard/` 下的 `BardJobDefinition` 连接世界侧与客户端侧；动作表、量谱模型、职业事实和探针都随宿主发布。

## 只读职业目录

| 查询 | 用途 |
|---|---|
| `JobCatalog.For(job)` | 按 `JobId` 取定义，访问 `World` 或 `Client` |
| `JobCatalog.ForGauge(kind)` | 按 `JobGaugeKind` 取定义，供量谱钳位诊断、探针、模拟世界量谱模型与统计面板使用 |
| `JobCatalog.Has(job)` | 判断是否有内置定义 |
| `JobCatalog.All` | 枚举内置定义，不代表已安装的策略 |
| `JobCatalog.TryGetAnimationLockMs(actionId, out ms)` | 查询动作默认动画锁毫秒数（未知动作返回 `false`） |

目录不扫描 ACR 根目录，也不接受运行时注册或替换。没有安装任何策略时，模拟世界仍可取得动作表，真机仍可读取量谱。安装、删除、重载策略不改变目录。策略以 `ProjectReference`（`Private=false`）引用 `AEAssist4.Jobs`，运行时共享宿主的程序集；更新职业定义须更新宿主。接入步骤见[新增内置职业](../simulation-add-a-job.md)。

## `IJobDefinition`

| 成员 | 语义 | 消费方 |
|---|---|---|
| `Id` | 稳定职业定义标识 | 识别职业定义 |
| `Job` | 对应 `JobId` | `JobCatalog.For(JobId)` 主键；`JobGaugeMapping`、`WorldProbe`、`FrameworkActionDecision`、`SimulatedCombatWorld` |
| `GaugeKind` | 对应 `JobGaugeKind` | `JobCatalog.ForGauge(JobGaugeKind)` 次键；`CombatFramePublisher`、`WorldProbe`、`SimulatedCombatWorld`、`PlayerStatsDebugStateProvider` |
| `FactsHash` | 职业事实 SHA-256（64 位十六进制，由 `JobFactsHasher.ComputeHash` 计算；保留原 7 参数重载，并提供覆盖 `gaugeRules`/`rateModifiers`/`potencyScalings`/`linearPotencyScalings`/`hitScalings`/`potion`/`customGaugeFields` 的扩展重载） | 宿主运行期不校验；由 `AcrTests` 中的职业事实哈希一致性测试校验 |
| `World` | `IJobWorld` 实例 | `SimulatedCombatWorld` 与 ACR 测试 |
| `Client` | `IJobClient` 实例 | 框架层（量谱、钳位诊断、探针、统计面板、自动盾姿、复活技能） |

## `IJobWorld`

定义于 `src/AEAssist4.Jobs/Simulation/IJobWorld.cs`（仅用于模拟世界与保真测试，不参与真机施法）：

| 成员 | 语义 |
|---|---|
| `Actions` / `ActionsForLevel(byte level)` | 完整动作表 / 按等级过滤的动作表（`SimulatedActionSpec`） |
| `Potion` | 该职业爆发药规格（可为 `null`） |
| `Timing` | `JobWorldTiming`：GCD 复唱（默认 2500）、复唱组（57）、DoT 间隔（3000）、默认动画锁（600）、`HasteStatusId` 与 `HasteMultiplier`（默认 1f）；世界在 setup 阶段读取一次 |
| `GaugeRules` | 量谱累积规则（`SimulatedGaugeRule`） |
| `DamageModifiers` / `RateModifiers` | 增伤与暴直率修正 |
| `PotencyScalings` / `LinearPotencyScalings` / `HitScalings` | 分档威力、线性威力与命中段数表 |
| `CreateGaugeModel()` | 每次调用新建一份 `JobGaugeModel`（每世界独立实例） |
| `TryReadGaugeField(in JobGaugePayload, SimulatedGaugeFieldId, out int)` | 纯值读取指定载荷中的字段（不触碰可变模型） |
| `TryGetActionId(string catalogKey, out uint? actionId)` | 目录 key → 动作 ID 映射 |
| `SimulationHooks` | 可选 `IJobSimulationHooks?`（默认 `null`）：提供 `AllowActionReplacement`（默认允许）、`EvaluateCondition`、`ApplyAfterAction`、`AdjustPotency`、`AdjustRecastMs`、`AdjustCastMs`、`AllowPassiveMpRegen`、`IsGuaranteedCriticalHit` |
| `CustomGaugeFields` | 可选 `IReadOnlyList<CustomGaugeFieldMetadata>`（默认空表）：声明职业定义自管槽位（`Slot`、`Name`、`MinValue`、`MaxValue`），无需扩展封闭枚举 |

## `IJobClient`

定义于 `src/AEAssist4.Jobs/Client/IJobClient.cs`：

| 成员 | 语义 | 消费方 |
|---|---|---|
| `TryReadGauge(IJobGaugeSource, out JobGaugePayload)` | 从宿主提供的原始量谱属性构建 `JobGaugePayload` | `JobGaugeMapping.TryBuildCore` |
| `GaugeBounds` | `IReadOnlyList<JobGaugeBound>`（`FieldId`、`Field`、`Max`）；覆盖全部 22 个带量谱职业（含 `MachinistJobClient`；通常由 `JobGaugeBounds.FromCustomFields` 构建，青魔无量谱） | `CombatFramePublisher` 钳位诊断（越界记录 `GaugeAnomaly`，不拦帧） |
| `CreateProbeTracker()` | 为单个 `WorldProbe` 创建独立 `IJobProbeTracker` | `WorldProbe` |
| `TimelineGaugeFields` | `IReadOnlyList<string>`（默认空表）：声明导出给时间轴能力清单的量谱字段名 | `AcrCapabilityExporter` |
| `TryReadTimelineField(in JobGaugePayload, string field, out long value)` | 按字段名从 `JobGaugePayload` 读取整数值 | `CombatFramePublisher`（量谱上界钳位诊断回退）与职业契约测试 |
| `StatsDebugFields` | `IReadOnlyList<JobStatsDebugField>`（`Key` + 读取委托） | `PlayerStatsDebugStateProvider` |
| `TankStance` | 可选 `(uint ActionId, uint StatusId)?`（默认 `null`） | `FrameworkActionDecision.SelectTankStance`（未提供盾姿时回落宿主基础职业表） |
| `RaiseActionId` | 可选 `uint?`（默认 `null`）：该职业复活技能 ID | `FrameworkRaiseDecision` |

## 无状态约束

`IJobDefinition`、`IJobWorld`、`IJobClient` 均为单例，**禁止持有可变实例字段或跨会话可变静态状态**。合法跨帧状态落点仅两处：

1. `JobGaugeModel`（`src/AEAssist4.Jobs/Simulation/JobGaugeModel.cs`）：每世界实例独立持有，`Clone()` 用于世界分叉。支持 `TimeScope`（`None`/`Timers`）、`TimersRequireCombat`、`MinimumTimerLevel`、`ActionSpeedMultiplier`、`TryTakeRecastAdvance` 与自定义槽位 `TryReadCustomField`/`TryWriteCustomField`。
2. `IJobProbeTracker`（`src/AEAssist4.Jobs/Client/IJobProbeTracker.cs`）：每 `WorldProbe` 实例独立持有；另提供默认 `HasChargePool(uint actionId) => false` 供 `WORLD use` 判断单层充能池。

## 量谱映射方向

`MemApiJobGauge` 将游戏读数映射为 `IJobGaugeSource` 的原始值。`JobGaugeMapping` 按职业查找定义，由 `IJobClient.TryReadGauge` 构造 `JobGaugePayload`。有职业定义不等于本帧一定有可用读数；缺失时不得捏造量谱。数值超界只作诊断，不丢弃整帧。

## `WORLD` 探针行与量谱字段查询

- **`WORLD` 骨架**：职业中立格式原语统一在 `JobProbeLines`（`src/AEAssist4.Jobs/Client/JobProbeLines.cs`），行首 `WORLD <kind> | t=<ms>`，`AppendGauge` 仅输出 `gauge=<Kind>`。`WorldProbe` 在首帧或量谱种类变化时输出种类行；若同帧职业定义 tracker 已输出 `gauge` 通道则不重复补打。
- **量谱字段查询**：`IJobClient.TryReadTimelineField` 按字段名从 `JobGaugePayload` 读取整数值（未识别或载荷缺失时返回 `false`），供 `CombatFramePublisher` 量谱上界钳位诊断回退与职业契约测试使用；职业对策轴 C# 脚本（`ITimelineJobScript`）则在回调内直接读取强类型 `frame.JobGauge` 或通过 `context.TryGetFact` 读取 ACR 发布的命名事实。

## 宿主边界

- `SimulatedPlayer.Default` 默认职业为 90 级诗人，作为模拟世界的测试便利默认值。
- `PotionItemResolver.StatForJob`（`src/AEAssist4/Framework/Services/PotionItemResolver.cs`）维护职业→主属性映射，为各职业提供全局爆发药选择兜底。
- `SimulatedGaugeField` / `SimulatedGaugeFieldId`（`src/AEAssist4.Jobs/Simulation/SimulatedGaugeField.cs`）定义共享量谱槽位标识与显示名；新职业扩展可直接使用 `CustomGaugeFieldMetadata` + `TryReadCustomField`/`TryWriteCustomField` 避免改枚举。
- `JobGaugeModel.SongProcCount`（默认 0）为模拟侧探针虚属性，不进入 `CombatFrame`。
- `ISimulatedWorldView.LastActionMatchedCombo`（默认接口实现返回 `false`）由模拟世界（`SimulatedCombatWorld`）实时回填最近一次动作是否命中连击，供职业 `IJobSimulationHooks` 判定连击派生。
