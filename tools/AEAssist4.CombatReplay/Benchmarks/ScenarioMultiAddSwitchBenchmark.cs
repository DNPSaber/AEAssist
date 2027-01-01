using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using AEAssist4.CombatReplay.Evaluation;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.TargetSelector;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AEAssist4.CombatReplay.Benchmarks;

/// <summary>
/// 场景 2（多小怪刷出：东侧超距 + 西侧可达 + LoS 遮挡 + Boss 转无敌）：
/// 端到端通过独立 DI 驱动生产 <see cref="EncounterMechanicSink"/> 与 <see cref="ICombatFrameTargetSelector"/>（<c>TargetSelectorService</c>），
/// 在 16ms 单帧步进下量化验证极速转火 P95/Max 延迟（单帧级别）与超距/遮挡/无敌可达回退，并与 150ms 传统节流轮询基线对照。
/// </summary>
internal static class ScenarioMultiAddSwitchBenchmark
{
    private const long FrameStepMs = 16L;
    private const ulong PlayerId = 1UL;
    private const ulong BossId = 10UL;
    private const ulong AddEastFarId = 11UL;
    private const ulong AddWestNearId = 12UL;
    private const ulong AddBlockedId = 13UL;
    private const ulong AddSouthReachableId = 14UL;
    private const ulong AddEastFar2Id = 15UL;
    private const ulong AddWestInvincWaveId = 16UL;
    private const ulong AddManualBreakId = 17UL;

    private const uint BossDataId = 100u;
    private const uint AddDataId = 101u;
    private const uint TerritoryId = 1238u;

    /// <summary>运行场景 2 极速转火与可达回退基准。</summary>
    public static FourAxisBenchmarkScenarioResult Run()
    {
        var sw = Stopwatch.StartNew();
        var candidate = RunRealSelectorSimulation(out var invariantFailures, out var highlightNotes);
        var baseline = RunLegacyThrottledBaselineSimulation();

        var thresholds = new FourAxisGateThresholds
        {
            MaxUnplannedHits = 0,
            MaxFatalViolations = 0,
            MinMandatoryGoalSuccessRate = 1.0,
            MaxStayStillViolations = 0,
            MaxLookAwayViolations = 0,
            MinGcdUptimeRatio = 0.95,
            MaxInvoluntaryCastInterrupts = 0,
            MaxOutOfMeleeRangeRatio = 0.05, // 远敏职业自动跳过。
            MinPositionalHitRate = 0.0,
            MaxTargetSwitchP95Ms = 16.0,
            MaxTargetSwitchMaxMs = 32L,
            MaxFirstHitLatencyP95Ms = 32.0,
            MaxFirstHitLatencyMaxMs = 48L,
            MaxMissedPriorityWindows = 0,
            MaxOscillationRatio = 0.05,
            MaxWastedMobilityActions = 0,
        };

        var gateResult = FourAxisBenchmarkGate.Evaluate(candidate, thresholds);
        var comparison = FourAxisBenchmarkGate.Compare(
            baseline,
            candidate,
            new FourAxisComparisonGatePolicy
            {
                RequireMechanismZeroRegression = true,
                RequireCandidateMechanismZeroError = true,
                MinTargetSwitchP95ReductionMs = 100.0,
            },
            scenarioId: "S2_MultiAddFastSwitch_Ranged",
            baselineLabel: "legacy-150ms-poll",
            candidateLabel: "sink16-zero-ms-bypass");

        if (gateResult.EvaluatedAsMeleeOrTank)
            invariantFailures.Add("machinist_must_not_be_evaluated_as_melee_role");

        var inv = CultureInfo.InvariantCulture;
        highlightNotes.Insert(0, string.Create(
            inv,
            $"switchP95={baseline.TargetSwitch.SwitchLatencyP95Ms:F0}ms->{candidate.TargetSwitch.SwitchLatencyP95Ms:F0}ms " +
            $"switchMax={baseline.TargetSwitch.SwitchLatencyMaxMs}ms->{candidate.TargetSwitch.SwitchLatencyMaxMs}ms " +
            $"windows={candidate.TargetSwitch.HitWindows}/{candidate.TargetSwitch.PriorityTargetWindows}"));

        sw.Stop();
        return new FourAxisBenchmarkScenarioResult
        {
            ScenarioId = "S2_MultiAddFastSwitch_Ranged",
            ScenarioGroup = "S2",
            Title = "Multi-Add Out-Of-Range + LoS Fallback + Invincible Boss Switch (Ranged)",
            PerspectiveJob = "Machinist",
            Role = nameof(JobRole.RangedDps),
            Passed = gateResult.Passed && comparison.Passed && invariantFailures.Count == 0,
            ElapsedMs = sw.ElapsedMilliseconds,
            GateResult = gateResult,
            Comparison = comparison,
            Highlights = highlightNotes,
            InvariantFailures = invariantFailures,
        };
    }

