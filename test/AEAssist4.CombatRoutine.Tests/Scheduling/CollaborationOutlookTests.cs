using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// B12/B13 共用宿主 Outlook 桥（v3 纯前瞻 + 只读停步预告 + 受理后排队冻结）：
/// ① 未获选/纯预告不建立冻结、不写承诺；
/// ② 合法 Outlook 每个有效决策至多只读调用一次，只影响 P11/StopFlush 预告；
/// ③ 获选且请求受理后才建立排队冻结；
/// ④ 拒绝/超时/取消/换代无残留、预告撤销；
/// ⑤ Outlook 异常/非法/多次/超时不影响选择与请求数；
/// ⑥ 旧 v1/v2 包与无 WithOutlook 保持原行为；
/// ⑦ 手操/暂停/停止不消费预告。
/// 覆盖真实 PackageRotationProxy/CombatScheduler/CombatRoutineService/MovementService 与动态 v3 包。
/// </summary>
public sealed class CollaborationOutlookTests
{
    private const ulong EnemyId = 8;
    private const ulong BossId = 900;
    private const uint CastActionId = 101u;
    private const uint InstantActionId = 102u;
    private const string ModeKey = "AEASSIST.OUTLOOK.MODE";
    private const string PlanKey = "AEASSIST.OUTLOOK.PLAN";
    private const string TraceKey = "AEASSIST.OUTLOOK.TRACE";

    // ─────────────────────────── 调度器 + 真实代理：预告与冻结隔离 ───────────────────────────

