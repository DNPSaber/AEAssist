using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Diagnostics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 战斗循环调试投影 section 测试：空状态保留完整结构，诊断关闭时返回 NotPublished（与"无事件"区分）。
public sealed class DebugRpcCombatSectionsTests
{
    private static readonly string[] Expected = ["config", "frame", "identity", "scheduler", "state", "targetSelection", "verdicts", "window"];

    [Fact]
    public void NoRotationLoadedStillProducesWellFormedSections()
    {
        // 没有 rotation、没有帧——冷启动与"ACR 半死"两种现场的共同形状。
        // 七个 section 必须都在、都是对象：不许缺段、不许抛、不许回 404。
        var projector = new DebugProjector([Provider(new CombatScheduler())]);

        var projection = projector.Project();

        Assert.Empty(projection.Failures);
        Assert.Equal(Expected, projection.Sections.Select(pair => pair.Key).Order().ToArray());
        Assert.All(projection.Sections, pair => Assert.IsType<JsonObject>(pair.Value));
        Assert.Null(projection.Sections["identity"]!["rotationKey"]);
        Assert.Null(projection.Sections["frame"]!["player"]!["jobId"]);
    }

    [Fact]
    public void ConfigShowsTheCurrentJobPreferenceEvenWhileUsingAFallback()
    {
        var config = new Configuration();
        config.CombatRoutine.SelectedRotationKey = "legacy::bard";
        config.CombatRoutine.SelectedRotationKeysByJob[JobId.Reaper] = "custom::rpr";
        var snapshot = Snapshot(new CombatScheduler()) with
        {
            CurrentRotationKey = "official::rpr",
            LastFrame = new CombatFrame { Player = new PlayerSnapshot { JobId = JobId.Reaper } },
        };
        var provider = new CombatRoutineDebugStateProvider(new FakeService(snapshot), config);
        var projector = new DebugProjector([provider]);
        Assert.Equal("custom::rpr", projector.Query("config.selectedRotationKey").Node!.GetValue<string>());
        Assert.Equal("official::rpr", projector.Query("identity.rotationKey").Node!.GetValue<string>());
    }

    [Fact]
    public void VerdictsIsNotPublishedWhenDiagnosticsAreOff()
    {
        // 一个空对象会被读成"什么都没发生"，而真相是"根本没在记"——所以这里必须是 NotPublished，
        // 并且 identity 里那个布尔要能把原因说出来。
        var off = Provider(new CombatScheduler(diagnosticsEnabled: false));
        var target = new JsonObject();

        Assert.False(off.Project("verdicts", target, DebugProjectionLimits.Default));
        Assert.Empty(target);

        // 开着的时候要真有内容，否则上面那条可以靠"永远返回 false"通过。
        var on = Provider(new CombatScheduler());
        var onTarget = new JsonObject();
        Assert.True(on.Project("verdicts", onTarget, DebugProjectionLimits.Default));
        Assert.True(onTarget["diagnosticsEnabled"]!.GetValue<bool>());
        Assert.NotNull(onTarget["counts"]!["submitFailure"]);
    }

    [Fact]
    public void WorldHintsDiagnosticsExposeTheCurrentHintsAndTheReasonACastWaited()
    {
        var scheduler = new CombatScheduler();
        var cast = SchedulerScaffold.Intent(10, ActionLane.Gcd);
        using var rotation = new ScriptedRotation([new("spell", ResolverLane.Gcd)], [ResolverResult.Execute(cast)]);
        SchedulerScaffold.WithFrame(frame => scheduler.ExecuteFrame(
            frame with { ActionStates = new[] { SchedulerScaffold.ItemState(cast.ActionKey, 0) with { CastTimeMs = 1500 } } },
            SchedulerScaffold.State(100, gcd: 0) with { MaxCastTimeMs = 500, TankBusterAtMs = 1500, KnockbackAtMs = 2500 },
            new Host(), rotation, true, false));

        var projector = new DebugProjector([Provider(scheduler)]);
        Assert.Equal(500L, projector.Query("state.worldHints.maxCastTimeMs").Node!.GetValue<long>());
        Assert.Equal(1500L, projector.Query("state.worldHints.tankBusterAtMs").Node!.GetValue<long>());
        Assert.False(projector.Query("state.worldHints.forceCancelCast").Node!.GetValue<bool>());
        Assert.False(projector.Query("state.worldHints.suppressActions").Node!.GetValue<bool>());
        Assert.False(projector.Query("state.worldHints.externalNoCasting").Node!.GetValue<bool>());
        Assert.Equal(2500L, projector.Query("state.worldHints.knockbackAtMs").Node!.GetValue<long>());
        Assert.False(projector.Query("state.actionsSuppressed").Node!.GetValue<bool>());
        Assert.Equal((byte)0, projector.Query("state.desiredPositional").Node!.GetValue<byte>());
        Assert.Equal("MechanicCastTimeLimit", projector.Query("verdicts.lastCastBlock.reason").Node!.GetValue<string>());
        Assert.Equal(1500L, projector.Query("verdicts.lastCastBlock.castTimeMs").Node!.GetValue<long>());
    }

    [Fact]
    public void BaseClassWithoutDedicatedRotationReportsMappedJobSelectionKeyFirst()
    {
        var scheduler = new CombatScheduler();
        using var rotation = new ScriptedRotation([], []);
        SchedulerScaffold.WithFrame(frame => scheduler.ExecuteFrame(
            frame with { Player = frame.Player with { JobId = JobId.Pugilist } },
            SchedulerScaffold.State(100, gcd: 0),
            new Host(), rotation, false, false));

        var config = new Configuration();
        config.CombatRoutine.SetSelectedRotationKey(JobId.Pugilist, "legacy.base::pgl");
        config.CombatRoutine.SetSelectedRotationKey(JobId.Monk, "official::mnk");
        var provider = new CombatRoutineDebugStateProvider(new FakeService(Snapshot(scheduler)), config);
        var projector = new DebugProjector([provider]);

        Assert.Equal("official::mnk", projector.Query("config.selectedRotationKey").Node!.GetValue<string>());

        // 映射特职无手选记录时，再回退到基础职业手选键。
        config.CombatRoutine.SelectedRotationKeysByJob.Remove(JobId.Monk);
        Assert.Equal("legacy.base::pgl", projector.Query("config.selectedRotationKey").Node!.GetValue<string>());
    }

    private static CombatRoutineDebugStateProvider Provider(CombatScheduler scheduler)
        => new(new FakeService(Snapshot(scheduler)), new Configuration());

    private static CombatRoutineSnapshot Snapshot(CombatScheduler scheduler) => new(
        5,
        true,
        false,
        false,
        scheduler.Epoch,
        null,
        scheduler.LastWindow,
        scheduler.Attempts.ToArray(),
        scheduler.PlanState,
        scheduler.LastResult,
        scheduler.Diagnostics.ToArray(),
        default,
        scheduler.ActivePlanSnapshot,
        scheduler.LastFrame,
        scheduler.LastHostState,
        scheduler.Verdicts);

    // 只答 Snapshot 的替身：这一层读的全在快照里，不必抬出整套生产装配。
    private sealed class FakeService(CombatRoutineSnapshot snapshot) : ICombatRoutineService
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
        public CombatRoutineSnapshot Snapshot { get; } = snapshot;
        public ActionExecutionResult RequestSprint(string source = "ui-sprint") => default;
        public bool InvokeNamedCommand(string name, string? invokerKey = null) => false;
    }
}
