# 任务清单：统一战斗协作架构（P0–P4）

每项任务均附独立可执行的验收命令（Windows PowerShell 5.1）。

---

## P0 立即止血（低风险直修，先拿确定性收益）

- [ ] **P0.1 接入斜视背对与方向弧段安全守卫，校准背对禁区角**
  - 范围：`src/AEAssist4/Modules/Mechanics/Actuation/WalkAndFacingArbiterSystem.cs`、`WorldHintsAndEdgeLogSystem.cs`、`CombatObjectiveBuilder.cs`、`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.Execution.cs`
  - 动作：将 `DefaultGazeForbiddenHalfAngleRad` 从 `0.40π`（±72°）校准至 `±50–55°`；接入 `TrySolveObliqueGazeFacing`；严守 `AutoFaceTarget` 安全红线——目标方位角在所有禁区外时放行指向技能，目标即背对源时仅在精确快照窗口内禁放指向技能并放行自身 buff。
  - 验收：`powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host -Class BmrWave1To4IntegrationTests; dotnet Output/Tools/CombatReplay/AEAssist4.CombatReplay.dll four-axis-bench`（0% 可避免受击回归）

- [ ] **P0.2 修复 TurretMode `R2 PlannedInstant` 断崖与 `MaxCastTimeMs` 滑步语义分裂**
  - 范围：`src/AEAssist4.Mechanics/Solver/HybridAvoidanceSolver.cs`、`src/AEAssist4/Modules/Mechanics/MechanicsSolverHintsAdapter.cs`
  - 动作：修复未读条且滑步链放不下时在 `slackSec > 2.0s` 下将 `timeUntilMove` 置 `0f` 并强置 `HoldCasts = true` 的断崖；统一非读条近战分支与 `ExpectedSafeDwellAtCurrentMs <= 4s` 截断分支的滑步信用口径。
  - 验收：`dotnet build src/AEAssist4.Mechanics -c Debug -p:Platform=x64; dotnet Output/Tools/CombatReplay/AEAssist4.CombatReplay.dll four-axis-bench`

- [ ] **P0.3 修复黑魔 `ReadWorldDowntimeMs` 缺陷**
  - 范围：`acr/src/AEAssist.ACR.BlackMageAI/BlackMageContext.cs`
  - 动作：将 `ReadWorldDowntimeMs` 改为在 `Timeline.FightEndMs` 已知时仍与 `WorldHints.NextDowntimeInMs` 取 `Math.Min`。
  - 验收：`powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope acr -Class BlackMageTurretAndTimelineP2Tests`

- [ ] **P0.4 武士接入 `IdleOgcd` 自动 `默想` 与临时 `StopFlush` 止血接线**
  - 范围：`acr/src/AEAssist.ACR.SamuraiAI/SamuraiPackageEntry.cs`、`SamuraiOgcdRules.cs`、`src/AEAssist4/Modules/Movement/MovementService.cs`
  - 动作：补齐武士 `IdleOgcd` 通道支持上天/长脱离自动 `默想`；临时将武士 `IsCastGcd` 接至 `StopFlush`（P2 正式收敛至统一 `PlannedGcdStep[8]`）。
  - 验收：`powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope acr -Class SamuraiCombatRunTests; dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr --acr=SamuraiAI --fail-below-baseline`

---

## P1 宿主因果闭环（破坏性管线重排）

- [ ] **P1.1 前移 `TimelineSessionCoordinator.Tick` 指令/策略段**
  - 范围：`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.cs`、`src/AEAssist4/Modules/CombatRoutine/Timeline/TimelineSessionCoordinator.cs`
  - 动作：将策略/指令触发与指导通道写入前移至 `TargetSelector` 与 `MechanicsCoordinator` 之前；将读取 ACR `SetFact` 的观察者留在 ACR 之后，消除指令晚 1 帧滞后。
  - 验收：`powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host -Class CombatRoutineServiceTargetTests`

- [ ] **P1.2 将战斗态 `MovementArbitration` 并入 P5 尾部**
  - 范围：`src/AEAssist4/Config/UpdatePriorities.cs`、`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatRoutineService.cs`、`src/AEAssist4/Modules/Movement/MovementService.cs`、`MovementArbiter.cs`
  - 动作：战斗态下紧随 `CombatScheduler.Commit` 完成运动与面向裁决，消除 P5 读 P11 上一帧状态的 800ms 起步锁存与 `StopFlush` 乒乓；原 P11 仅保留非战斗/暂停态 `DutyFlow` 寻路。
  - 验收：`powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host -Class RuntimePerfGateTests; dotnet Output/Debug/Simulator/AEAssist4.Simulator.dll --combat-smoke`

