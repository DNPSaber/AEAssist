# CombatRoutine Contracts — ACR 与宿主的 ABI

独立 ABI（`net10.0`）：纯值、接口、枚举与时间轴解析/校验/查询类型，仅 `ProjectReference` 引用 `AEAssist4.Analyzers`。加载期经 `CombatRoutineContractVersion`（`Current = 3`、`MinSupported = 1`）与 `CombatRoutinePackageAttribute.ContractVersion` 握手；未显式写 `ContractVersion` 命名参数按 v1，v3 协作能力须显式声明。

## 本目录顶层类型与直属子目录

直属 `.cs`：
- `AuthoringContracts.cs` — `RotationUi`、`UiControl`、`UiOption`、`UiDependency`、`Binding`/`BindingKind`、`NamedSettingMutation`、`NamedSettingPreset`、`RotationChangelogEntry`、`RotationHotkey`、`OverlayPane`、`SettingValue`/`SettingValueKind`、`SettingsOwner`、`CustomOpenerStep`。
- `FrameworkAoe.cs` / `FrameworkBurst.cs` / `FrameworkInterrupt.cs` / `FrameworkHostCommands.cs` — `FrameworkAoe`/`FrameworkBurst`/`FrameworkInterrupt`/`FrameworkHostCommands`（`aoe.on`/`burst.on`/`interrupt.on`/`host.sprint`/`potion`/`face.away`、`TryResolveFaceAwayDuration`、`All`）。
- `SettingsExt.cs` — `CallbackContextSettingsExtensions`、`SettingAccessException`；`VirtualKeys.cs` — `VirtualKeys`。

直属子目录：
- `Identity/` — `PackageIdentity`、`CombatRoutineContractVersion`、`CombatRoutinePackageAttribute`、`JobId`、`JobRole`、`PartyPosition`（含 Mask/Extensions）。
- `Callback/` — `ICallbackContext`（`TrySetFact`/`SetFact`、`PublishMobilityLease`/`ClearMobilityLease`）/`IResolverContext`/`INamedCommandContext`/`ICustomUiTabContext`/`IAcrPanelContext`、`HostCombatControls`（`IHostCombatControls` 等）、`ICustomUiTab`、`IAcrStandalonePanel`、`INamedValueSink`、`ResolverCallback`。
- `CombatFrame/` — `CombatFrame`、`ICombatFrame`（`HoldCasts`、`HasAnyDispellableStatus`）、`FrameQuery`、`FrameIndex`、`Availability`、`ActionState`、`BlockedTargets`、`CasterMobilityHints`、`CasterMoveCommitment`、`MeleePositionalPlan`、`MeleePositionalFeedback`、`MovementPlanIntent`、`WorldHints`、`EnemyList`、`ExecutionHistory`、`PriorityRequest`、`Events`、`Encounter`、`HeaderAndSnapshots`、`TargetMemory`、`TargetSelection`。
- `CombatFrame/JobGauge/` — `JobGaugeKind`（23 职业）、`JobGaugePayload`、22 个非托管 `XxxGauge`（含 `BeastmasterGauge`）。
- `Rotation/` — `Rotation` builder、`RotationContentKind`、`RotationFacts`、`RotationMetadata`、`RotationValues`、`IntentBuild`、`CommandSpec`/`CommandParameterSpec`、`AcrCapabilityManifest`、`AcrTimelineApiDocument`、`MitigationRequest`/`DamageMarkerKind`/`MitigationAction`/`MitigationCallback`、`AoeTargeting`。
- `Collaboration/` — v3 加法协作契约：`DecisionView`（`Forecast`/`Constraints` 经 `IEncounterForecastSource` 投影；无来源/故障保留未知；`InvocationKey`/`ExecutionEpoch`/`SettingsRead`）、`ActionConstraintView`、`EncounterForecastView`（`ForecastViews.cs`：`ForecastLimits`/`ForecastWindow`/`ForecastWindowList`/`ForecastEventKey`/`ForecastQuery`/`ForecastEvidence`；查询 `Query`/`CanHardcastAt`/`IsTargetableAt`）、`Candidate`/`CandidateBatch`/`CandidateWriter`/`CandidateWriteError`（≤3 项、同 lane、局部 ID 唯一、键在目录内）、`CandidateBuildCallback`/`CandidateAcceptedCallback`/`CandidateRegistration`、`AcceptedCandidate`/`FrozenTarget`、`PlannedGcdPlan`/`PlannedGcdStep`、`StationPreference`、`OutlookPlan`/`OutlookCallback`。`WithCandidates` 附加同键普通 `Gcd:<name>`/`Ogcd:<name>` resolver（每键一次；重复/悬空/错误 lane/空回调在 `Freeze` 整批拒绝）；`WithOutlook` 声明纯前瞻；冻结面读 `FrozenRotation.CandidateRegistrations`/`Outlook`。B09 已接候选 build/accepted 调度；B12/B13 已接 `InvokeOutlook` 调度（只读预告不建冻结）。
- `Plan/` — `PlanDefinition` 及步骤/激活策略纯值；`Timing/` — `ICombatRoutineClock`（帧内微秒单调时钟）。
- `Geometry/` — `Geometry`、`AoeShapes`（`AoeCircle`/`AoeCone`/`AoeRect`）、`AoeShapeExtensions`、`AoeTargetingQuery`；朝向角 `f` 遵循 `(sin f, 0, cos f)`。
- `Hosting/` — `ICombatRoutineHostAbilities`（`Services`/`Commands`/`Ipc`/`Chat`/`Log`）、`IFaceAwayControl`、`IOwnStatusControl`、`ChatCommandHandler`/`IpcMessageHandler`；`Services.Get<T>()` 不匹配返 null。
- `Mobility/` — `IMobilityLeaseChannel`、`IMobilityLeaseSink`（零分配位移租约仲裁契约）、`OutlookCastPreview`/`IOutlookCastPreviewChannel`（只读停步预告，非承诺/不证明停稳）。
- `Properties/` — `AssemblyInfo.cs`（向 `AEAssist4` 与 `AEAssist4.CombatRoutine.Tests` 暴露 internal）。
- `Timeline/` — schema v4 数据/校验/查询：`TimelineSchedule`、`TimelineSegment`、`TimelineTarget`/`TimelineTargetRole`、`TimelineBurst*`（Window/Mode/Policy/State）、`TimelineDotBlacklistEntry`、`TimelineDowntimeForecast`、`TimelineEncounterEvent`、`TimelinePositionalLock`/`TimelineEventPositionalLock`、`TimelineLocale`、`TimelinePhaseGraph`（含 Phase/TriggerKind）、`TimelinePhaseState`、`TimelineValue`/`TimelineValueKind`、`TimelineScheduleHash`、`TimelineResponseWindows`/`TimelineResponsePayload`、`TimelineRepositoryLayout`（已退役，仅ABI保留）、`ICombatTimeline`、`TimelineScheduleReader`（错抛 `FormatException`）、`TimelineDocumentValidator`、`CombatTimeline`（`PlayerDead`→`ActionLocked`；`IsInside` 兼查顶层与阶段窗口）、`TimelineEarlyPolicy*`、`ForecastAnnotation.cs`（`ForecastAnnotationIssue`/`Coverage`/`Window`、`EncounterForecast*`）；`TimelineSchedule.EarlyPolicies` 可选 `schedule.earlyPolicies`，不入 `TimelineScheduleHash`；`<slug>.forecast.json` v1 只读伴随，亦不入哈希。
- `Timeline/Scripting/` — `ITimelineJobScript`、`ITimelineJobPlan`、`ITimelineWatchBuilder`、`ITimelineCommandConfirmBuilder`、`ITimelineJobContext`、`ITimelineBlackboard`/`ITimelineBlackboardRead`、`ITimelineTurretGuidanceChannel`/`ITimelinePositionalGuidanceChannel`、`TimelineBlackboardTypes`、`TimelineOptionDefinition`、`TimelineAnchor`、`TimelineStatusScope`、`TimelineActionCallback`、`TimelinePollingCallback`、`TimelineFrameQuery`、`TimelineScriptMetadata`、`ITimelineEncounter*`。