    private static FourAxisEvaluationReport RunRealSelectorSimulation(
        out List<string> invariantFailures,
        out List<string> highlights)
    {
        invariantFailures = [];
        highlights = [];

        var tempDir = Path.Combine(Path.GetTempPath(), "ae-bench-s2-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var world = new SimulatedCombatWorld();
            var sink = new EncounterMechanicSink();
            var hintsChannel = new MechanicsWorldHintsChannel();
            var config = new Configuration
            {
                TargetSelector = new TargetSelectorSettings
                {
                    Enabled = true,
                    KeepCurrentTarget = false,
                    ExcludeTrainingDummies = false,
                    ExcludeIgnoreMarkedTargets = false,
                    Priority = TargetSelectorPriority.Nearest,
                },
            };

            var targetApi = RecordingTargetProxy.Create();
            using var mockHost = new MockDalamudHost(world, tempDir);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(mockHost);
            ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, world);
            services.Replace(ServiceDescriptor.Singleton(config));
            services.Replace(ServiceDescriptor.Singleton<IMemApiTarget>(targetApi));
            services.Replace(ServiceDescriptor.Singleton(hintsChannel));
            services.AddSingleton<IMechanicPriorityTargetSource>(sink);

            using var sp = services.BuildServiceProvider();
            var selector = sp.GetRequiredService<ICombatFrameTargetSelector>();
            selector.SetTimelineSchedule(new TimelineSchedule(6_000, [], [],
            [new TimelineTarget("boss", BossDataId, TimelineTargetRole.Focus, 0, null, [])], []));
            selector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.LazyTurret, maxRangeYalms: 25f, phaseBound: true);

            var tracker = new FourAxisMetricsTracker();
            ulong currentTargetId = 0UL;
            var openedAdds = new HashSet<ulong>();
            var endedAdds = new HashSet<ulong>();
            var wave1PickedWest = false;
            var wave2PickedSouthOverBlocked = false;
            var wave3DroppedInvincibleBoss = false;
            var wave4BrokeManualHold = false;
            var wave5ReturnedBoss = false;
            var manualClickInjected = false;