- [ ] **P1.3 实现约束级 Top-K（≤3）同帧回退与 `SelfInitiatedTeleportEvent` 重锚**
  - 范围：`src/AEAssist4/Modules/CombatRoutine/Scheduling/CombatScheduler.cs`、`src/AEAssist4.Mechanics/Async/SyncRealtimeGuard.cs`、`src/AEAssist4/Modules/Mechanics/TacticalActuationBridge.cs`
  - 动作：`CombatScheduler` 仅在宿主环境约束拒绝白名单（`WindowUnavailable`/背对、`OutOfRange`、`DashUnsafe`、`CastHeld`）时同帧回退至候选 #2/#3（严禁对 `AnimationLock`/`GcdNotReady`/`InsufficientResource` 回退）；ACR 副作用提交推迟至 Post-Commit；自发位移后发 `SelfInitiatedTeleportEvent(expectedLandingXZ, nowMs)` 重锚轨迹而不触发 `0.60y` 偏差急停。
  - 验收：`powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host; dotnet Output/Tools/CombatReplay/AEAssist4.CombatReplay.dll four-axis-bench`

- [ ] **P1.4 全职业统一 Lazy-Deadline + P95/P99 实时 RTT + 分级安全边距**
  - 范围：`src/AEAssist4.Mechanics/Async/LatencyBudgetModel.cs`、`src/AEAssist4.Mechanics/Solver/HybridAvoidanceSolver.cs`、`src/AEAssist4/Config/MechanicsSettings.cs`
  - 动作：以 P95/P99 实时 RTT（EWMA + 3σ，下限 ≥ 60ms）+ 服务端位置量化余量替代静态 `150ms`；滑步信用取保守动态值 `clamp(350..420ms - rttJitter)`；实施分级安全边距（致命/未知边缘 `0.5–0.8y`，已知几何/近战缝/黑魔纹边缘 `0.25–0.35y`）；将延迟出发推广至非炮台职业。
  - 验收：`dotnet build src/AEAssist4.Mechanics -c Release -p:Platform=x64; dotnet Output/Tools/CombatReplay/AEAssist4.CombatReplay.dll four-axis-bench`（确认 0% 可避免受击回归且行走距离下降）

---

## P2 统一契约与预报融合总线（Contracts vNext）

- [ ] **P2.1 定义 Contracts vNext 对称零分配契约并升级 ABI 版本**
  - 范围：`src/AEAssist4.CombatRoutine.Contracts/`
  - 动作：新增版本化只读 Span 视图 `EncounterForecastView`、`ActionConstraintField`（显式拆分 `MaxStationaryMs` / `EffectiveSlidecastCreditMs` / `MaxCastTimeMs`、暴露 `ForbiddenFacingArcs` / `TargetBearingInForbiddenArc` / `GazeSnapshotInMs` / `KnockbackInMs` / `MobilityGainReport`）及上行 `RotationIntentPlan`（`TopKIntents[3]`、统一 `PlannedGcdStep[8]`、4 级离散 `MobilityOfferTier`、`StationAnchorIntent`）。
  - 验收：`dotnet build AEAssist4.sln -c Release -p:Platform=x64; powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host`

- [ ] **P2.2 落地 `EncounterForecastFusionService`、`MechanicsForecastExtractor` 与 `LegacyChannelAdapter`**
  - 范围：`src/AEAssist4/Modules/Mechanics/`、`src/AEAssist4/Modules/CombatRoutine/`、`src/AEAssist4/Framework/Di/ServiceRegistrar.cs`
  - 动作：将 441 个既有副本脚本与 `strategies.json` 零重写投影为 0–6s 精确切片，与时间轴及 Boss HP 斜率融合为 `EncounterForecastView`（含伤害倒计时桥接）；提供 `LegacyChannelAdapter` 让其余 21 个内置 ACR 及外部 ACR 无感兼容运行。
  - 验收：`powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host; dotnet Output/Release/Simulator/AEAssist4.Simulator.dll --headless-smoke`

