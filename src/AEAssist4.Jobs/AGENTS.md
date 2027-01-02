# AEAssist4.Jobs — 宿主内置职业事实

纯 `net10.0` 库，仅依赖 `AEAssist4.CombatRoutine.Contracts` 与编译期分析器，不依赖 Core、Dalamud、模拟器或 ACR。跨工程背景见 `docs/contracts/jobs.md` 与 `docs/simulation-add-a-job.md`。

## 本目录顶层类型与直属子目录

直属 `.cs` 顶层类型：
- `IJobDefinition`（`IJobDefinition.cs`）— 单个职业的身份（`Id`/`Job`/`GaugeKind`）、事实指纹 `FactsHash`、`IJobWorld` 与 `IJobClient` 入口。
- `JobCatalog`（`JobCatalog.cs`）— 只读全职业索引：`All`（23 职业）、`For`、`Has`、`ForGauge`、`TryGetAnimationLockMs`、`TryReadCustomGaugeField`（零分配量谱槽位读取）；`For`/`ForGauge` 共享同一单例，未知键返回 `null`。
- `BurstWindowFacts`（`BurstWindowFacts.cs`）— 定时爆发增伤窗口事实表：`TryGet(JobId?, out BurstWindow)` 返回职业的定时爆发技 ID 与对应玩家侧增伤状态（`ReadOnlyMemory<uint>`，覆盖 11 个有玩家侧定时爆发增伤的职业；不含常驻维护增益、减伤姿态与目标侧易伤），供自动化层对齐本职爆发窗口。
- `ActionApplicationDelayCatalog`（`ActionApplicationDelayCatalog.cs`）— 源自 BMR 的技能生效延迟静态目录（**622** 条唯一技能，零堆分配查询，供减伤生效时机与模拟复用）。
- `ActionPositionLockCatalog`（`ActionPositionLockCatalog.cs`）— 技能位置锁定静态目录（**24** 条：21 个三段极限技、龙骑跳跃/高跳、`OccultJump`）。
- `JobStationCatalog`（`JobStationCatalog.cs`）— 全职业空间驻留锚点与位移前提状态事实表（`JobZoneTags`、`StationAnchorSpec`；对外仅暴露 `ReadOnlySpan<StationAnchorSpec>`）。
- `JobActionPositional`（`JobActionPositional.cs`）— 六近战职业技能 ID 到身位要求常量（`None`/`Rear`/`Flank`/`Front`）的静态映射 `Of(uint)`、未命中威力惩罚表 `MissedPotencyPenalty(uint)` 及真北常量（`TrueNorthActionId`/`TrueNorthStatusId`）。
- `JobBaseClassFacts`（`JobBaseClassFacts.cs`）— 9 个基础战斗职业到特职的固定映射 `Resolve(JobId)` 与判定 `IsBaseClass(JobId)`（秘术师固定映射到召唤师）。
- `JobRangeFacts`（`JobRangeFacts.cs`）— 按职能划分的基础射程：坦克/近战 3 米、其余战斗职能 25 米，未知或非战斗职业返回 0；并提供 `IsRanged(JobRole)` 判断远程物理、法系与治疗职能。
- `JobRoleFacts`（`JobRoleFacts.cs`）— 按职业推出 `JobRole` 的事实表 `RoleOf(JobId?)`：游戏 `ClassJob.Role` 把远程物理与法系都记为 3，分不出两者，帧快照据此以职业身份定量职能（含基础职业与驯兽师），非战斗/未知职业返回 `None`。
- `SharedCombatFacts`（`SharedCombatFacts.cs`）— 跨职业通用战斗常量（如 `SprintActionId`/`SprintStatusId`）。
- `PartyPositionDefaults`（`PartyPositionDefaults.cs`）— 八人职能站位默认分配表。
- `JobFactsHasher`（`JobFactsHasher.cs`）— `ComputeHash` 确定性 SHA-256 指纹计算器（含扩展规则表重载），供职业定义初始化与离线对账 `FactsHash`。
- `AcrCapabilityExporter`（`AcrCapabilityExporter.cs`）— 向时间轴导出动作、设置、命令、热键、事实与量谱字段清单。

