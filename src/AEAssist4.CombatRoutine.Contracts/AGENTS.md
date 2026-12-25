# CombatRoutine Contracts — ACR 与宿主的 ABI

独立 ABI（`net10.0`）：纯值、接口、枚举与时间轴解析/校验/查询类型，仅 `ProjectReference` 引用 `AEAssist4.Analyzers`。加载期经 `CombatRoutineContractVersion`（`Current = 2`、`MinSupported = 1`）与 `CombatRoutinePackageAttribute.ContractVersion` 握手。

## 本目录顶层类型与直属子目录

直属 `.cs`：
- `AuthoringContracts.cs` — `RotationUi`、`UiControl`/`UiControlKind`、`UiOption`、`UiDependency`/`UiDependencyOperator`、`Binding`/`BindingKind`、`NamedSettingMutation`、`NamedSettingPreset`、`RotationChangelogEntry`、`RotationHotkey`、`HotkeyChord`/`HotkeyConsumePolicy`、`OverlayPane`/`OverlayPaneKind`、`SettingValue`/`SettingValueKind`、`SettingsOwner`、`HostPreferenceKey`/`HostPreferenceRead`/`HostPreferenceReadKind`、`CustomOpenerStep`。
- `FrameworkAoe.cs` — `FrameworkAoe`（`aoe.on` / `aoe.off`、`All`）。
- `FrameworkBurst.cs` — `FrameworkBurst`（`burst.on` / `burst.off`、`All`）。
- `FrameworkHostCommands.cs` — `FrameworkHostCommands`（`host.sprint` / `host.potion` / `host.face.away`、`All`、`TryResolveFaceAwayDuration`）。
- `FrameworkInterrupt.cs` — `FrameworkInterrupt`（`interrupt.on` / `interrupt.off`、`All`）。
- `SettingsExt.cs` — `CallbackContextSettingsExtensions`、`SettingAccessException`。
- `VirtualKeys.cs` — `VirtualKeys`。

直属子目录：
- `Identity/` — `PackageIdentity`、`CombatRoutineContractVersion`、`CombatRoutinePackageAttribute`、`JobId`、`JobRole`、`PartyPosition`/`PartyPositionMask`/`PartyPositionExtensions`。
- `Callback/` — `ICallbackContext`（`TrySetFact`/`SetFact`、默认 `PublishMobilityLease`/`ClearMobilityLease`）/`IResolverContext`/`INamedCommandContext`/`ICustomUiTabContext`/`IAcrPanelContext`、`HostCombatControls`（`IHostCombatControls`/`HostCombatToggle`/`HostToggleState`/`HostToggleRestriction`/`HostDutyModeState`/`HostCombatRunState`/`HostSettingWriteOutcome`/`HostSettingWriteResult`）、`ICustomUiTab`、`IAcrStandalonePanel`、`INamedValueSink`、`ResolverCallback`。
- `CombatFrame/` — `CombatFrame`、`ICombatFrame`（`HoldCasts`、`HasAnyDispellableStatus`）、`FrameQuery`（`CannotHardcast`）、`FrameIndex`、`Availability`、`ActionState`、`BlockedTargets`、`CasterMobilityHints`（通用 `StationAnchor` 88B ABI）、`CasterMoveCommitment`、`MovementPlanIntent`、`WorldHints`、`EnemyList`、`ExecutionHistory`、`PriorityRequest`、`Events`（`CombatEventKind` `0..18` 含 `CastFinished`/`Headmarker`/`Tether`/`TetherBroken`/`MapEffect`/`DirectorUpdate`/`PlayActionTimeline`/`EventObjectState`/`EventObjectAnimation`/`NpcYell`/`EventVfx`/`LegacyMapEffect`，`CombatEvent` 末位可选 `AuxiliaryValue`）、`Encounter`、`HeaderAndSnapshots`（`EntitySnapshot.IsOmnidirectional`）、`TargetMemory`、`TargetSelection`。
- `CombatFrame/JobGauge/` — `JobGaugeKind`（23 职业，含青魔/驯兽师）、`JobGaugePayload`、22 个非托管 `XxxGauge`（含 `BeastmasterGauge`）。
- `Rotation/` — `Rotation` builder、`RotationContentKind`、`RotationFacts`、`RotationMetadata`、`RotationValues`（`ActionCatalog.TryGetEntry` O(1) 查表）、`RotationPlanValues`、`IntentBuild`、`CommandSpec`/`CommandParameterSpec`、`AcrCapabilityManifest`、`AcrTimelineApiDocument`、`MitigationRequest`/`DamageMarkerKind`/`MitigationAction`/`MitigationCallback`、`AoeTargeting`。
- `Plan/` — `PlanDefinition` 及步骤/激活策略纯值。
- `Geometry/` — `Geometry`、`AoeShapes`（`AoeCircle`/`AoeCone`/`AoeRect`）、`AoeShapeExtensions`、`AoeTargetingQuery`；朝向角 `f` 遵循 `(sin f, 0, cos f)`。
- `Hosting/` — `ICombatRoutineHostAbilities`（`Services`/`Commands`/`Ipc`/`Chat`/`Log`）、`IFaceAwayControl`、`IOwnStatusControl`（取消自身状态）及 `ChatCommandHandler`/`IpcMessageHandler`；`Services.Get<T>()` 未注册或类型身份不一致返回 null。
- `Mobility/` — `IMobilityLeaseChannel`、`IMobilityLeaseSink`（零分配位移租约仲裁契约，连接 ACR 与时间轴脚本和机制避险模块）。
- `Properties/` — `AssemblyInfo.cs`（向 `AEAssist4` 与 `AEAssist4.CombatRoutine.Tests` 暴露内部成员）。
- `Timeline/` — schema v4 时间轴数据、校验与查询面：`TimelineSchedule`、`TimelineSegment`、`TimelineTarget`/`TimelineTargetRole`、`TimelineBurstWindow`/`TimelineBurstMode`、`TimelineBurstPolicy`、`TimelineBurstState`、`TimelineDotBlacklistEntry`、`TimelineDowntimeForecast`、`TimelineEncounterEvent`（`Kind`/`DamageType`/`Severity`）、`TimelineLocale`、`TimelinePhaseGraph`（`TimelinePhase` 含 `ExpectedDurationMs`、`TimelinePhaseTriggerKind` `0..17` 含 `StatusChanged`/`ActorDespawn`/`Headmarker`/`Tether`/`MapEffect`/`DirectorUpdate`/`ActionTimeline`/`WeatherChanged`、`TimelineCastStage`、`VoiceLine` 支持 `YellId`）、`TimelinePhaseState`、`TimelineValue`/`TimelineValueKind`、`TimelineInterval`、`TimelineWindowFlags`、`TimelineScheduleHash`（含 `target.Targetable`/`BnpcNameId` 与长度前缀编码）、`TimelineResponseWindows`/`TimelineResponsePayload`、`TimelineRepositoryLayout`（含 `TimelineRepositoryInfo`/`TimelineRepositoryManifest`/`TimelineRepositoryJsonContext`，定义 `_baseline` 与 `timeline-repo.json` 布局）、`ICombatTimeline`、`TimelineScheduleReader`（格式错抛 `FormatException`）、`TimelineDocumentValidator`、`CombatTimeline`（构造时 `PlayerDead` 折算为 `ActionLocked`；`IsInside` 重载兼查顶层与活跃阶段窗口）。
- `Timeline/Scripting/` — `ITimelineJobScript`、`ITimelineJobPlan`、`ITimelineWatchBuilder`、`ITimelineCommandConfirmBuilder`、`ITimelineJobContext`（含默认 `GrantMobilityLease`/`RevokeMobilityLease`）、`ITimelineBlackboard`/`ITimelineBlackboardRead`/`ITimelineTurretGuidanceChannel`/`TimelineBlackboardTypes`（`TimelineSpatialMarker`/`TimelinePartyBitMask`/`TimelineBlackboardChangeEvent`）、`TimelineOptionDefinition`、`TimelineAnchor`、`TimelineStatusScope`、`TimelineActionCallback`、`TimelinePollingCallback`、`TimelineFrameQuery`、`TimelineScriptMetadata`、`ITimelineEncounterScript`、`ITimelineEncounterPlan`、`ITimelineEncounterSensorBuilder`、`ITimelineEncounterContext`、`TimelineEncounterSensorCallback`。
- `Timing/` — `ICombatRoutineClock`（亚帧微秒单调时钟，仅用于帧内规划预算）。

