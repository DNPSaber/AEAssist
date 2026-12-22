using AEAssist4.CombatRoutine.Contracts;
using Xunit;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Windows;
using AEAssist4.Scripting;

namespace AEAssist4.CombatRoutine.Tests;


/// <summary>验证类型化设置变更的事务发布、条件依赖与结构化列表深拷贝语义。</summary>
public sealed class ProductionAuthoringPhaseEightTests
{
    [Fact]
    public async Task TypedMutationIsTransactionalAndVisibleAtNextUpdate()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        await using var session = ui.CreateSession(new(new("p"), new("r")), PackageSessionKey.Create("phase8"), directory.Path, Definition(), EmptySet());
        var before = session.ContractSettings;

        Assert.True(session.ApplyMutation("songs.reverse"));
        Assert.Equal(["wanderer", "mage", "army"], before["songs"].Items);
        session.PublishFrame();

        Assert.Equal(["army", "mage", "wanderer"], session.ContractSettings["songs"].Items);
    }

    [Fact]
    public async Task DependenciesPreserveValuesAndStructuredListsAreDeepFrozen()
    {
        using var directory = new TemporaryDirectory();
        var source = new List<CustomOpenerStep> { new("one", "burst") };
        var definition = Definition() with { Settings = [.. Definition().Settings, new("opener", "opener", UiControlKind.StructuredList, SettingValue.FromCustomOpenerSteps(source), [new("burst", "burst")], Dependencies: [new("enabled", UiDependencyOperator.Equals, SettingValue.FromBool(true))], Capacity: 2)] };
        var ui = new RotationUiService();
        await using var session = ui.CreateSession(new(new("p"), new("r")), PackageSessionKey.Create("phase8"), directory.Path, definition, EmptySet());
        source[0] = new("changed", "burst");

        Assert.True(session.IsApplicable("opener"));
        Assert.True(session.SetControl("enabled", SettingValue.FromBool(false)));
        Assert.False(session.IsApplicable("opener"));
        Assert.Equal("one", session.ContractSettings["opener"].OpenerSteps![0].StepKey);
    }

    [Fact]
    public void InvalidBoundsCyclesAndPartialListsRejectCompleteCandidate()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        var cycle = new RotationUi([new("a", "a", UiControlKind.Toggle, SettingValue.FromBool(true), Dependencies: [new("b", UiDependencyOperator.Equals, SettingValue.FromBool(true))]), new("b", "b", UiControlKind.Toggle, SettingValue.FromBool(true), Dependencies: [new("a", UiDependencyOperator.Equals, SettingValue.FromBool(true))])], [], []);
        Assert.Throws<ArgumentException>(() => ui.CreateSession(new(new("p"), new("r")), PackageSessionKey.Create("phase8"), directory.Path, cycle, EmptySet()));
        Assert.Throws<ArgumentException>(() => ui.CreateSession(new(new("p"), new("r")), PackageSessionKey.Create("phase8"), directory.Path, new([], [new("bad", "bad", UiControlKind.Integer, SettingValue.FromInt64(5), Minimum: 10, Maximum: 1)], []), EmptySet()));
        Assert.Throws<ArgumentException>(() => SettingValue.FromOrderedUniqueList(["mage", "mage"]));
    }

    [Fact]
    public async Task HotkeyConflictRepeatAndContextClearingAreDeterministic()
    {
        using var directory = new TemporaryDirectory();
        var definition = new RotationUi([], [], [new("low", "low", new(65), new(BindingKind.Command, "low"), Priority: 0, RepeatDelayMs: 100, RepeatIntervalMs: 50), new("high", "high", new(65), new(BindingKind.Command, "high"), Priority: 10, RepeatDelayMs: 100, RepeatIntervalMs: 50)]);
        var ui = new RotationUiService();
        await using var session = ui.CreateSession(new(new("p"), new("r")), PackageSessionKey.Create("phase8"), directory.Path, definition, new HashSet<string> { "low", "high" });
        var dispatched = new List<string>();
        // 时间刻度要跨过 1 秒保底（见下面的 HotkeyRefireIsFlooredForPressEdges），
        // 所以这一条只测"重复节奏 + 上下文清除"，不去碰保底边界。
        Assert.True(session.EvaluateHotkeys(Input(65, 0), x => { dispatched.Add(x.Name); return true; }));
        Assert.False(session.EvaluateHotkeys(Input(65, 50), _ => true));
        Assert.True(session.EvaluateHotkeys(Input(65, 1_000), x => { dispatched.Add(x.Name); return true; }));
        session.EvaluateHotkeys(Input(65, 1_010) with { IsPaused = true }, _ => true);
        Assert.False(session.EvaluateHotkeys(Input(65, 1_500), _ => true));
        session.EvaluateHotkeys(Input(null, 1_510), _ => true);
        Assert.True(session.EvaluateHotkeys(Input(65, 2_020), x => { dispatched.Add(x.Name); return true; }));
        Assert.Equal(["high", "high", "high"], dispatched);
    }

    [Fact]
    public async Task HotkeyRefireIsFlooredForPressEdges()
    {
        // 1 秒保底：同一热键两次成功派发之间的最小间隔由宿主兜底，挡住双击与连点。
        // 保底盖住所有派发（含作者声明的按住重复），作者填的 repeat 参数只能把这个间隔拉长。
        using var directory = new TemporaryDirectory();
        var definition = new RotationUi([], [], [new("cmd", "cmd", new(65), new(BindingKind.Command, "cmd"), RepeatDelayMs: 100, RepeatIntervalMs: 50)]);
        var ui = new RotationUiService();
        await using var session = ui.CreateSession(new(new("p"), new("r")), PackageSessionKey.Create("floor"), directory.Path, definition, new HashSet<string> { "cmd" });

        Assert.True(session.EvaluateHotkeys(Input(65, 1_000), _ => true));
        session.EvaluateHotkeys(Input(null, 1_010), _ => true);              // 松手
        // 窗口内重按：这次边沿被吃掉，不排队——按住也不会在窗口到期时补发出来。
        Assert.False(session.EvaluateHotkeys(Input(65, 1_500), _ => true));
        session.EvaluateHotkeys(Input(null, 1_510), _ => true);
        Assert.True(session.EvaluateHotkeys(Input(65, 2_000), _ => true));   // 出了窗口才放行
    }

    [Fact]
    public async Task OutOfCombatHotkeysOnlyFireWhenDeclaredNotCombatOnly()
    {
        // CombatOnly 默认 true（现状语义），声明 false 的热键在战斗外也能按——调试/打日志的测试热键不该非得
        // 进战斗才能验证。但「战斗外能提交动作」是绝不能开的门，所以那类热键在 freeze 期就被限制成只能绑
        // Command/Mutation（见 Rotation.Freeze 的交叉校验）。
        using var directory = new TemporaryDirectory();
        var definition = new RotationUi([], [], [
            new("combat", "combat", new(65), new(BindingKind.Command, "cmd")),
            new("debug", "debug", new(66), new(BindingKind.Command, "cmd"), CombatOnly: false)]);
        var ui = new RotationUiService();
        await using var session = ui.CreateSession(new(new("p"), new("r")), PackageSessionKey.Create("outofcombat"), directory.Path, definition, new HashSet<string> { "cmd" });

        // 一帧里按住的键是一份完整快照，所以两条热键一起按住（不是两次各自只按一个键的调用）。
        var fired = new List<string>();
        session.EvaluateHotkeys(Both(1_000, inCombat: false), x => { fired.Add(x.HotkeyKey); return true; });
        Assert.Equal(["debug"], fired);   // 战斗外只放行声明了 CombatOnly=false 的那条

        // 战斗开始，两条都还按着：战斗热键不许凭空补一次边沿（它在战斗外就被记进抑制集合了），
        // 按住中的非 repeat 热键也不重复派发（"按住不算新边沿"）。
        fired.Clear();
        session.EvaluateHotkeys(Both(1_100, inCombat: true), x => { fired.Add(x.HotkeyKey); return true; });
        Assert.Empty(fired);

        session.EvaluateHotkeys(Input(null, 1_200), _ => true);   // 松手
        Assert.True(session.EvaluateHotkeys(Input(65, 1_300), x => x.HotkeyKey == "combat"));
    }

    [Fact]
    public void TimelineUnavailableFrameIsSafeAndRejectedPublishKeepsThePreviousPlan()
    {
        WithUnavailableFrame(frame =>
        {
            Assert.Null(frame.JobGauge);
            Assert.False(frame.HasPlayerStatus(1));
        });

        var dir = Path.Combine(Path.GetTempPath(), "ae-p8-tl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            const string validSource = """
                using AEAssist4.CombatRoutine.Contracts;
                namespace TimelineScripts;
                public sealed class ValidP8Script : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("*");
                        plan.OnPhaseEnter("*").ApplyMutation("burst.on");
                    }
                }
                """;
            const string phaseBoundSource = """
                using AEAssist4.CombatRoutine.Contracts;
                namespace TimelineScripts;
                public sealed class BadPhaseBoundScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("*");
                        plan.OnPhaseEnter("*").HoldBurst(maxDurationMs: 4000, phaseBound: true);
                    }
                }
                """;

            var okCompile = TimelineScriptCompiler.CompileOrLoadFromCache(
                [new TimelineScriptSource("ValidP8Script.cs", "ValidP8Script.cs", validSource)],
                Path.Combine(dir, "c1"),
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(okCompile.Success);
            var okPlan = TimelineScriptPlanExtractor.Extract(okCompile.Compiled!, encounterSchedule: null).Plan!;

            var badCompile = TimelineScriptCompiler.CompileOrLoadFromCache(
                [new TimelineScriptSource("BadPhaseBoundScript.cs", "BadPhaseBoundScript.cs", phaseBoundSource)],
                Path.Combine(dir, "c2"),
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(badCompile.Success);
            var badPlan = TimelineScriptPlanExtractor.Extract(badCompile.Compiled!, encounterSchedule: null).Plan!;

            var owner = PackageSessionKey.Create("timeline");
            var interpreter = new TimelineInterpreter();
            Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(new(owner, null, ["ValidP8Script.cs"], okPlan, okCompile.Compiled), owner));
            // 坏发布（无 phaseGraph 却声明 phaseBound: true）被整次拒绝之后，解释器保留的还是上一份——不留半成品。
            Assert.Equal(TimelineRejectionReason.InvalidValue, interpreter.Publish(new(owner, null, ["BadPhaseBoundScript.cs"], badPlan, badCompile.Compiled), owner));

            WithUnavailableFrame(frame =>
            {
                var active = frame with { Encounter = new EncounterSnapshot { InCombat = true } };
                interpreter.Tick(in active);
                var dispatched = interpreter.DrainDispatched();
                Assert.Single(dispatched.ToArray(), static a => a is SettingMutationAction { MutationKey: "burst.on" });
            });
            okCompile.Compiled!.Dispose();
            badCompile.Compiled!.Dispose();
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }

    private static RotationUi Definition() => new([new("enabled", "enabled", UiControlKind.Toggle, SettingValue.FromBool(true))], [new("songs", "songs", UiControlKind.OrderedUniqueList, SettingValue.FromOrderedUniqueList(["wanderer", "mage", "army"]), [new("wanderer", "wanderer"), new("mage", "mage"), new("army", "army")], Capacity: 3)], [], [new("songs.reverse", "songs", SettingValue.FromOrderedUniqueList(["army", "mage", "wanderer"]))]);
    private static IReadOnlySet<string> EmptySet() => new HashSet<string>();
    // 两条键同时按住的一帧。
    private static HostInputState Both(long now, bool inCombat) => new(true, false, false, inCombat, new HashSet<int> { 65, 66 }, false, false, false, now);
    private static HostInputState Input(int? key, long now) => new(true, false, false, true, key is { } value ? new HashSet<int> { value } : new HashSet<int>(), false, false, false, now);
    private static void WithUnavailableFrame(Action<CombatFrame> callback) => new CombatFramePublisher(new UnavailableSource(), new TargetMemory()).TryPublish(callback);
    private sealed class UnavailableSource : ICombatFrameSnapshotSource { public long MonotonicTimeMs => 1; public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, 1, 1); public PlayerSnapshot? ReadPlayer() => new(1, null, null, default, 0, 1, 1, null, null); public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count) { count = 0; return true; } public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) { count = 0; return true; } public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) { count = 0; return true; } public int CopyEvents(long startExclusiveMs, long endInclusiveMs, Span<CombatEvent> destination, out EventLoss loss) { loss = new(EventLossKind.Unavailable, null); return 0; } }
}