    [Fact]
    public void OutlookPreviewWithoutSelectionEstablishesNoFreezeOrCommitment()
    {
        var probe = new OutlookProbe { Plan = CastPlan() };
        var previewChannel = new OutlookCastPreviewChannel();
        var commitmentChannel = new CasterMoveCommitmentChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: false, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();
        using var updateScope = FrameworkUpdateScope.EnterPipeline();

        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300));

        Assert.Equal(1, probe.OutlookCalls);
        Assert.Equal(1, probe.OldResolveCalls);
        Assert.Equal(0, probe.BuildCalls);
        Assert.Equal(["outlook", "old:Gcd:main"], probe.Trace);
        Assert.Equal(0, host.Requests);
        Assert.Equal(0, updateScope.Scope!.ActionRequestAttempts); // Outlook 纯前瞻不占请求配额
        Assert.Empty(scheduler.Attempts);
        Assert.False(scheduler.IsPendingQueuedCastActive);
        Assert.False(scheduler.TryGetPendingQueuedHardcast(100, out _, out _));
        Assert.False(commitmentChannel.TryGetLatest(100, out _));
        Assert.True(previewChannel.TryGetLatest(100, out var preview));
        Assert.Equal(new ActionCatalogKey("action-10"), preview.ActionKey);
        Assert.Equal(EnemyId, preview.TargetObjectId);
        Assert.Equal(1300, preview.CastTimeMs);
        Assert.Equal(0, preview.StartOffsetMs);
        Assert.Equal(500, preview.HorizonMs);
        Assert.True(preview.Generation > 0);
        Assert.Equal(100L, preview.SampledAtMs);
        Assert.Equal(600L, preview.ExpiresAtMs);
        Assert.Contains(scheduler.Diagnostics, d => d.StartsWith("Outlook:Preview:action-10:1300:0:500:target=8", StringComparison.Ordinal));
    }

    [Fact]
    public void OutlookIsInvokedOncePerValidDecisionBeforeCandidateBuildWithoutChangingSelectionOrQuota()
    {
        // 基线：不声明 Outlook（无预告）时的候选选择结果与请求数。
        var baselineProbe = new OutlookProbe();
        baselineProbe.Specs.Add(new(11, "action-10"));
        baselineProbe.Specs.Add(new(12, "action-11"));
        var baselineProxy = CreateProxy(baselineProbe, 3, withCandidates: true, withOutlook: false, out _, out _);
        var baselineHost = new CandidateHost();
        baselineHost.ActualIds["action-10"] = 10;
        baselineHost.ActualIds["action-11"] = 11;
        var baselineScheduler = new CombatScheduler();
        RunFrame(baselineScheduler, baselineHost, baselineProxy, 100, FrameFor("action-10", 10, castMs: 1300, extra: ("action-11", 11, 0)));

        // 有 Outlook：同一批候选、同一选择、同一请求数；Outlook 在候选 build 之前只调用一次。
        var probe = new OutlookProbe { Plan = CastPlan() };
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11"));
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: true, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        host.ActualIds["action-11"] = 11;
        using var updateScope = FrameworkUpdateScope.EnterPipeline();

        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300, extra: ("action-11", 11, 0)));

        Assert.Equal(1, probe.OutlookCalls);
        Assert.Equal(1, probe.BuildCalls);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.Equal(["outlook", "build", "accepted"], probe.Trace);
        Assert.Equal(1, host.Requests);
        Assert.Equal(1, updateScope.Scope!.ActionRequestAttempts);
        Assert.Equal(baselineHost.Requests, host.Requests);
        Assert.Equal(baselineHost.FreezeCalls, host.FreezeCalls);
        Assert.Equal(baselineScheduler.Attempts.Select(a => a.ActualId), scheduler.Attempts.Select(a => a.ActualId));
        Assert.Equal(10u, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Equal([11], probe.Accepted.Select(a => a.LocalId).ToArray());
        // 受理后旧纯预告撤销，排队冻结建立；未写 CasterMoveCommitment。
        Assert.True(previewChannel.TryGetLatest(100, out _) == false);
        Assert.True(scheduler.IsPendingQueuedCastActive);
        Assert.Contains(scheduler.Diagnostics, d => d == "Outlook:Revoked:Accepted");
        Assert.Contains(scheduler.Diagnostics, d => d == "Outlook:Preview:action-10:1300:0:500:target=8");
    }

    [Fact]
    public void RollingGcdWithUsableFalseStillPreviewsButResourceMismatchDoesNot()
    {
        // 滚动 GCD 期间 IsUsable=false 仍应预告（起点偏移在视界内即可），不把预检当作放行。
        var probe = new OutlookProbe { Plan = CastPlan(startMs: 400) };
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: false, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();
        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300, usable: false));
        Assert.True(previewChannel.TryGetLatest(100, out var preview));
        Assert.Equal(400, preview.StartOffsetMs);
        Assert.Equal(1300, preview.CastTimeMs);
        Assert.Contains(scheduler.Diagnostics, d => d.StartsWith("Outlook:Preview:", StringComparison.Ordinal));

        // 资源明确不足（IsResourceSufficient=false）→ 无可证明的下一发读条，不发布预告。
        var resourceProbe = new OutlookProbe { Plan = CastPlan() };
        resourceProbe.Specs.Add(new(11, "action-10"));
        var resourceChannel = new OutlookCastPreviewChannel();
        var resourceProxy = CreateProxy(resourceProbe, 3, withCandidates: true, withOutlook: true, out _, out _);
        var resourceScheduler = new CombatScheduler(outlookPreview: resourceChannel);
        var resourceHost = new CandidateHost();
        resourceHost.ActualIds["action-10"] = 10;
        resourceHost.Accept = false;
        RunFrame(resourceScheduler, resourceHost, resourceProxy, 100, FrameFor("action-10", 10, castMs: 1300, resourceSufficient: false));
        Assert.False(resourceChannel.TryGetLatest(100, out _));
        Assert.Contains(resourceScheduler.Diagnostics, d => d == "Outlook:NoPreview:Resource");
    }

    // ─────────────────────────── 获选受理后冻结 ───────────────────────────

    [Fact]
    public void AcceptedHardcastCandidateEstablishesQueuedFreezeOnlyAfterRequest()
    {
        var probe = new OutlookProbe { Plan = CastPlan() };
        probe.Specs.Add(new(11, "action-10"));
        var previewChannel = new OutlookCastPreviewChannel();
        var commitmentChannel = new CasterMoveCommitmentChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: true, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        var attemptsAtAccepted = -1;
        probe.OnAccepted = _ => attemptsAtAccepted = scheduler.Attempts.Count;

        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300));

        Assert.Equal(1, probe.OutlookCalls);
        Assert.Equal(1, probe.BuildCalls);
        Assert.Equal(1, host.Requests);
        Assert.Equal(1, attemptsAtAccepted); // 请求受理且 attempt 记账后才通知受理
        Assert.Single(scheduler.Attempts);
        Assert.Equal(["outlook", "build", "accepted"], probe.Trace);
        Assert.True(scheduler.IsPendingQueuedCastActive);
        Assert.True(scheduler.TryGetPendingQueuedHardcast(100, out var totalMs, out var remainingMs));
        Assert.Equal(1300L, totalMs);
        Assert.Equal(1700L, remainingMs); // 起手在 GCD 剩余 400ms 后，剩余 = 400 + 1300
        Assert.False(commitmentChannel.TryGetLatest(100, out _));
        Assert.False(previewChannel.TryGetLatest(100, out _));
        // 未受理前不建立冻结：受理通知回调时 _pendingQueuedCast 已建立但此前从未设置（只在 Submit 受理成功后写）。
        Assert.Contains(scheduler.Diagnostics, d => d == "Outlook:Revoked:Accepted");
        Assert.DoesNotContain(scheduler.Diagnostics, d => d.StartsWith("Outlook:Revoked:Rejected", StringComparison.Ordinal));
    }

    [Fact]
    public void UnselectedAllSkippedCandidatesKeepOnlyReadOnlyPreviewAndNoFreeze()
    {
        var probe = new OutlookProbe { Plan = CastPlan() };
        probe.Specs.Add(new(11, "action-10"));
        probe.Specs.Add(new(12, "action-11"));
        var previewChannel = new OutlookCastPreviewChannel();
        var commitmentChannel = new CasterMoveCommitmentChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: true, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost { Range = (_, _) => CandidateRangePreview.OutOfRange };
        host.ActualIds["action-10"] = 10;
        host.ActualIds["action-11"] = 11;

        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300, extra: ("action-11", 11, 0)));

        Assert.Contains(scheduler.Diagnostics, d => d.StartsWith("Candidate:Skipped:Gcd:main:11:TargetOutOfRange", StringComparison.Ordinal));
        Assert.Equal(1, probe.OutlookCalls);
        Assert.Equal(1, probe.BuildCalls);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.Equal(["outlook", "build"], probe.Trace);
        Assert.Equal(0, host.Requests);
        Assert.Equal(0, host.FreezeCalls);
        Assert.Empty(scheduler.Attempts);
        Assert.Empty(probe.Accepted);
        Assert.False(scheduler.IsPendingQueuedCastActive);
        Assert.False(scheduler.TryGetPendingQueuedHardcast(100, out _, out _));
        Assert.False(commitmentChannel.TryGetLatest(100, out _));
        // 未获选（全批环境跳过、停帧）：不建冻结、不写承诺，纯预告仍只读保留给 P11/StopFlush。
        Assert.True(previewChannel.TryGetLatest(100, out var preview));
        Assert.Equal(1300, preview.CastTimeMs);
        Assert.Contains(scheduler.Diagnostics, d => d.StartsWith("Candidate:Skipped:Gcd:main:12:TargetOutOfRange", StringComparison.Ordinal));
        Assert.Contains(scheduler.Diagnostics, d => d.StartsWith("Outlook:Preview:", StringComparison.Ordinal));
    }

    [Fact]
    public void RejectedRequestClearsPendingAndPreviewWithoutSecondRequest()
    {
        var probe = new OutlookProbe { Plan = CastPlan() };
        probe.Specs.Add(new(11, "action-10"));
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: true, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost { Accept = false };
        host.ActualIds["action-10"] = 10;

        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300));

        Assert.Equal(1, probe.OutlookCalls);
        Assert.Equal(1, host.Requests);
        Assert.Empty(scheduler.Attempts);
        Assert.Empty(probe.Accepted);
        Assert.False(scheduler.IsPendingQueuedCastActive);
        Assert.False(previewChannel.TryGetLatest(100, out _));
        Assert.Equal(ContractErrorCode.RequestNotAccepted, scheduler.LastResult.ErrorCode);
        Assert.Contains(scheduler.Diagnostics, d => d == "Outlook:Revoked:Rejected");
        Assert.Equal(["outlook", "build"], probe.Trace);
    }

    [Fact]
    public void ServerRejectedAttemptClearsPendingAndPreview()
    {
        var probe = new OutlookProbe { Plan = CastPlan() };
        probe.Specs.Add(new(11, "action-10"));
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: true, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;

        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300));
        Assert.True(scheduler.IsPendingQueuedCastActive);
        Assert.Equal(1, host.Requests);

        probe.Specs.Clear();
        probe.Plan = default; // 下一帧无前瞻计划，便于断言无残留预告
        var rejected = new CombatEvent(CombatEventKind.ActionRejected, 7, 10, 150, 1, 1, EnemyId);
        RunFrame(scheduler, host, proxy, 200, FrameFor("action-10", 10, castMs: 1300, events: [rejected]));

        Assert.Equal(ActionAttemptState.Rejected, Assert.Single(scheduler.Attempts).State);
        Assert.False(scheduler.IsPendingQueuedCastActive);
        Assert.False(previewChannel.TryGetLatest(200, out _));
        Assert.Equal(1, host.Requests);
        Assert.Single(probe.Accepted);
        Assert.Contains(scheduler.Diagnostics, d => d == "Outlook:NoPlan");
    }

    [Fact]
    public void TimedOutAttemptClearsPendingAndPreviewWithoutSecondRequest()
    {
        var probe = new OutlookProbe { Plan = CastPlan() };
        probe.Specs.Add(new(11, "action-10"));
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: true, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;

        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300));
        Assert.True(scheduler.IsPendingQueuedCastActive);

        probe.Specs.Clear();
        probe.Plan = default;
        RunFrame(scheduler, host, proxy, 3_200, FrameFor("action-10", 10, castMs: 1300));

        Assert.Equal(ActionAttemptState.TimedOut, Assert.Single(scheduler.Attempts).State);
        Assert.False(scheduler.IsPendingQueuedCastActive);
        Assert.False(previewChannel.TryGetLatest(3_200, out _));
        Assert.Equal(1, host.Requests);
        Assert.Single(probe.Accepted);
        Assert.True(previewChannel.TryGetLatest(3_200, out _) == false);
    }

    [Fact]
    public void StopAndGenerationChangeClearPendingAndPreviewWithoutResidue()
    {
        // Stop：取消在途 attempt、清待发/预告，不产生第二请求。
        var stopProbe = new OutlookProbe { Plan = CastPlan() };
        stopProbe.Specs.Add(new(11, "action-10"));
        var stopChannel = new OutlookCastPreviewChannel();
        var stopProxy = CreateProxy(stopProbe, 3, withCandidates: true, withOutlook: true, out _, out _);
        var stopScheduler = new CombatScheduler(outlookPreview: stopChannel);
        var stopHost = new CandidateHost();
        stopHost.ActualIds["action-10"] = 10;
        RunFrame(stopScheduler, stopHost, stopProxy, 100, FrameFor("action-10", 10, castMs: 1300));
        Assert.True(stopScheduler.IsPendingQueuedCastActive);

        stopScheduler.Stop(stopProxy, stopScheduler.LastFrame);

        Assert.Equal(ActionAttemptState.Cancelled, Assert.Single(stopScheduler.Attempts).State);
        Assert.False(stopScheduler.IsPendingQueuedCastActive);
        Assert.False(stopChannel.TryGetLatest(100, out _));
        Assert.Equal(1, stopHost.Requests);

        // 换代（运行时切换）：取消在途 attempt、清待发/预告；下一帧不恢复旧状态。
        var genProbe = new OutlookProbe { Plan = CastPlan() };
        genProbe.Specs.Add(new(11, "action-10"));
        var genChannel = new OutlookCastPreviewChannel();
        var genProxy = CreateProxy(genProbe, 3, withCandidates: true, withOutlook: true, out _, out _);
        var genScheduler = new CombatScheduler(outlookPreview: genChannel);
        var genHost = new CandidateHost();
        genHost.ActualIds["action-10"] = 10;
        RunFrame(genScheduler, genHost, genProxy, 100, FrameFor("action-10", 10, castMs: 1300));
        Assert.True(genScheduler.IsPendingQueuedCastActive);

        genProbe.Specs.Clear();
        genProbe.Plan = default;
        RunFrame(genScheduler, genHost, genProxy, 200, FrameFor("action-10", 10, castMs: 1300, runtimeSessionId: 2));

        Assert.Equal(ActionAttemptState.Cancelled, Assert.Single(genScheduler.Attempts).State);
        Assert.False(genScheduler.IsPendingQueuedCastActive);
        Assert.False(genChannel.TryGetLatest(200, out _));
        Assert.Equal(1, genHost.Requests);
    }

    [Fact]
    public void RotationUnloadClearsPreviewAndPendingFreeze()
    {
        var probe = new OutlookProbe { Plan = CastPlan() };
        probe.Specs.Add(new(11, "action-10"));
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: true, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;

        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300));
        Assert.True(scheduler.IsPendingQueuedCastActive);

        scheduler.UnloadPublication();

        Assert.False(scheduler.IsPendingQueuedCastActive);
        Assert.False(previewChannel.TryGetLatest(100, out _));
        // 未受理的纯预告在卸载时同样撤销并留痕。
        var previewOnlyProbe = new OutlookProbe { Plan = CastPlan() };
        var previewOnlyChannel = new OutlookCastPreviewChannel();
        var previewOnlyProxy = CreateProxy(previewOnlyProbe, 3, withCandidates: false, withOutlook: true, out _, out _);
        var previewOnlyScheduler = new CombatScheduler(outlookPreview: previewOnlyChannel);
        RunFrame(previewOnlyScheduler, new CandidateHost(), previewOnlyProxy, 100, FrameFor("action-10", 10, castMs: 1300));
        Assert.True(previewOnlyChannel.TryGetLatest(100, out _));
        previewOnlyScheduler.UnloadPublication();
        Assert.False(previewOnlyChannel.TryGetLatest(100, out _));
        Assert.Contains(previewOnlyScheduler.Diagnostics, d => d == "Outlook:Revoked:Unload");
    }

    // ─────────────────────────── Outlook 异常/非法/多次不扰动选择与请求数 ───────────────────────────

    [Theory]
    [InlineData("throw")]
    [InlineData("invalid-horizon")]
    [InlineData("invalid-steps")]
    [InlineData("none")]
    [InlineData("instant")]
    [InlineData("wrong-target")]
    [InlineData("missing-action")]
    [InlineData("late-start")]
    public void OutlookFailureInvalidAndNonPreviewPlansDoNotChangeCandidateSelectionOrRequests(string mode)
    {
        var probe = new OutlookProbe { Plan = PlanForMode(mode), ThrowInOutlook = mode == "throw" };
        probe.Specs.Add(new(11, "action-10"));
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: true, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;

        RunFrame(scheduler, host, proxy, 3, FrameFor("action-10", 10, castMs: 1300));

        Assert.Equal(1, probe.OutlookCalls);
        Assert.Equal(1, probe.BuildCalls);
        Assert.Equal(0, probe.OldResolveCalls);
        Assert.Equal(1, host.Requests);
        Assert.Equal(10u, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Equal([11], probe.Accepted.Select(a => a.LocalId).ToArray());
        Assert.True(scheduler.LastResult.Succeeded);
        // 非法/异常/非预告计划不留下纯预告；受理后也撤销旧预告。
        Assert.False(previewChannel.TryGetLatest(3, out _));
    }

    [Theory]
    [InlineData("throw")]
    [InlineData("invalid-horizon")]
    [InlineData("invalid-steps")]
    [InlineData("none")]
    [InlineData("instant")]
    [InlineData("wrong-target")]
    [InlineData("missing-action")]
    [InlineData("late-start")]
    public void OutlookFailureInvalidAndNonPreviewPlansDoNotSuppressLegacyResolve(string mode)
    {
        var probe = new OutlookProbe
        {
            Plan = PlanForMode(mode),
            ThrowInOutlook = mode == "throw",
            OldResult = ResolverResult.Execute(Intent(10, ActionLane.Gcd)),
        };
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: false, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;

        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300));

        Assert.Equal(1, probe.OutlookCalls);
        Assert.Equal(1, probe.OldResolveCalls);
        Assert.Equal(0, probe.BuildCalls);
        Assert.Equal(1, host.Requests);
        Assert.Equal(10u, Assert.Single(scheduler.Attempts).ActualId);
        Assert.True(scheduler.LastResult.Succeeded);
        // 非法/异常计划绝不当作安全证明，也不留下纯预告。
        Assert.False(previewChannel.TryGetLatest(100, out _));
    }

    [Fact]
    public void OutlookIsInvokedAtMostOncePerFrameAcrossRepeatedFramesAndDoesNotAddRequests()
    {
        var probe = new OutlookProbe { Plan = CastPlan() };
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: false, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();

        for (var frame = 0; frame < 3; frame++)
        {
            var nowMs = 100 + frame * 50;
            RunFrame(scheduler, host, proxy, nowMs, FrameFor("action-10", 10, castMs: 1300));
            Assert.True(previewChannel.TryGetLatest(nowMs, out _));
        }

        Assert.Equal(3, probe.OutlookCalls); // 每帧至多一次
        Assert.Equal(3, probe.OldResolveCalls);
        Assert.Equal(0, host.Requests);
        Assert.Empty(scheduler.Attempts);
        Assert.False(scheduler.IsPendingQueuedCastActive);
        Assert.Equal(3, scheduler.Diagnostics.Count(d => d.StartsWith("Outlook:Preview:", StringComparison.Ordinal)));
    }

    [Fact]
    public void DirectHostOutlookExceptionIsIsolatedWithTypeAndDoesNotAffectLegacyResolve()
    {
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        var rotation = new DirectOutlookRotation
        {
            OldResult = ResolverResult.Execute(Intent(10, ActionLane.Gcd)),
            ThrowInOutlook = true,
        };
        var previewChannel = new OutlookCastPreviewChannel();
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);

        RunFrame(scheduler, host, rotation, 100, FrameFor("action-10", 10, castMs: 1300));

        Assert.Equal(1, rotation.OutlookCalls);
        Assert.Equal(1, rotation.OldCalls);
        Assert.Equal(1, host.Requests);
        Assert.Equal(10u, Assert.Single(scheduler.Attempts).ActualId);
        Assert.True(scheduler.LastResult.Succeeded);
        Assert.False(previewChannel.TryGetLatest(100, out _));
        Assert.True(scheduler.IsPendingQueuedCastActive); // 受理后的既有硬读条排队冻结不受 Outlook 异常影响
        Assert.Contains(scheduler.Diagnostics, d => d == "Outlook:Faulted:InvalidOperationException");
    }

    [Fact]
    public void SupportsOutlookExceptionIsIsolatedAndDoesNotAffectLegacyResolve()
    {
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        var rotation = new DirectOutlookRotation
        {
            OldResult = ResolverResult.Execute(Intent(10, ActionLane.Gcd)),
            ThrowInSupportsOutlook = true,
        };
        var scheduler = new CombatScheduler(outlookPreview: new OutlookCastPreviewChannel());

        RunFrame(scheduler, host, rotation, 100, FrameFor("action-10", 10, castMs: 1300));

        Assert.Equal(0, rotation.OutlookCalls);
        Assert.Equal(1, rotation.OldCalls);
        Assert.Equal(1, host.Requests);
        Assert.Equal(10u, Assert.Single(scheduler.Attempts).ActualId);
        Assert.Contains(scheduler.Diagnostics, d => d == "Outlook:Faulted:InvalidOperationException");
    }

    [Fact]
    public void DirectHostOutlookRejectedIsIsolatedAndDoesNotAffectLegacyResolve()
    {
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        var rotation = new DirectOutlookRotation
        {
            OldResult = ResolverResult.Execute(Intent(10, ActionLane.Gcd)),
            Outcome = OutlookInvocationOutcome.Rejected,
        };
        var previewChannel = new OutlookCastPreviewChannel();
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);

        RunFrame(scheduler, host, rotation, 100, FrameFor("action-10", 10, castMs: 1300));

        Assert.Equal(1, rotation.OutlookCalls);
        Assert.Equal(1, rotation.OldCalls);
        Assert.Equal(1, host.Requests);
        Assert.Equal(10u, Assert.Single(scheduler.Attempts).ActualId);
        Assert.True(scheduler.LastResult.Succeeded);
        Assert.False(previewChannel.TryGetLatest(100, out _));
        Assert.True(scheduler.IsPendingQueuedCastActive);
        Assert.Contains(scheduler.Diagnostics, d => d == "Outlook:Rejected");
    }

    [Fact]
    public void MultiStepOutlookUsesOnlyFirstStepForPreviewAndDoesNotChangeRequests()
    {
        var steps = new[]
        {
            new PlannedGcdStep { ActionKey = new ActionCatalogKey("action-10"), Target = ActionTarget.ForObjectId(EnemyId), StartOffsetMs = 0, CastTimeMs = 1300 },
            new PlannedGcdStep { ActionKey = new ActionCatalogKey("action-11"), Target = ActionTarget.ForObjectId(EnemyId), StartOffsetMs = 1_300, CastTimeMs = 0 },
        };
        var probe = new OutlookProbe { Plan = new OutlookPlan { HorizonMs = 500, Gcd = PlannedGcdPlan.Create(steps) } };
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: false, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();

        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300, extra: ("action-11", 11, 0)));

        Assert.Equal(1, probe.OutlookCalls);
        Assert.Equal(0, host.Requests); // 旧 Resolve 无决策，纯预告不产生请求
        Assert.True(previewChannel.TryGetLatest(100, out var preview));
        Assert.Equal(1300, preview.CastTimeMs);
        Assert.Equal(new ActionCatalogKey("action-10"), preview.ActionKey);
        Assert.Equal(0, preview.StartOffsetMs);
    }

    // ─────────────────────────── 旧 v1/v2 与无 Outlook：零行为变化 ───────────────────────────

    [Fact]
    public void LegacyV2PackageWithRegisteredOutlookCallbackNeverInvokesItAndKeepsOldBehavior()
    {
        var probe = new OutlookProbe
        {
            Plan = CastPlan(),
            OldResult = ResolverResult.Execute(Intent(10, ActionLane.Gcd)),
        };
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 2, withCandidates: false, withOutlook: true, out _, out _);
        // v2 包显式声明了 Outlook 回调但未声明 v3：代理保持 Unsupported，不调用、无预告、无诊断。
        Assert.False(proxy.SupportsOutlook);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;

        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300));

        Assert.Equal(0, probe.OutlookCalls);
        Assert.Equal(1, probe.OldResolveCalls);
        Assert.Equal(1, host.Requests);
        Assert.Equal(10u, Assert.Single(scheduler.Attempts).ActualId);
        Assert.True(scheduler.LastResult.Succeeded);
        Assert.False(previewChannel.TryGetLatest(100, out _));
        Assert.DoesNotContain(scheduler.Diagnostics, d => d.StartsWith("Outlook:", StringComparison.Ordinal));
        Assert.True(scheduler.IsPendingQueuedCastActive); // 既有硬读条排队冻结行为不变
    }

    [Fact]
    public void V3PackageWithoutWithOutlookNeverInvokesAndKeepsOldBehavior()
    {
        var probe = new OutlookProbe
        {
            OldResult = ResolverResult.Execute(Intent(10, ActionLane.Gcd)),
        };
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: false, withOutlook: false, out _, out _);
        Assert.False(proxy.SupportsOutlook);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;

        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300));

        Assert.Equal(0, probe.OutlookCalls);
        Assert.Equal(1, probe.OldResolveCalls);
        Assert.Equal(1, host.Requests);
        Assert.False(previewChannel.TryGetLatest(100, out _));
        Assert.DoesNotContain(scheduler.Diagnostics, d => d.StartsWith("Outlook:", StringComparison.Ordinal));
    }

    // ─────────────────────────── 目标/阶段/过期撤销；手操/暂停/停止不消费 ───────────────────────────

    [Fact]
    public void TargetChangeRevokesPreviewAndDoesNotConsumeStalePlan()
    {
        var probe = new OutlookProbe { Plan = CastPlan(target: ActionTarget.ForObjectId(EnemyId)) };
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: false, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();

        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300));
        Assert.True(previewChannel.TryGetLatest(100, out _));

        // 换目标：旧预告必须撤销；新目标与计划目标不匹配 → 不发布新预告。
        RunFrame(scheduler, host, proxy, 150, FrameFor("action-10", 10, castMs: 1300, currentTarget: 9UL));

        Assert.False(previewChannel.TryGetLatest(150, out _));
        Assert.Contains(scheduler.Diagnostics, d => d == "Outlook:Revoked:TargetChanged");
        Assert.Contains(scheduler.Diagnostics, d => d == "Outlook:NoPreview:Target");
        Assert.Equal(0, host.Requests);
    }

    [Fact]
    public void ExpiredPreviewIsRevokedBeforeNextDecisionAndChannelRefusesStaleRead()
    {
        var probe = new OutlookProbe { Plan = CastPlan() };
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: false, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();

        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300));
        Assert.True(previewChannel.TryGetLatest(100, out _));
        // 通道自身按采样时刻/有效期拒绝过期读取，并清除旧值。
        Assert.False(previewChannel.TryGetLatest(601, out _));
        Assert.False(previewChannel.TryGetLatest(100, out _));

        // 重新发布后越过有效期：调度器在下一有效决策前撤销旧预告（不把它当新计划）。
        probe.Plan = CastPlan();
        RunFrame(scheduler, host, proxy, 200, FrameFor("action-10", 10, castMs: 1300));
        Assert.True(previewChannel.TryGetLatest(200, out _));
        probe.Plan = default;
        RunFrame(scheduler, host, proxy, 900, FrameFor("action-10", 10, castMs: 1300));

        Assert.False(previewChannel.TryGetLatest(900, out _));
        Assert.Contains(scheduler.Diagnostics, d => d == "Outlook:Revoked:Expired");
        Assert.Contains(scheduler.Diagnostics, d => d == "Outlook:NoPlan");
    }

    [Fact]
    public void PhaseChangeRevokesOldPreviewAndRequiresNewPlan()
    {
        var probe = new OutlookProbe { Plan = CastPlan() };
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: false, withOutlook: true, out _, out _);
        var phase = "p1";
        var transition = 0;
        var scheduler = new CombatScheduler(
            new CombatRoutineSettings(),
            aoeActions: null,
            timelineContext: () => (null, new TimelinePhaseState(phase, 0, transition)),
            outlookPreview: previewChannel);
        var host = new CandidateHost();

        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300));
        Assert.True(previewChannel.TryGetLatest(100, out var first));
        Assert.Equal(1, probe.OutlookCalls);

        phase = "p2";
        transition = 1;
        probe.Plan = default; // 新阶段无可信计划 → 旧预告撤销且不沿用
        RunFrame(scheduler, host, proxy, 150, FrameFor("action-10", 10, castMs: 1300));

        Assert.False(previewChannel.TryGetLatest(150, out _));
        Assert.Contains(scheduler.Diagnostics, d => d == "Outlook:Revoked:PhaseChanged");
        Assert.Equal(2, probe.OutlookCalls);
        Assert.Equal(1, first.Generation);
    }

    [Fact]
    public void PendingManualHotbarActionSkipsAndRevokesPreviewWithoutBlockingResolver()
    {
        var probe = new OutlookProbe { Plan = CastPlan() };
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: false, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;

        // 第 1 帧：正常决策点，旧 Resolve 无决策，发布纯预告。
        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300, manualActionsEnabled: true));
        Assert.Equal(1, probe.OutlookCalls);
        Assert.Equal(1, probe.OldResolveCalls);
        Assert.True(previewChannel.TryGetLatest(100, out _));

        // 入队手操请求但不让宿主立即选中（候选宿主无手动接口）：手操锁让权，Outlook 不调用、旧预告撤销。
        var pressed = new ManualActionPress(10u, 10u, IsGcd: true, ResolvedActionTarget.ForObjectId(EnemyId),
            PlayerId: 7UL, TerritoryId: 1u, Job: JobId.Bard, PressedAtMs: 120);
        Assert.True(scheduler.TryQueueManualAction(pressed));
        probe.OldResult = ResolverResult.Execute(Intent(10, ActionLane.Gcd));
        RunFrame(scheduler, host, proxy, 130, FrameFor("action-10", 10, castMs: 1300, manualActionsEnabled: true));

        Assert.Equal(1, probe.OutlookCalls); // 手操待选时不调用 Outlook
        Assert.False(previewChannel.TryGetLatest(130, out _));
        Assert.Contains(scheduler.Diagnostics, d => d == "Outlook:Revoked:ManualLock");
        // 选择链仍按原优先级运行（旧 Resolve 被调用一次）。
        Assert.Equal(2, probe.OldResolveCalls);
        Assert.Equal(1, host.Requests);
    }

    [Fact]
    public void PausedOrStoppedFramesDoNotInvokeOutlookOrConsumePreview()
    {
        // 暂停：旧预告撤销、不调用 Outlook、不提交。
        var probe = new OutlookProbe { Plan = CastPlan() };
        var previewChannel = new OutlookCastPreviewChannel();
        var proxy = CreateProxy(probe, 3, withCandidates: false, withOutlook: true, out _, out _);
        var scheduler = new CombatScheduler(outlookPreview: previewChannel);
        var host = new CandidateHost();
        host.ActualIds["action-10"] = 10;
        RunFrame(scheduler, host, proxy, 100, FrameFor("action-10", 10, castMs: 1300));
        Assert.True(previewChannel.TryGetLatest(100, out _));
        Assert.Equal(1, probe.OutlookCalls);
        Assert.Equal(0, host.Requests);

        probe.OldResult = ResolverResult.Execute(Intent(10, ActionLane.Gcd));
        RunFrame(scheduler, host, proxy, 150, FrameFor("action-10", 10, castMs: 1300), paused: true);
        Assert.Equal(1, probe.OutlookCalls);
        Assert.False(previewChannel.TryGetLatest(150, out _));
        Assert.Equal(0, host.Requests); // 暂停帧不提交
        Assert.Contains(scheduler.Diagnostics, d => d == "Outlook:Revoked:Paused");

        // 暂停也清除已受理的排队冻结。
        probe.OldResult = ResolverResult.NoDecision;
        probe.Plan = CastPlan();
        probe.Specs.Add(new(11, "action-10"));
        var freezeChannel = new OutlookCastPreviewChannel();
        var freezeProxy = CreateProxy(probe, 3, withCandidates: true, withOutlook: true, out _, out _);
        var freezeScheduler = new CombatScheduler(outlookPreview: freezeChannel);
        var freezeHost = new CandidateHost();
        freezeHost.ActualIds["action-10"] = 10;
        RunFrame(freezeScheduler, freezeHost, freezeProxy, 100, FrameFor("action-10", 10, castMs: 1300));
        Assert.True(freezeScheduler.IsPendingQueuedCastActive);
        freezeScheduler.SetPaused(true, 150);
        Assert.False(freezeScheduler.IsPendingQueuedCastActive);
        RunFrame(freezeScheduler, freezeHost, freezeProxy, 150, FrameFor("action-10", 10, castMs: 1300), paused: true);
        Assert.False(freezeScheduler.IsPendingQueuedCastActive);

        // 停止：撤销预告，后续帧不再调用 Outlook。
        var stopProbe = new OutlookProbe { Plan = CastPlan() };
        var stopChannel = new OutlookCastPreviewChannel();
        var stopProxy = CreateProxy(stopProbe, 3, withCandidates: false, withOutlook: true, out _, out _);
        var stopScheduler = new CombatScheduler(outlookPreview: stopChannel);
        var stopHost = new CandidateHost();
        RunFrame(stopScheduler, stopHost, stopProxy, 100, FrameFor("action-10", 10, castMs: 1300));
        Assert.Equal(1, stopProbe.OutlookCalls);
        stopScheduler.Stop(stopProxy, stopScheduler.LastFrame);
        RunFrame(stopScheduler, stopHost, stopProxy, 150, FrameFor("action-10", 10, castMs: 1300));
        Assert.Equal(1, stopProbe.OutlookCalls);
        Assert.False(stopChannel.TryGetLatest(150, out _));
        Assert.Contains(stopScheduler.Diagnostics, d => d == "Outlook:Revoked:Stopped");
    }

    // ─────────────────────────── 真实 P11 MovementService：预告只推动 StopFlush，不冻结 ───────────────────────────

    [Fact]
    public void P11MovementServiceUsesPreviewForStopFlushOnlyWhileMovingAndNeverFreezes()
    {
        var world = new SimulatedCombatWorld();
        using var dalamudHost = new MockDalamudHost(world);
        ConfigureMovementWorld(world);
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world) { IsAvailable = false };
        var arbiter = new MovementArbiter(movement, navigation);
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, _) => method.Name switch
        {
            nameof(IMemApiAction.GetRemainingGCDMs) => 40f,
            nameof(IMemApiAction.GetGCDDurationMs) => 2_500f,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        var microSource = new StaticMicroMovementSource(new MicroMovementRequest(
            IsActive: true,
            HasActiveHazard: false,
            TargetPoint3D: new Vector3(10f, 0f, 0f),
            AllowMoveWhileCasting: false));
        var previewChannel = new OutlookCastPreviewChannel();
        using var service = new MovementService(
            config,
            arbiter,
            new RollingPatchSampler(navigation, new RollingWalkablePatch()),
            microSource,
            new StaticMacroSource(),
            new MockMemApiDuty(world),
            new MacroNavexController(navigation),
            dalamudHost.ObjectTable,
            world.Clock,
            actions: actions,
            outlookPreview: previewChannel);

        // 无预告：移动中不刹停（证明 StopFlush 确实由预告驱动）。
        service.OnFrameworkUpdate();
        Assert.False(arbiter.IsStopFlushActive);
        Assert.False(service.HasOutlookCastPreview);
        Assert.False(arbiter.IsPendingQueuedCastFreezeActive(world.MonotonicTimeMs));

        // 有效预告：移动中按 StopFlush 预停（MicroStopFlush），但不是读条冻结、不证明已停稳。
        var nowMs = world.MonotonicTimeMs;
        previewChannel.Publish(CreatePreview(nowMs, castMs: 1300, startMs: 0, marginMs: 60), nowMs);
        service.OnFrameworkUpdate();
        Assert.True(service.HasOutlookCastPreview);
        Assert.Equal(1300, service.LastOutlookCastPreview.CastTimeMs);
        Assert.True(arbiter.IsStopFlushActive);
        Assert.Equal(MovementLockReason.MicroStopFlush, arbiter.LastLockReason);
        Assert.False(arbiter.IsPendingQueuedCastFreezeActive(nowMs));
        Assert.False(service.IsPendingQueuedCastFreezeActive);

        // 手操移动接管：完全不消费预告（不刹停、不报告已读取预告）。
        world.Advance(20);
        movement.SimulatedUserManualOverride = true;
        service.OnFrameworkUpdate(); // 进入手动接管
        Assert.True(arbiter.IsManualTakeoverActive);
        world.Advance(20);
        var manualNowMs = world.MonotonicTimeMs;
        previewChannel.Publish(CreatePreview(manualNowMs, castMs: 1300, startMs: 0, marginMs: 60), manualNowMs);
        service.OnFrameworkUpdate();
        Assert.False(service.HasOutlookCastPreview);
        Assert.False(arbiter.IsStopFlushActive);
        Assert.Equal(MovementOwner.UserManualOverride, arbiter.Owner);

        // 释放手操后预告过期：不再刹停。
        movement.SimulatedUserManualOverride = false;
        world.Advance(700); // 超过 500ms 有效期
        service.OnFrameworkUpdate();
        Assert.False(service.HasOutlookCastPreview);
        Assert.False(arbiter.IsStopFlushActive);
        Assert.False(previewChannel.TryGetLatest(world.MonotonicTimeMs, out _));
        Assert.False(service.IsPendingQueuedCastFreezeActive);
    }

    // ─────────────────────────── 真实 CombatRoutineService：P5 StopFlush 消费预告 ───────────────────────────

    [Fact]
    public void P5SyncStopFlushConsumesPreviewOnlyWhileMovingAndNeverEstablishesFreeze()
    {
        var world = new SimulatedCombatWorld();
        ConfigureMovementWorld(world);
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, _) => method.Name switch
        {
            nameof(IMemApiAction.GetRemainingGCDMs) => 400f,
            nameof(IMemApiAction.GetGCDDurationMs) => 2_500f,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var auras = CombatRoutineServiceStubs.Aura();
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((_, _) => null);
        var previewChannel = new OutlookCastPreviewChannel();
        var microSource = new StaticMicroMovementSource(new MicroMovementRequest(
            IsActive: true,
            HasActiveHazard: false,
            TargetPoint3D: new Vector3(10f, 0f, 0f),
            AllowMoveWhileCasting: false));
        using var service = CombatRoutineTestHost.Create(
            actions,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            plugins,
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, actions, auras),
            microMovement: microSource,
            outlookPreview: previewChannel);
        service.IsEnabled = true;
        var dispatcher = new RecordingDispatcher();
        var hotkeys = new CombatRoutineHotkeys(new RotationUiService(), dispatcher, new RecordingInput
        {
            State = new(IsFocused: true, IsTyping: false, IsPaused: false, InCombat: true,
                PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false)
        }, new HotkeyCapture());
        var timeline = new TimelineInterpreter();

        // 无预告：移动中不延后读条。
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.IsStopFlushDeferringCastNow);

        // 有效预告：移动中 P5 StopFlush 延后硬读条；但排队冻结/受理状态仍为空。
        var nowMs = world.MonotonicTimeMs;
        previewChannel.Publish(CreatePreview(nowMs, castMs: 1300, startMs: 0, marginMs: 60), nowMs);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(service.IsStopFlushDeferringCastNow);
        Assert.True(service.TryGetOutlookCastPreview(out var preview));
        Assert.Equal(1300, preview.CastTimeMs);
        Assert.False(service.IsPendingQueuedCastActive);
        Assert.False(service.IsPendingQueuedCastFreezeActive);

        // 停止移动：不消费预告（SyncStopFlush 早退为 false）。
        microSource.LatestMicroRequest = MicroMovementRequest.None;
        world.Advance(50);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.IsStopFlushDeferringCastNow);
        Assert.True(service.TryGetOutlookCastPreview(out _)); // 预告仍有效，但未被消费为 StopFlush
        Assert.False(service.IsPendingQueuedCastActive);

        // 暂停：预告撤销且不再延后。
        microSource.LatestMicroRequest = new MicroMovementRequest(
            IsActive: true,
            HasActiveHazard: false,
            TargetPoint3D: new Vector3(10f, 0f, 0f),
            AllowMoveWhileCasting: false);
        world.Advance(50);
        var pauseNowMs = world.MonotonicTimeMs;
        previewChannel.Publish(CreatePreview(pauseNowMs, castMs: 1300, startMs: 0, marginMs: 60), pauseNowMs);
        service.IsPaused = true;
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.IsStopFlushDeferringCastNow);
        Assert.False(service.TryGetOutlookCastPreview(out _));
    }

    // ─────────────────────────── 动态 v3 包 + 真实 RotationManager/DI 全链路 ───────────────────────────

    [Fact]
    public void DynamicV3PackagePreviewOnlyFlowsThroughRealHostToObjectiveBuilderAndP11WithoutFreeze()
    {
        using var fixture = new RealOutlookHostFixture();
        fixture.SetPlan("cast");
        fixture.SetMode("preview");
        fixture.ResetTrace();

        fixture.Step(100);

        Assert.Equal("|outlook|build", fixture.Trace);
        Assert.Empty(fixture.Service.Snapshot.Attempts);
        Assert.Equal(0u, fixture.World.LastActionId);
        Assert.True(fixture.Service.TryGetOutlookCastPreview(out var preview));
        Assert.Equal(new ActionCatalogKey("outlook-cast"), preview.ActionKey);
        Assert.Equal(1300, preview.CastTimeMs);
        Assert.Equal(0, preview.StartOffsetMs);
        Assert.Equal(500, preview.HorizonMs);
        Assert.Equal(EnemyId, preview.TargetObjectId);
        Assert.False(fixture.Service.IsPendingQueuedCastActive);
        Assert.False(fixture.Service.IsPendingQueuedCastFreezeActive);
        Assert.False(fixture.Service.IsStopFlushDeferringCastNow);
        Assert.False(fixture.Arbiter.IsPendingQueuedCastFreezeActive(fixture.World.MonotonicTimeMs));
        Assert.False(fixture.Commitment.TryGetLatest(fixture.World.MonotonicTimeMs, out _));
        Assert.True(fixture.Movement.HasOutlookCastPreview);
        Assert.False(fixture.Movement.IsPendingQueuedCastFreezeActive);
        // 首帧 ObjectiveBuilder 在调度器发布前运行，尚无预告；下一帧（同一预告仍有效）读取只读预告。
        Assert.False(fixture.Mechanics.ObjectiveBuilder.LastHasOutlookCastPreview);

        fixture.Step(50);

        Assert.True(fixture.Mechanics.ObjectiveBuilder.LastHasOutlookCastPreview);
        Assert.Equal(1300, fixture.Mechanics.ObjectiveBuilder.LastOutlookCastPreview.CastTimeMs);
        Assert.False(fixture.Service.IsPendingQueuedCastActive);
        Assert.False(fixture.Service.IsPendingQueuedCastFreezeActive);
        Assert.False(fixture.Arbiter.IsPendingQueuedCastFreezeActive(fixture.World.MonotonicTimeMs));
        Assert.False(fixture.Commitment.TryGetLatest(fixture.World.MonotonicTimeMs, out _));
        Assert.Equal(2, fixture.Trace.Split('|').Count(part => part == "outlook")); // 每帧至多一次
        Assert.Equal(2, fixture.Trace.Split('|').Count(part => part == "build"));
    }

    [Fact]
    public void DynamicV3PackageAcceptedHardcastFreezesOnlyAfterRealRequestAndRevokesPreview()
    {
        using var fixture = new RealOutlookHostFixture();
        fixture.SetPlan("cast");
        fixture.SetMode("candidates");
        fixture.ResetTrace();

        fixture.Step(100);

        var attempt = Assert.Single(fixture.Service.Snapshot.Attempts);
        Assert.Equal(CastActionId, attempt.ActualId);
        Assert.Equal(ActionAttemptState.Submitted, attempt.State);
        Assert.Equal(CastActionId, fixture.World.LastActionId);
        Assert.Equal(0u, fixture.World.LastFailureActionId);
        Assert.Equal("|outlook|build|accepted:11:101", fixture.Trace);
        Assert.True(fixture.Service.IsPendingQueuedCastActive);
        Assert.True(fixture.Service.IsPendingQueuedCastFreezeActive);
        Assert.True(fixture.Arbiter.IsPendingQueuedCastFreezeActive(fixture.World.MonotonicTimeMs));
        Assert.True(fixture.Movement.IsPendingQueuedCastFreezeActive);
        Assert.False(fixture.Commitment.TryGetLatest(fixture.World.MonotonicTimeMs, out _));
        Assert.False(fixture.Service.TryGetOutlookCastPreview(out _));
        Assert.False(fixture.PreviewChannel.TryGetLatest(fixture.World.MonotonicTimeMs, out _));
        var diagnostics = fixture.Service.Snapshot.Diagnostics;
        Assert.Contains(diagnostics, d => d == "Outlook:Revoked:Accepted");
        Assert.Contains(diagnostics, d => d.StartsWith("Candidate:Accepted:Gcd:main:11", StringComparison.Ordinal));
    }

    [Fact]
    public void DynamicV3PackageOutlookFaultDoesNotChangeRealSelectionOrRequests()
    {
        using var fixture = new RealOutlookHostFixture();
        fixture.SetPlan("throw");
        fixture.SetMode("candidates");
        fixture.ResetTrace();

        fixture.Step(100);

        var attempt = Assert.Single(fixture.Service.Snapshot.Attempts);
        Assert.Equal(CastActionId, attempt.ActualId);
        Assert.Equal(CastActionId, fixture.World.LastActionId);
        Assert.Equal(0u, fixture.World.LastFailureActionId);
        Assert.Equal("|outlook|build|accepted:11:101", fixture.Trace);
        Assert.False(fixture.Service.TryGetOutlookCastPreview(out _));
        Assert.False(fixture.PreviewChannel.TryGetLatest(fixture.World.MonotonicTimeMs, out _));
        Assert.True(fixture.Service.IsPendingQueuedCastActive); // 受理后排队冻结仍建立
        var diagnostics = fixture.Service.Snapshot.Diagnostics;
        Assert.Contains(diagnostics, d => d == "Outlook:Faulted");
        Assert.Contains(diagnostics, d => d.StartsWith("Candidate:Accepted:Gcd:main:11", StringComparison.Ordinal));
    }

    [Fact]
    public void DynamicV3PackageInvalidOutlookPlanDoesNotChangeRealSelectionOrRequests()
    {
        using var fixture = new RealOutlookHostFixture();
        fixture.SetPlan("invalid");
        fixture.SetMode("candidates");
        fixture.ResetTrace();

        fixture.Step(100);

        var attempt = Assert.Single(fixture.Service.Snapshot.Attempts);
        Assert.Equal(CastActionId, attempt.ActualId);
        Assert.Equal(CastActionId, fixture.World.LastActionId);
        Assert.Equal(0u, fixture.World.LastFailureActionId);
        Assert.Equal("|outlook|build|accepted:11:101", fixture.Trace);
        Assert.False(fixture.Service.TryGetOutlookCastPreview(out _));
        var diagnostics = fixture.Service.Snapshot.Diagnostics;
        Assert.Contains(diagnostics, d => d == "Outlook:Invalid");
        Assert.Contains(diagnostics, d => d.StartsWith("Candidate:Accepted:Gcd:main:11", StringComparison.Ordinal));
    }

    // ─────────────────────────── 测试辅助 ───────────────────────────

    private static OutlookPlan CastPlan(ActionTarget? target = null, int castMs = 1300, int startMs = 0, int horizonMs = 500, int positionLockMs = 0)
    {
        var steps = new[]
        {
            new PlannedGcdStep
            {
                ActionKey = new ActionCatalogKey("action-10"),
                Target = target ?? ActionTarget.ForObjectId(EnemyId),
                StartOffsetMs = startMs,
                EffectOffsetMs = startMs + castMs,
                CastTimeMs = castMs,
                PositionLockMs = positionLockMs,
            }
        };
        return new OutlookPlan { HorizonMs = horizonMs, Gcd = PlannedGcdPlan.Create(steps) };
    }

    private static OutlookPlan PlanForMode(string mode) => mode switch
    {
        "throw" => CastPlan(),
        "invalid-horizon" => CastPlan(horizonMs: 501),
        "invalid-steps" => new OutlookPlan { HorizonMs = 500, Gcd = new PlannedGcdPlan { Count = 9 } },
        "none" => default,
        "instant" => CastPlan(castMs: 0),
        "wrong-target" => CastPlan(target: ActionTarget.ForObjectId(999)),
        "missing-action" => new OutlookPlan
        {
            HorizonMs = 500,
            Gcd = PlannedGcdPlan.Create(new[]
            {
                new PlannedGcdStep
                {
                    ActionKey = new ActionCatalogKey("missing-action"),
                    Target = ActionTarget.ForObjectId(EnemyId),
                    StartOffsetMs = 0,
                    CastTimeMs = 1300,
                }
            })
        },
        "late-start" => CastPlan(startMs: 700),
        _ => CastPlan(),
    };

    private static ActionCatalog OutlookCatalog() => new(
    [
        new(new("action-10"), ActionKind.Gcd, 10, ActionTargetCompatibility.Hostile, false),
        new(new("action-11"), ActionKind.Gcd, 11, ActionTargetCompatibility.Hostile, false),
        new(new("action-12"), ActionKind.Gcd, 12, ActionTargetCompatibility.Hostile, false),
        new(new("action-20"), ActionKind.Ogcd, 20, ActionTargetCompatibility.Hostile, false),
    ]);

    private static PackageRotationProxy CreateProxy(
        OutlookProbe probe,
        int contractVersion,
        bool withCandidates,
        bool withOutlook,
        out PackageInvocationRegistry registry,
        out PackageSessionKey session)
    {
        registry = new PackageInvocationRegistry();
        session = PackageSessionKey.Create("outlook-" + Guid.NewGuid().ToString("N"));
        registry.RegisterSession(session, static () => { });
        var resolverRegistrations = new List<ResolverRegistration> { new("Gcd:main", ResolverLane.Gcd) };
        var resolverIds = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        {
            ["Gcd:main"] = registry.Register(session, PackageCallbackKind.Resolve, (ResolverCallback)((frame, _) => probe.OldResolve(frame)))
        };
        var buildIds = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        var acceptedIds = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        if (withCandidates)
        {
            CandidateBuildCallback build = probe.Build;
            buildIds["Gcd:main"] = registry.Register(session, PackageCallbackKind.CandidateBuild, build);
            CandidateAcceptedCallback accepted = probe.AcceptedNotification;
            acceptedIds["Gcd:main"] = registry.Register(session, PackageCallbackKind.CandidateAccepted, accepted);
        }
        var executionEventId = registry.Register(session, PackageCallbackKind.ExecutionEvent, (ExecutionEventCallback)probe.ExecutionEvent);
        CallbackId? outlookId = withOutlook
            ? registry.Register(session, PackageCallbackKind.Outlook, (OutlookCallback)probe.Outlook)
            : null;
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("test.outlook"), new RotationId("main")),
            "Outlook",
            "Tests",
            [JobId.Bard],
            1,
            100,
            "Combat",
            ResolverRegistrations: resolverRegistrations,
            ActionCatalog: OutlookCatalog())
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
            Outlook = outlookId,
        };
        return new PackageRotationProxy(registry, session, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
    }

    private static ActionStateSnapshot StateOf(string key, uint resolvedId, long castMs = 0, bool usable = true, bool resourceSufficient = true) => new(
        new ActionCatalogKey(key),
        Availability.Available,
        resolvedId,
        resolvedId,
        true,
        usable,
        2_500,
        0,
        1,
        1,
        0,
        castMs,
        0,
        0,
        25f,
        ActionTargetCompatibility.Hostile,
        true,
        resourceSufficient);

    private static FrameOptions FrameFor(
        string key,
        uint resolvedId,
        long castMs,
        bool usable = true,
        bool resourceSufficient = true,
        (string Key, uint Id, long CastMs)? extra = null,
        bool manualActionsEnabled = false,
        ulong runtimeSessionId = 1,
        ulong currentTarget = EnemyId,
        CombatEvent[]? events = null)
    {
        var states = new List<ActionStateSnapshot> { StateOf(key, resolvedId, castMs, usable, resourceSufficient) };
        if (extra is { } other)
            states.Add(StateOf(other.Key, other.Id, other.CastMs));
        return new FrameOptions
        {
            ActionStates = states.ToArray(),
            ManualActionsEnabled = manualActionsEnabled,
            RuntimeSessionId = runtimeSessionId,
            CurrentTarget = currentTarget,
            Events = events,
        };
    }

    private static CombatFrame RunFrame(
        CombatScheduler scheduler,
        CandidateHost host,
        IRotationCallbackHost? rotation,
        long nowMs,
        FrameOptions? options = null,
        bool enabled = true,
        bool paused = false)
    {
        options ??= new FrameOptions();
        var state = State(nowMs, gcd: options.Gcd, duration: options.Duration, cycle: options.Cycle, casting: options.Casting) with
        {
            HoldCasts = options.HoldCasts,
            ManualActionsEnabled = options.ManualActionsEnabled,
        };
        var trigger = new List<string>();
        CombatFrame built = default;
        WithFrame(frame =>
        {
            built = frame with
            {
                Header = new CombatFrameHeader(frame.Header.SampledAtMs, frame.Header.TerritoryId, options.RuntimeSessionId),
                Player = frame.Player with { JobId = JobId.Bard, InCombat = true },
                CurrentTarget = new(options.CurrentTarget),
                Entities = new[] { options.Enemy ?? CombatRoutineServiceFixture.Enemy(EnemyId, 100) },
                EntityIndex = default,
                ActionStates = options.ActionStates ?? [],
                Encounter = options.Encounter ?? new EncounterSnapshot(true, 0, null, 1, 1, DutyState.InProgress, 0, false, false, false, null) { IsBetweenAreas = false },
                AoeDisabled = options.AoeDisabled || frame.AoeDisabled,
            };
            scheduler.ExecuteFrame(built, state, host, rotation, enabled, paused);
        }, options.Events, nowMs);
        return built;
    }

    private static OutlookCastPreview CreatePreview(long sampledAtMs, int castMs, int startMs, int marginMs = 60) => new()
    {
        SampledAtMs = sampledAtMs,
        ExpiresAtMs = sampledAtMs + 500,
        TargetObjectId = EnemyId,
        ActionKey = new ActionCatalogKey("outlook-cast"),
        CastTimeMs = castMs,
        StartOffsetMs = startMs,
        PositionLockMs = 0,
        HorizonMs = 500,
        StopFlushMarginMs = marginMs,
    };

    private static void ConfigureMovementWorld(SimulatedCombatWorld world)
    {
        world.SetHeader(1u, 1UL);
        world.SetPlayer(world.Player with
        {
            Job = JobId.Samurai,
            Role = JobRole.MeleeDps,
            Level = 100,
            PositionYalms = Vector3.Zero,
            FacingRadians = 0f,
            IsDead = false,
        });
        world.SetEncounter(default(EncounterSnapshot) with
        {
            TerritoryId = 1u,
            InCombat = true,
            IsPvp = false,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true,
            IsBetweenAreas = false,
        });
        world.SetEntities([new SimEntity(MakeHostile(EnemyId, new Vector3(0f, 0f, 5f), inCombat: true, dataId: 100u, isBoss: false), "Boss")]);
        world.SetCurrentTarget(EnemyId);
        world.Declare(SimulatedActionSpec.Gcd(CastActionId, castMs: 1300, rangeYalms: 25f));
        world.Declare(SimulatedActionSpec.Gcd(InstantActionId, castMs: 0, rangeYalms: 25f));
    }

    private static EntitySnapshot MakeHostile(ulong id, Vector3 pos, bool inCombat, uint dataId, bool isBoss, ulong? targetId = null) =>
        new(id, dataId, CombatEntityCategory.Hostile, pos, 1f, 0f, null, false, null, null,
            true, true, false, inCombat, 100_000, 100_000, null, null, targetId)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            IsBoss = isBoss
        };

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

    private static string DynamicOutlookPackageSource() => """
        using System;
        using System.Collections.Generic;
        using AEAssist4.CombatRoutine.Contracts;

        [assembly: CombatRoutinePackage("test.b13.outlook", ContractVersion = 3)]

        namespace TestOutlookPackage;

        public sealed class Entry : IRoutinePackage
        {
            public PackageId PackageId => new("test.b13.outlook");

            public IReadOnlyList<RotationInfo> GetRotations() => new RotationInfo[]
            {
                new RotationInfo(new RotationId("main"), "Outlook Bridge", "Tests", new[] { JobId.Bard }, 1, 100),
            };

            public Rotation CreateRotation(RotationId rotationId) => Rotation.Create()
                .ActionCatalog(new ActionCatalog(new[]
                {
                    new ActionCatalogEntry(new ActionCatalogKey("outlook-cast"), ActionKind.Gcd, 101, ActionTargetCompatibility.Hostile, false),
                    new ActionCatalogEntry(new ActionCatalogKey("outlook-instant"), ActionKind.Gcd, 102, ActionTargetCompatibility.Hostile, false),
                }))
                .Resolver(ResolverLane.Gcd, "main", OldGcd)
                .WithCandidates(ResolverLane.Gcd, "main", Build, Accepted)
                .WithOutlook(Outlook);

            private static string Mode => AppDomain.CurrentDomain.GetData("AEASSIST.OUTLOOK.MODE") as string ?? "preview";
            private static string PlanMode => AppDomain.CurrentDomain.GetData("AEASSIST.OUTLOOK.PLAN") as string ?? "cast";

            private static ResolverResult OldGcd(ICombatFrame frame, IResolverContext context)
            {
                Append("old");
                return ResolverResult.NoDecision;
            }

            private static void Build(ICombatFrame frame, in DecisionView view, ref CandidateWriter writer)
            {
                Append("build");
                if (Mode == "candidates")
                    writer.TryAdd(11, new ActionIntent(new ActionCatalogKey("outlook-cast"), ActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "cand-11"));
            }

            private static void Accepted(in AcceptedCandidate accepted) =>
                Append($"accepted:{accepted.LocalId}:{accepted.ActualId}");

            private static OutlookPlan Outlook(ICombatFrame frame, in DecisionView view)
            {
                Append("outlook");
                var mode = PlanMode;
                if (mode == "throw") throw new InvalidOperationException("outlook failure");
                if (mode == "none") return default;
                if (mode == "invalid") return new OutlookPlan { HorizonMs = 501, Gcd = SingleStep(1300, 0) };
                var target = frame.CurrentTarget.ObjectId ?? 0;
                if (target == 0) return default;
                return new OutlookPlan { HorizonMs = 500, Gcd = SingleStep(1300, 0) };
            }

            private static PlannedGcdPlan SingleStep(int castMs, int startMs)
            {
                var steps = new[]
                {
                    new PlannedGcdStep
                    {
                        ActionKey = new ActionCatalogKey("outlook-cast"),
                        Target = ActionTarget.CurrentTarget,
                        StartOffsetMs = startMs,
                        EffectOffsetMs = startMs + castMs,
                        CastTimeMs = castMs,
                    }
                };
                return PlannedGcdPlan.Create(steps);
            }

            private static void Append(string value)
            {
                var current = AppDomain.CurrentDomain.GetData("AEASSIST.OUTLOOK.TRACE") as string ?? string.Empty;
                AppDomain.CurrentDomain.SetData("AEASSIST.OUTLOOK.TRACE", current + "|" + value);
            }
        }
        """;

    private sealed class FrameOptions
    {
        public float Gcd { get; init; } = 400f;
        public float Duration { get; init; } = 2_500f;
        public bool Casting { get; init; }
        public bool HoldCasts { get; init; }
        public long Cycle { get; init; } = 1;
        public ulong RuntimeSessionId { get; init; } = 1;
        public ulong CurrentTarget { get; init; } = EnemyId;
        public bool AoeDisabled { get; init; }
        public EncounterSnapshot? Encounter { get; init; }
        public EntitySnapshot? Enemy { get; init; }
        public ActionStateSnapshot[]? ActionStates { get; init; }
        public CombatEvent[]? Events { get; init; }
        public bool ManualActionsEnabled { get; init; }
    }

    private sealed class OutlookProbe
    {
        public List<string> Trace { get; } = [];
        public List<CandidateSpec> Specs { get; } = [];
        public List<AcceptedCandidate> Accepted { get; } = [];
        public OutlookPlan Plan { get; set; }
        public ResolverResult OldResult { get; set; } = ResolverResult.NoDecision;
        public bool ThrowInOutlook { get; set; }
        public Action<AcceptedCandidate>? OnAccepted { get; set; }
        public int OutlookCalls { get; private set; }
        public int OldResolveCalls { get; private set; }
        public int BuildCalls { get; private set; }

        public ResolverResult OldResolve(ICombatFrame frame)
        {
            OldResolveCalls++;
            Trace.Add("old:Gcd:main");
            return OldResult;
        }

        public OutlookPlan Outlook(ICombatFrame frame, in DecisionView view)
        {
            OutlookCalls++;
            Trace.Add("outlook");
            if (ThrowInOutlook)
                throw new InvalidOperationException("outlook failure");
            return Plan;
        }

        public void Build(ICombatFrame frame, in DecisionView view, ref CandidateWriter writer)
        {
            BuildCalls++;
            Trace.Add("build");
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
        }

        public void AcceptedNotification(in AcceptedCandidate accepted)
        {
            Trace.Add("accepted");
            Accepted.Add(accepted);
            OnAccepted?.Invoke(accepted);
        }

        public void ExecutionEvent(ExecutionEvent value, ICombatFrame frame, IExecutionEventContext context)
        {
        }
    }

    private readonly record struct CandidateSpec(
        int LocalId,
        string Key,
        ActionLane Lane = ActionLane.Gcd,
        ActionTarget? Target = null,
        PlannedGcdPlan? Plan = null,
        WeaveTiming Weave = WeaveTiming.Asap);

    private sealed class CandidateHost : IActionExecutionHost
    {
        public bool Accept { get; set; } = true;
        public Func<uint, ResolvedActionTarget, CandidateRangePreview> Range { get; set; } = (_, _) => CandidateRangePreview.InRange;
        public Dictionary<string, uint> ActualIds { get; } = new(StringComparer.Ordinal);
        public int Requests { get; private set; }
        public int FreezeCalls { get; private set; }

        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame)
        {
            FreezeCalls++;
            var actualId = ActualIds.TryGetValue(intent.ActionKey.Value, out var configured)
                ? configured
                : uint.TryParse(intent.ActionKey.Value.AsSpan(intent.ActionKey.Value.LastIndexOf('-') + 1), out var parsed) ? parsed : 0u;
            return new FrozenSubmission(ContractErrorCode.None, actualId, ResolvedActionTarget.ForObjectId(EnemyId));
        }

        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target) => ContractErrorCode.None;

        public CandidateRangePreview PreviewCandidateRange(uint actualId, ResolvedActionTarget target) => Range(actualId, target);

        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            Requests++;
            return Accept;
        }
    }

    private sealed class DirectOutlookRotation : IRotationCallbackHost
    {
        public string Name => "direct-outlook";
        public string Author => "tests";
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations { get; } = [new("Gcd:main", ResolverLane.Gcd)];
        public ActionCatalog ActionCatalog { get; } = OutlookCatalog();
        public ResolverResult OldResult { get; set; } = ResolverResult.NoDecision;
        public OutlookInvocationOutcome Outcome { get; set; } = OutlookInvocationOutcome.NoPlan;
        public bool ThrowInOutlook { get; set; }
        public bool ThrowInSupportsOutlook { get; set; }
        public int OutlookCalls { get; private set; }
        public int OldCalls { get; private set; }

        public bool SupportsOutlook => ThrowInSupportsOutlook
            ? throw new InvalidOperationException("supports outlook failure")
            : true;

        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
        {
            OldCalls++;
            return OldResult;
        }

        public OutlookInvocationResult InvokeOutlook(ICombatFrame frame, long epoch)
        {
            OutlookCalls++;
            if (ThrowInOutlook)
                throw new InvalidOperationException("outlook failure");
            return new OutlookInvocationResult(Outcome, default);
        }

        public void Dispose() { }
    }

    private sealed class StaticMicroMovementSource(MicroMovementRequest initial) : IMicroMovementSource
    {
        public MicroMovementRequest LatestMicroRequest { get; set; } = initial;
    }

    private sealed class StaticMacroSource : IMacroMovementSource
    {
        public MacroMovementRequest LatestMacroRequest => MacroMovementRequest.None;
    }

    private sealed class DynamicPackage : IDisposable
    {
        private readonly TemporaryDirectory _root = new("AEAssist4.OutlookPkg");
        private readonly RotationManagerTestHarness _harness;

        public DynamicPackage(string source, string folder)
        {
            var directory = Path.Combine(_root.Path, folder);
            Directory.CreateDirectory(directory);
            EmitDynamicPackage(Path.Combine(directory, folder + ".dll"), source);
            _harness = new RotationManagerTestHarness(acrRootDirectory: _root.Path);
            _harness.Manager.ReloadAll();
            Loaded = Assert.Single(_harness.Manager.Snapshot.LoadedRotations);
        }

        public LoadedRotation Loaded { get; }

        public void Dispose()
        {
            _harness.Dispose();
            _root.Dispose();
        }
    }

    private sealed class RealOutlookHostFixture : IDisposable
    {
        private readonly DynamicPackage _package;
        private readonly MockDalamudHost _host;
        private readonly ServiceProvider _provider;

        public RealOutlookHostFixture()
        {
            _package = new DynamicPackage(DynamicOutlookPackageSource(), "TestOutlook");
            World = new SimulatedCombatWorld();
            ConfigureMovementWorld(World);
            InitialActionRequests = World.ActionRequests;
            _host = new MockDalamudHost(World);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(_host);
            ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, World);
            Configuration = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            Configuration.CombatRoutine.IsEnabled = true;
            Configuration.Mechanics.Enabled = true;
            Configuration.Mechanics.ControlMovement = true;
            Configuration.Mechanics.Radar.Enabled = true;
            Configuration.Mechanics.AsyncSolverEnabled = false;
            services.AddSingleton(Configuration);
            _provider = services.BuildServiceProvider();
            Service = _provider.GetRequiredService<CombatRoutineService>();
            Movement = _provider.GetRequiredService<MovementService>();
            Arbiter = _provider.GetRequiredService<MovementArbiter>();
            MockMovement = Assert.IsType<MockMemApiMovement>(_provider.GetRequiredService<IMemApiMovement>());
            PreviewChannel = _provider.GetRequiredService<IOutlookCastPreviewChannel>();
            Commitment = _provider.GetRequiredService<ICasterMoveCommitmentChannel>();
            Mechanics = _provider.GetRequiredService<MechanicsCoordinator>();
            Hotkeys = _provider.GetRequiredService<CombatRoutineHotkeys>();
            Dispatcher = _provider.GetRequiredService<IBindingDispatcher>();
            var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => DispatchProxyStub.Default(method.ReturnType));
            var loaded = _package.Loaded;
            ((ICombatRoutineHost)Service).SetCurrentRotation(
                new LoadedRotation("outlook", "outlook.dll", loaded.Rotation, ui, loaded.Identity, loaded.SessionKey));
            AppDomain.CurrentDomain.SetData(ModeKey, "preview");
            AppDomain.CurrentDomain.SetData(PlanKey, "cast");
            AppDomain.CurrentDomain.SetData(TraceKey, null);
        }

        public SimulatedCombatWorld World { get; }
        public Configuration Configuration { get; }
        public CombatRoutineService Service { get; }
        public MovementService Movement { get; }
        public MovementArbiter Arbiter { get; }
        public MockMemApiMovement MockMovement { get; }
        public IOutlookCastPreviewChannel PreviewChannel { get; }
        public ICasterMoveCommitmentChannel Commitment { get; }
        public MechanicsCoordinator Mechanics { get; }
        public CombatRoutineHotkeys Hotkeys { get; }
        public IBindingDispatcher Dispatcher { get; }
        public long InitialActionRequests { get; }
        public string Trace => AppDomain.CurrentDomain.GetData(TraceKey) as string ?? string.Empty;

        public void SetMode(string mode) => AppDomain.CurrentDomain.SetData(ModeKey, mode);

        public void SetPlan(string plan) => AppDomain.CurrentDomain.SetData(PlanKey, plan);

        public void ResetTrace() => AppDomain.CurrentDomain.SetData(TraceKey, null);

        public void Step(long advanceMs = 0)
        {
            if (advanceMs > 0)
                World.Advance(advanceMs);
            Service.ProcessFrame(Hotkeys, new TimelineInterpreter(), Dispatcher);
            Movement.OnFrameworkUpdate();
        }

        public void Dispose()
        {
            AppDomain.CurrentDomain.SetData(ModeKey, null);
            AppDomain.CurrentDomain.SetData(PlanKey, null);
            AppDomain.CurrentDomain.SetData(TraceKey, null);
            _provider.Dispose();
            _host.Dispose();
            _package.Dispose();
        }
    }
}