直属子目录：
| 目录 | 职责 |
|---|---|
| `Client/` | 真机量谱与诊断接口：`IJobClient`（含 `RaiseActionId`）、`IJobGaugeSource`、`IJobProbeTracker`、`JobProbeLines`（`WORLD <kind>` 行骨架与三态字段原语）、`JobGaugeBounds`（由自定义量谱元数据构建只读上界列表）。 |
| `Simulation/` | 共享动作规格（`SimulatedActionSpec`）、`SimulatedActionTiming`（7.0+ 官方 `ParamGrow` GCD 表 **101** 行，等级 0..100）、`JobGaugeModel`、状态/量谱/proc/缩放/效果纯值模型与模拟钩子 `IJobSimulationHooks`。 |
| 23 个职业目录 | `Astrologian/`、`Bard/`、`Beastmaster/`（含 `BeastmasterCrucibleCatalog`：**68** 道具 / **47** 亲和 / **50** 技巧）、`BlackMage/`、`BlueMage/`、`Dancer/`、`DarkKnight/`、`Dragoon/`、`Gunbreaker/`、`Machinist/`、`Monk/`、`Ninja/`、`Paladin/`、`Pictomancer/`、`Reaper/`、`RedMage/`（含 `ManaficationMeleeRange = 25` 魔元化强化射程）、`Sage/`、`Samurai/`、`Scholar/`、`Summoner/`、`Viper/`、`Warrior/`、`WhiteMage/` — 每职业的动作表（动画锁已逐项对齐 BMR）、事实常量（`XxxJobFacts`）、量谱模型（`XxxGaugeModel`）、`IJobDefinition`/`IJobWorld`/`IJobClient`、探针 tracker 与可选模拟钩子。 |

## 本地约定与失败模式

- **职责边界**：只存放职业事实、量谱状态演化与真机读数映射，不实现技能优先级或决策。
- **无可变共享状态**：`XxxJobDefinition`/`XxxJobWorld`/`XxxJobClient` 为单例，跨帧可变状态仅存于各模拟世界独立持有的 `JobGaugeModel`（`XxxGaugeModel`）或每探针实例化的 `IJobProbeTracker`。
- **事实哈希同步**：修改 `XxxJobFacts` 任意公开常量或动作表后必须同步更新 `FactsHash`（与 `JobFactsHasher.ComputeHash` 一致），由 `AcrTests` 哈希一致性测试校验。
- **探针格式与文档同步**：`WORLD` 行首、分隔符与三态布尔走 `JobProbeLines`；`BardProbeLines` 定义诗人专属字段与来源标签，改动字段名须同步更新 `docs/world-probe.md`、`tools/probe-report.ps1` 与 `WorldProbeBardLinesTests`。
- **局部职业特性**：`BardLockProfile` 按 `BardLockProfileKind`（`Default`/`Stress`）重写诗人动作动画锁；全部 22 个带量谱职业（含 `MachinistJobClient`）均声明 `GaugeBounds` 与时间轴/调试字段。
- **量谱读取零分配**：`IJobClient.TryReadTimelineField` 对 `IReadOnlyList<CustomGaugeFieldMetadata>`（`Fields`；Scholar/Viper 为 `SnapshotFields`）必须按索引 `for` 遍历（`for (var index = 0; index < Fields.Count; index++)` 取 `Fields[index]`），禁止 `foreach`——接口枚举器会在 `CombatFramePublisher.NoteGaugeAnomalies` 的每帧发布路径经 `GaugeBounds` 装箱；`JobCatalog.TryReadCustomGaugeField` 同为零分配。

## 验证

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Project src/AEAssist4.Jobs
```

全职业索引与世界隔离校验位于 `test/AEAssist4.CombatRoutine.Tests/Contracts/JobCatalogTests.cs`，职业事实哈希与探针行测试位于 `acr/test/AEAssist4.CombatRoutine.AcrTests/`。
