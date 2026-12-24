# AEAssist4.Mechanics — 通用机制避险与声明式引擎纯库

独立纯计算库（`net10.0` / `x64`，命名空间 `AEAssist4.Mechanics`）：零 Dalamud、零 Roslyn、零 Core 依赖，仅引用 `AEAssist4.CombatRoutine.Contracts`、`AEAssist4.Jobs` 与编译期分析器 `AEAssist4.Analyzers`。

## 目录职责

- `Abstractions/` — `IComputeClock` / `StopwatchComputeClock`（`AEAS0008` 单点豁免）、`IMechanicSink`、`IEncounterScript`、`IMechanicLogger`、`PartyBitMask`、`MechanicsMath`。
- `Payloads/` — `HazardSpecs`（含真实 `Polygon` 顶点缓冲与 `TargetPartyMask`）、`ChoreographySpecs`（真实 `StageIndex` / `AllowedPartyMask`）、`KinematicsAndHintSpecs`（定向/径向 `Knockback`、`CombatHintSpec`、`PriorityTargetSpec`）。
- `Geometry/` — `PolygonGeometry`、`ArenaBounds`、`HazardPrimitive`（原生 `Polygon`）、`HazardSweep`（自适应动态危险区间采样）、`GoalSpec`、`RollingWalkablePatch`、`SolverWorkspace`。
- `Runtime/` — 单局私有 `EncounterRunState`（无全局 `IRunBlackboard`）、`EncounterWorldView`、`EncounterWorldTracker`（`MaxStatuses=512`）、`EncounterComponent`（`ModulePersistent` / `StageScoped`）、`EncounterModule`（双池扩容告警）、`EncounterStateMachine`。
- `Components/` — 活跃机制组件库：`Voidzone`、`Cleave`、`Protean`、`Towers`、`Chains`、`TankSwap`、`Knockback`、`ForcedMarch`、`Gaze`。
- `Declarative/` — `DutyManifest`、`DutyDataCatalog`、`DeclarativeEncounterEngine`、`DutyMetadataModels` / `DutyMechanicsModels` / `DutyStrategyModels` / `DutyWaymarkModels`、`MechanicsJsonContext`（`System.Text.Json` 源生成）。
- `Cooperative/` — `AllyKinematicsTracker`、`CooperativeHazardResolver`、`KnockbackPreImage`、`PartyPositionResolver`。
- `Choreography/` — `CombinatorialSlotSolver`（`MaxStages=8` 分阶段状态隔离，防止同帧互清驻留/Tabu/承诺锁）、栈上 O(n³) 匈牙利算法。
- `Async/` — `AsyncTacticalComputeHost`（单后台线程 `MaxSolverConcurrency=1`，构造不自启、惰性 `Start()`/`Stop()`、P0 边沿哈希抢占防活锁，`AEAS0010` 单点豁免）、`TacticalSnapshotChannel`、`LatencyBudgetModel`、`SyncRealtimeGuard`。
- `Solver/` & `Planner/` — `CoarseSippPlanner`、`AnalyticRefiner`、`HybridAvoidanceSolver`、多阶段前瞻 `TacticalPipelineKernel`（Stage +1/+2）与 `TacticalTransitionPlanner`（3 跳非平面宏观过渡规划）。
- `Simulation/` — `ClientPositionPacketQuantizer`、`DeterministicDelayedTacticalExecutor`（供离线回放复用）。

## 约束与验证

- 生产热路径保持零堆分配；不得引入 Dalamud、Roslyn、全局共享黑板或 `SetPos`。
- `data/duties/` 的 JSON 字段名、枚举编码与 `MechanicsJsonContext` 必须严格同步。

```powershell
dotnet build src/AEAssist4.Mechanics -c Debug -p:Platform=x64
```
