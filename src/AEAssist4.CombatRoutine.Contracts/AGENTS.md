# CombatRoutine Contracts — ACR 与宿主的 ABI

独立 ABI（`net10.0`）：纯值、接口、枚举与时间轴解析/校验/查询类型，仅 `ProjectReference` 引用 `AEAssist4.Analyzers`。加载期经 `CombatRoutineContractVersion`（`Current = 2`、`MinSupported = 1`）与 `CombatRoutinePackageAttribute.ContractVersion` 握手。

## 本目录顶层类型与直属子目录

直属 `.cs`：
- `AuthoringContracts.cs` — `RotationUi`、`UiControl`/`UiControlKind`、`UiOption`、`UiDependency`/`UiDependencyOperator`、`Binding`/`BindingKind`、`NamedSettingMutation`、`NamedSettingPreset`、`RotationChangelogEntry`、`RotationHotkey`、`HotkeyChord`/`HotkeyConsumePolicy`、`OverlayPane`/`OverlayPaneKind`、`SettingValue`/`SettingValueKind`、`SettingsOwner`、`HostPreferenceKey`/`HostPreferenceRead`/`HostPreferenceReadKind`、`CustomOpenerStep`。
- `FrameworkAoe.cs` / `FrameworkBurst.cs` / `FrameworkInterrupt.cs` / `FrameworkHostCommands.cs` — `FrameworkAoe`（`aoe.on`/`off`）、`FrameworkBurst`（`burst.on`/`off`）、`FrameworkInterrupt`（`interrupt.on`/`off`）、`FrameworkHostCommands`（`host.sprint`/`potion`/`face.away`、`TryResolveFaceAwayDuration`、`All`）。
- `SettingsExt.cs` — `CallbackContextSettingsExtensions`、`SettingAccessException`；`VirtualKeys.cs` — `VirtualKeys`。

直属子目录：
- `Identity/` — `PackageIdentity`、`CombatRoutineContractVersion`、`CombatRoutinePackageAttribute`、`JobId`、`JobRole`、`PartyPosition`/`PartyPositionMask`/`PartyPositionExtensions`。
- `Callback/` — `ICallbackContext`（`TrySetFact`/`SetFact`、默认 `PublishMobilityLease`/`ClearMobilityLease`）/`IResolverContext`/`INamedCommandContext`/`ICustomUiTabContext`/`IAcrPanelContext`、`HostCombatControls`（`IHostCombatControls`/`HostCombatToggle`/`HostToggleState`/`HostToggleRestriction`/`HostDutyModeState`/`HostCombatRunState`/`HostSettingWriteOutcome`/`HostSettingWriteResult`）、`ICustomUiTab`、`IAcrStandalonePanel`、`INamedValueSink`、`ResolverCallback`。
- `CombatFrame/` — `CombatFrame`、`ICombatFrame`（`HoldCasts`、`HasAnyDispellableStatus`）、`FrameQuery`（`CannotHardcast`）、`FrameIndex`、`Availability`、`ActionState`、`BlockedTargets`、`CasterMobilityHints`（88B `StationAnchor`）、`CasterMoveCommitment`、`MeleePositionalPlan`（112B / 8-step + `IMeleePositionalPlanChannel`）、`MeleePositionalFeedback`（40B，含前瞻 `SafeSectorsAtHorizonMask`/`HorizonRecommendedSide`/`StepSafeMask`/`HorizonPositionalEtaMs`）、`MovementPlanIntent`、`WorldHints`（含 `MeleePositional` 与 `NextRaidwideInMs`/`NextTankBusterInMs`/`NextPersonalDamageInMs`/`NextGuaranteedSelfDamageInMs`）、`EnemyList`、`ExecutionHistory`、`PriorityRequest`、`Events`（`CombatEventKind` `0..18`，`CombatEvent` 可选 `AuxiliaryValue`）、`Encounter`、`HeaderAndSnapshots`（`EntitySnapshot.IsOmnidirectional`）、`TargetMemory`、`TargetSelection`。
- `CombatFrame/JobGauge/` — `JobGaugeKind`（23 职业）、`JobGaugePayload`、22 个非托管 `XxxGauge`（含 `BeastmasterGauge`）。
- `Rotation/` — `Rotation` builder、`RotationContentKind`、`RotationFacts`、`RotationMetadata`、`RotationValues`（`ActionCatalog.TryGetEntry`）、`RotationPlanValues`、`IntentBuild`、`CommandSpec`/`CommandParameterSpec`、`AcrCapabilityManifest`、`AcrTimelineApiDocument`、`MitigationRequest`/`DamageMarkerKind`/`MitigationAction`/`MitigationCallback`、`AoeTargeting`。
- `Plan/` — `PlanDefinition` 及步骤/激活策略纯值；`Timing/` — `ICombatRoutineClock`（帧内微秒单调时钟）。
- `Geometry/` — `Geometry`、`AoeShapes`（`AoeCircle`/`AoeCone`/`AoeRect`）、`AoeShapeExtensions`、`AoeTargetingQuery`；朝向角 `f` 遵循 `(sin f, 0, cos f)`。
- `Hosting/` — `ICombatRoutineHostAbilities`（`Services`/`Commands`/`Ipc`/`Chat`/`Log`）、`IFaceAwayControl`、`IOwnStatusControl`、`ChatCommandHandler`/`IpcMessageHandler`；`Services.Get<T>()` 不匹配返 null。
- `Mobility/` — `IMobilityLeaseChannel`、`IMobilityLeaseSink`（零分配位移租约仲裁契约）。
- `Properties/` — `AssemblyInfo.cs`（向 `AEAssist4` 与 `AEAssist4.CombatRoutine.Tests` 暴露 internal）。
- `Timeline/` — schema v4 数据/校验/查询：`TimelineSchedule`（含 `PositionalLocks`）、`TimelineSegment`、`TimelineTarget`/`TimelineTargetRole`、`TimelineBurstWindow`/`TimelineBurstMode`/`TimelineBurstPolicy`/`TimelineBurstState`、`TimelineDotBlacklistEntry`、`TimelineDowntimeForecast`、`TimelineEncounterEvent`（`Kind`/`DamageType`/`Severity`/`PositionalLock`）、`TimelinePositionalLock`/`TimelineEventPositionalLock`、`TimelineLocale`、`TimelinePhaseGraph`（`TimelinePhase` 含 `ExpectedDurationMs`/`PositionalLocks`、`TimelinePhaseTriggerKind` `0..17`、`TimelineCastStage`、`VoiceLine.YellId`）、`TimelinePhaseState`、`TimelineValue`/`TimelineValueKind`、`TimelineInterval`、`TimelineWindowFlags`、`TimelineScheduleHash`、`TimelineResponseWindows`/`TimelineResponsePayload`、`TimelineRepositoryLayout`（`TimelineRepositoryInfo`/`TimelineRepositoryManifest`/`TimelineRepositoryJsonContext`）、`ICombatTimeline`、`TimelineScheduleReader`（错抛 `FormatException`）、`TimelineDocumentValidator`、`CombatTimeline`（`PlayerDead`→`ActionLocked`；`IsInside` 兼查顶层与阶段窗口）。
- `Timeline/Scripting/` — `ITimelineJobScript`、`ITimelineJobPlan`、`ITimelineWatchBuilder`、`ITimelineCommandConfirmBuilder`、`ITimelineJobContext`（默认 `GrantMobilityLease`/`RevokeMobilityLease`/`ReserveTrueNorth`/`PlanTrueNorthWindow`/`SetTrueNorthPolicy`）、`ITimelineBlackboard`/`ITimelineBlackboardRead`/`ITimelineTurretGuidanceChannel`/`ITimelinePositionalGuidanceChannel`（`TimelinePositionalGuidanceSnapshot` 280B）/`TimelineBlackboardTypes`（`TimelineSpatialMarker`/`TimelinePartyBitMask`/`TimelineBlackboardChangeEvent`）、`TimelineOptionDefinition`、`TimelineAnchor`、`TimelineStatusScope`、`TimelineActionCallback`、`TimelinePollingCallback`、`TimelineFrameQuery`、`TimelineScriptMetadata`、`ITimelineEncounterScript`、`ITimelineEncounterPlan`、`ITimelineEncounterSensorBuilder`、`ITimelineEncounterContext`、`TimelineEncounterSensorCallback`。