- [ ] **P2.3 升级 `.encounter.json` 至 v5 语义分布注解并瘦身 Job Timeline 控制面**
  - 范围：`acr/config/timelines/_baseline/encounters/`、`acr/tools/AEAssist4.Timeline.Validator/`、`src/AEAssist4/Modules/CombatRoutine/Timeline/`
  - 动作：为代表高难本（如 `m9s`–`m12s`、`fru`、`top`）补齐 `MoveDemand`、`DisengageWindow`、`StationDwellEnvelope`、`ControlConstraint` 与 `DamageEvent` 分布注解；更新 L1–L5 校验器；标记/收敛基线 0 调用的冗余空间/身位控制 API；异步 SIPP 边缘哈希仅在 GCD 边界/阶段切换/突发新危险时更新。
  - 验收：`dotnet build acr/AEAssist.ACR.sln -c Release -p:Platform=x64 -p:GenerateTimelineApiDocs=false; dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll --dir test/AEAssist4.Simulation/Schedules`

- [ ] **P2.4 定义 `pack.json` / `duty.meta.json` 规范并实现 `DutyDataGen migrate-layout` 与 `index`**
  - 范围：`tools/AEAssist4.DutyDataGen/`、`data/packs/_official/`、`data/drafts/`、`data/tools-assets/`
  - 动作：实现 `migrate-layout` 自动将 441 个 C# 副本脚本、76 份航点与 37 份标点按统一 `dutyKey` 归位至 `data/packs/_official/duties/<category>/<dutyKey>/`（不重写脚本内部逻辑）并拆分生成 `duty.meta.json`；实现 `index` 自动聚合生成单一 `pack.json`；将 `_bmr_drafts/`、`job-profiles/` 移入 `data/drafts/` 与 `data/tools-assets/`，将 `guides/`、`reports/`、`plans/` 剥离出运行时数据包。
  - 验收：`dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll migrate-layout --dry-run; dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll index --pack data/packs/_official; dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official`

- [ ] **P2.5 升级 `RuntimePathLayout`、`DutyDataCatalog` 与 `EncounterTimelineLoader` 支持 `Packs/` 同构布局与旧路径双读回退**
  - 范围：`src/AEAssist4/Framework/RuntimePathLayout.cs`、`src/AEAssist4.Mechanics/Declarative/DutyDataCatalog.cs`、`src/AEAssist4/Modules/CombatRoutine/Timeline/`、`build-release.bat`
  - 动作：运行时统一解析只读 `Packs/_official/` 与可写 `pluginConfigs/AEAssist4/Packs/<third-party-pack-id>/`（支持第三方内容包按文件粒度叠加覆盖）；过渡期保留旧 `Duties/` 与 `Timelines/<repo>/` 只读回退与迁移提示日志；同步更新开发期 staging 脚本。
  - 验收：`powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host; dotnet Output/Release/Simulator/AEAssist4.Simulator.dll --headless-smoke`

- [ ] **P2.6 代表高难本迁入 `Encounter.cs` / `Strategy.cs` / `jobs/_party.cs`（`[JobStrategy]`）**
  - 范围：`data/packs/_official/duties/{savage,ultimate}/`、`acr/tools/AEAssist4.Timeline.Validator/`
  - 动作：将首批代表高难本（`m9s`–`m12s`、`fru`、`top`）的阶段状态机、编舞逻辑与客观事件表拆分迁入 `Encounter.cs`、`Strategy.cs` 与可选 `encounter.events.meta.json`；将 21 份重复 `.job.json` 收敛为共享 `jobs/_party.cs` + 仅保留特化覆写的 `jobs/<acrId>.cs`；适配 L1–L5 校验器支持 `[JobStrategy]` 特性绑定。
  - 验收：`dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll validate --data data/packs/_official; dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll validate --level=all --pack data/packs/_official`

---

## P3 黑魔（BLM）与武士（SAM）标杆高手化

- [ ] **P3.1 黑魔：事件驱动 Tier-1 预算器 + 30s 双点黑魔纹评估 + 退场 `Conservative` 一刀切**
  - 范围：`acr/src/AEAssist.ACR.BlackMageAI/`、`acr/config/timelines/_baseline/jobs/ultimate/ai.blm/scripts/fru/`
  - 动作：迁移至原生 `EncounterForecastView` + `RotationIntentPlan`；以 `[now, now+CD]` P90/CVaR 余量门控替代 `BlmTurretMode.Conservative`；上线原地 30s + 魔纹移步双点停留评估；删除绝伊甸 `AtPhaseTime -> blm.reserve_instants` 等硬编码脚本。
  - 验收：`powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope acr -Class BlackMageIntentCollabP1BTests; dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr --acr=BlackMageAI --fail-below-baseline`

