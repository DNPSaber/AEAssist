# CombatRoutine Contracts — ACR 与宿主的 ABI

独立 ABI（`net10.0`）：纯值、接口、枚举与时间轴解析/校验/查询类型，仅 `ProjectReference` 引用 `AEAssist4.Analyzers`。加载期经 `CombatRoutineContractVersion`（`Current = 3`、`MinSupported = 1`）与 `CombatRoutinePackageAttribute.ContractVersion` 握手；未显式写 `ContractVersion` 命名参数按 v1，v3 协作能力须显式声明。

## 本目录顶层类型与直属子目录

直属 `.cs`：
- `AuthoringContracts.cs` — `RotationUi`、`UiControl`/`UiControlKind`、`UiOption`、`UiDependency`/`UiDependencyOperator`、`Binding`/`BindingKind`、`NamedSettingMutation`、`NamedSettingPreset`、`RotationChangelogEntry`、`RotationHotkey`/`HotkeyChord`/`HotkeyConsumePolicy`、`OverlayPane`/`OverlayPaneKind`、`SettingValue`/`SettingValueKind`、`SettingsOwner`、`HostPreferenceKey`/`HostPreferenceRead`、`CustomOpenerStep`。
- `FrameworkAoe.cs` / `FrameworkBurst.cs` / `FrameworkInterrupt.cs` / `FrameworkHostCommands.cs` — `FrameworkAoe`/`FrameworkBurst`/`FrameworkInterrupt`/`FrameworkHostCommands`（`aoe.on`/`burst.on`/`interrupt.on`/`host.sprint`/`potion`/`face.away`、`TryResolveFaceAwayDuration`、`All`）。
- `SettingsExt.cs` — `CallbackContextSettingsExtensions`、`SettingAccessException`；`VirtualKeys.cs` — `VirtualKeys`。

直属子目录：
- `Identity/` — `PackageIdentity`、`CombatRoutineContractVersion`、`CombatRoutinePackageAttribute`、`JobId`、`JobRole`、`PartyPosition`（含 Mask/Extensions）。
- `Callback/` — `ICallbackContext`（`TrySetFact`/`SetFact`、`PublishMobilityLease`/`ClearMobilityLease`）/`IResolverContext`/`INamedCommandContext`/`ICustomUiTabContext`/`IAcrPanelContext`、`HostCombatControls`（含运行状态写入）、`HostHotkeyBindings`（当前循环绑定与共享录制）、`HostMechanicsControls`（机制 JSON 配置与状态）、`ICustomUiTab`、`IAcrStandalonePanel`、`INamedValueSink`、`ResolverCallback`。
- `CombatFrame/` — `CombatFrame`、`ICombatFrame`（`HoldCasts`、`HasAnyDispellableStatus`、`TimingProjection`）、`EncounterTimingProjection`、`FrameQuery`、`FrameIndex`、`Availability`、`ActionState`、`BlockedTargets`、`CasterMobilityHints`、`CasterMoveCommitment`、`MeleePositionalPlan`、`MeleePositionalFeedback`、`MovementPlanIntent`、`WorldHints`、`EnemyList`、`ExecutionHistory`、`PriorityRequest`、`Events`、`Encounter`、`HeaderAndSnapshots`、`TargetMemory`、`TargetSelection`；子目录 `JobGauge/` 含 `JobGaugeKind`（23 职业）、`JobGaugePayload` 与 22 个非托管 `XxxGauge`（含 `BeastmasterGauge`）。
- `Rotation/` — `Rotation` builder、`RotationContentKind`、`RotationFacts`、`RotationMetadata`、`RotationValues`、`IntentBuild`、`CommandSpec`/`CommandParameterSpec`、`AcrCapabilityManifest`、`AcrTimelineApiDocument`、`MitigationRequest`/`DamageMarkerKind`/`MitigationAction`/`MitigationCallback`、`AoeTargeting`。
- `Collaboration/` — v3 协作契约：`DecisionView`（`Forecast`/`Constraints` 经 `IEncounterForecastSource` 投影，无来源/故障保留未知；含 `InvocationKey`/`ExecutionEpoch`/`SettingsRead`）、`ActionConstraintView`、`EncounterForecastView`（`ForecastLimits`/`ForecastWindow*`/`ForecastEventKey`/`ForecastQuery`/`ForecastEvidence`；查询 `Query`/`CanHardcastAt`/`IsTargetableAt`）、`Candidate`/`CandidateBatch`/`CandidateWriter`/`CandidateWriteError`（≤3 项、同 lane、局部 ID 唯一、键在目录内）、`CandidateBuildCallback`/`CandidateAcceptedCallback`/`CandidateRegistration`、`AcceptedCandidate`/`FrozenTarget`、`PlannedGcdPlan`/`PlannedGcdStep`、`StationPreference`、`OutlookPlan`/`OutlookCallback`。`WithCandidates` 附加同键普通 `Gcd:<name>`/`Ogcd:<name>` resolver（每键一次；重复/悬空/错误 lane/空回调在 `Freeze` 整批拒绝）；`WithOutlook` 声明纯前瞻（只读预告不建冻结）；冻结面读 `FrozenRotation.CandidateRegistrations`/`Outlook`。
- `Plan/` — `PlanDefinition` 及步骤/激活策略纯值；`Timing/` — `ICombatRoutineClock`（帧内微秒单调时钟）。
- `Geometry/` — `Geometry`、`AoeShapes`（`AoeCircle`/`AoeCone`/`AoeRect`）、`AoeShapeExtensions`、`AoeTargetingQuery`；朝向角 `f` 遵循 `(sin f, 0, cos f)`。
- `Hosting/` — `ICombatRoutineHostAbilities`（`Services`/`Commands`/`Ipc`/`Chat`/`Log`）、`IFaceAwayControl`、`IOwnStatusControl`、`ChatCommandHandler`/`IpcMessageHandler`；`Services.Get<T>()` 不匹配返 null。
- `Mobility/` — `IMobilityLeaseChannel`、`IMobilityLeaseSink`（零分配位移租约仲裁契约）、`OutlookCastPreview`/`IOutlookCastPreviewChannel`（只读停步预告，非承诺/不证明停稳）。
- `Properties/` — `AssemblyInfo.cs`（向 `AEAssist4` 与 `AEAssist4.CombatRoutine.Tests` 暴露 internal）。
- `Timeline/` — `ForecastCastProfile` 校验并索引 `liveCasts`。schema v4 数据/校验/查询：`TimelineSchedule`、`TimelineSegment`、`TimelineTarget`/`TimelineTargetRole`、`TimelineBurst*`、`TimelineDotBlacklistEntry`、`TimelineDowntimeForecast`、`TimelineEncounterEvent`、`TimelinePositionalLock`/`TimelineEventPositionalLock`、`TimelineLocale`、`TimelinePhaseGraph`/`TimelinePhaseState`、`TimelineValue`/`TimelineValueKind`、`TimelineScheduleHash`、`TimelineResponseWindows`/`TimelineResponsePayload`、`TimelineRepositoryLayout`、`ICombatTimeline`、`TimelineScheduleReader`（错抛 `FormatException`）、`TimelineDocumentValidator`、`CombatTimeline`（`PlayerDead`→`ActionLocked`；`IsInside` 兼查顶层与阶段窗口）、`TimelineEarlyPolicy*`、`ForecastAnnotation`；`EarlyPolicies` 与伴随 `<slug>.forecast.json` v1 不入 `TimelineScheduleHash`。子目录 `Scripting/` 含 `ITimelineJobScript`/`ITimelineJobPlan`/`ITimelineWatchBuilder`/`ITimelineCommandConfirmBuilder`/`ITimelineJobContext`/`ITimelineBlackboard*`/`ITimelineTurretGuidanceChannel`/`ITimelinePositionalGuidanceChannel`/`TimelineOptionDefinition`/`TimelineAnchor`/`TimelineStatusScope`/`TimelineActionCallback`/`TimelinePollingCallback`/`TimelineFrameQuery`/`TimelineScriptMetadata`/`ITimelineEncounter*`。

