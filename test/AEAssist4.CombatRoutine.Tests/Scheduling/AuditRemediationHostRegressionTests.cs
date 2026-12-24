using System.Numerics;
using System.Text.Json;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.Scripting;
using Dalamud.Game.DutyState;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using ContractActionTarget = AEAssist4.CombatRoutine.Contracts.ActionTarget;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 宿主关键审计修复回归测试：覆盖 HoldCasts 移动解耦、ActivePlan 抢占预算保护与共通技能让位、
/// 共通技能开关所有权移交，以及独立职业轴 burstPlan、近战身位与 FrameView 共享射程缓存。
/// </summary>
public sealed class AuditRemediationHostRegressionTests
{
    private const uint SecondWindId = 7541;
    private const uint BloodbathId = 7542;
    private const uint LucidDreamingId = 7562;
    private const uint HeadGrazeId = 7551;
    private const uint InterjectId = 7538;
    private const uint EsunaId = 7568;
    private const uint RaiseId = 125;
    private const uint SwiftcastId = 7561;
    private const uint ThinAirId = 7430;
    private const uint ThinAirStatusId = 1217;

    [Fact]
    public void HoldCastsKeepsPlayerIsMovingFalseAndBlocksHardcastWhileAllowingInstantGcd()
    {
        var hardcast = Intent(10, ActionLane.Gcd);
        var instant = Intent(11, ActionLane.Gcd);
        var scheduler = new CombatScheduler();
        var host = new Host();
        var rotation = new HoldCastsObservationRotation(hardcast, instant);

        ActionStateSnapshot[] spells =
        [
            ItemState(hardcast.ActionKey, 0) with { CastTimeMs = 1_500, ResolvedId = 10 },
            ItemState(instant.ActionKey, 0) with { CastTimeMs = 0, ResolvedId = 11 }
        ];

        WithFrame(frame => scheduler.ExecuteFrame(
            frame with
            {
                Player = frame.Player with { IsMoving = false },
                ActionStates = spells
            },
            State(100, gcd: 0) with { HoldCasts = true },
            host,
            rotation,
            true,
            false));

        Assert.Equal(2, rotation.Observations.Count);
        foreach (var observation in rotation.Observations)
        {
            Assert.False(observation.IsMoving);
            Assert.True(observation.HoldCasts);
            Assert.True(observation.CannotHardcast);
        }

        var block = Assert.IsType<CastBlockVerdict>(scheduler.Verdicts.LastCastBlock);
        Assert.True(block.Movement);
        Assert.Equal(1_500L, block.CastTimeMs);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(11u, attempt.ActualId);
        Assert.Equal(ActionAttemptState.Submitted, attempt.State);
    }

    [Fact]
    public void HoldCastsIsPreservedInSettleExecutionEventCallback()
    {
        var instant = Intent(11, ActionLane.Gcd);
        var scheduler = new CombatScheduler();
        var host = new Host();
        var rotation = new HoldCastsSettleRotation(instant);
        ActionStateSnapshot[] spells = [ItemState(instant.ActionKey, 0) with { CastTimeMs = 0, ResolvedId = 11 }];

        ulong actorId = 0;
        WithFrame(frame =>
        {
            actorId = frame.Player.ObjectId;
            scheduler.ExecuteFrame(
                frame with { ActionStates = spells },
                State(100, gcd: 0) with { HoldCasts = false },
                host,
                rotation,
                true,
                false);
        }, nowMs: 100);
        Assert.Equal(ActionAttemptState.Submitted, Assert.Single(scheduler.Attempts).State);

        var confirmEvent = new CombatEvent(CombatEventKind.ActionEffect, actorId, 11, 180, 2, 1);
        WithFrame(frame => scheduler.ExecuteFrame(
            frame with { ActionStates = spells },
            State(200, gcd: 2_400, cycle: 2) with { HoldCasts = true },
            host,
            rotation,
            true,
            false), [confirmEvent], 200);

        Assert.Equal([true], rotation.ExecutionEventHoldCasts);
    }

