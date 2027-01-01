using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
using AEAssist4.CombatRoutine.Tests;

namespace AEAssist4.CombatRoutine.Tests;

// B09 事务化候选路径：只读环境预检、唯一正式提交、受理通知事务与无副作用泄漏。
// 测试通过真实 PackageRotationProxy（含写入器/异常隔离）驱动真实 CombatScheduler，不只测私有辅助。
public sealed class ResolverCandidateTransactionTests
{
    private const ulong EnemyId = 8;

    [Fact]
    public void ZeroCandidatesFollowsNoDecisionWithoutOldHandlerAndContinuesToNextRule()
    {
        var probe = new CandidateProbe();
        probe.OldResults["Gcd:legacy"] = ResolverResult.Execute(GcdIntent(10));
        var proxy = CreateProxy(probe, 3,
            [("Gcd:main", ResolverLane.Gcd, true), ("Gcd:legacy", ResolverLane.Gcd, false)],
            out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;

        RunFrame(scheduler, host, proxy, 100);

        Assert.Equal(1, probe.BuildCalls);
        Assert.Equal(1, probe.OldResolveCalls); // 仅 Gcd:legacy 的旧 handler 被调用一次
        Assert.Equal(["build", "old:Gcd:legacy"], probe.Trace);
        Assert.Equal(10u, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Equal(1, host.Requests);
        Assert.Empty(probe.Accepted);
        Assert.DoesNotContain(scheduler.Diagnostics, d => d.Contains("Selected", StringComparison.Ordinal));
    }

    [Fact]
    public void SingleCandidateSubmitsOnceAndAcceptedNotificationCarriesAttemptAndPlanBeforeSubmitted()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(31, "action-10", Plan: PlanOf(2)));
        probe.OldResults["Gcd:main"] = ResolverResult.Execute(GcdIntent(12));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        var sharedTrace = new List<string>();
        probe.SharedTrace = sharedTrace;
        host.SharedTrace = sharedTrace;
        var attemptsAtAccepted = -1;
        probe.OnAccepted = _ => attemptsAtAccepted = scheduler.Attempts.Count;

        RunFrame(scheduler, host, proxy, 100);

        Assert.Equal(1, probe.BuildCalls);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.Single(probe.Accepted);
        var accepted = probe.Accepted[0];
        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(31, accepted.LocalId);
        Assert.Equal(attempt.Id, accepted.AttemptId);
        Assert.Equal(10u, accepted.ActualId);
        Assert.Equal(new FrozenTarget(EnemyId, null), accepted.FrozenTarget);
        Assert.Equal(100L, accepted.SubmittedAtMs);
        Assert.Equal(probe.Specs[0].Plan, accepted.Plan);
        Assert.Equal(1, attemptsAtAccepted);
        Assert.Equal(1, host.Requests);
        Assert.True(scheduler.LastResult.Succeeded);
        Assert.Equal(["build", "freeze:action-10", "validate", "request", "accepted", "event:Submitted"], sharedTrace);
        Assert.Contains(scheduler.Diagnostics, d => d.StartsWith("Candidate:Selected:Gcd:main:31", StringComparison.Ordinal));
        Assert.Contains(scheduler.Diagnostics, d => d.StartsWith("Candidate:Accepted:Gcd:main:31", StringComparison.Ordinal));
    }

    [Fact]
    public void ThreeCandidatesKeepDeclarationOrderAndFirstValidIsSelected()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11"));
        probe.Specs.Add(new(13, "action-12"));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        host.ActualIds["action-11"] = 11;
        host.ActualIds["action-12"] = 12;

        RunFrame(scheduler, host, proxy, 100);

        Assert.Equal(1, probe.BuildCalls);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.Equal([11], probe.Accepted.Select(a => a.LocalId).ToArray());
        Assert.Equal(1, host.FreezeCalls);
        Assert.Equal(10u, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Equal(1, host.Requests);
    }