- [ ] **P3.2 黑魔：推广 56 B 栈上 `BlackMageMicroRollout` 至任意受限 4–6 GCD 窗**
  - 范围：`acr/src/AEAssist.ACR.BlackMageAI/BlackMageMicroRollout.cs`、`BlackMageGcdRules.cs`
  - 动作：接入时间索引 `forecast.CanHardcastAt` / `IsTargetableAt`；限定触发为 `GcdRemainingMs <= 600ms || stateHashChanged` 且 `MaxNodes <= 128`；输出完整 `PlannedGcdStep[8]` 吸附非紧急移动至天然瞬发。
  - 验收：`dotnet acr/test/AEAssist4.CombatRoutine.Benchmarks/bin/x64/Release/AEAssist4.CombatRoutine.Benchmarks.dll --output artifacts/CombatRoutineBenchmarks`（维持 `0.00 B/frame`、`Gen0/1/2 == 0`）

- [ ] **P3.3 武士：接入 `EncounterForecastView` 实现脱离闭环与 2m 防漂移**
  - 范围：`acr/src/AEAssist.ACR.SamuraiAI/`
  - 动作：以事件驱动 Tier-1 确定性规则实现居合/奥义错峰（通过 `PlannedGcdStep.CastMs` 正式接入统一 `StopFlush`）、3–8y 脱离预攒 6y 乱雪月花 / 8y 奥义、>8y 脱离自动 `夜天 → 强化燕飞 → 晓天`、20–45s 中途上天前闪/彼岸花/叶隐防漂移（不强套 DFS 树搜索）。
  - 验收：`powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope acr -Class SamuraiStrategyBenchmarkTests; dotnet Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll eval-acr --acr=SamuraiAI --fail-below-baseline; dotnet acr/test/AEAssist4.CombatRoutine.Benchmarks/bin/x64/Release/AEAssist4.CombatRoutine.Benchmarks.dll --output artifacts/CombatRoutineBenchmarks`

---

## P4 全职业推广与旧通道退场

- [ ] **P4.1 分批迁移其余 21 个内置 ACR 至 `RotationIntentPlan`**
  - 范围：`acr/src/AEAssist.ACR.*/`
  - 动作：按职能（法系 → 近战 → 治疗 → 坦克 → 远敏）分批迁移，移除对旧通道与角色隔离字段的依赖。
  - 验收：`powershell -NoProfile -ExecutionPolicy Bypass -File tools/gate/gate-run.ps1`

- [ ] **P4.2 正式下线 `LegacyChannelAdapter` 与 6 条旧碎片通道并同步现行文档**
  - 范围：`src/AEAssist4.CombatRoutine.Contracts/`、`src/AEAssist4/Modules/`、`docs/`、`AGENTS.md`
  - 动作：移除旧通道、清理 `strategies.json` 冗余编舞字段，并将最终有效架构同步并入 `docs/architecture.md`、`docs/mechanics-and-dutyflow.md` 与对应 `AGENTS.md`。
  - 验收：`powershell -NoProfile -ExecutionPolicy Bypass -File tools/gate/gate-run.ps1; powershell -NoProfile -ExecutionPolicy Bypass -File docs/conventions/check-agents-chains.ps1; openspec validate --all --strict`

- [ ] **P4.3 正式下线旧 `Duties/` 与 `Timelines/` 双头路径回退及 `acr/config/timelines/` 旧目录**
  - 范围：`src/AEAssist4/Framework/RuntimePathLayout.cs`、`build-release.bat`、`tools/package-dalamud-release.ps1`、`data/duties/`、`acr/config/timelines/`、`docs/mechanics-and-dutyflow.md`、`data/packs/` 文档
  - 动作：确认内置与社区包均完成迁移后移除旧路径只读回退代码、旧目录与双头分发逻辑；发布包仅分发 `Packs/_official/`；同步更新打包脚本与现行文档。
  - 验收：`powershell -NoProfile -ExecutionPolicy Bypass -File tools/gate/gate-run.ps1; powershell -NoProfile -ExecutionPolicy Bypass -File docs/conventions/check-agents-chains.ps1; openspec validate --all --strict`