    [Fact]
    public void ActivePlanDoesNotTimeOutDuringContinuousFrameworkRaiseHoldPreemption()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            ObjectId = 1,
            Job = JobId.WhiteMage,
            Role = JobRole.Healer,
            Level = 100,
            CurrentHp = 1_000,
            MaxHp = 1_000,
            CurrentMp = 10_000,
            MaxMp = 10_000,
            IsDead = false,
            IsMoving = false
        });
        var deadAlly = new PartyMemberSnapshot(2, 20, null, 100, 0, 100, 0, 10_000, true)
        {
            Role = JobRole.Tank,
            PositionYalms = new Vector3(2, 0, 0),
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true
        };
        world.SetParty([deadAlly]);
        Assert.True(world.TryReadLiveEntity(1, out var playerEntity));
        Assert.True(world.TryReadLiveEntity(20, out var deadAllyEntity));
        world.SetEntities([new(playerEntity, "Player"), new(deadAllyEntity, "DeadTank")]);
        world.DeclareRange(
        [
            SimulatedActionSpec.Gcd(RaiseId, rangeYalms: 30, castMs: 8_000) with
            {
                Level = 12,
                ResourceCost = 2_400,
                RequiresDeadPlayer = true,
                InstantCastStatus = 167
            },
            SimulatedActionSpec.Ogcd(SwiftcastId, recastMs: 40_000, rangeYalms: 0) with { Level = 18 },
            SimulatedActionSpec.Ogcd(ThinAirId, recastMs: 60_000, rangeYalms: 0) with { Level = 58 }
        ]);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress, IsDutyStarted = true });

        var settings = new CombatRoutineSettings { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = false };
        var scheduler = new CombatScheduler(settings, aoeActions: null, frameworkActionDecision: new(settings, world), actions: world);
        var host = new Host();
        var stepIntent = Intent(10, ActionLane.Gcd) with { ConfirmPolicy = ConfirmPolicy.FireAndForget };
        var rotation = new PlanRotation([PlanStepResult.Execute(stepIntent)]);

        scheduler.RegisterPlans([
            PlanDefinition.Create("raise-hold-plan", PlanKind.Sequence, PlanActivationPolicy.Explicit)
                .WithSteps([new("step-1")])
                .WithCallback((_, _) => PlanStepResult.Wait)
        ]);
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("raise-hold-plan", "test")));

        StatusSnapshot[] holdStatuses = [new(1, ThinAirStatusId, 1, 10_000, 0)];
        PartyMemberSnapshot[] deadParty = [deadAlly];
        EntitySnapshot[] entities = [playerEntity, deadAllyEntity];
        ActionStateSnapshot[] actionStates = [ItemState(stepIntent.ActionKey, 0) with { CastTimeMs = 0, ResolvedId = 10 }];
        var playerSnapshot = world.ReadPlayer()!.Value;

        // 连续 1100ms（大于 1000ms 步骤预算）被 FrameworkRaiseDecision 的 holdFrame=true 抢占。
        // gcd=400 使 CanSubmitGcd=true 而 CanSubmitOgcd=false，触发 WHM 无中生有+即刻准备期的 holdFrame=true。
        foreach (var nowMs in new long[] { 100, 600, 1_200 })
        {
            var frame = BuildFrame(nowMs, playerSnapshot, world.Encounter, entities, deadParty, holdStatuses, actionStates);
            scheduler.ExecuteFrame(in frame, State(nowMs, gcd: 400, duration: 2_500), host, rotation, true, false);
            Assert.Equal(PlanState.Active, scheduler.PlanState);
            Assert.Equal(PlanAbortReason.None, scheduler.PlanAbortReason);
            Assert.Empty(scheduler.Attempts);
        }

        // 抢占结束（无死亡队友），plan 恢复推进并完成全部步骤。
        var aliveAllyEntity = deadAllyEntity with { IsDead = false, CurrentHp = 100 };
        var aliveParty = deadAlly with { IsDead = false, CurrentHp = 100 };
        var resumedFrame = BuildFrame(1_300, playerSnapshot, world.Encounter, [playerEntity, aliveAllyEntity], [aliveParty], [], actionStates);
        scheduler.ExecuteFrame(in resumedFrame, State(1_300, gcd: 0, duration: 2_500), host, rotation, true, false);

        Assert.Equal(PlanState.Completed, scheduler.PlanState);
        Assert.Equal(PlanAbortReason.None, scheduler.PlanAbortReason);
        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(10u, attempt.ActualId);
        Assert.Equal(ActionAttemptState.Confirmed, attempt.State);
    }

    [Fact]
    public void ActivePlanDoesNotTimeOutDuringContinuousMitigationPreemption()
    {
        var settings = new CombatRoutineSettings { IsEnabled = true, AutoMitigation = true };
        var scheduler = new CombatScheduler(settings, aoeActions: null);
        var host = new Host();
        var planIntent = Intent(10) with { ConfirmPolicy = ConfirmPolicy.FireAndForget };
        var mitigationKey = new ActionCatalogKey("action-20");
        var rotation = new PreemptableMitigationPlanRotation(planIntent, mitigationKey, 20);

        scheduler.RegisterPlans([
            PlanDefinition.Create("mitigation-hold-plan", PlanKind.Sequence, PlanActivationPolicy.Explicit)
                .WithSteps([new("step-1")])
                .WithCallback((_, _) => PlanStepResult.Wait)
        ]);
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("mitigation-hold-plan", "test")));

        var player = new PlayerSnapshot(7, JobId.Bard, 100, null, 0, 1_000, 1_000, null, null)
        {
            Role = JobRole.RangedDps,
            IsDead = false
        };
        var encounter = default(EncounterSnapshot) with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress };
        ActionStateSnapshot[] actionStates =
        [
            ItemState(planIntent.ActionKey, 0) with { ResolvedId = 10 },
            ItemState(mitigationKey, 0) with { ResolvedId = 20 }
        ];

        // 连续 1100ms（大于 1000ms 步骤预算）在可出 oGCD 的窗口内被减伤决策抢占。
        (long NowMs, long RaidwideAtMs, long Cycle)[] preemptFrames =
        [
            (100, 1_800, 1),
            (600, 2_400, 2),
            (1_200, 3_000, 3)
        ];
        foreach (var (nowMs, raidwideAtMs, cycle) in preemptFrames)
        {
            var events = cycle > 1
                ? new CombatEventBatch(nowMs - 20, nowMs, new(EventLossKind.Complete, null),
                    new[] { new CombatEvent(CombatEventKind.ActionEffect, 7, 20, nowMs - 10, 1, (ulong)(cycle - 1)) })
                : new CombatEventBatch(0, nowMs, new(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty);
            var frame = BuildFrame(nowMs, player, encounter, [], [], [], actionStates) with { Events = events };
            scheduler.ExecuteFrame(in frame, State(nowMs, gcd: 1_500, cycle: cycle) with { RaidwideAtMs = raidwideAtMs }, host, rotation, true, false);
            Assert.Equal(PlanState.Active, scheduler.PlanState);
            Assert.Equal(PlanAbortReason.None, scheduler.PlanAbortReason);
        }

        Assert.Equal(3, rotation.MitigationCalls);

        // 抢占结束，plan 立即推进并完成。
        var resumedFrame = BuildFrame(1_300, player, encounter, [], [], [], actionStates) with
        {
            Events = new CombatEventBatch(1_280, 1_300, new(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.ActionEffect, 7, 20, 1_290, 1, 3) })
        };
        scheduler.ExecuteFrame(in resumedFrame, State(1_300, gcd: 1_500, cycle: 4), host, rotation, true, false);

        Assert.Equal(PlanState.Completed, scheduler.PlanState);
        Assert.Equal(PlanAbortReason.None, scheduler.PlanAbortReason);
        Assert.Contains(scheduler.Attempts, a => a.ActualId == 10u && a.State == ActionAttemptState.Confirmed);
    }

    [Theory]
    [InlineData(JobId.WhiteMage, JobRole.Healer, 1_000u, 1_000u, 8_000u, 10_000u, LucidDreamingId)]
    [InlineData(JobId.Samurai, JobRole.MeleeDps, 300u, 1_000u, 0u, 0u, SecondWindId)]
    [InlineData(JobId.Samurai, JobRole.MeleeDps, 500u, 1_000u, 0u, 0u, BloodbathId)]
    public void NonUrgentFrameworkUtilitiesYieldOgcdSlotWhenActivePlanHasPendingAction(
        JobId job, JobRole role, uint hp, uint maxHp, uint mp, uint maxMp, uint utilityActionId)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            ObjectId = 1,
            Job = job,
            Role = role,
            Level = 100,
            CurrentHp = hp,
            MaxHp = maxHp,
            CurrentMp = mp,
            MaxMp = maxMp,
            IsDead = false
        });
        world.DeclareRange([SimulatedActionSpec.Ogcd(utilityActionId, recastMs: 60_000, rangeYalms: 0) with { Level = 8 }]);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress, IsDutyStarted = true });

        var settings = new CombatRoutineSettings { IsEnabled = true };
        var scheduler = new CombatScheduler(settings, aoeActions: null, frameworkActionDecision: new(settings, world), actions: world);
        var host = new Host();
        var planIntent = Intent(10) with { ConfirmPolicy = ConfirmPolicy.FireAndForget };
        var rotation = new PlanRotation([PlanStepResult.Execute(planIntent)]);

        scheduler.RegisterPlans([
            PlanDefinition.Create("ogcd-priority-plan", PlanKind.Sequence, PlanActivationPolicy.Explicit)
                .WithSteps([new("step-1")])
                .WithCallback((_, _) => PlanStepResult.Wait)
        ]);
        Assert.Equal(PlanRequestResult.Accepted, scheduler.RequestPlan(new("ogcd-priority-plan", "test")));

        EntitySnapshot[] entities = utilityActionId == BloodbathId
            ? [new(50UL, 500u, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 1f, 0f, null, false, null, null, true, true, false, true, 100_000, 100_000, null, null, null)]
            : [];
        ActionStateSnapshot[] actionStates = [ItemState(planIntent.ActionKey, 0) with { ResolvedId = 10 }];
        var frame = BuildFrame(100, world.ReadPlayer()!.Value, world.Encounter, entities, [], [], actionStates);
        scheduler.ExecuteFrame(in frame, State(100, gcd: 1_500), host, rotation, true, false);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(10u, attempt.ActualId);
        Assert.NotEqual(utilityActionId, attempt.ActualId);
        Assert.Equal(PlanState.Completed, scheduler.PlanState);
    }

    [Theory]
    [InlineData(JobId.Bard, JobRole.RangedDps, HeadGrazeId, false, false, true)]
    [InlineData(JobId.Bard, JobRole.RangedDps, HeadGrazeId, true, false, false)]
    [InlineData(JobId.Warrior, JobRole.Tank, InterjectId, false, false, true)]
    [InlineData(JobId.Warrior, JobRole.Tank, InterjectId, true, false, false)]
    [InlineData(JobId.Bard, JobRole.RangedDps, HeadGrazeId, true, true, true)]
    public void FrameworkInterruptYieldsOnlyWhenActiveRotationDeclaresAutoInterruptSetting(
        JobId job, JobRole role, uint expectedActionId, bool withRotation, bool declareEsunaInstead, bool expectedAttempt)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { ObjectId = 1, Job = job, Role = role, Level = 100, IsDead = false });
        var enemy = new SimEntity(default(EntitySnapshot) with
        {
            ObjectId = 20,
            Category = CombatEntityCategory.Hostile,
            CurrentHp = 100,
            MaxHp = 100,
            IsHostile = true,
            IsDead = false,
            DataId = 200,
            IsTargetable = true,
            InCombat = true,
            IsCasting = true,
            IsCastInterruptible = true,
            CastActionId = 9001,
            CastRemainingMs = 1_500,
            PositionYalms = new Vector3(3, 0, 0),
            HitboxRadiusYalms = 1.0f
        }, "Caster");
        Assert.True(world.TryReadLiveEntity(1, out var playerEntity));
        world.SetEntities([new(playerEntity, "Player"), enemy]);
        world.SetEnemyList([20]);
        world.SetCurrentTarget(20);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress, IsDutyStarted = true });
        world.DeclareRange([SimulatedActionSpec.Ogcd(expectedActionId, recastMs: 30_000, rangeYalms: 25) with { Level = 18 }]);

        var settings = new CombatRoutineSettings
        {
            IsEnabled = true,
            AutoInterrupt = true,
            AutoCleanse = true,
            AutoRaise = false
        };

        var declaredKey = declareEsunaInstead ? "esuna" : "auto-interrupt";
        var rotation = withRotation
            ? CreateDeclaredSettingRotation(job, declaredKey)
            : null;
        var scheduler = new CombatScheduler(settings, aoeActions: null, frameworkActionDecision: new(settings, world), actions: world);
        var host = new WorldExecutionHost(world);
        var frame = BuildFrame(100, world.ReadPlayer()!.Value, world.Encounter, [playerEntity, enemy.Snapshot], [], [], []);

        scheduler.ExecuteFrame(in frame, State(100, gcd: 1_500), host, rotation, true, false);

        if (expectedAttempt)
        {
            var attempt = Assert.Single(scheduler.Attempts);
            Assert.Equal(expectedActionId, attempt.ActualId);
        }
        else
        {
            Assert.Empty(scheduler.Attempts);
        }
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void FrameworkCleanseYieldsOnlyWhenActiveRotationDeclaresEsunaSetting(
        bool withRotation, bool declareInterruptInstead, bool expectedAttempt)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            ObjectId = 1,
            Job = JobId.WhiteMage,
            Role = JobRole.Healer,
            Level = 100,
            CurrentHp = 1_000,
            MaxHp = 1_000,
            CurrentMp = 10_000,
            MaxMp = 10_000,
            IsDead = false
        });
        var ally = new PartyMemberSnapshot(2, 20, null, 100, 0, 1_000, 1_000, 10_000, false)
        {
            Role = JobRole.Tank,
            PositionYalms = new Vector3(3, 0, 0),
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true
        };
        world.SetParty([ally]);
        Assert.True(world.TryReadLiveEntity(1, out var playerEntity));
        Assert.True(world.TryReadLiveEntity(20, out var allyEntity));
        world.SetEntities([new(playerEntity, "Player"), new(allyEntity, "Ally")]);
        StatusSnapshot[] statuses = [new(20, 18, 99, 10_000, 0) { CanDispel = true }];
        world.SetStatuses(statuses);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress, IsDutyStarted = true });
        world.DeclareRange([SimulatedActionSpec.Gcd(EsunaId, rangeYalms: 30, castMs: 0) with { Level = 10 }]);

        var settings = new CombatRoutineSettings
        {
            IsEnabled = true,
            AutoCleanse = true,
            AutoInterrupt = true,
            AutoRaise = false
        };

        var declaredKey = declareInterruptInstead ? "auto-interrupt" : "esuna";
        var rotation = withRotation
            ? CreateDeclaredSettingRotation(JobId.WhiteMage, declaredKey)
            : null;
        var scheduler = new CombatScheduler(settings, aoeActions: null, frameworkActionDecision: new(settings, world), actions: world);
        var host = new WorldExecutionHost(world);
        var frame = BuildFrame(100, world.ReadPlayer()!.Value, world.Encounter, [playerEntity, allyEntity], [ally], statuses, []) with
        {
            HasAnyDispellableStatus = true
        };

        scheduler.ExecuteFrame(in frame, State(100, gcd: 0), host, rotation, true, false);

        if (expectedAttempt)
        {
            var attempt = Assert.Single(scheduler.Attempts);
            Assert.Equal(EsunaId, attempt.ActualId);
            Assert.Equal(20UL, attempt.TargetObjectId);
        }
        else
        {
            Assert.Empty(scheduler.Attempts);
        }
    }

    [Fact]
    public void TimelinePlanExtractorProjectsPhaseBurstWindowsWhenScheduleIsNull()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace AuditBurstScripts;

            public sealed class StandaloneBurstScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("*");
                    plan.AllowBurstWindow("*", 10000, 30000);
                    plan.HoldBurstWindow("*", 50000, 65000);
                }
            }
            """;

        using var dir = new TemporaryDirectory();
        var scriptPath = Path.Combine(dir.Path, "StandaloneBurst.cs");
        File.WriteAllText(scriptPath, source);
        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("StandaloneBurst.cs", scriptPath, source)],
            Path.Combine(dir.Path, ".cache"),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        using var compiled = compile.Compiled!;

        var extraction = TimelineScriptPlanExtractor.Extract(compiled, encounterSchedule: null);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));
        var plan = extraction.Plan!;

        Assert.Equal(2, plan.ProjectedBurstWindows.Count);
        Assert.Equal(new TimelineBurstWindow(10_000, 30_000, TimelineBurstMode.Allowed), plan.ProjectedBurstWindows[0]);
        Assert.Equal(new TimelineBurstWindow(50_000, 65_000, TimelineBurstMode.Forbidden), plan.ProjectedBurstWindows[1]);
    }

    [Fact]
    public void MeleePositionalAdvisorRespectsOmnidirectionalTargetAndAcrForecastPriority()
    {
        var spellKey = new ActionCatalogKey("sam.jinpu");
        var normalEnemy = default(EntitySnapshot) with
        {
            ObjectId = 9,
            Category = CombatEntityCategory.Hostile,
            CurrentHp = 100,
            MaxHp = 100,
            IsHostile = true,
            IsDead = false,
            IsOmnidirectional = false
        };
        var omnidirectionalEnemy = normalEnemy with { IsOmnidirectional = true };

        var baseFrame = default(CombatFrame) with
        {
            Header = new(100, 1, 1),
            Encounter = default(EncounterSnapshot) with { InCombat = true, IsPvp = false },
            Player = new PlayerSnapshot(1, JobId.Samurai, 100, null, 0, 100, 100, null, null)
            {
                Role = JobRole.MeleeDps,
                IsDead = false,
                CurrentTargetObjectId = 9,
                Combo = new ComboSnapshot(SamuraiActions.Jinpu.CanonicalId, 10_000)
            },
            CurrentTarget = new CurrentTargetSnapshot(9),
            Entities = new[] { normalEnemy },
            ActionStates = new[] { ItemState(spellKey, 0) }
        };

        // 目标无身位要求时，即使已决策带身位战技或有 ACR 预报，也必须返回 None。
        var omniFrame = baseFrame with { Entities = new[] { omnidirectionalEnemy } };
        Assert.Equal(
            MeleePositionalAdvisor.None,
            MeleePositionalAdvisor.Evaluate(in omniFrame, SamuraiActions.Gekko.CanonicalId, MeleePositionalAdvisor.Flank));

        // resolvedGcdActionId == 0 时，优先采用 acrForecastPositional（覆盖第三层连击前瞻的 Rear）。
        Assert.Equal(
            MeleePositionalAdvisor.Flank,
            MeleePositionalAdvisor.Evaluate(in baseFrame, resolvedGcdActionId: 0, acrForecastPositional: MeleePositionalAdvisor.Flank));

        // resolvedGcdActionId != 0 时，精确已决策技能身位优先于 ACR 预报。
        Assert.Equal(
            MeleePositionalAdvisor.Rear,
            MeleePositionalAdvisor.Evaluate(in baseFrame, SamuraiActions.Gekko.CanonicalId, acrForecastPositional: MeleePositionalAdvisor.Flank));
    }

    [Fact]
    public void FrameViewRangeCheckSupportsOverOneHundredTwentyEightQueriesWithoutDegradingToNull()
    {
        const uint actionId = 142;
        var spellKey = new ActionCatalogKey("test.fire");
        var spyActions = new CountingRangeCheckMemApi(new SimulatedCombatWorld(), targetId => targetId % 2 == 0);
        var frameView = new FrameView(spyActions);
        var frame = default(CombatFrame) with
        {
            Header = new(1_000, 1, 1),
            ActionStates = new[]
            {
                new ActionStateSnapshot(
                    spellKey,
                    Availability.Available,
                    actionId,
                    actionId,
                    true,
                    true,
                    2_500,
                    0,
                    null,
                    0,
                    null,
                    null,
                    null,
                    null,
                    null,
                    ActionTargetCompatibility.Hostile)
            }
        };
        frameView.Update(in frame);

        // 查询 160 个不同目标（远超 32 与缓存上限 128），全部应返回真实布尔值而非 null。
        for (ulong targetId = 1; targetId <= 160; targetId++)
        {
            var expected = targetId % 2 == 0;
            Assert.Equal(expected, frameView.IsActionTargetReachable(spellKey, targetId));
        }

        Assert.Equal(160, spyActions.TotalRangeChecks);

        // 同帧内前 128 对命中共享缓存，不再触发底层 CheckActionRange。
        for (ulong targetId = 1; targetId <= 128; targetId++)
        {
            var expected = targetId % 2 == 0;
            Assert.Equal(expected, frameView.IsActionTargetReachable(spellKey, targetId));
        }

        Assert.Equal(160, spyActions.TotalRangeChecks);

        // 超出 128 容量后的项仍可正常回源查询返回真实可达性，不退化为 null。
        Assert.False(frameView.IsActionTargetReachable(spellKey, 129));
        Assert.True(frameView.IsActionTargetReachable(spellKey, 130));
        Assert.Equal(162, spyActions.TotalRangeChecks);
    }

    [Fact]
    public void TargetingFrameAndCallbackFrameShareRangeCheckCacheWithinSameFrame()
    {
        const uint spellId = 142;
        var spellKey = new ActionCatalogKey("test.fire");
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { ObjectId = 1, Job = JobId.BlackMage, Role = JobRole.MagicDps, Level = 100 });
        var enemy11 = new SimEntity(default(EntitySnapshot) with
        {
            ObjectId = 11,
            Category = CombatEntityCategory.Hostile,
            CurrentHp = 100,
            MaxHp = 100,
            IsHostile = true,
            IsDead = false,
            DataId = 110,
            IsTargetable = true,
            InCombat = true,
            PositionYalms = new Vector3(5, 0, 0),
            HitboxRadiusYalms = 0.5f
        }, "Enemy11");
        var enemy12 = new SimEntity(default(EntitySnapshot) with
        {
            ObjectId = 12,
            Category = CombatEntityCategory.Hostile,
            CurrentHp = 100,
            MaxHp = 100,
            IsHostile = true,
            IsDead = false,
            DataId = 120,
            IsTargetable = true,
            InCombat = true,
            PositionYalms = new Vector3(15, 0, 0),
            HitboxRadiusYalms = 0.5f
        }, "Enemy12");
        Assert.True(world.TryReadLiveEntity(1, out var playerEntity));
        world.SetEntities([new(playerEntity, "Player"), enemy11, enemy12]);
        world.SetEnemyList([11, 12]);
        world.SetCurrentTarget(11);
        world.SetEncounter(world.Encounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress, IsDutyStarted = true });
        world.Declare(SimulatedActionSpec.Gcd(spellId, rangeYalms: 10));

        var spyActions = new CountingRangeCheckMemApi(world);
        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        services.AddSingleton<IMemApiAction>(spyActions);
        services.AddSingleton(new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            TargetSelector = new TargetSelectorSettings { Enabled = true },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, AoeEnabled = true }
        });
        using var provider = services.BuildServiceProvider();

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var hotkeys = provider.GetRequiredService<CombatRoutineHotkeys>();
        var timeline = provider.GetRequiredService<TimelineInterpreter>();
        var dispatcher = provider.GetRequiredService<IBindingDispatcher>();

        var targetingResults = new List<(bool? First, bool? Second)>();
        var callbackResults = new List<(bool? First, bool? Second)>();

        var sessionKey = PackageSessionKey.Create("shared-range-cache");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var catalog = new ActionCatalog([new(spellKey, ContractActionKind.Gcd, spellId, ActionTargetCompatibility.Hostile, false)]);
        AoeTargetingCallback aoeCallback = (frame, _, _) =>
        {
            targetingResults.Add((frame.IsActionTargetReachable(spellKey, 11), frame.IsActionTargetReachable(spellKey, 12)));
            return new(11, spellKey, 200, 2);
        };
        ResolverCallback resolveCallback = (frame, _) =>
        {
            callbackResults.Add((frame.IsActionTargetReachable(spellKey, 11), frame.IsActionTargetReachable(spellKey, 12)));
            return ResolverResult.NoDecision;
        };
        var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Gcd, "probe", resolveCallback)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("shared.cache"), new RotationId("shared.cache.rot")),
            "shared-cache",
            "test",
            [JobId.BlackMage],
            1,
            100,
            "Combat",
            ResolverRegistrations: frozen.Resolvers,
            ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
            {
                ["Gcd:probe"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolveCallback)
            },
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            AoeTargeting = registry.Register(sessionKey, PackageCallbackKind.AoeTargeting, aoeCallback)
        };
        using var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], timeline));
        var ui = new RotationUiService().CreateSession(
            metadata.Identity,
            sessionKey,
            Path.GetTempPath(),
            new RotationUi([], [], []),
            new HashSet<string>(StringComparer.Ordinal),
            catalog);
        ((ICombatRoutineHost)routine).SetCurrentRotation(new LoadedRotation("shared-cache", "shared-cache.dll", proxy, ui, metadata.Identity, sessionKey));

        world.Advance(100);
        routine.ProcessFrame(hotkeys, timeline, dispatcher);

        Assert.Equal(1, routine.Snapshot.PublishDiagnostics.PublishedFrames);
        var targeting = Assert.Single(targetingResults);
        var callback = Assert.Single(callbackResults);
        Assert.Equal((true, false), targeting);
        Assert.Equal((true, false), callback);
        Assert.Equal(1, spyActions.CountFor(spellId, 11));
        Assert.Equal(1, spyActions.CountFor(spellId, 12));
        Assert.Equal(2, spyActions.TotalRangeChecks);
    }

    private static CombatFrame BuildFrame(
        long nowMs,
        PlayerSnapshot player,
        EncounterSnapshot encounter,
        EntitySnapshot[] entities,
        PartyMemberSnapshot[] party,
        StatusSnapshot[] statuses,
        ActionStateSnapshot[] actionStates) => default(CombatFrame) with
        {
            Header = new(nowMs, 1, 1),
            Player = player,
            CurrentTarget = new CurrentTargetSnapshot(player.CurrentTargetObjectId),
            Encounter = encounter,
            Entities = entities,
            Party = party,
            Statuses = statuses,
            ActionStates = actionStates
        };

    private static DeclaredSettingRotation CreateDeclaredSettingRotation(JobId job, string declaredSettingKey)
        => new(job, declaredSettingKey);

    private sealed class HoldCastsObservationRotation(ActionIntent hardcast, ActionIntent instant) : IRotationCallbackHost
    {
        public string Name => "hold-casts-observer";
        public string Author => "test";
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations { get; } =
        [
            new("hardcast", ResolverLane.Gcd),
            new("instant", ResolverLane.Gcd)
        ];
        public List<(bool? IsMoving, bool HoldCasts, bool CannotHardcast)> Observations { get; } = [];

        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
        {
            Observations.Add((frame.Player.IsMoving, frame.HoldCasts, FrameQuery.CannotHardcast(frame)));
            return resolverKey switch
            {
                "hardcast" => ResolverResult.Execute(hardcast),
                "instant" => ResolverResult.Execute(instant),
                _ => ResolverResult.NoDecision
            };
        }

        public void Dispose() { }
    }

    private sealed class HoldCastsSettleRotation(ActionIntent instant) : IRotationCallbackHost
    {
        private bool _submitted;
        public string Name => "hold-casts-settle-observer";
        public string Author => "test";
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations { get; } = [new("instant", ResolverLane.Gcd)];
        public List<bool> ExecutionEventHoldCasts { get; } = [];

        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
        {
            if (_submitted)
                return ResolverResult.NoDecision;
            _submitted = true;
            return ResolverResult.Execute(instant);
        }

        public void OnExecutionEvent(ExecutionEvent executionEvent, ICombatFrame frame)
        {
            if (executionEvent.AttemptState == ActionAttemptState.Confirmed)
                ExecutionEventHoldCasts.Add(frame.HoldCasts);
        }

        public void Dispose() { }
    }

    private sealed class PreemptableMitigationPlanRotation(
        ActionIntent planIntent,
        ActionCatalogKey mitigationKey,
        uint mitigationActionId) : IRotationCallbackHost
    {
        private bool _planExecuted;
        public string Name => "preemptable-mitigation-plan";
        public string Author => "test";
        public bool SupportsMitigation => true;
        public int MitigationCalls { get; private set; }
        public ActionCatalog ActionCatalog { get; } = new(
        [
            new(planIntent.ActionKey, planIntent.Kind, 10, ActionTargetCompatibility.Self, false),
            new(mitigationKey, ContractActionKind.Ogcd, mitigationActionId, ActionTargetCompatibility.Self, false)
        ]);

        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;

        public PlanStepResult AdvancePlan(ICombatFrame frame, long epoch, PlanInvocation invocation)
        {
            if (!_planExecuted)
            {
                _planExecuted = true;
                return PlanStepResult.Execute(planIntent);
            }

            return PlanStepResult.Complete;
        }

        public MitigationAction? ResolveMitigation(ICombatFrame frame, MitigationRequest request, long epoch)
        {
            MitigationCalls++;
            return new(mitigationKey, ContractActionTarget.Self);
        }

        public void Dispose() { }
    }

    private sealed class DeclaredSettingRotation(JobId job, string declaredSettingKey) : IRotationCallbackHost
    {
        public string Name => "declared-setting-rotation";
        public string Author => "test";
        public IReadOnlyList<JobId> SupportedJobs { get; } = [job];
        public bool HasDeclaredSetting(string key) => string.Equals(key, declaredSettingKey, StringComparison.Ordinal);
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public void Dispose() { }
    }

    private sealed class WorldExecutionHost(SimulatedCombatWorld world) : IActionExecutionHost
    {
        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame)
            => new(ContractErrorCode.None, 0, ResolvedActionTarget.ForObjectId(frame.Player.ObjectId));

        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target)
            => ContractErrorCode.None;

        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
            => world.TryUseAction(actualId, NativeActionKind.Action, target).Succeeded;
    }

    private sealed class CountingRangeCheckMemApi(
        IMemApiAction inner,
        Func<ulong, bool>? customRangeCheck = null) : IMemApiAction
    {
        private readonly Dictionary<(uint ActionId, ulong TargetId), int> _counts = new();

        public int TotalRangeChecks { get; private set; }
        public int CountFor(uint actionId, ulong targetId) => _counts.TryGetValue((actionId, targetId), out var count) ? count : 0;

        public float AnimationLock => inner.AnimationLock;
        public uint? SkillSpeed => inner.SkillSpeed;
        public uint? SpellSpeed => inner.SpellSpeed;
        public uint? CriticalHit => inner.CriticalHit;
        public uint? DirectHit => inner.DirectHit;
        public uint? Determination => inner.Determination;
        public float GetRemainingGCDMs() => inner.GetRemainingGCDMs();
        public float GetGCDDurationMs() => inner.GetGCDDurationMs();
        public ComboSnapshot? ReadCombo() => inner.ReadCombo();
        public bool IsUnlocked(uint actionId) => inner.IsUnlocked(actionId);
        public bool IsLevelEnough(uint actionId) => inner.IsLevelEnough(actionId);
        public bool IsActionOffCooldown(uint actionId) => inner.IsActionOffCooldown(actionId);
        public bool IsResourceSufficient(uint actionId) => inner.IsResourceSufficient(actionId);
        public bool IsReady(uint actionId) => inner.IsReady(actionId);
        public bool AreUseConditionsMet(uint actionId, bool targetSelf = false) => inner.AreUseConditionsMet(actionId, targetSelf);
        public bool IsReadyOnTarget(uint actionId, ulong targetObjectId) => inner.IsReadyOnTarget(actionId, targetObjectId);
        public PhantomActionSlots ReadPhantomActions() => inner.ReadPhantomActions();
        public bool CanQueueGcd(uint actionId, float cooldownRemainingMs, ulong targetObjectId = 0xE000_0000) => inner.CanQueueGcd(actionId, cooldownRemainingMs, targetObjectId);
        public float GetCooldownMs(uint actionId) => inner.GetCooldownMs(actionId);
        public float GetNextChargeMs(uint actionId) => inner.GetNextChargeMs(actionId);
        public TimeSpan GetRecastTime(uint actionId) => inner.GetRecastTime(actionId);
        public uint CurrentCharges(uint actionId) => inner.CurrentCharges(actionId);
        public int MaxCharges(uint actionId) => inner.MaxCharges(actionId);
        public uint CheckActionChange(uint actionId) => inner.CheckActionChange(actionId);
        public float GetActionRange(uint actionId) => inner.GetActionRange(actionId);
        public ushort? RecastGroup(uint actionId) => inner.RecastGroup(actionId);
        public ActionQueueRead? ReadActionQueue() => inner.ReadActionQueue();
        public ItemStateRead ReadItemState(uint itemId) => inner.ReadItemState(itemId);
        public ActionSequenceRead ReadActionSequence() => inner.ReadActionSequence();
        public uint CurrentCastingActionId() => inner.CurrentCastingActionId();
        public BattleCastRead? ReadCurrentCast() => inner.ReadCurrentCast();
        public long GetCastTimeMs(uint actionId) => inner.GetCastTimeMs(actionId);
        public void SuppressCombatActions(ulong expectedPlayerId) => inner.SuppressCombatActions(expectedPlayerId);
        public void SuppressAutoAttack(ulong expectedPlayerId) => inner.SuppressAutoAttack(expectedPlayerId);
        public bool TryCancelCast(ulong expectedPlayerId) => inner.TryCancelCast(expectedPlayerId);
        public void PulseHotbarAction(uint actionId) => inner.PulseHotbarAction(actionId);
        public void ScheduleOwnedStatusRemoval(uint statusId, long delayMs) => inner.ScheduleOwnedStatusRemoval(statusId, delayMs);
        public ActionUseResult TryUseAction(uint actionId, NativeActionKind actionKind, ResolvedActionTarget target)
            => inner.TryUseAction(actionId, actionKind, target);

        public ActionRangeCheck CheckActionRange(uint actionId, ResolvedActionTarget target)
        {
            TotalRangeChecks++;
            var key = (actionId, target.ObjectId);
            _counts[key] = _counts.TryGetValue(key, out var existing) ? existing + 1 : 1;
            if (customRangeCheck is not null)
                return customRangeCheck(target.ObjectId) ? ActionRangeCheck.Ok : ActionRangeCheck.OutOfRange;
            return inner.CheckActionRange(actionId, target);
        }
    }
}