    [Fact]
    public void FourCandidatesRejectWholeBatchWithoutPartialExecution()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(1, "action-10"));
        probe.Specs.Add(new(2, "action-11"));
        probe.Specs.Add(new(3, "action-12"));
        probe.Specs.Add(new(4, "action-13"));
        probe.OldResults["Gcd:main"] = ResolverResult.Execute(GcdIntent(10));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();

        RunFrame(scheduler, host, proxy, 100);

        Assert.Equal(1, probe.BuildCalls);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, host.Requests);
        Assert.Empty(probe.Accepted);
        Assert.Equal(0, host.FreezeCalls);
        Assert.Contains(scheduler.Diagnostics, d => d.StartsWith("Candidate:BatchRejected:Gcd:main", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("lane")]
    [InlineData("catalog")]
    [InlineData("plan")]
    public void CrossLaneDuplicateCatalogAndPlanViolationsRejectWholeBatch(string mode)
    {
        var probe = new CandidateProbe();
        switch (mode)
        {
            case "duplicate":
                probe.Specs.Add(new(1, "action-10"));
                probe.Specs.Add(new(1, "action-11"));
                break;
            case "lane":
                probe.Specs.Add(new(1, "action-10"));
                probe.Specs.Add(new(2, "action-20", ActionLane.Ogcd));
                break;
            case "catalog":
                probe.Specs.Add(new(1, "action-10"));
                probe.Specs.Add(new(2, "missing-action"));
                break;
            default:
                probe.Specs.Add(new(1, "action-10", Plan: new PlannedGcdPlan { Count = PlannedGcdPlan.MaxSteps + 1 }));
                break;
        }
        probe.OldResults["Gcd:main"] = ResolverResult.Execute(GcdIntent(11));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();

        RunFrame(scheduler, host, proxy, 100);

        Assert.Equal(1, probe.BuildCalls);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, host.Requests);
        Assert.Empty(probe.Accepted);
        Assert.Equal(0, host.FreezeCalls);
        Assert.Contains(scheduler.Diagnostics, d => d.StartsWith("Candidate:BatchRejected:Gcd:main:InvalidBatch", StringComparison.Ordinal));
    }

    [Fact]
    public void BuildExceptionDiscardsPartialBatchAndIsolatesAsResolverFault()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11"));
        probe.ThrowInBuild = true;
        probe.OldResults["Gcd:main"] = ResolverResult.Execute(GcdIntent(10));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out var registry, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();

        RunFrame(scheduler, host, proxy, 100);

        Assert.Equal(1, probe.BuildCalls);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, host.Requests);
        Assert.Empty(probe.Accepted);
        Assert.Contains(registry.Diagnostics, d => d.StartsWith("CallbackFailed:CandidateBuild", StringComparison.Ordinal));
        Assert.Contains(scheduler.Diagnostics, d => d.StartsWith("Candidate:BatchRejected:Gcd:main:Faulted", StringComparison.Ordinal));
        Assert.Contains(scheduler.Diagnostics, d => d == "ResolverError:Gcd:main:CandidateBuildFaulted");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void CustomHostInvalidCountIsRejectedWholeWithoutPartialExecution(int count)
    {
        var rotation = new DirectCandidateRotation();
        var intent = GcdIntent(10);
        rotation.BuildResult = new CandidateBuildResult(
            CandidateBuildOutcome.Candidates,
            new CandidateBatch
            {
                Count = count,
                First = new Candidate(1, intent with { Source = "cand-1" }),
                Second = new Candidate(2, intent with { Source = "cand-2" }),
                Third = new Candidate(3, intent with { Source = "cand-3" }),
            });
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();

        RunFrame(scheduler, host, rotation, 100);

        Assert.Equal(1, rotation.BuildCalls);
        Assert.Equal(0, rotation.OldCalls);
        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, host.Requests);
        Assert.Equal(0, host.FreezeCalls);
        Assert.Contains(scheduler.Diagnostics, d => d == "Candidate:BatchRejected:Gcd:main:CapacityExceeded");
    }

    [Fact]
    public void FirstCandidateOutOfRangeSecondCandidateSelectedWithoutEngageNeed()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11", Plan: PlanOf(1)));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        host.ActualIds["action-11"] = 11;
        host.Range = (actualId, _) => actualId == 10u ? CandidateRangePreview.OutOfRange : CandidateRangePreview.InRange;

        RunFrame(scheduler, host, proxy, 100, new FrameOptions
        {
            ActionStates = [ActionState("action-10", 10), ActionState("action-11", 11)],
        });

        Assert.Equal([10u, 11u], host.RangePreviewCalls);
        Assert.Equal(["action-11"], host.FreezeKeys);
        Assert.Equal(11u, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Equal([12], probe.Accepted.Select(a => a.LocalId).ToArray());
        Assert.Equal(probe.Specs[1].Plan, probe.Accepted[0].Plan);
        Assert.Empty(host.EngageCalls);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.Equal(1, host.Requests);
        Assert.Contains(scheduler.Diagnostics, d => d == "Candidate:Skipped:Gcd:main:11:TargetOutOfRange");
    }

    [Fact]
    public void CastThatCannotFitSkipsToNextInstantCandidate()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11"));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        host.ActualIds["action-11"] = 11;

        RunFrame(scheduler, host, proxy, 100, new FrameOptions
        {
            MaxStationaryMs = 800,
            ActionStates = [ActionState("action-10", 10, castTimeMs: 1_500), ActionState("action-11", 11)],
        });

        Assert.Equal(["action-11"], host.FreezeKeys);
        Assert.Equal(11u, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Equal([12], probe.Accepted.Select(a => a.LocalId).ToArray());
        Assert.Contains(scheduler.Diagnostics, d => d == "Candidate:Skipped:Gcd:main:11:CastDoesNotFit");
    }

    [Fact]
    public void PositionLockedCandidateSkipsToNextInstantCandidate()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "meteor"));
        probe.Specs.Add(new(12, "action-11"));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["meteor"] = 205;
        host.ActualIds["action-11"] = 11;

        RunFrame(scheduler, host, proxy, 100, new FrameOptions
        {
            MaxStationaryMs = 800,
            ActionStates = [ActionState("meteor", 205, castTimeMs: 1_000), ActionState("action-11", 11)],
        });

        Assert.Equal(["action-11"], host.FreezeKeys);
        Assert.Equal(11u, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Contains(scheduler.Diagnostics, d => d == "Candidate:Skipped:Gcd:main:11:CastDoesNotFit");
    }

    [Fact]
    public void ForbiddenFacingArcSkipsToNextNonFacingCandidate()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11", Target: ActionTarget.Self));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-11"] = 11;

        RunFrame(scheduler, host, proxy, 100, new FrameOptions { SuppressTargetFacing = true });

        Assert.Equal(["action-11"], host.FreezeKeys);
        Assert.Equal([12], probe.Accepted.Select(a => a.LocalId).ToArray());
        Assert.Contains(scheduler.Diagnostics, d => d == "Candidate:Skipped:Gcd:main:11:ForbiddenFacingArc");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnsafeMovementPathSkipsToNextCandidate(bool specialMode)
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "samurai-dash"));
        probe.Specs.Add(new(12, "action-11"));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["samurai-dash"] = 7492;
        host.ActualIds["action-11"] = 11;
        var hints = new WorldHints
        {
            IsAvailable = true,
            IsDashSafe = specialMode ? null : false,
            ImminentSpecialMode = specialMode ? WorldSpecialMode.NoMovement : WorldSpecialMode.None,
        };

        RunFrame(scheduler, host, proxy, 100, new FrameOptions
        {
            WorldHints = hints,
            ActionStates = [ActionState("samurai-dash", 7492), ActionState("action-11", 11)],
        });

        Assert.Equal(["action-11"], host.FreezeKeys);
        Assert.Equal([12], probe.Accepted.Select(a => a.LocalId).ToArray());
        Assert.Contains(scheduler.Diagnostics, d => d == "Candidate:Skipped:Gcd:main:11:UnsafeMovementPath");
    }

    [Fact]
    public void HoldCastsStopsBatchWithoutTryingNextCandidate()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11"));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        host.ActualIds["action-11"] = 11;

        RunFrame(scheduler, host, proxy, 100, new FrameOptions
        {
            HoldCasts = true,
            ActionStates = [ActionState("action-10", 10, castTimeMs: 1_500), ActionState("action-11", 11)],
        });

        Assert.Equal(["action-10"], host.FreezeKeys);
        Assert.Equal(0, host.Requests);
        Assert.Empty(scheduler.Attempts);
        Assert.Empty(probe.Accepted);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.DoesNotContain(scheduler.Diagnostics, d => d.Contains("Skipped", StringComparison.Ordinal));
    }

    [Fact]
    public void ResourceWaitStopsBatchWithoutTryingNextCandidate()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11"));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost
        {
            ValidateOverride = (_, actualId, _) => actualId == 10u ? ContractErrorCode.ActionUnavailable : ContractErrorCode.None,
        };
        host.ActualIds["action-10"] = 10;
        host.ActualIds["action-11"] = 11;

        RunFrame(scheduler, host, proxy, 100);

        Assert.Equal(["action-10"], host.FreezeKeys);
        Assert.Equal(1, host.ValidateCalls);
        Assert.Equal(0, host.Requests);
        Assert.Empty(scheduler.Attempts);
        Assert.Empty(probe.Accepted);
        Assert.Equal(ContractErrorCode.ActionUnavailable, scheduler.LastResult.ErrorCode);
        Assert.Equal(0, probe.OldResolveCalls);
    }

    [Fact]
    public void SecondHalfWindowWaitStopsBatchWithoutTryingNextCandidate()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-20", ActionLane.Ogcd, Weave: WeaveTiming.SecondHalf));
        probe.Specs.Add(new(12, "action-21", ActionLane.Ogcd));
        var proxy = CreateProxy(probe, 3, [("Ogcd:main", ResolverLane.Ogcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-20"] = 20;
        host.ActualIds["action-21"] = 21;

        RunFrame(scheduler, host, proxy, 100, new FrameOptions { Gcd = 1_500 });

        Assert.Empty(host.FreezeKeys);
        Assert.Equal(0, host.Requests);
        Assert.Empty(scheduler.Attempts);
        Assert.Empty(probe.Accepted);
        Assert.Equal(ContractErrorCode.WindowUnavailable, scheduler.LastResult.ErrorCode);
        Assert.Equal(0, probe.OldResolveCalls);
    }

    [Fact]
    public void ClosedWindowSkipsCandidateCallbacksAndOldHandler()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.OldResults["Gcd:main"] = ResolverResult.Execute(GcdIntent(10));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();

        RunFrame(scheduler, host, proxy, 100, new FrameOptions { Casting = true });

        Assert.Equal(0, probe.BuildCalls);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.Equal(0, host.Requests);
        Assert.Empty(scheduler.Attempts);
    }

    [Fact]
    public void AllCandidatesEnvironmentRejectedEndsFrameAndPublishesSingleEngageNeed()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11"));
        probe.OldResults["Gcd:legacy"] = ResolverResult.Execute(GcdIntent(12));
        var proxy = CreateProxy(probe, 3,
            [("Gcd:main", ResolverLane.Gcd, true), ("Gcd:legacy", ResolverLane.Gcd, false)],
            out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        host.ActualIds["action-11"] = 11;
        host.Range = (actualId, _) => actualId == 10u ? CandidateRangePreview.OutOfRange : CandidateRangePreview.InRange;
        using var updateScope = FrameworkUpdateScope.EnterPipeline();

        RunFrame(scheduler, host, proxy, 100, new FrameOptions
        {
            MaxStationaryMs = 800,
            ActionStates = [ActionState("action-10", 10), ActionState("action-11", 11, castTimeMs: 1_500)],
        });

        Assert.Equal(1, probe.BuildCalls);
        Assert.Equal(0, probe.OldResolveCalls); // 候选键旧 handler 与低优先旧规则都不得执行
        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, host.Requests);
        Assert.Equal(0, host.FreezeCalls);
        Assert.Equal(0, host.ValidateCalls);
        Assert.Empty(probe.Accepted);
        Assert.Equal(0, updateScope.Scope!.ActionRequestAttempts);
        Assert.Equal([(EnemyId, CandidateEngageNeedKind.OutOfRange, 100L)], host.EngageCalls);
        Assert.Contains(scheduler.Diagnostics, d => d == "Candidate:Skipped:Gcd:main:11:TargetOutOfRange");
        Assert.Contains(scheduler.Diagnostics, d => d == "Candidate:Skipped:Gcd:main:12:CastDoesNotFit");
        Assert.Contains(scheduler.Diagnostics, d => d == "Candidate:EngageNeed:OutOfRange:8");
    }

    [Fact]
    public void MultipleOutOfRangeCandidatesDoNotPublishEngageNeed()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11"));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        host.ActualIds["action-11"] = 11;
        host.Range = (_, _) => CandidateRangePreview.OutOfRange;

        RunFrame(scheduler, host, proxy, 100, new FrameOptions
        {
            ActionStates = [ActionState("action-10", 10), ActionState("action-11", 11)],
        });

        Assert.Empty(host.EngageCalls);
        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, host.Requests);
        Assert.Contains(scheduler.Diagnostics, d => d == "Candidate:Skipped:Gcd:main:11:TargetOutOfRange");
        Assert.Contains(scheduler.Diagnostics, d => d == "Candidate:Skipped:Gcd:main:12:TargetOutOfRange");
    }

    [Fact]
    public void PrecheckHasNoSideEffectsAndDoesNotConsumeRequestQuota()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11"));
        probe.OldResults["Gcd:main"] = ResolverResult.Execute(GcdIntent(13));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        host.ActualIds["action-11"] = 11;
        using var updateScope = FrameworkUpdateScope.EnterPipeline();

        var frame = RunFrame(scheduler, host, proxy, 100, new FrameOptions
        {
            MaxStationaryMs = 800,
            ActionStates = [ActionState("action-10", 10, castTimeMs: 1_500), ActionState("action-11", 11, castTimeMs: 1_500)],
        });

        Assert.Equal(EnemyId, frame.CurrentTarget.ObjectId);
        Assert.Equal(1, probe.BuildCalls);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.Equal(0, host.FreezeCalls);
        Assert.Equal(0, host.ValidateCalls);
        Assert.Equal(0, host.Requests);
        Assert.Empty(host.EngageCalls);
        Assert.Empty(scheduler.Attempts);
        Assert.Empty(probe.Accepted);
        Assert.Equal(PlanState.Idle, scheduler.PlanState);
        Assert.Null(scheduler.ActivePlanSnapshot);
        Assert.Equal(0, updateScope.Scope!.ActionRequestAttempts);
        Assert.Equal(0L, scheduler.SubmittedCount);
        Assert.DoesNotContain(scheduler.Diagnostics, d => d.StartsWith("Submitted:", StringComparison.Ordinal));
    }

    [Fact]
    public void ReplacementActualActionIsRevalidatedAndFailureStopsWithoutFallback()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11"));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost
        {
            FreezeOverride = _ => new FrozenSubmission(ContractErrorCode.None, 20, ResolvedActionTarget.ForObjectId(EnemyId)),
        };
        host.ValidateOverride = (_, actualId, _) => actualId == 20u ? ContractErrorCode.ActionUnavailable : ContractErrorCode.None;

        RunFrame(scheduler, host, proxy, 100);

        Assert.Equal(["action-10"], host.FreezeKeys);
        Assert.Equal(20u, host.LastValidatedActualId);
        Assert.Equal(0, host.Requests);
        Assert.Empty(scheduler.Attempts);
        Assert.Empty(probe.Accepted);
        Assert.Equal(ContractErrorCode.ActionUnavailable, scheduler.LastResult.ErrorCode);
        Assert.Equal(0, probe.OldResolveCalls);
    }

    [Fact]
    public void ReplacementToLongerCastIsRecheckedByCastGateWithoutFallback()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11"));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            "GetCastTimeMs" => (uint)args![0]! == 20u ? 1_500L : 0L,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var scheduler = new CombatScheduler(true, actions);
        var host = new CandidateHost
        {
            FreezeOverride = _ => new FrozenSubmission(ContractErrorCode.None, 20, ResolvedActionTarget.ForObjectId(EnemyId)),
        };

        RunFrame(scheduler, host, proxy, 100, new FrameOptions
        {
            MaxStationaryMs = 800,
            ActionStates = [ActionState("action-10", 10), ActionState("action-11", 11)],
        });

        Assert.Equal(["action-10"], host.FreezeKeys);
        Assert.Equal(0, host.Requests);
        Assert.Empty(scheduler.Attempts);
        Assert.Empty(probe.Accepted);
        var block = Assert.IsType<CastBlockVerdict>(scheduler.Verdicts.LastCastBlock);
        Assert.Equal(20u, block.ActualId);
        Assert.Equal(1_500L, block.CastTimeMs);
        Assert.Equal(0, probe.OldResolveCalls);
    }

    [Fact]
    public void ReplacementActualActionIsReportedByAcceptedNotification()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost
        {
            FreezeOverride = _ => new FrozenSubmission(ContractErrorCode.None, 20, ResolvedActionTarget.ForObjectId(9)),
        };

        RunFrame(scheduler, host, proxy, 100);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(20u, attempt.ActualId);
        var accepted = Assert.Single(probe.Accepted);
        Assert.Equal(20u, accepted.ActualId);
        Assert.Equal(attempt.Id, accepted.AttemptId);
        Assert.Equal(new FrozenTarget(9, null), accepted.FrozenTarget);
        Assert.Equal(1, host.Requests);
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("lane")]
    [InlineData("catalog")]
    [InlineData("plan")]
    public void CustomHostInvalidBatchIsRejectedWholeBySchedulerValidation(string mode)
    {
        var second = mode switch
        {
            "duplicate" => new Candidate(1, GcdIntent(11)),
            "lane" => new Candidate(2, Intent(20, ActionLane.Ogcd)),
            "catalog" => new Candidate(2, new ActionIntent(new("missing-action"), ActionKind.Gcd, ActionLane.Gcd, ActionTarget.Self)),
            _ => new Candidate(2, GcdIntent(11)) { Plan = new PlannedGcdPlan { Count = PlannedGcdPlan.MaxSteps + 1 } },
        };
        var rotation = new DirectCandidateRotation
        {
            BuildResult = new CandidateBuildResult(
                CandidateBuildOutcome.Candidates,
                CandidateBatch.Create([new Candidate(1, GcdIntent(10)), second])),
            OldResult = ResolverResult.Execute(GcdIntent(10)),
        };
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();

        RunFrame(scheduler, host, rotation, 100);

        var expected = mode switch
        {
            "duplicate" => "DuplicateLocalId",
            "lane" => "LaneMismatch",
            "catalog" => "InvalidActionKey",
            _ => "InvalidPlan",
        };
        Assert.Equal(1, rotation.BuildCalls);
        Assert.Equal(0, rotation.OldCalls);
        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, host.Requests);
        Assert.Equal(0, host.FreezeCalls);
        Assert.Equal(0, rotation.AcceptedCalls);
        Assert.Contains(scheduler.Diagnostics, d => d == $"Candidate:BatchRejected:Gcd:main:{expected}");
    }

    [Fact]
    public void UserBanStopsBatchWithoutTryingNextCandidate()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "aoe-gcd"));
        probe.Specs.Add(new(12, "action-11"));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["aoe-gcd"] = 14;
        host.ActualIds["action-11"] = 11;

        RunFrame(scheduler, host, proxy, 100, new FrameOptions { AoeDisabled = true });

        Assert.Empty(host.FreezeKeys);
        Assert.Equal(0, host.Requests);
        Assert.Empty(scheduler.Attempts);
        Assert.Empty(probe.Accepted);
        Assert.Equal(ContractErrorCode.AoeDisabled, scheduler.LastResult.ErrorCode);
        Assert.Equal(0, probe.OldResolveCalls);
    }

    [Fact]
    public void FinalFreezeTargetFailureStopsWithoutFallbackOrAttempt()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11"));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost
        {
            FreezeOverride = _ => new FrozenSubmission(ContractErrorCode.TargetUnavailable, 0, null),
        };

        RunFrame(scheduler, host, proxy, 100);

        Assert.Equal(["action-10"], host.FreezeKeys);
        Assert.Equal(0, host.ValidateCalls);
        Assert.Equal(0, host.Requests);
        Assert.Empty(scheduler.Attempts);
        Assert.Empty(probe.Accepted);
        Assert.Equal(ContractErrorCode.TargetUnavailable, scheduler.LastResult.ErrorCode);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.DoesNotContain(scheduler.Diagnostics, d => d.Contains("Skipped", StringComparison.Ordinal));
    }

    [Fact]
    public void AcceptedNotificationExceptionDoesNotRollbackOrResendAndStillDeliversSubmitted()
    {
        var probe = new CandidateProbe { ThrowOnAccepted = true };
        probe.Specs.Add(new(31, "action-10", Plan: PlanOf(1)));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        var sharedTrace = new List<string>();
        probe.SharedTrace = sharedTrace;
        host.SharedTrace = sharedTrace;

        RunFrame(scheduler, host, proxy, 100);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.True(scheduler.LastResult.Succeeded);
        Assert.Equal(1, host.Requests);
        Assert.Single(probe.Accepted);
        Assert.Equal(31, probe.Accepted[0].LocalId);
        Assert.Equal(attempt.Id.Epoch, probe.Accepted[0].AttemptId.Epoch);
        Assert.Contains("event:Submitted", sharedTrace);
        Assert.Contains(scheduler.Diagnostics, d => d.StartsWith("Candidate:AcceptNotificationFailed:Gcd:main:31", StringComparison.Ordinal));
        Assert.DoesNotContain(scheduler.Diagnostics, d => d.StartsWith("Candidate:Accepted:", StringComparison.Ordinal));
        Assert.Equal(ActionAttemptState.Submitted, attempt.State);

        // 通知失败不重发：下一帧窗口关闭，不产生新请求、不重复通知、不改变既有 attempt 终态。
        RunFrame(scheduler, host, proxy, 200, new FrameOptions { Casting = true });
        Assert.Equal(1, host.Requests);
        Assert.Single(probe.Accepted);
        Assert.Single(scheduler.Attempts);
        Assert.Equal(ActionAttemptState.Submitted, scheduler.Attempts[0].State);

        // 超时仍按既有 ledger 结算，通知仍只有一次。
        RunFrame(scheduler, host, proxy, 3_200, new FrameOptions { Casting = true });
        Assert.Equal(ActionAttemptState.TimedOut, scheduler.Attempts[0].State);
        Assert.Equal(1, host.Requests);
        Assert.Single(probe.Accepted);
    }

    [Fact]
    public void DirectHostAcceptedExceptionIsIsolated()
    {
        var rotation = new DirectCandidateRotation
        {
            BuildResult = new CandidateBuildResult(
                CandidateBuildOutcome.Candidates,
                CandidateBatch.Create([new Candidate(7, GcdIntent(10))])),
            ThrowOnAccepted = true,
        };
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();

        RunFrame(scheduler, host, rotation, 100);

        Assert.Equal(1, rotation.AcceptedCalls);
        Assert.Equal(1, host.Requests);
        Assert.Single(scheduler.Attempts);
        Assert.True(scheduler.LastResult.Succeeded);
        Assert.Contains(scheduler.Diagnostics, d => d.StartsWith("Candidate:AcceptNotificationFailed:Gcd:main:7", StringComparison.Ordinal));
    }

    [Fact]
    public void DuplicateReceiptsKeepSingleTerminalAndSingleNotification()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;

        RunFrame(scheduler, host, proxy, 100);
        Assert.Single(scheduler.Attempts);

        var first = new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 150, 1, 1, EnemyId);
        var second = new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 160, 1, 2, EnemyId);
        RunFrame(scheduler, host, proxy, 200, new FrameOptions
        {
            Gcd = 2_500,
            Events = [first, second],
        });
        Assert.Equal(ActionAttemptState.Confirmed, Assert.Single(scheduler.Attempts).State);
        Assert.Single(probe.Accepted);
        Assert.Equal(1, host.Requests);

        var late = new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 260, 1, 3, EnemyId);
        RunFrame(scheduler, host, proxy, 300, new FrameOptions
        {
            Gcd = 2_500,
            Events = [late],
        });
        Assert.Equal(ActionAttemptState.Confirmed, Assert.Single(scheduler.Attempts).State);
        Assert.Single(probe.Accepted);
        Assert.Equal(1, host.Requests);
    }

    [Fact]
    public void RejectedRequestDoesNotNotifyAcceptedOrCreateAttemptAndDoesNotFallback()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11"));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost { Accept = false };
        host.ActualIds["action-10"] = 10;
        host.ActualIds["action-11"] = 11;

        RunFrame(scheduler, host, proxy, 100);

        Assert.Equal(["action-10"], host.FreezeKeys);
        Assert.Equal(1, host.Requests);
        Assert.Empty(scheduler.Attempts);
        Assert.Empty(probe.Accepted);
        Assert.Equal(ContractErrorCode.RequestNotAccepted, scheduler.LastResult.ErrorCode);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.DoesNotContain(probe.ExecutionEvents, e => e.Kind == ExecutionEventKind.AttemptTransition);
    }

    [Fact]
    public void TimeoutReleasesCandidatePlanThroughTerminalEvent()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10", Plan: PlanOf(1)));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;

        RunFrame(scheduler, host, proxy, 100);
        Assert.NotNull(probe.PendingPlan);

        RunFrame(scheduler, host, proxy, 3_200, new FrameOptions { Casting = true });

        Assert.Equal(ActionAttemptState.TimedOut, Assert.Single(scheduler.Attempts).State);
        Assert.Single(probe.Accepted);
        Assert.Equal(1, host.Requests);
        Assert.Null(probe.PendingPlan);
        Assert.Contains(probe.ExecutionEvents, e => e.Kind == ExecutionEventKind.AttemptTransition && e.AttemptState == ActionAttemptState.TimedOut);
    }

    [Fact]
    public void StopCancelsCandidateAttemptAndReleasesPlanWithoutRenotification()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10", Plan: PlanOf(1)));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;

        RunFrame(scheduler, host, proxy, 100);
        RunFrame(scheduler, host, proxy, 150, new FrameOptions { Casting = true });
        Assert.NotNull(probe.PendingPlan);

        scheduler.Stop(proxy, scheduler.LastFrame);

        Assert.Equal(ActionAttemptState.Cancelled, Assert.Single(scheduler.Attempts).State);
        Assert.Null(probe.PendingPlan);
        Assert.Single(probe.Accepted);
        Assert.Equal(1, host.Requests);
        Assert.Contains(probe.ExecutionEvents, e => e.Kind == ExecutionEventKind.AttemptTransition && e.AttemptState == ActionAttemptState.Cancelled);
    }

    [Fact]
    public void GenerationChangeCancelsAttemptAndLateEventDoesNotRestorePlanOrNotification()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10", Plan: PlanOf(1)));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;

        RunFrame(scheduler, host, proxy, 100);

        RunFrame(scheduler, host, proxy, 200, new FrameOptions { RuntimeSessionId = 2, Casting = true });
        Assert.Equal(ActionAttemptState.Cancelled, Assert.Single(scheduler.Attempts).State);
        Assert.Single(probe.Accepted);
        Assert.Equal(1, host.Requests);

        var late = new CombatEvent(CombatEventKind.ActionEffect, 7, 10, 260, 1, 1, EnemyId);
        RunFrame(scheduler, host, proxy, 300, new FrameOptions { RuntimeSessionId = 2, Casting = true, Events = [late] });
        Assert.Equal(ActionAttemptState.Cancelled, Assert.Single(scheduler.Attempts).State);
        Assert.Single(probe.Accepted);
        Assert.Equal(1, host.Requests);
    }

    [Fact]
    public void AcceptedNotificationMapsLocationFrozenTargetWithoutPlan()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10", Target: ActionTarget.ForLocation(new Vector3(10, 20, 30))));
        var proxy = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        host.Targets["action-10"] = ResolvedActionTarget.ForLocation(new Vector3(10, 20, 30));

        RunFrame(scheduler, host, proxy, 100);

        var accepted = Assert.Single(probe.Accepted);
        Assert.Equal(0UL, accepted.FrozenTarget.ObjectId);
        Assert.Equal(new Vector3(10, 20, 30), accepted.FrozenTarget.LocationYalms);
        Assert.Null(accepted.Plan);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void NoCandidateCapabilityKeepsOldResolvePath(int contractVersion, bool registerCallbacks)
    {
        var probe = new CandidateProbe();
        probe.OldResults["Gcd:main"] = ResolverResult.Execute(GcdIntent(10));
        var proxy = CreateProxy(probe, contractVersion,
            [("Gcd:main", ResolverLane.Gcd, registerCallbacks)], out _, out _);
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;

        RunFrame(scheduler, host, proxy, 100);

        Assert.Equal(0, probe.BuildCalls);
        Assert.Equal(1, probe.OldResolveCalls);
        Assert.Equal(10u, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Empty(probe.Accepted);
    }

    [Theory]
    [InlineData(CandidateBuildOutcome.Unsupported)]
    [InlineData(CandidateBuildOutcome.Rejected)]
    [InlineData(CandidateBuildOutcome.Faulted)]
    public void CandidateEnabledKeyNeverFallsBackToOldHandlerWhenBuildDoesNotProduceCandidates(CandidateBuildOutcome outcome)
    {
        var rotation = new DirectCandidateRotation
        {
            BuildResult = new CandidateBuildResult(outcome, default),
            OldResult = ResolverResult.Execute(GcdIntent(10)),
        };
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();

        RunFrame(scheduler, host, rotation, 100);

        Assert.Equal(1, rotation.BuildCalls);
        Assert.Equal(0, rotation.OldCalls);
        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, host.Requests);
        Assert.Equal(0, rotation.AcceptedCalls);
    }

    [Fact]
    public void DirectHostBuildExceptionIsIsolatedWithoutOldHandlerFallback()
    {
        var rotation = new DirectCandidateRotation
        {
            ThrowOnBuild = true,
            OldResult = ResolverResult.Execute(GcdIntent(10)),
        };
        var scheduler = new CombatScheduler();
        var host = new CandidateHost();

        RunFrame(scheduler, host, rotation, 100);

        Assert.Equal(1, rotation.BuildCalls);
        Assert.Equal(0, rotation.OldCalls);
        Assert.Empty(scheduler.Attempts);
        Assert.Equal(0, host.Requests);
        Assert.Contains(scheduler.Diagnostics, d => d.StartsWith("ResolverError:Gcd:main:", StringComparison.Ordinal));
    }

    [Fact]
    public void ActivePlanKeepsOldResolvePath()
    {
        var rotation = new DirectCandidateRotation
        {
            BuildResult = new CandidateBuildResult(
                CandidateBuildOutcome.Candidates,
                CandidateBatch.Create([new Candidate(11, GcdIntent(10))])),
            OldResult = ResolverResult.Execute(GcdIntent(10)),
        };
        var scheduler = new CombatScheduler();
        scheduler.RegisterPlans(
        [
            PlanDefinition.Create("plan", PlanKind.Sequence, PlanActivationPolicy.Explicit)
                .WithSteps([new PlanStepDeclaration("step")])
                .WithCallback((_, _) => PlanStepResult.Wait),
        ]);
        scheduler.RequestPlan(new("plan", "test"));
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;

        RunFrame(scheduler, host, rotation, 100);

        Assert.Equal(PlanState.Active, scheduler.PlanState);
        Assert.Equal(0, rotation.BuildCalls);
        Assert.Equal(1, rotation.OldCalls);
        Assert.Single(scheduler.Attempts);
        Assert.Equal(0, rotation.AcceptedCalls);
    }

    [Fact]
    public void ProactiveOutOfCombatLoopKeepsOldResolvePath()
    {
        var settings = new CombatRoutineSettings { ProactiveAttackEnabled = true };
        var scheduler = new CombatScheduler(settings, aoeActions: null);
        var rotation = new DirectCandidateRotation
        {
            BuildResult = new CandidateBuildResult(
                CandidateBuildOutcome.Candidates,
                CandidateBatch.Create([new Candidate(11, GcdIntent(10))])),
            OldResult = ResolverResult.Execute(GcdIntent(10)),
        };
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        var enemy = CombatRoutineServiceFixture.Enemy(EnemyId, 100) with
        {
            InCombat = false, IsDead = false, IsTargetable = true, HasIgnoreMarker = false, CurrentHp = 100, MaxHp = 100,
        };
        var encounter = new EncounterSnapshot(false, null, null, 1, null, DutyState.None, 0, false, false, null, null);

        RunFrame(scheduler, host, rotation, 100, new FrameOptions { Enemy = enemy, Encounter = encounter });

        Assert.Equal(0, rotation.BuildCalls);
        Assert.Equal(1, rotation.OldCalls);
        Assert.Single(scheduler.Attempts);
        Assert.Equal(0, rotation.AcceptedCalls);
    }

    [Fact]
    public void DynamicV3PackageCandidatePathRunsThroughRealProxyAndScheduler()
    {
        using var root = new TemporaryDirectory();
        const string folder = "TestB09Candidates";
        var directory = Path.Combine(root.Path, folder);
        Directory.CreateDirectory(directory);
        EmitDynamicPackage(Path.Combine(directory, folder + ".dll"), DynamicV3PackageSource());
        const string traceKey = "AEASSIST.B09.TRACE";
        AppDomain.CurrentDomain.SetData(traceKey, null);
        try
        {
            using var harness = new RotationManagerTestHarness(acrRootDirectory: root.Path);
            harness.Manager.ReloadAll();
            Assert.Equal(1, harness.Manager.Snapshot.LoadedRotationCount);
            var loaded = Assert.Single(harness.Manager.Snapshot.LoadedRotations);
            Assert.Equal(3, loaded.ContractVersion);
            Assert.True(loaded.Rotation.SupportsCandidates("Gcd:main"));

            var scheduler = new CombatScheduler();
            var host = new CandidateHost();
            host.ActualIds["gcd-a"] = 10;
            host.ActualIds["gcd-b"] = 11;
            host.Range = (actualId, _) => actualId == 10u ? CandidateRangePreview.OutOfRange : CandidateRangePreview.InRange;

            RunFrame(scheduler, host, loaded.Rotation, 100, new FrameOptions
            {
                ActionStates = [ActionState("gcd-a", 10), ActionState("gcd-b", 11)],
            });

            Assert.Equal(1, host.Requests);
            var attempt = Assert.Single(scheduler.Attempts);
            Assert.Equal(11u, attempt.ActualId);
            Assert.Equal("|build|accepted:22:11:1:100", AppDomain.CurrentDomain.GetData(traceKey) as string);
            Assert.Empty(host.EngageCalls);
        }
        finally
        {
            AppDomain.CurrentDomain.SetData(traceKey, null);
        }
    }

    [Fact]
    public void RealServiceHostCandidatePathPreviewsRangeAndSubmitsSecondCandidateWithoutFeedbackLeak()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11"));
        using var fixture = new RealHostCandidateFixture(probe, action10Range: ActionRangeCheck.OutOfRange);

        var frame = fixture.Run(100);

        Assert.Equal(EnemyId, frame.CurrentTarget.ObjectId);
        Assert.Equal(1, probe.BuildCalls);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.Equal(1, fixture.Host.Requests);
        Assert.Equal(11u, Assert.Single(fixture.Scheduler.Attempts).ActualId);
        Assert.Equal([12], probe.Accepted.Select(a => a.LocalId).ToArray());
        // 预检只读：未选中的首选超距不得写射程反馈；选中的第二项正常通过后也不该残留超距反馈。
        Assert.Equal(0UL, fixture.Service.LatestRangeFeedback.TargetObjectId);
        Assert.False(fixture.Service.LatestRangeFeedback.IsOutOfRange);
        Assert.Contains(fixture.Scheduler.Diagnostics, d => d == "Candidate:Skipped:Gcd:main:11:TargetOutOfRange");
    }

    [Fact]
    public void RealServiceHostAllSkippedCandidatePublishesReadOnlyEngageNeedWithoutRequestOrAttempt()
    {
        var probe = new CandidateProbe();
        probe.Specs.Add(new(11, "action-10"));
        probe.OldResults["Gcd:main"] = ResolverResult.Execute(GcdIntent(10));
        using var fixture = new RealHostCandidateFixture(probe, action10Range: ActionRangeCheck.OutOfRange);
        using var updateScope = FrameworkUpdateScope.EnterPipeline();

        fixture.Run(100);

        Assert.Equal(1, probe.BuildCalls);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.Equal(0, fixture.Host.Requests);
        Assert.Empty(fixture.Scheduler.Attempts);
        Assert.Empty(probe.Accepted);
        Assert.Equal(0, updateScope.Scope!.ActionRequestAttempts);
        var feedback = fixture.Service.LatestRangeFeedback;
        Assert.Equal(EnemyId, feedback.TargetObjectId);
        Assert.True(feedback.IsOutOfRange);
        Assert.Equal(100L, feedback.AtMs);
        Assert.Contains(fixture.Scheduler.Diagnostics, d => d == "Candidate:EngageNeed:OutOfRange:8");
    }

    // ── 测试辅助 ──

    private static ActionIntent GcdIntent(uint id) => Intent(id, ActionLane.Gcd);

    private static PlannedGcdPlan PlanOf(int steps)
    {
        var buffer = new PlannedGcdStep[steps];
        for (var index = 0; index < steps; index++)
        {
            buffer[index] = new PlannedGcdStep
            {
                ActionKey = new("action-10"),
                Target = ActionTarget.ForObjectId(EnemyId),
                StartOffsetMs = index * 2_500,
                EffectOffsetMs = index * 2_500,
                CastTimeMs = 0,
            };
        }
        return PlannedGcdPlan.Create(buffer);
    }

    private static ActionCatalog TestCatalog() => new(
    [
        new(new("action-10"), ActionKind.Gcd, 10, ActionTargetCompatibility.Hostile, false),
        new(new("action-11"), ActionKind.Gcd, 11, ActionTargetCompatibility.Hostile, false),
        new(new("action-12"), ActionKind.Gcd, 12, ActionTargetCompatibility.Hostile, false),
        new(new("action-13"), ActionKind.Gcd, 13, ActionTargetCompatibility.Hostile, false),
        new(new("aoe-gcd"), ActionKind.Gcd, 14, ActionTargetCompatibility.Hostile, false) { IsOffensiveAoe = true },
        new(new("samurai-dash"), ActionKind.Gcd, 7492, ActionTargetCompatibility.Hostile, false),
        new(new("meteor"), ActionKind.Gcd, 205, ActionTargetCompatibility.Hostile, false),
        new(new("action-20"), ActionKind.Ogcd, 20, ActionTargetCompatibility.Hostile, false),
        new(new("action-21"), ActionKind.Ogcd, 21, ActionTargetCompatibility.Hostile, false),
    ]);

    private static PackageRotationProxy CreateProxy(
        CandidateProbe probe,
        int contractVersion,
        (string Key, ResolverLane Lane, bool WithCandidates)[] registrations,
        out PackageInvocationRegistry registry,
        out PackageSessionKey session)
    {
        registry = new PackageInvocationRegistry();
        session = PackageSessionKey.Create("b09-" + Guid.NewGuid().ToString("N"));
        registry.RegisterSession(session, static () => { });
        var catalog = TestCatalog();
        var resolverRegistrations = new List<ResolverRegistration>();
        var resolverIds = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        var buildIds = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        var acceptedIds = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        foreach (var (key, lane, withCandidates) in registrations)
        {
            resolverRegistrations.Add(new(key, lane));
            ResolverCallback old = (frame, context) => probe.OldResolve(key, frame, context);
            resolverIds[key] = registry.Register(session, PackageCallbackKind.Resolve, old);
            if (!withCandidates)
                continue;
            CandidateBuildCallback build = probe.Build;
            CandidateAcceptedCallback accepted = (in AcceptedCandidate value) => probe.AcceptedNotification(key, in value);
            buildIds[key] = registry.Register(session, PackageCallbackKind.CandidateBuild, build);
            acceptedIds[key] = registry.Register(session, PackageCallbackKind.CandidateAccepted, accepted);
        }
        var executionEventId = registry.Register(session, PackageCallbackKind.ExecutionEvent, (ExecutionEventCallback)probe.ExecutionEvent);
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("test.b09"), new RotationId("main")),
            "B09",
            "Tests",
            [JobId.Bard],
            1,
            100,
            "Combat",
            ResolverRegistrations: resolverRegistrations,
            ActionCatalog: catalog)
        {
            ContractVersion = contractVersion,
        };
        var callbacks = new PackageCallbackMap
        {
            Resolvers = resolverIds,
            Commands = new(StringComparer.Ordinal),
            Plans = new(StringComparer.Ordinal),
            ExecutionEvent = executionEventId,
            CandidateBuilds = buildIds,
            CandidateAccepted = acceptedIds,
        };
        return new PackageRotationProxy(registry, session, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
    }

    private static CombatFrame RunFrame(
        CombatScheduler scheduler,
        CandidateHost host,
        IRotationCallbackHost? rotation,
        long nowMs,
        FrameOptions? options = null)
    {
        options ??= new FrameOptions();
        var state = State(
            nowMs,
            gcd: options.Gcd,
            duration: options.Duration,
            cycle: options.Cycle,
            animationLock: options.AnimationLock,
            casting: options.Casting) with
        {
            HoldCasts = options.HoldCasts,
            MaxStationaryMs = options.MaxStationaryMs,
            MaxCastTimeMs = options.MaxCastTimeMs,
            ExternalMaxCastTimeMs = options.ExternalMaxCastTimeMs,
            StartDelayMs = options.StartDelayMs,
            SuppressTargetFacingActions = options.SuppressTargetFacing,
        };
        CombatFrame built = default;
        WithFrame(frame =>
        {
            built = frame with
            {
                Header = new CombatFrameHeader(frame.Header.SampledAtMs, frame.Header.TerritoryId, options.RuntimeSessionId),
                CurrentTarget = new(options.CurrentTarget),
                Entities = new[] { options.Enemy },
                EntityIndex = default,
                ActionStates = options.ActionStates ?? [],
                WorldHints = options.WorldHints,
                Encounter = options.Encounter ?? frame.Encounter,
                AoeDisabled = options.AoeDisabled || frame.AoeDisabled,
            };
            scheduler.ExecuteFrame(built, state, host, rotation, true, false);
        }, options.Events, nowMs);
        return built;
    }

    private static ActionStateSnapshot ActionState(string key, uint resolvedId, long castTimeMs = 0) => new(
        new ActionCatalogKey(key),
        Availability.Available,
        resolvedId,
        resolvedId,
        true,
        true,
        1_000,
        0,
        1,
        1,
        0,
        castTimeMs,
        0,
        0,
        25f,
        ActionTargetCompatibility.Hostile,
        true,
        true);

    private static void EmitDynamicPackage(string outputPath, string source)
    {
        var runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var references = new MetadataReference[]
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(Path.Combine(runtimeDirectory, "System.Runtime.dll")),
            MetadataReference.CreateFromFile(Path.Combine(runtimeDirectory, "System.Collections.dll")),
            MetadataReference.CreateFromFile(typeof(IRoutinePackage).Assembly.Location),
        };
        var compilation = CSharpCompilation.Create(
            Path.GetFileNameWithoutExtension(outputPath),
            [CSharpSyntaxTree.ParseText(source)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var result = compilation.Emit(outputPath);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
    }

    private static string DynamicV3PackageSource() => """
        using System;
        using System.Collections.Generic;
        using AEAssist4.CombatRoutine.Contracts;

        [assembly: CombatRoutinePackage("test.b09.candidates", ContractVersion = 3)]

        namespace TestB09Candidates;

        public sealed class Entry : IRoutinePackage
        {
            public PackageId PackageId => new("test.b09.candidates");

            public IReadOnlyList<RotationInfo> GetRotations() => new RotationInfo[]
            {
                new RotationInfo(new RotationId("main"), "B09 Candidates", "Tests", new[] { JobId.Bard }, 1, 100),
            };

            public Rotation CreateRotation(RotationId rotationId) => Rotation.Create()
                .ActionCatalog(new ActionCatalog(new[]
                {
                    new ActionCatalogEntry(new ActionCatalogKey("gcd-a"), ActionKind.Gcd, 10, ActionTargetCompatibility.Hostile, false),
                    new ActionCatalogEntry(new ActionCatalogKey("gcd-b"), ActionKind.Gcd, 11, ActionTargetCompatibility.Hostile, false),
                }))
                .Resolver(ResolverLane.Gcd, "main", OldGcd)
                .WithCandidates(ResolverLane.Gcd, "main", Build, Accepted);

            private static ResolverResult OldGcd(ICombatFrame frame, IResolverContext context)
            {
                Append("old");
                return ResolverResult.Execute(new ActionIntent(new ActionCatalogKey("gcd-a"), ActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(8), Source: "old"));
            }

            private static void Build(ICombatFrame frame, in DecisionView view, ref CandidateWriter writer)
            {
                Append("build");
                writer.TryAdd(21, new ActionIntent(new ActionCatalogKey("gcd-a"), ActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(8), Source: "cand-21"));
                writer.TryAdd(22, new ActionIntent(new ActionCatalogKey("gcd-b"), ActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(8), Source: "cand-22"));
            }

            private static void Accepted(in AcceptedCandidate accepted) =>
                Append($"accepted:{accepted.LocalId}:{accepted.ActualId}:{accepted.AttemptId.Sequence}:{accepted.SubmittedAtMs}");

            private static void Append(string value)
            {
                var current = AppDomain.CurrentDomain.GetData("AEASSIST.B09.TRACE") as string ?? string.Empty;
                AppDomain.CurrentDomain.SetData("AEASSIST.B09.TRACE", current + "|" + value);
            }
        }
        """;

    private sealed class FrameOptions
    {
        public float Gcd { get; init; } = 400f;
        public float Duration { get; init; } = 2_500f;
        public float AnimationLock { get; init; }
        public bool Casting { get; init; }
        public bool HoldCasts { get; init; }
        public long? MaxStationaryMs { get; init; }
        public long? MaxCastTimeMs { get; init; }
        public long? ExternalMaxCastTimeMs { get; init; }
        public long StartDelayMs { get; init; }
        public bool SuppressTargetFacing { get; init; }
        public bool AoeDisabled { get; init; }
        public long Cycle { get; init; } = 1;
        public ulong RuntimeSessionId { get; init; } = 1;
        public ulong CurrentTarget { get; init; } = EnemyId;
        public EntitySnapshot Enemy { get; init; } = CombatRoutineServiceFixture.Enemy(EnemyId, 100);
        public EncounterSnapshot? Encounter { get; init; }
        public ActionStateSnapshot[]? ActionStates { get; init; }
        public WorldHints WorldHints { get; init; }
        public CombatEvent[]? Events { get; init; }
    }

    private readonly record struct CandidateSpec(
        int LocalId,
        string Key,
        ActionLane Lane = ActionLane.Gcd,
        ActionTarget? Target = null,
        PlannedGcdPlan? Plan = null,
        WeaveTiming Weave = WeaveTiming.Asap);

    private sealed class CandidateProbe
    {
        public List<CandidateSpec> Specs { get; } = [];
        public List<string> Trace { get; } = [];
        public List<string> SharedTrace { get; set; } = [];
        public List<AcceptedCandidate> Accepted { get; } = [];
        public List<ExecutionEvent> ExecutionEvents { get; } = [];
        public Dictionary<string, ResolverResult> OldResults { get; } = new(StringComparer.Ordinal);
        public bool ThrowInBuild { get; set; }
        public bool ThrowOnAccepted { get; set; }
        public Action<AcceptedCandidate>? OnAccepted { get; set; }
        public PlannedGcdPlan? PendingPlan { get; private set; }
        public int BuildCalls { get; private set; }
        public int OldResolveCalls { get; private set; }

        public ResolverResult OldResolve(string key, ICombatFrame frame, IResolverContext context)
        {
            OldResolveCalls++;
            Trace.Add("old:" + key);
            SharedTrace.Add("old:" + key);
            return OldResults.TryGetValue(key, out var result) ? result : ResolverResult.NoDecision;
        }

        public void Build(ICombatFrame frame, in DecisionView view, ref CandidateWriter writer)
        {
            BuildCalls++;
            Trace.Add("build");
            SharedTrace.Add("build");
            foreach (var spec in Specs)
            {
                var target = spec.Target ?? ActionTarget.ForObjectId(EnemyId);
                var intent = new ActionIntent(
                    new ActionCatalogKey(spec.Key),
                    spec.Lane == ActionLane.Ogcd ? ActionKind.Ogcd : ActionKind.Gcd,
                    spec.Lane,
                    target,
                    Weave: spec.Weave,
                    Source: "candidate-" + spec.LocalId);
                writer.TryAdd(spec.LocalId, intent, spec.Plan);
            }
            if (ThrowInBuild)
                throw new InvalidOperationException("candidate build failure");
        }

        public void AcceptedNotification(string key, in AcceptedCandidate accepted)
        {
            Trace.Add("accepted");
            SharedTrace.Add("accepted");
            Accepted.Add(accepted);
            if (accepted.Plan is { } plan)
                PendingPlan = plan;
            OnAccepted?.Invoke(accepted);
            if (ThrowOnAccepted)
                throw new InvalidOperationException("accepted callback failure");
        }

        public void ExecutionEvent(ExecutionEvent value, ICombatFrame frame, IExecutionEventContext context)
        {
            ExecutionEvents.Add(value);
            SharedTrace.Add(value.Kind == ExecutionEventKind.AttemptTransition ? "event:" + value.AttemptState : "event:" + value.Kind);
            if (value.Kind == ExecutionEventKind.AttemptTransition
                && value.AttemptState is ActionAttemptState.Rejected or ActionAttemptState.TimedOut or ActionAttemptState.Cancelled)
                PendingPlan = null;
        }
    }

    private sealed class CandidateHost : IActionExecutionHost
    {
        public bool Accept { get; set; } = true;
        public Func<ActionIntent, FrozenSubmission>? FreezeOverride { get; set; }
        public Func<ActionIntent, uint, ResolvedActionTarget, ContractErrorCode>? ValidateOverride { get; set; }
        public Func<uint, ResolvedActionTarget, CandidateRangePreview> Range { get; set; } = (_, _) => CandidateRangePreview.InRange;
        public Dictionary<string, uint> ActualIds { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, ResolvedActionTarget> Targets { get; } = new(StringComparer.Ordinal);
        public List<string> SharedTrace { get; set; } = [];
        public List<string> FreezeKeys { get; } = [];
        public List<uint> RangePreviewCalls { get; } = [];
        public List<(ulong TargetObjectId, CandidateEngageNeedKind Kind, long AtMs)> EngageCalls { get; } = [];
        public int FreezeCalls => FreezeKeys.Count;
        public int ValidateCalls { get; private set; }
        public int Requests { get; private set; }
        public uint LastValidatedActualId { get; private set; }

        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame)
        {
            FreezeKeys.Add(intent.ActionKey.Value);
            SharedTrace.Add("freeze:" + intent.ActionKey.Value);
            if (FreezeOverride is { } freezeOverride)
                return freezeOverride(intent);
            var actualId = ActualIds.TryGetValue(intent.ActionKey.Value, out var configured)
                ? configured
                : uint.TryParse(intent.ActionKey.Value.AsSpan(intent.ActionKey.Value.LastIndexOf('-') + 1), out var parsed) ? parsed : 0u;
            var target = Targets.TryGetValue(intent.ActionKey.Value, out var configuredTarget)
                ? configuredTarget
                : ResolvedActionTarget.ForObjectId(EnemyId);
            return new FrozenSubmission(ContractErrorCode.None, actualId, target);
        }

        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            ValidateCalls++;
            LastValidatedActualId = actualId;
            SharedTrace.Add("validate");
            return ValidateOverride?.Invoke(intent, actualId, target) ?? ContractErrorCode.None;
        }

        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            Requests++;
            SharedTrace.Add("request");
            return Accept;
        }

        public CandidateRangePreview PreviewCandidateRange(uint actualId, ResolvedActionTarget target)
        {
            RangePreviewCalls.Add(actualId);
            return Range(actualId, target);
        }

        public void PublishCandidateEngageNeed(ulong targetObjectId, CandidateEngageNeedKind kind, long atMs)
            => EngageCalls.Add((targetObjectId, kind, atMs));
    }

    private sealed class DirectCandidateRotation : IRotationCallbackHost
    {
        public string Name => "direct";
        public string Author => "tests";
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations { get; } = [new("Gcd:main", ResolverLane.Gcd)];
        public ActionCatalog ActionCatalog { get; } = TestCatalog();
        public CandidateBuildResult BuildResult { get; set; } = CandidateBuildResult.Unsupported;
        public ResolverResult OldResult { get; set; } = ResolverResult.NoDecision;
        public bool ThrowOnBuild { get; set; }
        public bool ThrowOnAccepted { get; set; }
        public int OldCalls { get; private set; }
        public int BuildCalls { get; private set; }
        public int AcceptedCalls { get; private set; }
        public AcceptedCandidate? LastAccepted { get; private set; }

        public bool SupportsCandidates(string resolverKey) => true;

        public CandidateBuildResult BuildCandidates(ICombatFrame frame, string resolverKey, long epoch)
        {
            BuildCalls++;
            if (ThrowOnBuild)
                throw new InvalidOperationException("candidate build failure");
            return BuildResult;
        }

        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
        {
            OldCalls++;
            return OldResult;
        }

        public bool NotifyCandidateAccepted(string resolverKey, in AcceptedCandidate accepted)
        {
            AcceptedCalls++;
            LastAccepted = accepted;
            if (ThrowOnAccepted)
                throw new InvalidOperationException("accepted callback failure");
            return true;
        }

        public void Dispose() { }
    }

    // 真实 CombatRoutineService 作为执行宿主（Freeze/ValidateLive/只读预览/接敌反馈全走真实实现，仅 Request 计数不触原生）。
    private sealed class RealHostCandidateFixture : ICombatFrameSnapshotSource, IDisposable
    {
        private readonly TemporaryDirectory _configDirectory = new("AEAssist4.B09PluginConfig");
        private readonly PackageRotationProxy _rotation;

        public RealHostCandidateFixture(CandidateProbe probe, ActionRangeCheck action10Range)
        {
            Configuration = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            var actions = CombatRoutineServiceStubs.ActionByTarget(
                (actionId, _) => actionId == 10u ? action10Range : ActionRangeCheck.Ok);
            Service = CombatRoutineTestHost.Create(
                actions,
                CombatRoutineServiceStubs.Aura(),
                CombatRoutineServiceStubs.Client(),
                this,
                Configuration,
                CombatRoutineServiceStubs.PluginInterface(_configDirectory.Path),
                new EncounterTimelineLoader(),
                new CombatTimelineService(),
                new WorldProbe(Configuration, CombatRoutineServiceStubs.Action(), CombatRoutineServiceStubs.Aura()));
            _rotation = CreateProxy(probe, 3, [("Gcd:main", ResolverLane.Gcd, true)], out _, out var session);
            ((ICombatRoutineHost)Service).SetCurrentRotation(new LoadedRotation(
                "b09-real",
                "b09-real.dll",
                _rotation,
                null!,
                new RotationIdentity(new PackageId("test.b09"), new RotationId("main")),
                session));
            Host = new RealHost(Service);
            Scheduler = new CombatScheduler();
        }

        public Configuration Configuration { get; }
        public CombatRoutineService Service { get; }
        public RealHost Host { get; }
        public CombatScheduler Scheduler { get; }
        public long NowMs { get; set; } = 100;

        public CombatFrame Run(long nowMs)
        {
            NowMs = nowMs;
            CombatFrame built = default;
            Assert.True(Service.TryPublishFrame(frame =>
            {
                built = frame;
                Scheduler.ExecuteFrame(frame, State(nowMs, gcd: 400), Host, _rotation, true, false);
            }));
            return built;
        }

        public long MonotonicTimeMs => NowMs;

        public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, 1, 1);

        public PlayerSnapshot? ReadPlayer() => new(
            7, JobId.Bard, 100, default, 0, 100, 100, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: EnemyId)
        {
            HitboxRadiusYalms = 0.5f,
        };

        public bool TryReadCurrentTarget(out CurrentTargetSnapshot target)
        {
            target = new(EnemyId);
            return true;
        }

        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count)
        {
            destination[0] = CombatRoutineServiceFixture.Enemy(EnemyId, 100) with
            {
                PositionYalms = new Vector3(0, 0, 5),
                HitboxRadiusYalms = 1f,
            };
            count = 1;
            return true;
        }

        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count)
        {
            count = 0;
            return true;
        }

        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count)
        {
            count = 0;
            return true;
        }

        public bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries, Span<ActionStateSnapshot> destination, out int count)
        {
            count = entries.Length;
            for (var index = 0; index < entries.Length; index++)
            {
                var entry = entries[index];
                destination[index] = new(
                    entry.Key,
                    Availability.Available,
                    entry.CanonicalId,
                    entry.CanonicalId,
                    true,
                    true,
                    0,
                    0,
                    1,
                    1,
                    0,
                    0,
                    0,
                    0,
                    25f,
                    (ActionTargetCompatibility)entry.TargetCompatibility);
            }
            return true;
        }

        public bool TryReadEncounter(out EncounterSnapshot encounter)
        {
            encounter = new EncounterSnapshot(true, 0, null, 1, null, DutyState.InProgress, 0, false, false, false, null);
            return true;
        }

        public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss)
        {
            loss = new(EventLossKind.Complete, null);
            return 0;
        }

        public void Dispose()
        {
            Service.Dispose();
            _configDirectory.Dispose();
        }
    }

    private sealed class RealHost(CombatRoutineService service) : IActionExecutionHost
    {
        private readonly IActionExecutionHost _service = service;

        public int Requests { get; private set; }

        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame) => _service.Freeze(intent, frame);

        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target)
            => _service.ValidateLive(intent, actualId, target);

        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            Requests++;
            return true;
        }

        public CandidateRangePreview PreviewCandidateRange(uint actualId, ResolvedActionTarget target)
            => _service.PreviewCandidateRange(actualId, target);

        public void PublishCandidateEngageNeed(ulong targetObjectId, CandidateEngageNeedKind kind, long atMs)
            => _service.PublishCandidateEngageNeed(targetObjectId, kind, atMs);
    }
}
