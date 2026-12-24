using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Diagnostics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 调试投影框架测试：逐 section 故障隔离、三重封顶与点路径导航（保障框架线程取值低开销且有界）。
public sealed class DebugRpcProjectionTests
{
    [Fact]
    public void AProviderThatThrowsDegradesOnlyItsOwnSection()
    {
        var projector = new DebugProjector(
        [
            new FakeProvider("good", (target, _) => target["value"] = 1),
            new FakeProvider("bad", (_, _) => throw new InvalidOperationException("boom"))
        ]);

        var projection = projector.Project();

        Assert.Equal(1, projection.Sections["good"]!["value"]!.GetValue<int>());
        Assert.False(projection.Sections.ContainsKey("bad"));
        var failure = Assert.Single(projection.Failures);
        Assert.Equal("bad", failure.Section);
        Assert.Equal(DebugSectionUnavailableReason.ProviderFault, failure.Reason);
    }

    [Fact]
    public void AProviderThatReturnsFalseIsReportedAsNotPublished()
    {
        var projector = new DebugProjector(
        [
            new FakeProvider("quiet", (_, _) => { }, published: false)
        ]);

        var projection = projector.Project();

        Assert.False(projection.Sections.ContainsKey("quiet"));
        var failure = Assert.Single(projection.Failures);
        Assert.Equal("quiet", failure.Section);
        Assert.Equal(DebugSectionUnavailableReason.NotPublished, failure.Reason);
    }

    [Fact]
    public void CollectionsLongerThanTheLimitAreTruncatedAndMarkedOnTheParent()
    {
        var projector = new DebugProjector(
        [
            new FakeProvider("alpha", (target, _) =>
            {
                var aura = new JsonArray();
                for (var index = 0; index < 100; index++)
                    aura.Add(index);
                target["aura"] = aura;
            })
        ]);

        var projection = projector.Project(DebugProjectionLimits.Default with { MaxCollectionItems = 32 });
        var alpha = projection.Sections["alpha"]!.AsObject();

        Assert.Equal(32, alpha["aura"]!.AsArray().Count);
        Assert.True(alpha["auraTruncated"]!.GetValue<bool>());
    }

    [Fact]
    public void NodesDeeperThanTheLimitAreCutOffAndMarkedOnTheParent()
    {
        var projector = new DebugProjector(
        [
            new FakeProvider("alpha", (target, _) => target["a"] = new JsonObject
            {
                ["b"] = new JsonObject
                {
                    ["c"] = new JsonObject
                    {
                        ["d"] = new JsonObject()
                    }
                }
            })
        ]);

        var projection = projector.Project(DebugProjectionLimits.Default with { MaxDepth = 3 });
        var alpha = projection.Sections["alpha"]!.AsObject();
        var a = alpha["a"]!.AsObject();
        var b = a["b"]!.AsObject();
        var c = b["c"]!.AsObject();

        Assert.True(c.ContainsKey("dTruncated"));
        Assert.False(c.ContainsKey("d"));
    }

    [Fact]
    public void ASectionOverItsByteCapIsReplacedInsteadOfBeingCutInHalf()
    {
        var projector = new DebugProjector(
        [
            new FakeProvider("huge", (target, _) => target["blob"] = new string('x', 200))
        ]);

        var projection = projector.Project(DebugProjectionLimits.Default with { MaxSectionBytes = 64 });
        var huge = projection.Sections["huge"]!.AsObject();

        Assert.Equal("ProviderFault", huge["unavailable"]!.GetValue<string>());
        Assert.True(huge["oversizeBytes"]!.GetValue<int>() > 64);
    }

