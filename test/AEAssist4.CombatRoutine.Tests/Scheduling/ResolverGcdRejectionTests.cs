using AEAssist4.CombatRoutine.Contracts;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>本地拒绝只影响同一目标的自动 GCD，其他来源继续使用原始动作事实。</summary>
public sealed class ResolverGcdRejectionTests
{
    private static readonly ActionIntent First = Intent(16507, ActionLane.Gcd) with { Target = ActionTarget.CurrentTarget };
    private static readonly ActionIntent Other = Intent(25797, ActionLane.Gcd) with { Target = ActionTarget.CurrentTarget };

    private readonly CombatScheduler _scheduler = new();
    private readonly RequestHost _host = new();
    private readonly PriorityRotation _rotation = new();

    [Fact]
    public void RepeatedRefusalsAllowTheSameResolverToChooseAnotherGcdWithoutCreatingPhantomAttempts()
    {
        RejectFirstThree();
        _host.Accept = true;
        Tick(151);

        Assert.Equal(Other.ActionKey, Assert.Single(_scheduler.Attempts).ActionKey);
        Assert.True(_rotation.OriginalVisibleOnUpdate);
        Assert.True(FrameQuery.ActionReady(_scheduler.LastFrame, First.ActionKey));
        Assert.Equal(4, _host.Requests);
    }

    [Fact]
    public void ARefusalOnTheCurrentTargetDoesNotHideTheSpellOnAnotherExplicitTarget()
    {
        RejectFirstThree();
        _rotation.ExplicitTarget = 24;
        _host.Accept = true;
        Tick(151);
        var accepted = Assert.Single(_scheduler.Attempts);
        Assert.Equal(First.ActionKey, accepted.ActionKey);
        Assert.Equal(24UL, accepted.TargetObjectId);
    }

    [Fact]
    public void ManualHotbarStillSubmitsTheSameSkillOnTheSameTarget()
    {
        RejectFirstThree();
        _host.Accept = true;
        Assert.True(_scheduler.TryQueueManualAction(new(16507, 16507, true, ResolvedActionTarget.ForObjectId(23),
            PlayerId: 7, TerritoryId: 1063, Job: JobId.BlackMage, PressedAtMs: 140)));
        Tick(151);
        var attempt = Assert.Single(_scheduler.Attempts);
        Assert.Equal("manual-hotbar", attempt.Source);
        Assert.Equal(16507u, attempt.ActualId);
        Assert.Equal(23UL, attempt.TargetObjectId);
    }

    [Fact]
    public void ActivePlanCanUseAnActionDeferredByTheRegularResolver()
    {
        RejectFirstThree();
        RegisterPlan(_scheduler, "plan", "step");
        _scheduler.RequestPlan(new("plan", "test"));
        _rotation.RunPlan = true;
        _host.Accept = true;
        Tick(151);
        Assert.Equal(First.ActionKey, Assert.Single(_scheduler.Attempts).ActionKey);
    }

    [Fact]
    public void SingleRefusalDoesNotDelayAnImmediateRetry()
    {
        Tick(100);
        _host.Accept = true;
        Tick(116);
        Assert.Equal(First.ActionKey, Assert.Single(_scheduler.Attempts).ActionKey);
    }

    [Fact]
    public void SpacedRefusalsDoNotAccumulate()
    {
        Tick(100);
        Tick(400);
        Tick(700);
        _host.Accept = true;
        Tick(716);
        Assert.Equal(First.ActionKey, Assert.Single(_scheduler.Attempts).ActionKey);
    }

    [Theory]
    [InlineData(39, 4)]
    [InlineData(40, 3)]
    public void ThreeRefusalsMustSpanAtLeastFortyMilliseconds(int refusalSpanMs, int expectedRequests)
    {
        _rotation.AlwaysReturnFirst = true;
        Tick(100);
        Tick(104);
        Tick(100 + refusalSpanMs);
        Tick(144);

        Assert.Equal(expectedRequests, _host.Requests);
        Assert.Empty(_scheduler.Attempts);
    }

    [Fact]
    public void HighFrameRateRefusalsDoNotDeferUntilTheTimeThresholdIsReached()
    {
        _rotation.AlwaysReturnFirst = true;
        for (var timeMs = 100; timeMs <= 140; timeMs += 4)
            Tick(timeMs);
        Assert.Equal(11, _host.Requests);

        Tick(144);
        Assert.Equal(11, _host.Requests);
        Assert.Empty(_scheduler.Attempts);
    }

    [Fact]
    public void ConstantCandidateIsRateLimitedAndRecoversWithoutAnAlternate()
    {
        _rotation.AlwaysReturnFirst = true;
        RejectFirstThree();
        for (var t = 150; t <= 580; t += 16)
            Tick(t);
        Assert.Equal(3, _host.Requests);
        Assert.Empty(_scheduler.Attempts);
        _host.Accept = true;
        Tick(700);
        Assert.Equal(First.ActionKey, Assert.Single(_scheduler.Attempts).ActionKey);
    }

