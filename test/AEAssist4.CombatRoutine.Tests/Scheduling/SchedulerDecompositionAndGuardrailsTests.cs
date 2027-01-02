using AEAssist4.Actions;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Scheduling;

/// <summary>验证 <see cref="OgcdWeavePolicy"/>、<see cref="JobCombatGuardrails"/> 与调度器拆分组件（<see cref="ScheduledHostActionSlot{T}"/>、<see cref="ViperFollowupTracker"/>）的核心行为。</summary>
public sealed class SchedulerDecompositionAndGuardrailsTests
{
    [Fact]
    public void OgcdWeavePolicy_AllowGcdTailImpliesIdleAndGcdTailWhileAllowIdleBlocksGcdTail()
    {
        var baseIntent = new ActionIntent(
            new("test.ogcd"),
            ActionKind.Ogcd,
            ActionLane.Ogcd,
            ActionTarget.Self);
        var idleIntent = baseIntent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle };
        var tailIntent = baseIntent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowGcdTail };

        var tailWindow = new ExecutionWindow(
            GcdCycle: 1,
            GcdDurationMs: 2_500,
            GcdRemainingMs: 300,
            GcdQueueOpenMs: 500,
            AnimationLockRemainingMs: 0,
            EstimatedLatencyMs: 50,
            SafetyMarginMs: 100,
            WeaveLockBudgetMs: 600,
            WeavesThatFit: 0,
            AllowedWeaves: 0,
            ConfirmedWeaveCount: 0,
            SubmittedWeaveReservations: 0,
            SubmittedReservations: 0,
            RemainingWeaveCapacity: 0,
            CanSubmitGcd: true,
            OgcdQueueOpen: true,
            CanSubmitOgcd: false,
            SecondHalfOpen: true,
            ClosedForCycle: false);

        var idleWindow = tailWindow with { GcdRemainingMs = 0 };

        Assert.False(ExecutionWindowGates.Allows(baseIntent, tailWindow));
        Assert.False(ExecutionWindowGates.Allows(idleIntent, tailWindow));
        Assert.True(ExecutionWindowGates.Allows(tailIntent, tailWindow));

        Assert.True(ExecutionWindowGates.Allows(idleIntent, idleWindow));
        Assert.True(ExecutionWindowGates.Allows(tailIntent, idleWindow));
        Assert.True(ExecutionWindowGates.Allows(idleIntent, tailWindow, forced: true));
        Assert.True(ExecutionWindowGates.Allows(tailIntent, tailWindow, forced: true));

        Assert.False(ExecutionWindowGates.Allows(tailIntent, tailWindow with { ServerAckPending = true }));
        Assert.False(ExecutionWindowGates.Allows(tailIntent, tailWindow with { SubmittedReservations = 1 }));
    }

    [Fact]
    public void JobCombatGuardrails_AreConfiguredForNinjaDancerAndViperAndDefaultElsewhere()
    {
        var ninja = JobCatalog.For(JobId.Ninja)?.Guardrails;
        Assert.NotNull(ninja);
        Assert.Contains(496u, ninja.DisruptiveStatusIds.ToArray());
        Assert.False(ninja.HasMandatoryFollowupOgcdGuard);

        var dancer = JobCatalog.For(JobId.Dancer)?.Guardrails;
        Assert.NotNull(dancer);
        Assert.Contains(1818u, dancer.DisruptiveStatusIds.ToArray());
        Assert.Contains(1819u, dancer.DisruptiveStatusIds.ToArray());
        Assert.NotNull(dancer.IsActionDisruptiveFromGauge);
        Assert.Equal(14.0f, dancer.EffectiveRangedEngageMaxYalms);
        Assert.Equal(11.5f, dancer.EffectiveRangedEngageStopYalms);
        Assert.Equal(4.2f, dancer.RangedAoeCloseEnterYalms);
        Assert.Equal(2.8f, dancer.RangedAoeCloseStopYalms);
        Assert.Equal(15, dancer.RangedAoeMinLevel);

        var viper = JobCatalog.For(JobId.Viper)?.Guardrails;
        Assert.NotNull(viper);
        Assert.NotNull(viper.ShouldDeferNonUrgentUtilityFromGauge);
        Assert.True(viper.HasMandatoryFollowupOgcdGuard);
        Assert.True(ViperFollowupTracker.IsEnabledForJob(JobId.Viper));
        Assert.False(ViperFollowupTracker.IsEnabledForJob(JobId.Samurai));

        var bard = JobCatalog.For(JobId.Bard)?.Guardrails;
        Assert.Same(JobCombatGuardrails.Default, bard);
    }

    [Fact]
    public void HostActionDisruptionGuard_UsesJobCatalogGuardrailsForNinjaDancerAndViper()
    {
        var normalWindow = new ExecutionWindow(
            GcdCycle: 1,
            GcdDurationMs: 2_500,
            GcdRemainingMs: 1_500,
            GcdQueueOpenMs: 500,
            AnimationLockRemainingMs: 0,
            EstimatedLatencyMs: 50,
            SafetyMarginMs: 100,
            WeaveLockBudgetMs: 600,
            WeavesThatFit: 2,
            AllowedWeaves: 2,
            ConfirmedWeaveCount: 0,
            SubmittedWeaveReservations: 0,
            SubmittedReservations: 0,
            RemainingWeaveCapacity: 2,
            CanSubmitGcd: false,
            OgcdQueueOpen: true,
            CanSubmitOgcd: true,
            SecondHalfOpen: false,
            ClosedForCycle: false);

        var mudraFrame = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = 1UL, JobId = JobId.Ninja },
            Statuses = new StatusSnapshot[] { new(TargetObjectId: 1UL, StatusId: 496u, SourceObjectId: 1UL, RemainingMs: 5_000, Stacks: 1) }
        };
        Assert.True(HostActionDisruptionGuard.IsActionDisruptive(in mudraFrame));

        var dancerDancingFrame = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = 1UL, JobId = JobId.Dancer },
            JobGauge = new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new DancerGauge(0, 0, 0, IsDancing: true, 15999u) }
        };
        Assert.True(HostActionDisruptionGuard.IsActionDisruptive(in dancerDancingFrame));

        var dancerStepFrame = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = 1UL, JobId = JobId.Dancer },
            Statuses = new StatusSnapshot[] { new(TargetObjectId: 1UL, StatusId: 1818u, SourceObjectId: 1UL, RemainingMs: 5_000, Stacks: 1) }
        };
        Assert.True(HostActionDisruptionGuard.IsActionDisruptive(in dancerStepFrame));

        var viperLegacyFrame = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = 1UL, JobId = JobId.Viper },
            JobGauge = new JobGaugePayload { Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.FirstLegacy) }
        };
        Assert.True(HostActionDisruptionGuard.ShouldDeferNonUrgentUtility(in viperLegacyFrame, in normalWindow));

        var viperNoneFrame = new CombatFrame
        {
            Player = new PlayerSnapshot { ObjectId = 1UL, JobId = JobId.Viper },
            JobGauge = new JobGaugePayload { Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.None, ViperSerpentCombo.None) }
        };
        Assert.False(HostActionDisruptionGuard.ShouldDeferNonUrgentUtility(in viperNoneFrame, in normalWindow));
    }

    [Fact]
    public void ScheduledHostActionSlot_HandlesExpiryAndSourceScopedCancel()
    {
        var slot = new ScheduledHostActionSlot<int>();
        Assert.False(slot.HasValue);

        slot.Set(42, "mechanics", deadlineMs: 1_000L);
        Assert.True(slot.HasValue);
        Assert.Equal(42, slot.Value);

        Assert.False(slot.Cancel("other"));
        Assert.True(slot.HasValue);

        Assert.True(slot.TryGetActive(999L, out var active));
        Assert.Equal(42, active);

        Assert.False(slot.TryGetActive(1_001L, out _));
        Assert.False(slot.HasValue);

        slot.Set(7, "timeline", deadlineMs: 2_000L);
        Assert.True(slot.Cancel("timeline"));
        Assert.False(slot.HasValue);
    }
}
