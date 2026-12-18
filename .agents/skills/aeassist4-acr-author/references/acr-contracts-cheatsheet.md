# AEAssist4 ACR Contracts Cheatsheet

Concise ABI reference for external ACR authors (`AEAssist4.CombatRoutine.Contracts`) and shared helpers (`AEAssist4.ACR.Common`).

## 1. Package Entry, ABI Version & Fluent `Rotation`

- **Contract ABI handshake**: `CombatRoutineContractVersion.Current` (`2`), `MinSupported` (`1`). Declare `[assembly: CombatRoutinePackage("<PackageId>")]` (optional `ContractVersion`, defaults to `Current`) and implement `IRoutinePackage` (`PackageId`, `GetRotations()`, `CreateRotation(RotationId)`).
- **Fluent `Rotation` builder** (`Rotation.Create()`):
  - Decision & actions: `.ActionCatalog(...)`, `.Resolver(ResolverLane, [name,] handler)`, `.Plans([...])`, `.Command([name,] handler[, CommandSpec])` (`CommandSpec` + `CommandParameterSpec` for typed timeline arguments via `context.TryGetArgument`).
  - Host integration: `.Facts(params RotationFactDeclaration[])` (write via `context.SetFact`, read via `context.TryGetValue`), `.Mitigation(cb)`, `.TankBusterMitigation(cb[, includePartyTargets])`, `.AoeTargeting(cb)`.
  - Lifecycle & UI: `.OnEnter(...)`, `.OnExit(...)`, `.OnUpdate(...)`, `.Events(...)`, `.OnDispose(...)`, `.Ui(RotationUi)`, `.CustomUi(params ICustomUiTab[])`, `.StandalonePanels(params IAcrStandalonePanel[])`.

## 2. `ICombatFrame` Surface

### Available Per-Frame Partitions
- `Header`: `SampledAtMs`, `TerritoryId`, `RuntimeSessionId`, `SamplerGeneration`
- `Player`: `ObjectId`, `JobId`, `Level`, `Role`, `PositionYalms`, `FacingRadians`, `HitboxRadiusYalms`, `CurrentHp`/`MaxHp`, `CurrentMp`/`MaxMp`, `Combo` (`LastActionId`, `RemainingMs`), `IsMoving`, `IsCasting`/`CastActionId`/`CastRemainingMs`, `IsDead`, `InCombat`, `CurrentTargetObjectId`
- `CurrentTarget`: `ObjectId`
- `Party`: `ReadOnlyMemory<PartyMemberSnapshot>` (slot `1..8`, `ObjectId`, `JobId`, `Role`, `Level`, HP/MP, position/facing/hitbox, casting, `IsTargetable`, `IsDead`)
- `Entities`: `ReadOnlyMemory<EntitySnapshot>` (position/facing/hitbox, casting, `IsCastInterruptible`, `CastTargetObjectId`, `IsTargetable`, `IsHostile`, `IsDead`, `InCombat`, HP/MP, `CurrentTargetObjectId`, `IsDummy`, `IsBoss`, `ShieldPercent`, `IsPlayerCharacter`, `BattleNpcNameId`, `IsAllianceMember`, `Role`, `FateId`, `IsHuntMark`, `IsTreasureHuntEnemy`, `AttackMarkerNumber`, `HasIgnoreMarker`)
- `Statuses`: `ReadOnlyMemory<StatusSnapshot>` (`TargetObjectId`, `StatusId`, `SourceObjectId`, `RemainingMs`, `Stacks`, `CanDispel`)
- `ActionStates`: `ReadOnlyMemory<ActionStateSnapshot>` (`ActionKey`, `Availability`, `CanonicalId`, `ResolvedId`, `IsUnlocked`, `IsUsable`, `IsOffCooldown`, `IsResourceSufficient`, cooldown, charges, recast group, cast/range, `NativeAcceptedTargetObjectId`)
- `frame.IsActionTargetReachable(actionKey, targetObjectId)`: frame-cached native range + LoS check (`null` if unavailable)
- `Encounter`: `InCombat`, `CombatElapsedMs`, `CountdownRemainingMs`, `TerritoryId`/`ContentId`, `DutyState`, `WeatherId`, `IsPvp`, `IsHighEndDuty`, `IsLevelSynced`, `SyncedLevel`, `InBossBattle`, `InMission`, `InDeepDungeon`, `IsBetweenAreas`, `IsDutyStarted`, `IsDungeon`, `ActiveFateId`
- `JobGauge`: `frame.JobGauge?.Bard` / `.Machinist` / `.Warrior` / `.WhiteMage` / `.Pictomancer` / etc. (`null` if missing or mismatched)
- `ExecutionWindow`: `GcdCycle`, `GcdDurationMs`, `GcdRemainingMs`, `GcdQueueOpenMs`, `AnimationLockRemainingMs`, `EstimatedLatencyMs`, `SafetyMarginMs`, `WeaveLockBudgetMs`, `WeavesThatFit`, `AllowedWeaves`, `ConfirmedWeaveCount`, `SubmittedWeaveReservations`, `SubmittedReservations`, `RemainingWeaveCapacity`, `CanSubmitGcd`, `OgcdQueueOpen`, `CanSubmitOgcd`, `CanSubmitIdleOgcd`, `SecondHalfOpen`, `ClosedForCycle`, `PrePullOpenMs`
- `Events`, `ExecutionHistory`, `PriorityRequestHistory`, `TargetMemory`, `ActionIndex` (`ActionStateIndex`), `StatusIndex` (`StatusIndex`), `EntityIndex` (`EntityIndex`), `EnemyList`, `BlockedTargets`, `AoeTargeting`, `AutoMitigationEnabled`, `BurstDisabled`, `AoeDisabled`, `IsProactiveAttack`, `WorldHints`, `HoldCasts`, `HasAnyDispellableStatus`
- `WorldHints` (`IsAvailable`, `MaxCastTimeMs`, `NextDowntimeInMs`, `NextDowntimeEndInMs`, `NextVulnerableInMs`, `NextVulnerableEndInMs`, `ImminentSpecialMode`, `ForbiddenDirectionsActive`, `ShouldCleansePlayers`, `IsPositionSafe`, `IsDashSafe`, `IsFixedDashSafe`, `IsBackdashSafe`)