## 作者面契约

- `EntitySnapshot.IsInvincible` 只限制输出。`TargetSelection.Collect` 排除无敌目标，`Admit` 保留通用准入。机制和减伤需要计入无敌目标时，向 `FrameQuery.HasAttackableTarget` 或 `CountHostileHits` 传入 `includeInvincible: true`。
- 每入口 DLL 暴露唯一 `IRoutinePackage` 并标 `[assembly: CombatRoutinePackage("...", ContractVersion = CombatRoutineContractVersion.Current)]`；`RotationUi` 扩展走具名 `init`。
- `BindingKind`：`Command`/`Mutation`/`PriorityRequest`/`Preset`；mutation 写固定值，带时长动作走命令；标签走 i18n key，自绘页签走 `ICustomUiTab`。
- 包内嵌 `loc/en.json` 与 `loc/zh-CN.json`（`LogicalName = <程序集>.loc.<lang>.json`），缺 `zh-CN` 回退 `en`，缺 key 原样显示并告警；禁跨帧缓存 `Resolve`。
- 强类型设置读取（`ReadBool`/`ReadInt`/`ReadFloat`/`ReadString`/`ReadOption`/`ReadStringList`/`ReadSteps`）缺失或类型错抛 `SettingAccessException`；列表整表替换。
- 单调时间用 `*Ms` `long`；未知事实用 nullable + `Availability`；`CanonicalId == 0` 仅用于宿主解析药水。
- `WorldHints.MaxStationaryMs`：同源纯驻留上限（已扣行程/必等/退出余量；无滑步信用；未知 null）；旧 `MaxCastTimeMs` 仍保守，旧 `ICombatFrame` 默认空提示。v3 `ActionConstraintView` 与预报合并只收紧、未知不放宽；旧包不迁移。
- `TrySetFact` 挂载 `INamedValueSink` 时写入返 `true` 否则 `false`；`SetFact` 未挂载抛 `InvalidOperationException`。
- `CombatFrame`/借用集合/callback context 仅当次回调有效，禁跨帧或 `static` 缓存；宿主服务在 `Start(host)` 获取、`Stop()` 退订。

## 量谱载荷（`CombatFrame/JobGauge/`）

- `JobGaugeKind` 覆盖 23 战斗职业；青魔无槽位（`HasSlotForKind` 恒 false）。
- `JobGaugePayload`（`SchemaVersion = 1`）：`[StructLayout(LayoutKind.Explicit)]` `JobGaugeUnion` + `_filledMask`（`SizeOf <= 64B`），单帧至多一槽位且与 `Kind` 一致；`Bard` 在三参构造与 `Deconstruct`，其余 21 职业走具名 `init`。

## 验证

```powershell
dotnet build test/AEAssist4.CombatRoutine.Tests -c Debug -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -automated -noColor -class "*Contracts*" -class "*HotPathAndRegistryTests"
```