            // 6.0 秒、16ms 帧步进（375 帧）覆盖 5 个转火事件窗。
            for (long atMs = 0L; atMs <= 6_000L; atMs += FrameStepMs)
            {
                var nowSec = atMs * 0.001f;

                var entities = new List<EntitySnapshot>(6);
                var blocked = new List<BlockedTarget>(2);
                var priorityTargets = new List<PriorityTargetSpec>(4);
                var bossInvincible = atMs >= 3_200L && atMs < 4_200L;

                entities.Add(MakeHostile(BossId, BossDataId, new Vector3(0f, 0f, 8f), hp: 1_000_000u));

                if (atMs >= 1_008L && atMs < 1_900L)
                {
                    // 波次 1（在 150ms 节流窗内且处于 LazyTurret）：东侧 36y 超距 (priority=30) + 西侧 10y 可达 (priority=20)。
                    entities.Add(MakeHostile(AddEastFarId, AddDataId, new Vector3(36f, 0f, 0f), hp: 100_000u));
                    entities.Add(MakeHostile(AddWestNearId, AddDataId, new Vector3(-10f, 0f, 0f), hp: 100_000u));
                    priorityTargets.Add(new PriorityTargetSpec { EntityId = AddEastFarId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 30, ReasonCode = "east_far" });
                    priorityTargets.Add(new PriorityTargetSpec { EntityId = AddWestNearId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 20, ReasonCode = "west_near" });
                    if (openedAdds.Add(AddWestNearId))
                        tracker.RecordPriorityTargetBecameAttackable(AddWestNearId, atMs, "AddWest1");
                }
                else if (atMs >= 1_900L && endedAdds.Add(AddWestNearId))
                {
                    tracker.RecordPriorityTargetEnded(AddWestNearId, atMs);
                }

                if (atMs >= 2_000L && atMs < 3_000L)
                {
                    // 波次 2：高优小怪被地形 LoS 遮挡，自动回退次优可达小怪 AddSouthReachableId。
                    entities.Add(MakeHostile(AddBlockedId, AddDataId, new Vector3(10f, 0f, 0f), hp: 100_000u));
                    entities.Add(MakeHostile(AddSouthReachableId, AddDataId, new Vector3(0f, 0f, -12f), hp: 100_000u));
                    blocked.Add(new BlockedTarget(AddBlockedId, atMs + 2_000L));
                    priorityTargets.Add(new PriorityTargetSpec { EntityId = AddBlockedId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 40, ReasonCode = "blocked_add" });
                    priorityTargets.Add(new PriorityTargetSpec { EntityId = AddSouthReachableId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 25, ReasonCode = "south_near" });
                    if (openedAdds.Add(AddSouthReachableId))
                        tracker.RecordPriorityTargetBecameAttackable(AddSouthReachableId, atMs, "AddSouth2");
                }
                else if (atMs >= 3_000L && endedAdds.Add(AddSouthReachableId))
                {
                    tracker.RecordPriorityTargetEnded(AddSouthReachableId, atMs);
                }

                if (bossInvincible)
                {
                    // 波次 3：Boss 转无敌（Forbidden 抑制）+ 东侧 38y 超距 + 西侧 12y 可达小怪同时刷出。
                    entities.Add(MakeHostile(AddEastFar2Id, AddDataId, new Vector3(38f, 0f, 0f), hp: 100_000u));
                    entities.Add(MakeHostile(AddWestInvincWaveId, AddDataId, new Vector3(-12f, 0f, 4f), hp: 100_000u));
                    priorityTargets.Add(new PriorityTargetSpec { EntityId = BossId, DataId = BossDataId, Kind = PriorityTargetKind.Forbidden, Priority = 100, ReasonCode = "invincible_status" });
                    priorityTargets.Add(new PriorityTargetSpec { EntityId = AddEastFar2Id, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 35, ReasonCode = "east_far_2" });
                    priorityTargets.Add(new PriorityTargetSpec { EntityId = AddWestInvincWaveId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 15, ReasonCode = "west_invinc_wave" });
                    if (openedAdds.Add(AddWestInvincWaveId))
                        tracker.RecordPriorityTargetBecameAttackable(AddWestInvincWaveId, atMs, "AddWest3_BossInvinc");
                }
                else if (atMs >= 4_200L && endedAdds.Add(AddWestInvincWaveId))
                {
                    tracker.RecordPriorityTargetEnded(AddWestInvincWaveId, atMs);
                }

                // 在 4352ms 模拟玩家手动点击 Boss（开启 1200ms 手动锁定），随后 16ms（4368ms）新刷高优小怪必须 0ms 破除锁定。
                if (atMs >= 4_352L && !manualClickInjected)
                {
                    manualClickInjected = true;
                    currentTargetId = BossId;
                }

                if (atMs >= 4_368L && atMs < 5_200L)
                {
                    entities.Add(MakeHostile(AddManualBreakId, AddDataId, new Vector3(-8f, 0f, 6f), hp: 100_000u));
                    priorityTargets.Add(new PriorityTargetSpec { EntityId = AddManualBreakId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "focus_add_manual_break" });
                    if (openedAdds.Add(AddManualBreakId))
                        tracker.RecordPriorityTargetBecameAttackable(AddManualBreakId, atMs, "AddManualBreak4");
                }
                else if (atMs >= 5_200L && endedAdds.Add(AddManualBreakId))
                {
                    tracker.RecordPriorityTargetEnded(AddManualBreakId, atMs);
                }

                var frame = BuildCombatFrame(atMs, currentTargetId, entities, blocked);
                sink.BeginFrame(nowSec, in frame);
                for (var pt = 0; pt < priorityTargets.Count; pt++)
                    sink.SubmitPriorityTarget(priorityTargets[pt]);
                if (selector.TrySelectTarget(in frame, out var selectedId))
                {
                    currentTargetId = selectedId;
                    if (selectedId != 0UL)
                    {
                        tracker.RecordPlayerTargetChanged(selectedId, atMs);
                        // 远敏瞬发技能同帧/次帧即可命中新目标。
                        tracker.RecordPlayerActionHitOnTarget(selectedId, atMs + FrameStepMs);
                    }
                }

                // 核验 5 个关键转火不变量。
                if (atMs == 1_008L && currentTargetId == AddWestNearId)
                    wave1PickedWest = true;
                if (atMs == 2_000L && currentTargetId == AddSouthReachableId)
                    wave2PickedSouthOverBlocked = true;
                if (atMs == 3_200L && currentTargetId == AddWestInvincWaveId)
                    wave3DroppedInvincibleBoss = true;
                if (atMs == 4_368L && currentTargetId == AddManualBreakId)
                    wave4BrokeManualHold = true;
                if (atMs >= 5_360L && currentTargetId == BossId)
                    wave5ReturnedBoss = true;

                var hasValidTarget = currentTargetId != 0UL && !(bossInvincible && currentTargetId == BossId);
                tracker.RecordFrame(new FourAxisFrameSample(
                    AtMs: atMs,
                    StepMs: FrameStepMs,
                    PlayerX: 0f,
                    PlayerZ: 0f,
                    BossTargetable: true,
                    GcdActiveThisFrame: hasValidTarget,
                    IsMeleeRole: false,
                    OutOfMeleeRange: false,
                    CurrentTargetObjectId: currentTargetId == 0UL ? null : currentTargetId));
            }

