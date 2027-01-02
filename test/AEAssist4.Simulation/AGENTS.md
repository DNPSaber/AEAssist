# AEAssist4.Simulation — 模拟战斗世界

模拟世界库（`net10.0-windows`，无 `OutputPath`），当前直接引用 Core（`AEAssist4`）及 `Contracts`、`Jobs`、`CombatReplay.Core`（继承编译期引用；Dalamud 对象替身集中在 `AEAssist4.Simulator.Mocks`）。唯一持有模拟可变战斗状态：虚拟时钟推进，经 `ICombatFrameSnapshotSource` 回填帧、`IMemApiAction` 应答动作。默认从只读 `JobCatalog` 解析职业数据与钩子；`SimulatedCombatWorld(JobId, IJobWorld)` 仅覆盖当前实例；每世界独立创建量谱模型。详见 [fixture 指南](../../docs/combat-routine-simulator-fixtures.md)。

## 目录与直属类型

| 子目录 | 职责 |
|---|---|
| `Profiles/` | 机制 profile 证据：`MechanicsEvidence`、`MechanicsUnresolved` |
| `Schedules/` | Boss 时间轴模型与 JSON：`FightScheduleFile`、`lindwurm`/`m1s`/`m2s`/`m3s`/`m4s1`/`m4s2` 及 `responses/` 应对轴参考数据 |
| `Melee/` | 职业无关近战副本驱动器：`MeleeEncounterDriver`、`MeleeEncounterScenario`、`MeleeEncounterPresets`、`MeleeEncounterReport`（配合根级 `MovementImperfectionProfile` 支持确定性种子不完美走位） |
| `Replay/` | 上游日志回放驱动：`ReplayWorldPlayer`（消费 `AEAssist4.CombatReplay.Core` 的 `ReplayFightTimeline`）、`ReplayWorldSchedule`、`ReplayWorldPhaseVisit` |

直属 `.cs` 顶层类型：
- 世界与时基：`SimulatedCombatWorld`（`sealed partial`）、`SimulationMode`（`Full`/`MechanicsOnly` 无伤害模式）、`VirtualClock`、`SimEntity`、`SimulatedPlayer`、`SimObjectKind`、`StatusRuntime`、`SimulatedActionUseRecord`、`QueuedFire`、`QueueBlocker`、`DiagnosticDamageEvent`、`DiagnosticStatusEvent`、`DiagnosticStatusChange`、`MovementImperfectionProfile`（含 `DeterministicSimRng`）、`ProfileFingerprint`
- 事件：`WorldEvent`、`WorldEventKind`、`WorldEventQueue`
- 属性与队伍：`SimulatedCombatStats`、`SimulatedHitRates`、`SimulatedPartySpec`、`SimulatedSupportWindow`
- 时间轴与布局：`FightSchedule`、`FightSegment`、`FightWindow`、`FightSchedules`、`FightScheduleLayout`、`TargetKeyframe`、`WorldTimelineTarget`

动作规格（`SimulatedActionSpec`）、量谱（`JobGaugeModel`）、状态/proc（`SimulatedAppliedStatus`/`SimulatedProcScript`/`SimulatedStatusProcChannel`）与钩子（`IJobSimulationHooks`）定义在 `AEAssist4.Jobs`。

## 推进、事件队列与动态扩容

- `Advance(deltaMs)` 是唯一时间演化入口（负值抛异常）；`AdvanceToNextEvent`/`AdvanceToNextStop` 按离散事件点停驻（`SimulatedCombatWorld.Events`）。
- 按切点（目标时刻/下一事件/最早排队出手）分段推进：先线性结算再批处理该时刻事件，整批完后调 `FireDueQueued`（`AdvanceUntil`）。`AdvanceCore` 顺序：时钟 → `CombatElapsedMs`（仅 `IsInCombat`）→ 倒计时 → 队伍 → 时间轴 → 复唱 → 动画锁 → 咏唱 → 状态 → `FinalizeTimelineTargets` → 量谱 → 道具复唱。
- `WorldEventQueue` 全序 `(TimeMs, Kind, SourceOrdinal, Sequence)`（`Compare`），满足 `EmittedEvents == ConsumedEvents + PendingEvents`；不读墙钟、不并行，随机数仅走 `SimulatedProcSampler`。
- 动态扩容与开关：`WorldEventQueue` 初始 `InitialEventCapacity`（`1024`）倍增至 `EventCapacity`（`32768`）；`_landings`/`_effectLandings` 初始 `InitialLandingCapacity`（`256`）倍增至 `EventCapacity`，并通过空闲链表 + 代次校验复用槽位。`_damageLog`/`_useLog`/`_useTargetLog`/`_queuedFires`/`_statusTimeline` 均上限 `MaxDamageLogEntries`（`65_536`，满截前 1/4）；`RecordDiagnostics` 默认 `true`，置 `false` 关闭 `_damageLog`/`UseLog`/`UseTargetLog`/`QueuedFires` 追加。