## 作者面契约

- `EntitySnapshot.IsInvincible` 只限制输出。`TargetSelection.Collect` 排除无敌目标，`Admit` 保留通用准入。机制和减伤需要计入无敌目标时，向 `FrameQuery.HasAttackableTarget` 或 `CountHostileHits` 传入 `includeInvincible: true`。
- 每入口 DLL 暴露唯一 `IRoutinePackage` 并标 `[assembly: CombatRoutinePackage("...", ContractVersion = CombatRoutineContractVersion.Current)]`；`RotationUi` 扩展走具名 `init`。
- `BindingKind`：`Command`/`Mutation`/`PriorityRequest`/`Preset`；mutation 写固定值，带时长动作走命令；标签走 i18n key，自绘页签走 `ICustomUiTab`。
- 包内嵌 `loc/en.json` 与 `loc/zh-CN.json`（`LogicalName = <程序集>.loc.<lang>.json`），缺 `zh-CN` 回退 `en`，缺 key 原样显示并告警；禁跨帧缓存 `Resolve`。
- 强类型设置读取（`ReadBool`/`ReadInt`/`ReadFloat`/`ReadString`/`ReadOption`/`ReadStringList`/`ReadSteps`）缺失或类型错抛 `SettingAccessException`；列表整表替换。
- 单调时间用 `*Ms` `long`；未知事实用 nullable + `Availability`；`CanonicalId == 0` 仅用于宿主解析药水。
- `WorldHints.MaxStationaryMs` 为同源纯驻留上限（已扣行程/必等/退出余量，无滑步信用，未知 null）；`MaxCastTimeMs` 保持保守语义，`ICombatFrame` 默认返回空提示；v3 `ActionConstraintView` 与预报合并只收紧、未知不放宽。
- `TrySetFact` 挂载 `INamedValueSink` 时写入返 `true` 否则 `false`；`SetFact` 未挂载抛 `InvalidOperationException`。
- `CombatFrame`/借用集合/callback context 仅当次回调有效，禁跨帧或 `static` 缓存；宿主服务在 `Start(host)` 获取、`Stop()` 退订。

## 量谱载荷（`CombatFrame/JobGauge/`）

- `JobGaugeKind` 覆盖 23 战斗职业；青魔无槽位（`HasSlotForKind` 恒 false）。
- `JobGaugePayload`（`SchemaVersion = 1`）：`[StructLayout(LayoutKind.Explicit)]` `JobGaugeUnion` + `_filledMask`（`SizeOf <= 64B`），单帧至多一槽位且与 `Kind` 一致；`Bard` 在三参构造与 `Deconstruct`，其余 21 职业走具名 `init`。

## 验证

```powershell
dotnet build test/AEAssist4.CombatRoutine.Tests -c Release -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Release/AEAssist4.CombatRoutine.Tests.dll -automated -noColor -class "*Contracts*" -class "*HotPathAndRegistryTests"
```
