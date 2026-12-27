# AEAssist4 ACR Contracts Cheatsheet

Concise ABI reference for external ACR authors (`AEAssist4.CombatRoutine.Contracts`) and shared helpers (`AEAssist4.ACR.Common`).

## 1. Package Entry, ABI Version & Fluent `Rotation`

- **Contract ABI handshake**: `CombatRoutineContractVersion.Current` (`3`), `MinSupported` (`1`), supported range `[1, 3]`. Declare `[assembly: CombatRoutinePackage("<PackageId>", ContractVersion = CombatRoutineContractVersion.Current)]` and implement `IRoutinePackage` (`PackageId`, `GetRotations()`, `CreateRotation(RotationId)`). The `ContractVersion` **named argument** is authoritative: packages that omit it load as v1 (the attribute's property initializer equal to `Current` does not count as a declaration); out-of-range versions are rejected before entry instantiation. Existing v1/v2 binaries load unchanged and keep their old callbacks; collaboration capabilities require explicit v3 plus registration.
- **Fluent `Rotation` builder** (`Rotation.Create()`):
  - Decision & actions: `.ActionCatalog(...)`, `.Resolver(ResolverLane, [name,] handler)`, `.Plans([...])`, `.Command([name,] handler[, CommandSpec])` (`CommandSpec` + `CommandParameterSpec` for typed timeline arguments via `context.TryGetArgument`).
  - Host integration: `.Facts(params RotationFactDeclaration[])` (write via `context.SetFact`, read via `context.TryGetValue`), `.Mitigation(cb)`, `.TankBusterMitigation(cb[, includePartyTargets])`, `.AoeTargeting(cb)`. v3 only: `.WithCandidates(lane, name, build, accepted)`, `.WithOutlook(callback)` (see below).
  - Lifecycle & UI: `.OnEnter(...)`, `.OnExit(...)`, `.OnUpdate(...)`, `.Events(...)`, `.OnDispose(...)`, `.Ui(RotationUi)`, `.CustomUi(params ICustomUiTab[])`, `.StandalonePanels(params IAcrStandalonePanel[])`.

### v3 Collaboration ABI (Additive)

- **Read-only views**: `Contracts/Collaboration/` adds `DecisionView` (`Forecast`, `Constraints`, `InvocationKey`, `ExecutionEpoch`, `SettingsRead`), `ActionConstraintView`, `EncounterForecastView` (`ForecastViews.cs`: `ForecastLimits`, `ForecastWindowKind`, `ForecastSourceKind`, `ForecastWindow`, `ForecastWindowList`, `ForecastEventKey`, `ForecastQuery`, `ForecastEvidence`; queries `Query`, `CanHardcastAt`, `IsTargetableAt`), `Candidate`/`CandidateBatch`, `AcceptedCandidate`/`FrozenTarget`, `PlannedGcdPlan`/`PlannedGcdStep`, `StationPreference`, `OutlookPlan`. They are read-only values valid only for the current callback: no target switching, submission, lease or state-write entry points, and no cross-frame retention. `DecisionView.Forecast`/`Constraints` are filled by the host projection (B07; fallback unknown/disabled when no source or session fault); `Unknown` never grants permission; projection/constraints are read-only and never submit actions or mitigation. Separate host preview value: `Contracts/Mobility/OutlookCastPreview.cs` (`OutlookCastPreview`, `IOutlookCastPreviewChannel`; see Outlook below).
- **Forecast companion (`<slug>.forecast.json` v1, host/timeline-level)**: optional read-only annotation next to an encounter axis; not a callback/ACR API, not a timeline candidate, and not part of `TimelineScheduleHash`. It declares `coverage` and `move`/`disengage`/`station` windows bound by dutyKey/encounterId/encounterHash/phase; malformed/mismatched/ambiguous files are isolated whole while the v4 axis continues. Runtime `strategyId` selection, `targetKey`/`anchorKey` resolution and manifest `role=forecast` discovery are not yet wired (unverified); unresolved windows add no evidence. See docs `contracts/fight-schedule.md`.
- **Candidates**: `Rotation.WithCandidates(lane, name, build, accepted)` attaches to the same-key ordinary `Gcd:<name>`/`Ogcd:<name>` resolver (once per key; wrong lane, invalid name, null callback, dangling key or duplicate is rejected wholesale at `Freeze` as `InvalidDefinition`). `build` writes via `CandidateWriter.TryAdd`: at most 3 candidates per call, same lane, unique `LocalId` within the call, action key present in the catalog, optional `PlannedGcdPlan` of at most 8 steps; any invalid write invalidates the whole batch (`Error != None`) and the host returns no partial result. B09 host path: only in the normal combat loop with no active plan does the key call `build` exactly once (never in parallel with the old `Resolve`); 0 candidates -> `NoDecision`. 1–3 candidates run read-only precheck in declaration order via `ResolverCandidateGate` (skip only on explicit cast/position-lock misfit, out-of-range/LoS, forbidden facing arc, or known-unsafe movement path); 4 items, cross-lane, duplicate `LocalId`, unknown action key or oversized plan reject the whole batch. Resource/animation-lock/window waits, `HoldCasts`, user bans and live/freeze failures are not precheck skips: the first selected candidate goes through normal validation and a failure stops the frame without trying the next candidate or falling back. A valid non-empty batch fully skipped by precheck ends new action selection for the frame (no old-handler/lower-rule fallback); a single out-of-range first candidate may publish a read-only engage need.
- **Acceptance**: `accepted` runs only after the game accepted the request and the host recorded the attempt, exactly once and before the original `Submitted` event; `AcceptedCandidate` carries `LocalId`, `AttemptId`, `ActualId`, `FrozenTarget`, `SubmittedAtMs` and optional `Plan` (only for that acceptance). Notification exceptions/rejections are isolated to diagnostics: no rollback, retry or resend; duplicate receipts, timeout, stop or generation change never produce a second notification. Acceptance is not effect confirmation (hit/resource/movement are confirmed later), and the candidate path never falls back to the key's old handler (even when `build` yields unsupported/rejected/faulted).
- **Outlook**: `Rotation.WithOutlook(callback)` returns a pure `OutlookPlan`: horizon in `(0, 500]` ms, up to 8 future GCD steps, optional `StationPreference`; no action, state write or rewrite of the completed solve. Out-of-range or oversized plans are dropped whole. **B12/B13: the scheduler now calls it** at most once per normal combat resolver decision point, before candidate building/the old `Resolve`, only for v3 packages with explicit `WithOutlook`; skipped on pause/stop/disable/death/map change/occupied/no target. Exceptions or `Faulted`/`Rejected`/`Invalid`/`NoPlan` become diagnostics and revoke the old preview without affecting candidates/the old `Resolve` or consuming quota. Only `Gcd.GetStep(0)` is consumed as a trusted next hardcast: `CastTimeMs>0`, `0<=StartOffsetMs<=HorizonMs<=500`, target is the current target, action sample available/unlocked/resource-sufficient/resolved; `IsUsable`/`IsOffCooldown` are NOT required and `PositionLockMs` never freezes. The host publishes a read-only `OutlookCastPreview` through `IOutlookCastPreviewChannel` (`OutlookCastPreviewChannel`: generation increments on publish, clears on expiry/clock rollback). P11/P5 consume it read-only only for StopFlush/pre-stop while actually moving and not manually overridden; `CombatObjectiveBuilder` consumes it read-only too — no freeze, no `CasterMoveCommitment`, no `IsCasting`, no slidecast credit, and it never proves the player is settled. Only an accepted hardcast GCD request (after `host.Request` success and attempt bookkeeping) establishes the pending queued-cast freeze; not selected / preview only / rejected request never freezes. Pause/stop/disable/manual selection/target change/phase change (axis+phase+transition+generation)/reject/timeout/cancel/new generation/unload/exception revoke preview and pending. Old v1/v2/no-`WithOutlook` behavior is unchanged.
- **Compatibility & current wiring**: v1/v2 packages keep old callbacks; v1/v2 declaring `WithCandidates`/`WithOutlook` are rejected wholesale with `InvalidDefinition` (no downgrade, no silent ignore). v3 packages only enable candidates/outlook when explicitly registered; un-attached keys keep the old resolver handler. B09 wires candidate build/acceptance into the scheduler (covered by a dynamic v3 test package through the real `RotationManager`/`PackageRotationProxy`/`CombatScheduler`, plus real `CombatRoutineService` host-path tests); **B12/B13 wire `InvokeOutlook` and the read-only preview bridge**. B10 wires the shared `FacingGateEvaluator` (candidate precheck + submit gate) and `DisplacementAttributionTracker` in the host (see scheduling/mechanics docs); `SyncRealtimeGuard` does not yet consume `ReanchorAllowed`, and attempt-terminal callbacks into the tracker are not yet wired. B11 completed the BLM deterministic corrections; B12 BLM declares `WithCandidates`+`WithOutlook` only for the restricted window key `Gcd:blackmage-gcd-window` (old `Gcd:blackmage-gcd`/`Ogcd:blackmage-ogcd`/`Always:blackmage-idle-ogcd`/`Pull:blackmage-pull` not migrated); B13 SAM declares only `WithOutlook` (no `WithCandidates`; auto Yaten/Meditate default off, deferred to B15b). The other 21 production ACRs declare neither; full migration is incomplete. BLM/SAM `eval-acr` (`409.26` / `468.47`) show no regression only, not a gain; real machine/RTT/replay and non-restricted-frame candidate probe cost are unverified.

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