## 帧回填与定长表

- 零分配热路径：实体（`EntityCapacity = 256`）、队伍（`PartyCapacity = 8`）、状态（`StatusCapacity = 512`）、技能表（`SpecCapacity = 128`）、复唱组（`RecastCapacity = 64`）用预分配定长数组 + `Span` 回填。`FixedTable` 用 `where TKeySelector : struct, IKeySelector<T, TKey>` 让 JIT 特化内联，满表抛异常。
- `SourceLoss` 整体报不可用：`ReadPlayer()` 返回 `null`，`TryCopy*` 返回 `false` 且 `count = 0`，`CopyEvents` 报 `Unavailable`；`TryCopyEntities` 中玩家实体以 `_player` 对齐 `DataId`/`Category`。

## 动作、真机落差与边界

- 技能表由 setup 按 `IJobWorld.ActionsForLevel` 声明；表外动作 `IsReady = false`、冷却 `+∞`，提交失败写 `LastFailureActionId`/`LastFailureReason`；`RecastState` 语义对齐 `Framework/MemApi/AGENTS.md`。
- **与真机落差**：(1) `IsUnlocked` 与 `IsLevelEnough` 同源（表内存在 + `EffectivePlayerLevel >= spec.Level`）；(2) `PutOnRecast`/`PutItemOnRecast` 仅在 setup 铺状态不写历史（`ActionRequests`/动作序号/`LastActionId`/待投递事件不动）。
- 提交与结算：`ReadActionQueue` 与 `CanQueueGcd` 对齐 `MemApiAction`；瞬发即时结算，咏唱在 `CastComplete` 结算（扣 MP、`GaugeEffects`、捕获 DoT 快照并以 `StatusLandDelayMs = 300` 入队、`_gaugeRules`、直伤/AoE、连击、`ApplyAfterAction`、推进序号并施加 `PostCastAnimationLockMs = 100`），滑步窗（`SlidecastWindowMs = 500`）外移动、锁行动、死亡或目标失效打断咏唱（`TryUseActionCore`/`SettleActionEffects`）。
- 职业钩子与自管量谱：`IJobSimulationHooks` 经 `HookWorldViewAdapter`/`HookWorldMutatorAdapter` 介入条件、复唱与结算后回调（`ResolveJobTiming`）；自定义量谱槽经 `TryReadCustomGaugeField`/`TryWriteCustomGaugeField` 读写并按 `CustomGaugeFields` 校验。
- 队伍与时间轴：`SimulatedPartySpec` 分记 `PartyDamage`/`PartyBaseDamage`/`PartyBuffDamage`，支援窗 `PartySupportActive` 锚定 `CombatElapsedMs`；`FightSchedule` 四标志正交（`Untargetable`/`Invulnerable`/`ActionLocked`/`PlayerDead`），累计 `ForcedIdleMs`/`InvulnerableMs`/`UntargetableMs` 与复活 30s 恢复窗（`RecoveryWindowMs = 30_000`）；`AoeRadiusYalms > 0` 触发范围直伤（`DealAoeSplash`）、可选扇形与范围状态。`CopyEvents` 同时输出 NPC 读条（`StartNpcCast`/`CancelNpcCast`/`SetEntities` 差分产 `CastStarted`/`CastFinished`/`CastCancelled`/`ActionEffect`）与状态变化（`ApplyNpcStatus`/`RemoveNpcStatus`/`SetStatuses` 差分及到期/清除产 `StatusApplied`/`StatusRemoved`），`AdvancePhaseGraph` 与 `EncounterPhaseTracker` 对齐 `ActionEffect`/`StatusChanged`/`ActorDespawn`/`Occurrence` 及 `All(HpBelow, TargetableChanged)` 同实例退场判定。
- **空集合与不模拟边界**：未调 `SetEnemyList` 时敌对列表默认取“在场 + `IsHostile` + 未死”，`SetEnemyList([])` 显式覆盖为**无敌人**，`Reset` 恢复；`DeclareLineOfSightBlocked` 使 `CheckActionRange` 报 `LineOfSightBlocked`。不做减伤公式、不扣 ledger 伤害到 HP、不内嵌职业数据/上界、不模拟队友循环、不触游戏内存。

## 验证

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .agents/scripts/verify.ps1 -Scope host -Class AEAssist4.CombatRoutine.Tests.SimulatedCombatWorldCoreTests
# 或手动：
dotnet build test/AEAssist4.Simulation -c Release -p:Platform=x64
dotnet build test/AEAssist4.CombatRoutine.Tests -c Release -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -noColor -class AEAssist4.CombatRoutine.Tests.SimulatedCombatWorldCoreTests
```