### Missing Fields (Do Not Branch On)
| Field | Status / Fallback |
|---|---|
| Per-entity `IsMoving` | Only `Player.IsMoving` is populated; entity `IsMoving` is `null` |
| Blue Mage gauge | No Dalamud/game gauge structure (`JobGauge` is `null`) |
| PLD Confiteor step, GNB combo timer max, full DNC dance step array | Not exposed (`DancerGauge` provides core 5 fields) |
| Condition bitflags (mounted/cutscene/bound) | Only `Encounter.IsBetweenAreas`; control effects appear in `Statuses` |
| Interactive sub-kinds, enmity table, ground AoE telegraphs | No source |

## 3. `FrameQuery` & `AEAssist4.ACR.Common` Helpers

- `FrameQuery` (`in TFrame frame` zero-boxing helpers):
  - Combat & target: `IsCurrentTargetInCombat(in frame)`, `TryFindEntity(in frame, objectId, out entity)`, `TryCurrentEntity(in frame, out entity)`, `TryPartyEntity(in frame, in PartyMemberSnapshot member, out EntitySnapshot entity)`, `HasAttackableTarget(in frame)`, `CurrentTargetIsDummy(in frame)`
  - Actions & cooldowns: `Action(in frame, key)`, `ActionReady(in frame, key)`, `ActionReadySoon(in frame, key, withinMs)`, `ActionReadyForExplicitTarget(in frame, key)`, `ActionOffCooldown(in frame, key)`, `ActionResourceSufficient(in frame, key)`, `ActionBlockedBy(in frame, key)`, `RecentlyUsedAction(in frame, key, windowMs)`
  - Statuses & casts: `Status(in frame, targetId, statusId)`, `OwnedStatusRemaining(in frame, targetId, statusId[, secondStatusId])`, `HasOwnedStatus(in frame, statusId)`, `HasDispellableDebuff(in frame, targetId)`, `PlayerCastRemainingMs(in frame)`, `CastRemainingMs(in frame, objectId)`
  - Geometry & vitals: `CountHostileHits(in frame, shape)`, `CountNearTarget(in frame, radiusYalms)`, `HpPercent(...)`, `MpPercent(...)`, `HitboxDistanceYalms(...)`
- `AEAssist4.ACR.Common` (`Private="true"`):
  - Priority, trace & memo: `PriorityRule<TContext>`, `PriorityChain.Evaluate(...)` (`ref struct` zero-alloc chain), `DecisionTraceRing`, `FrameMemo`, `FrameSliceMemo<TSlice, TValue>`
  - Timeline, burst & motion: `AcrTimelineView` (`Refresh`, `FightRemainingMs`, `IsDotBlacklisted`, `BurstAllowanceAt`/`IsBurstAllowed`, `IsDowntimeAt`, `NextAllowedBurstInMs`, `NextDowntimeInMs`, `TargetDespawnMs`), `PartyBurstWindow` / `PartyBurstOptions`, `MotionStateTracker`, `ChannelGuard` (`IsChanneling`, `HoldIfChanneling`), `SettingQuery`
  - Queries & guards: `ActionReadyQuery`, `TargetQuery`, `AoeTargetingHelper` (`CanEvaluateAoe`, `TryFindAreaAction`, `CountCircleHits`/`CountRectHits`/`CountConeHits`), `DungeonTrashQuery` / `DungeonPackMetrics`, `PartyQuery`, `HealerPartySnapshot` / `HealerAlly`, `HealerCleanseQuery`, `RaidBuffQuery`, `InterruptQuery`, `RoutineGuard`, `AcrCommonCommands`
  - Mitigation & enmity: `TankDungeonEnmity` / `TankEnmitySpec`, `TankMitigationPlanner` / `TankSelfMitigationSet` / `TankTrashMitigationSet`, `RangedMitigationQuery`, `MeleeMitigationQuery`, `CasterMitigationQuery`, `TargetedMitigationHelper` (`internal`)
  - Author UI & debug panel: `AcrStandardUiBuilder`, `AcrDebugMonitor<TMetrics>`, `PriorityDebugPanelBase`, `PriorityDebugSnapshot`