## 作者面契约

- `EntitySnapshot.IsInvincible` 只限制输出。`TargetSelection.Collect` 排除无敌目标，`Admit` 保留通用准入。机制和减伤需要计入无敌目标时，向 `FrameQuery.HasAttackableTarget` 或 `CountHostileHits` 传入 `includeInvincible: true`。
- 每入口 DLL 暴露唯一 `IRoutinePackage` 并标 `[assembly: CombatRoutinePackage("...", ContractVersion = CombatRoutineContractVersion.Current)]`；`RotationUi` 扩展走具名 `init`。
- `BindingKind`：`Command`/`Mutation`/`PriorityRequest`/`Preset`；mutation 写固定值，带时长动作走命令；标签走 i18n key，自绘页签走 `ICustomUiTab`。
- 包内嵌 `loc/en.json` 与 `loc/zh-CN.json`（`LogicalName = <程序集>.loc.<lang>.json`），缺 `zh-CN` 回退 `en`，缺 key 原样显示并告警；禁跨帧缓存 `Resolve`。
- 强类型设置读取（`ReadBool`/`ReadInt`/`ReadFloat`/`ReadString`/`ReadOption`/`ReadStringList`/`ReadSteps`）缺失或类型错抛 `SettingAccessException`；列表整表替换。
- 单调时间用 `*Ms` `long`；未知事实用 nullable + `Availability`；`CanonicalId == 0` 仅用于宿主解析药水。
- `TrySetFact` 挂载 `INamedValueSink` 时写入返 `true` 否则 `false`；`SetFact` 未挂载抛 `InvalidOperationException`。
- `CombatFrame`/借用集合/callback context 仅当次回调有效，禁跨帧或 `static` 缓存；宿主服务在 `Start(host)` 获取、`Stop()` 退订。

## 量谱载荷（`CombatFrame/JobGauge/`）

- `JobGaugeKind` 覆盖 23 战斗职业；青魔无槽位（`HasSlotForKind` 恒 false）。
- `JobGaugePayload`（`SchemaVersion = 1`）：`[StructLayout(LayoutKind.Explicit)]` `JobGaugeUnion` + `_filledMask`（`SizeOf <= 64B`），单帧至多一槽位且与 `Kind` 一致；`Bard` 在三参构造与 `Deconstruct`，其余 21 职业走具名 `init`。

## 验证

```powershell
dotnet build src/AEAssist4.CombatRoutine.Contracts -c Debug -p:Platform=x64
dotnet build test/AEAssist4.CombatRoutine.Tests -c Debug -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -automated -noColor -class "*Contracts*" -class "*HotPathAndRegistryTests"
```