    [Fact]
    public void QueryNavigatesByDottedPathAndReportsKeysWhenNotFound()
    {
        var projector = new DebugProjector(
        [
            new FakeProvider("alpha", (target, _) =>
            {
                target["inner"] = new JsonObject { ["value"] = 42 };
                target["list"] = new JsonArray(1, 2, 3);
            })
        ]);

        var hit = projector.Query("alpha.inner.value");
        Assert.True(hit.Found);
        Assert.Equal(42, hit.Node!.GetValue<int>());

        var miss = projector.Query("alpha.nope");
        Assert.False(miss.Found);
        Assert.Null(miss.Node);
        Assert.Equal(["inner", "list"], miss.AvailableKeys);

        // 数组没有键可枚举，长度就在响应里；给一串编造的 "#0/#1" 只会让调用方以为那是可查询的键。
        var array = projector.Query("alpha.list");
        Assert.True(array.Found);
        Assert.Equal(3, array.Node!.AsArray().Count);
        Assert.Empty(array.AvailableKeys);
    }

    [Fact]
    public void VerdictsAndStateProjectCastCancelAttributionCastSettleHoldAndSuppression()
    {
        var scheduler = new CombatScheduler();
        var castSpell = SchedulerScaffold.Intent(10, ActionLane.Gcd);
        using var rotation = new ScriptedRotation([new("spell", ResolverLane.Gcd)], [ResolverResult.Execute(castSpell)]);
        SchedulerScaffold.WithFrame(frame =>
        {
            scheduler.SetCastSettleHold(castSettleHold: true, bossModHoldCasts: false);
            scheduler.NotifyCastCancelled(CastCancelReason.Movement, 3577, 7, 1_100, in frame, rotation, deliver: false);
            scheduler.ExecuteFrame(
                frame with { ActionStates = new[] { SchedulerScaffold.ItemState(castSpell.ActionKey, 0) with { CastTimeMs = 1500 } } },
                SchedulerScaffold.State(1_100, gcd: 0) with { HoldCasts = true, ActionsSuppressed = true },
                new Host(),
                rotation,
                true,
                false);
        }, nowMs: 1_100);

        var config = new Configuration();
        var provider = new CombatRoutineDebugStateProvider(new SnapshotOnlyService(scheduler), config);
        var projector = new DebugProjector([provider]);

        Assert.True(projector.Query("state.actionsSuppressed").Node!.GetValue<bool>());
        Assert.Equal("Movement", projector.Query("verdicts.lastCastCancel.reason").Node!.GetValue<string>());
        Assert.Equal(3577u, projector.Query("verdicts.lastCastCancel.actionId").Node!.GetValue<uint>());
        Assert.Equal(7UL, projector.Query("verdicts.lastCastCancel.targetObjectId").Node!.GetValue<ulong>());
        Assert.Equal(1_100L, projector.Query("verdicts.lastCastCancel.atMs").Node!.GetValue<long>());

        // 模拟未被 ActionsSuppressed 暂停时的 CastSettleHold 拦截。
        SchedulerScaffold.WithFrame(frame =>
        {
            scheduler.SetCastSettleHold(castSettleHold: true, bossModHoldCasts: false);
            scheduler.ExecuteFrame(
                frame with { ActionStates = new[] { SchedulerScaffold.ItemState(castSpell.ActionKey, 0) with { CastTimeMs = 1500 } } },
                SchedulerScaffold.State(1_200, gcd: 0) with { HoldCasts = true },
                new Host(),
                rotation,
                true,
                false);
        }, nowMs: 1_200);
        provider = new CombatRoutineDebugStateProvider(new SnapshotOnlyService(scheduler), config);
        projector = new DebugProjector([provider]);
        Assert.Equal("CastSettleHold", projector.Query("verdicts.lastCastBlock.reason").Node!.GetValue<string>());
        Assert.Equal(config.CombatRoutine.EffectiveCastSettleHoldMs, projector.Query("config.castSettleHoldMs").Node!.GetValue<int>());
        Assert.Equal(config.CombatRoutine.CancelCastOnDeadTarget, projector.Query("config.cancelCastOnDeadTarget").Node!.GetValue<bool>());
        Assert.Equal(config.CombatRoutine.SimulateHotbarPress, projector.Query("config.simulateHotbarPress").Node!.GetValue<bool>());
    }