## 4. `ExecutionWindow` & Submission Rules

- **At most 1 action submission per frame**.
- `WeavesThatFit = floor((GcdRemaining - AnimationLockRemaining - Latency - SafetyMargin) / WeaveLockBudgetMs)` (`600ms` default budget).
- During the GCD queue window (`GcdQueueOpenMs`), `CanSubmitOgcd == false`.
- `WeaveTiming.Asap` vs `WeaveTiming.SecondHalf` (wait until `SecondHalfOpen`).
- Only `PrePull: true` intents are accepted during countdown within `PrePullOpenMs`; `AllowIdleOgcd: true` permits oGCDs when `CanSubmitIdleOgcd` holds.

## 5. `RotationUi`, Bindings & `ActionCatalogKey`

| BindingKind | Decision Owner | Runtime Behavior |
|---|---|---|
| `PriorityRequest` | Declaration | Fixed pure-value action template + target |
| `Mutation` | Declaration | Writes fixed `SettingValue` to declared setting key (visible next frame) |
| `Command` | Code | Callback reads `ICombatFrame` + `INamedCommandContext` and returns `Execute(intent)` / `Completed` / `Rejected` / `Request(PlanRequest)` / `SuppressBurstFor(durationMs)` |
| (`Preset`) | Declaration | Applies an ordered list of declared `NamedSettingMutation` keys |

- **UI extensions**: `UiControl.ShortLabelKey` for compact overlay buttons, `RotationUi.Changelog` (`RotationChangelogEntry`), `Rotation.StandalonePanels` (`IAcrStandalonePanel`).
- **`ActionCatalogKey` vs raw `uint`**: Use `ActionCatalogKey` everywhere in catalog declarations, `IntentBuild`, `ActionReadyQuery`, timelines, and `ExecutionHistory`. Reserve raw `uint` IDs for `CanonicalId` declaration, status IDs, and `CastActionId`.
- **Setting access errors**: `ReadBool`/`ReadInt`/`ReadFloat`/`ReadString`/`ReadOption`/`ReadStringList`/`ReadSteps` throw `SettingAccessException` on undeclared keys or mismatched kinds -> `PackageResultReason.SettingFault` disables the rotation until reload.

## 6. `AEAS0001`–`AEAS0012` Analyzer Rules

| ID | Rule |
|---|---|
| `AEAS0001` | No Chinese characters in string literals (halfwidth katakana `\uFF61`–`\uFF9F` allowed); use embedded `loc/zh-CN.json` & `loc/en.json` keys |
| `AEAS0002` | No `[PluginService]`; use `ICombatRoutineHostAbilities` if host services are required |
| `AEAS0003` | No direct `IFramework.Update` subscription |
| `AEAS0004` | No `Dalamud` segment in `AEAssist4.*` namespaces |
| `AEAS0006` | `IFrameworkUpdate` restricted to `[Service]` classes |
| `AEAS0007` | `[Module]` restricted to non-abstract `IModule` / `IModuleStartup` classes (enforced in `ModuleStartupGenerator`) |
| `AEAS0008` | No wall-clock / monotonic clock APIs (`DateTime.Now`, `Stopwatch`, `Environment.TickCount64`); use `frame.Header.SampledAtMs` |
| `AEAS0009` | No raw paired ImGui Begin/End/Push/Pop calls; use `ImRaii` |
| `AEAS0010` | No threads, `Task.Run`, `Timer`, timed `CancellationTokenSource` / `CancelAfter`, `Channel`, `async Task`/`ValueTask`/`void`, or blocking `.Wait()` / `.Result` |
| `AEAS0011` | No `lock`, `Monitor`, `Concurrent*`, `[ThreadStatic]`, `AsyncLocal`, `ThreadLocal`, mutable `static` fields/events |
| `AEAS0012` | No `CallbackContextSettingsExtensions.Read*` calls; use `SettingQuery.Read*OrDefault` or `context.TryGetSetting` |