## 作者面契约

- 每入口 DLL 暴露唯一 `IRoutinePackage` 并标注 `[assembly: CombatRoutinePackage("...", ContractVersion = CombatRoutineContractVersion.Current)]`；`RotationUi` 扩展走具名 `init`。
- `BindingKind` 含 `Command` / `Mutation` / `PriorityRequest` / `Preset`；mutation 只写固定值，带时长动作走命令。用户标签走 i18n key，自绘页签走 `ICustomUiTab`。
- 包内嵌 `loc/en.json` 与 `loc/zh-CN.json`（`LogicalName = <程序集>.loc.<lang>.json`）：宿主按生效语言选表，缺 `zh-CN.json` 回退 `en.json`，缺 key 原样显示并告警；作者不监听语言切换、不跨帧缓存 `Resolve` 结果。
- 强类型设置读取（`ReadBool`/`ReadInt`/`ReadFloat`/`ReadString`/`ReadOption`/`ReadStringList`/`ReadSteps`）缺失或类型错抛 `SettingAccessException`；列表类型整表原子替换。
- 单调时间均用带 `Ms` 的 `long`；未知事实用 nullable 与 `Availability`；`CanonicalId == 0` 仅用于宿主解析的药水。
- `TrySetFact` 在已挂载 `INamedValueSink` 时写入并返回 `true`，未挂载返回 `false`；`SetFact` 未挂载抛 `InvalidOperationException`。
- `CombatFrame`、借用集合与 callback context 仅当次回调有效，严禁跨帧或 `static` 缓存；宿主服务仅在 `Start(host)` 获取并在 `Stop()` 退订。

## 量谱载荷（`CombatFrame/JobGauge/`）

- `JobGaugeKind` 覆盖 23 战斗职业；青魔无槽位（`HasSlotForKind` 恒 false）。
- `JobGaugePayload`（`SchemaVersion = 1`）为 `[StructLayout(LayoutKind.Explicit)]` 联合体 `JobGaugeUnion` + `_filledMask` 位掩码（`Unsafe.SizeOf<JobGaugePayload>() <= 64` 字节），单帧至多一槽位非空且与 `Kind` 一致；`Bard` 在三参数构造器与 `Deconstruct` 中，其余 21 职业走具名 `init`。

## 验证

```powershell
dotnet build src/AEAssist4.CombatRoutine.Contracts -c Debug -p:Platform=x64
dotnet build test/AEAssist4.CombatRoutine.Tests -c Debug -p:Platform=x64
dotnet test/AEAssist4.CombatRoutine.Tests/bin/x64/Debug/AEAssist4.CombatRoutine.Tests.dll -automated -noColor -class "*Contracts*" -class "*HotPathAndRegistryTests"
```