    [Fact]
    public void AProviderWritingInfinityDegradesToProviderFaultWithoutBreakingSnapshotOrOtherQueries()
    {
        var projector = new DebugProjector(
        [
            new FakeProvider("good", (target, _) => target["value"] = 42),
            new FakeProvider("inf", (target, _) =>
            {
                target["signedDistanceInside"] = double.PositiveInfinity;
            })
        ]);

        var projection = projector.Project();
        Assert.Equal(42, projection.Sections["good"]!["value"]!.GetValue<int>());
        Assert.False(projection.Sections.ContainsKey("inf"));
        var failure = Assert.Single(projection.Failures);
        Assert.Equal("inf", failure.Section);
        Assert.Equal(DebugSectionUnavailableReason.ProviderFault, failure.Reason);

        var goodHit = projector.Query("good.value");
        Assert.True(goodHit.Found);
        Assert.Equal(42, goodHit.Node!.GetValue<int>());

        var infMiss = projector.Query("inf.signedDistanceInside");
        Assert.False(infMiss.Found);
        Assert.Null(infMiss.Node);
        Assert.Equal(["good"], infMiss.AvailableKeys);
    }

    [Fact]
    public void QueryProjectsOnlyTheTargetedSectionAndPreservesAvailableKeysOnUnknownSection()
    {
        var runtimeCalls = 0;
        var expensiveCalls = 0;
        var projector = new DebugProjector(
        [
            new FakeProvider("runtime", (target, _) =>
            {
                runtimeCalls++;
                target["ok"] = true;
            }),
            new FakeProvider("actions", (target, _) =>
            {
                expensiveCalls++;
                target["count"] = 100;
            })
        ]);

        var hit = projector.Query("runtime.ok");
        Assert.True(hit.Found);
        Assert.True(hit.Node!.GetValue<bool>());
        Assert.Equal(1, runtimeCalls);
        Assert.Equal(0, expensiveCalls);

        var unknown = projector.Query("nonexistent.field");
        Assert.False(unknown.Found);
        Assert.Null(unknown.Node);
        Assert.Equal(["runtime", "actions"], unknown.AvailableKeys);
        Assert.Equal(1, runtimeCalls);
        Assert.Equal(0, expensiveCalls);
    }

    private sealed class SnapshotOnlyService(CombatScheduler scheduler) : ICombatRoutineService
    {
        public bool IsEnabled { get; set; }
        public bool IsPaused { get; set; }
        public bool IsStopped { get; set; }
        public bool IsAutoMitigationEnabled { get; set; }
        public bool IsAutoPotionEnabled { get; set; }
        public bool IsBurstEnabled { get; set; } = true;
        public bool IsAoeEnabled { get; set; } = true;
        public bool IsAutoInterruptEnabled { get; set; } = true;
        public bool IsProactiveAttackEnabled { get; set; }
        public CombatDutyMode DutyMode { get; set; }
        public CombatRoutineSnapshot Snapshot { get; } = new(
            7, true, false, false, scheduler.Epoch, null, scheduler.LastWindow, scheduler.Attempts.ToArray(),
            scheduler.PlanState, scheduler.LastResult, scheduler.Diagnostics.ToArray(), default,
            scheduler.ActivePlanSnapshot, scheduler.LastFrame, scheduler.LastHostState, scheduler.Verdicts);
        public ActionExecutionResult RequestSprint(string source = "ui-sprint") => default;
        public bool InvokeNamedCommand(string name, string? invokerKey = null) => false;
    }

    // 假 provider：section 名 + 往 target 里写什么。`published: false` 冒充"这个 section 现在没内容"。
    private sealed class FakeProvider(string name, Action<JsonObject, DebugProjectionLimits> write, bool published = true)
        : IDebugStateProvider
    {
        public IReadOnlyList<DebugSectionInfo> Sections { get; } = [new(name, $"{name} section")];

        public bool Project(string section, JsonObject target, DebugProjectionLimits limits)
        {
            if (!published)
                return false;
            write(target, limits);
            return true;
        }
    }
}