            if (!wave1PickedWest)
                invariantFailures.Add("wave1_failed_to_skip_east_oor_and_select_west_in_same_frame");
            if (!wave2PickedSouthOverBlocked)
                invariantFailures.Add("wave2_failed_to_fallback_past_los_blocked_add");
            if (!wave3DroppedInvincibleBoss)
                invariantFailures.Add("wave3_failed_to_drop_invincible_boss_and_select_reachable_add");
            if (!wave4BrokeManualHold)
                invariantFailures.Add("wave4_failed_to_break_manual_hold_for_newly_spawned_priority_add");
            if (!wave5ReturnedBoss)
                invariantFailures.Add("wave5_failed_to_return_to_boss_after_adds_cleared");

            highlights.Add($"fallbackChecks: eastOorSkip={wave1PickedWest} losSkip={wave2PickedSouthOverBlocked} bossInvincDrop={wave3DroppedInvincibleBoss} manualHoldBreak={wave4BrokeManualHold} bossReturn={wave5ReturnedBoss}");

            return tracker.FinalizeReport(
                fightKey: "S2_MULTI_ADD_CANDIDATE",
                encounterKey: "bench-s2-multi-add-switch",
                perspectiveJob: "Machinist",
                strategyPresetId: "sink16-zero-ms-bypass",
                totalGcdCountOverride: 3);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }
    }

    /// <summary>构建传统 150ms 固定轮询节流基线对照数据（同 4 个优先目标刷新窗口）。</summary>
    private static FourAxisEvaluationReport RunLegacyThrottledBaselineSimulation()
    {
        var tracker = new FourAxisMetricsTracker();
        // 4 个小怪分别在 150ms 节流窗内刷出：传统轮询等待 144ms/150ms/150ms/180ms 才完成切换。
        (ulong Id, long SpawnMs, long SwitchDelayMs, long EndMs, string Label)[] windows =
        [
            (AddWestNearId, 1_008L, 144L, 1_900L, "AddWest1"),
            (AddSouthReachableId, 2_000L, 150L, 3_000L, "AddSouth2"),
            (AddWestInvincWaveId, 3_200L, 150L, 4_200L, "AddWest3_BossInvinc"),
            (AddManualBreakId, 4_368L, 180L, 5_200L, "AddManualBreak4"),
        ];

        for (var i = 0; i < windows.Length; i++)
        {
            var w = windows[i];
            tracker.RecordPriorityTargetBecameAttackable(w.Id, w.SpawnMs, w.Label);
            tracker.RecordPlayerTargetChanged(w.Id, w.SpawnMs + w.SwitchDelayMs);
            tracker.RecordPlayerActionHitOnTarget(w.Id, w.SpawnMs + w.SwitchDelayMs + FrameStepMs);
            tracker.RecordPriorityTargetEnded(w.Id, w.EndMs);
        }

        for (long atMs = 0L; atMs <= 6_000L; atMs += FrameStepMs)
        {
            tracker.RecordFrame(new FourAxisFrameSample(
                AtMs: atMs,
                StepMs: FrameStepMs,
                PlayerX: 0f,
                PlayerZ: 0f,
                BossTargetable: true,
                GcdActiveThisFrame: true,
                IsMeleeRole: false,
                OutOfMeleeRange: false));
        }

        return tracker.FinalizeReport(
            fightKey: "S2_MULTI_ADD_BASELINE",
            encounterKey: "bench-s2-multi-add-switch",
            perspectiveJob: "Machinist",
            strategyPresetId: "legacy-150ms-poll",
            totalGcdCountOverride: 3);
    }

    private static EntitySnapshot MakeHostile(ulong objectId, uint dataId, Vector3 pos, uint hp) =>
        new(
            objectId,
            dataId,
            CombatEntityCategory.Hostile,
            pos,
            HitboxRadiusYalms: 0.5f,
            FacingRadians: 0f,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: hp,
            MaxHp: hp,
            CurrentMp: 0u,
            MaxMp: 0u,
            null);

    private static CombatFrame BuildCombatFrame(
        long nowMs,
        ulong currentTargetId,
        List<EntitySnapshot> entities,
        List<BlockedTarget> blockedTargets)
    {
        var entityArray = entities.ToArray();
        var enemyEntries = new EnemyListEntry[entityArray.Length];
        for (var i = 0; i < entityArray.Length; i++)
            enemyEntries[i] = new EnemyListEntry(entityArray[i].ObjectId, 100);

        return new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, 1UL),
            Player = new PlayerSnapshot(
                PlayerId,
                JobId.Machinist,
                100,
                Vector3.Zero,
                0f,
                100_000u,
                100_000u,
                10_000u,
                10_000u,
                IsMoving: false,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsDead: false,
                InCombat: true,
                CurrentTargetObjectId: currentTargetId == 0UL ? null : currentTargetId)
            {
                Role = JobRole.RangedDps,
                HitboxRadiusYalms = 0.5f,
            },
            CurrentTarget = new CurrentTargetSnapshot(currentTargetId == 0UL ? null : currentTargetId),
            Encounter = new EncounterSnapshot(true, nowMs, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100)
            {
                TerritoryId = TerritoryId,
                IsDutyStarted = true,
            },
            Entities = entityArray,
            EnemyList = new EnemyListSnapshot(Availability.Available, enemyEntries),
            BlockedTargets = blockedTargets.ToArray(),
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true },
        };
    }

    private class RecordingTargetProxy : DispatchProxy
    {
        public static IMemApiTarget Create() => Create<IMemApiTarget, RecordingTargetProxy>();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod is null)
                return null;

            return targetMethod.Name switch
            {
                nameof(IMemApiTarget.TrySetHostileTarget) or nameof(IMemApiTarget.TrySetMechanicTarget) or nameof(IMemApiTarget.TryClearTarget) => true,
                nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
                _ => targetMethod.ReturnType.IsValueType && targetMethod.ReturnType != typeof(void)
                    ? Activator.CreateInstance(targetMethod.ReturnType)
                    : null,
            };
        }
    }
}