    [Theory]
    [InlineData("target")]
    [InlineData("territory")]
    [InlineData("session")]
    [InlineData("gcd")]
    [InlineData("resolved")]
    [InlineData("pause")]
    [InlineData("stop")]
    [InlineData("reload")]
    [InlineData("clock")]
    public void NewContextDoesNotInheritARefusal(string change)
    {
        RejectFirstThree();
        if (change == "pause")
            Tick(145, paused: true);
        if (change == "stop")
        {
            _scheduler.Stop();
            _scheduler.Resume();
        }
        if (change == "reload")
            _scheduler.InstallPublication(_rotation);
        _host.Accept = true;
        Tick(change == "clock" ? 1 : 160,
            target: change == "target" ? 24UL : 23UL,
            territory: change == "territory" ? 1064u : 1063u,
            session: change == "session" ? 2UL : 1UL,
            cycle: change == "gcd" ? 2 : 1,
            resolved: change == "resolved" ? 7422u : 16507u);
        Assert.Equal(First.ActionKey, Assert.Single(_scheduler.Attempts).ActionKey);
    }

    [Fact]
    public void RefusalsDuringTheQueueWindowDoNotBlockTheFirstReadyFrame()
    {
        _rotation.AlwaysReturnFirst = true;
        Tick(100, remaining: 60);
        Tick(117, remaining: 43);
        Tick(140, remaining: 20);
        Tick(151, remaining: 9);
        Assert.Equal(3, _host.Requests);
        _host.Accept = true;
        Tick(161);
        Assert.Equal(4, _host.Requests);
        Assert.Equal(First.ActionKey, Assert.Single(_scheduler.Attempts).ActionKey);
    }

    private void RejectFirstThree()
    {
        Tick(100);
        Tick(117);
        Tick(140);
        Assert.Equal(3, _host.Requests);
        Assert.Equal(Contracts.ErrorCode.RequestNotAccepted, _scheduler.LastResult.ErrorCode);
        Assert.Empty(_scheduler.Attempts);
    }

    private void Tick(long ms, ulong target = 23, uint territory = 1063, ulong session = 1,
        long cycle = 1, uint resolved = 16507, bool paused = false, float remaining = 0)
    {
        var state = State(ms, gcd: remaining, cycle: cycle) with { ManualActionsEnabled = true };
        var frame = new CombatFrame
        {
            Header = new(ms, territory, session),
            Player = new(7, JobId.BlackMage, 100, default, 0, 100, 100, null, null, InCombat: true),
            CurrentTarget = new CurrentTargetSnapshot(target),
            Encounter = new EncounterSnapshot { InCombat = true, IsPvp = false },
            ActionStates = new[]
            {
                ItemState(First.ActionKey, 0) with { CanonicalId = 16507, ResolvedId = resolved, TargetCompatibility = ActionTargetCompatibility.Hostile },
                ItemState(Other.ActionKey, 0) with { CanonicalId = 25797, ResolvedId = 25797, TargetCompatibility = ActionTargetCompatibility.Hostile }
            }
        };
        _scheduler.ExecuteFrame(frame, state, _host, _rotation, true, paused);
    }

    private sealed class RequestHost : IActionExecutionHost, IManualActionExecutionHost
    {
        public int Requests { get; private set; }
        public bool Accept { get; set; }

        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame) =>
            new(Contracts.ErrorCode.None, FrameQuery.Action(frame, intent.ActionKey)!.Value.ResolvedId!.Value,
                ResolvedActionTarget.ForObjectId(intent.Target.Kind == ActionTargetKind.ObjectId
                    ? intent.Target.Value : frame.CurrentTarget.ObjectId!.Value));

        public Contracts.ErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target) => Contracts.ErrorCode.None;
        public Contracts.ErrorCode ValidateManualAction(ActionIntent intent, uint actualId, ResolvedActionTarget target) => Contracts.ErrorCode.None;
        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            Requests++;
            return Accept;
        }
    }

    private sealed class PriorityRotation() : TestRotation(First)
    {
        public bool AlwaysReturnFirst { get; set; }
        public bool RunPlan { get; set; }
        public ulong? ExplicitTarget { get; set; }
        public bool OriginalVisibleOnUpdate { get; private set; } = true;
        public override IReadOnlyList<ResolverRegistration> ResolverRegistrations => [new("gcd", ResolverLane.Gcd)];

        public override void OnUpdate(ICombatFrame frame, long epoch) =>
            OriginalVisibleOnUpdate &= FrameQuery.ActionReady(frame, First.ActionKey)
                && !frame.IsGcdRetryDeferred(First.ActionKey, frame.CurrentTarget.ObjectId.GetValueOrDefault());

        public override PlanStepResult AdvancePlan(ICombatFrame frame, long epoch, PlanInvocation invocation) =>
            RunPlan ? PlanStepResult.Execute(First) : PlanStepResult.Wait;

        public override ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
        {
            var primary = ExplicitTarget is { } target ? First with { Target = ActionTarget.ForObjectId(target) } : First;
            var targetId = ExplicitTarget ?? frame.CurrentTarget.ObjectId.GetValueOrDefault();
            var canUse = FrameQuery.ActionReady(frame, First.ActionKey) && !frame.IsGcdRetryDeferred(First.ActionKey, targetId);
            return ResolverResult.Execute(AlwaysReturnFirst || canUse ? primary : Other);
        }
    }
}
