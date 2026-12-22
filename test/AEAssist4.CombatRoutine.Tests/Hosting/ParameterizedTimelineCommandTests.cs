using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 参数化时间轴命令执行与校验回归测试：覆盖受控 <see cref="ITimelineJobScript"/> 无参/单参/多参调用、
/// <see cref="TimelineScriptHost"/> 参数校验与限流、以及命名参数经调度链传递至回调。
/// </summary>
public sealed class ParameterizedTimelineCommandTests
{
    private const string ParameterizedScriptSource = """
        using AEAssist4.CombatRoutine.Contracts;

        namespace TestParamScripts;

        public sealed class ParameterizedCommandScript : ITimelineJobScript
        {
            public void Configure(ITimelineJobPlan plan)
            {
                plan.Phases("p1");
                plan.OnPhaseEnter("p1").Run(OnEnter);
                plan.OnPhaseFrame("p1").Run(OnFrame);
            }

            private static void OnEnter(in CombatFrame frame, ITimelineJobContext context)
            {
                context.InvokeCommand("plain");
                context.InvokeCommand("single", "scope", TimelineValue.FromUtf8String("party"));
            }

            private static void OnFrame(in CombatFrame frame, ITimelineJobContext context)
            {
                if (frame.Encounter.CombatElapsedMs == 100)
                {
                    context.InvokeCommand(
                        "multi",
                        ("durationMs", TimelineValue.FromDurationMs(6000)),
                        ("force", TimelineValue.FromBool(true)));
                }
            }
        }
        """;

    [Fact]
    public void CompiledScriptBuffersZeroOneAndMultiArgumentCommands()
    {
        using var temp = new TemporaryDirectory();
        var scriptPath = Path.Combine(temp.Path, "ParamScript.cs");
        File.WriteAllText(scriptPath, ParameterizedScriptSource);

        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("ParamScript.cs", scriptPath, ParameterizedScriptSource)],
            Path.Combine(temp.Path, ".cache"),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        Assert.NotNull(compile.Compiled);

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "Phase 1", null, [], [], [], [])]));
        var extraction = TimelineScriptPlanExtractor.Extract(compile.Compiled!, schedule);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));
        var plan = extraction.Plan!;

        var specs = new Dictionary<string, CommandSpec>(StringComparer.Ordinal)
        {
            ["plain"] = new CommandSpec("Plain command"),
            ["single"] = new CommandSpec("Single arg command", Parameters:
            [
                new CommandParameterSpec("scope", TimelineValueKind.Utf8String, Required: true, AllowedValues: ["party", "self"])
            ]),
            ["multi"] = new CommandSpec("Multi arg command", Parameters:
            [
                new CommandParameterSpec("durationMs", TimelineValueKind.DurationMs, Required: true),
                new CommandParameterSpec("force", TimelineValueKind.Bool, Required: false),
            ]),
        };

        using var host = new TimelineScriptHost(
            compile.Compiled!,
            plan,
            schedule,
            mutationKeys: new HashSet<string>(StringComparer.Ordinal),
            commandNames: new HashSet<string>(["plain", "single", "multi"], StringComparer.Ordinal),
            hotkeyKeys: new HashSet<string>(StringComparer.Ordinal),
            commandSpecs: specs);

        var interpreter = new TimelineInterpreter();
        var owner = PackageSessionKey.Create("param");
        Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(new TimelinePublication(owner, schedule, ["ParamScript.cs"], plan, compile.Compiled), owner));

        var frame = MakeFrame(1000, 100);
        interpreter.Tick(in frame, null, host);

        Assert.False(host.IsTripped);
        Assert.Equal(["plain", "single", "multi"], host.PendingCommands);
        Assert.Equal(3, host.PendingCommandCalls.Count);

        Assert.Equal("plain", host.PendingCommandCalls[0].CommandName);
        Assert.Null(host.PendingCommandCalls[0].Arguments);

        Assert.Equal("single", host.PendingCommandCalls[1].CommandName);
        Assert.Equal("party", host.PendingCommandCalls[1].Arguments!["scope"].Utf8String);

        Assert.Equal("multi", host.PendingCommandCalls[2].CommandName);
        Assert.Equal(6000L, host.PendingCommandCalls[2].Arguments!["durationMs"].Int64);
        Assert.True(host.PendingCommandCalls[2].Arguments!["force"].Bool);

        host.ClearBufferedOutputs();
        Assert.Empty(host.PendingCommands);
        Assert.Empty(host.PendingCommandCalls);
    }

    [Fact]
    public void InvalidCommandArgumentsAreRejectedWithWarningWithoutTrippingCircuitBreaker()
    {
        var specs = new Dictionary<string, CommandSpec>(StringComparer.Ordinal)
        {
            ["strict"] = new CommandSpec("Strict command", Parameters:
            [
                new CommandParameterSpec("mode", TimelineValueKind.Utf8String, Required: true, AllowedValues: ["fast", "safe"]),
                new CommandParameterSpec("count", TimelineValueKind.Int64, Required: false),
            ]),
        };

        const string invalidScriptSource = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace TestParamScripts;

            public sealed class InvalidCallsScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("*");
                    plan.OnPhaseFrame("*").Run(OnFrame);
                }

                private static void OnFrame(in CombatFrame frame, ITimelineJobContext context)
                {
                    context.InvokeCommand("strict");
                    context.InvokeCommand("strict", "unknown", TimelineValue.FromBool(true));
                    context.InvokeCommand("strict", "mode", TimelineValue.FromInt64(1));
                    context.InvokeCommand("strict", "mode", TimelineValue.FromUtf8String("greedy"));
                    context.InvokeCommand("strict", ("count", TimelineValue.FromInt64(2)));
                    context.InvokeCommand("strict", ("mode", TimelineValue.FromUtf8String("fast")), ("mode", TimelineValue.FromUtf8String("safe")));
                    context.InvokeCommand("strict", ("mode", TimelineValue.FromUtf8String("safe")), ("count", TimelineValue.FromInt64(3)));
                }
            }
            """;

        using var temp = new TemporaryDirectory();
        var scriptPath = Path.Combine(temp.Path, "InvalidCalls.cs");
        File.WriteAllText(scriptPath, invalidScriptSource);

        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("InvalidCalls.cs", scriptPath, invalidScriptSource)],
            Path.Combine(temp.Path, ".cache"),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        using var compiled = compile.Compiled!;

        var extraction = TimelineScriptPlanExtractor.Extract(compiled);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));
        var plan = extraction.Plan!;

        var warnings = new List<string>();
        using var host = new TimelineScriptHost(
            compiled,
            plan,
            schedule: null,
            mutationKeys: new HashSet<string>(StringComparer.Ordinal),
            commandNames: new HashSet<string>(["strict"], StringComparer.Ordinal),
            hotkeyKeys: new HashSet<string>(StringComparer.Ordinal),
            logWarning: msg => warnings.Add(msg),
            commandSpecs: specs);

        var frame = MakeFrame(1000, 100);
        host.BeginFrame(in frame, new TimelinePhaseState("p1", 100, 0));
        host.InvokeActionCallback(plan.Watches[0].ActionCallback!, in frame);
        host.EndFrame();

        Assert.False(host.IsTripped);
        // LogMaxTokens = 5.0：同帧 6 次非法调用应受限流器限制最多输出 5 条告警，且绝不触发熔断。
        Assert.Equal(5, warnings.Count);
        var accepted = Assert.Single(host.PendingCommandCalls);
        Assert.Equal("strict", accepted.CommandName);
        Assert.Equal("safe", accepted.Arguments!["mode"].Utf8String);
    }

    [Fact]
    public void CommandArgumentsPropagateThroughSchedulerAndProxyToNamedCommandContext()
    {
        var sessionKey = PackageSessionKey.Create("param-test");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });

        IReadOnlyDictionary<string, TimelineValue>? capturedArgs = null;
        bool hasDuration = false;
        long capturedDuration = 0;
        bool hasMissing = true;

        NamedCommandCallback handler = (_, ctx) =>
        {
            capturedArgs = ctx.Arguments;
            hasDuration = ctx.TryGetArgument("durationMs", out var dv);
            capturedDuration = dv.Int64;
            hasMissing = ctx.TryGetArgument("absent", out TimelineValue _);
            return NamedCommandResult.Completed;
        };

        var rot = Contracts.Rotation.Create()
            .Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision)
            .Command("suppress", handler, new CommandSpec("Suppress", Parameters:
            [
                new CommandParameterSpec("durationMs", TimelineValueKind.DurationMs, Required: true),
            ]))
            .Freeze();

        var identity = new RotationIdentity(new("pkg"), new("rot"));
        var metadata = new RotationMetadata(identity, "Rot", "Author", [JobId.Bard], 1, 100, "Combat", rot.Resolvers, rot.Plans, rot.Commands, rot.ActionCatalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
            {
                ["suppress"] = registry.Register(sessionKey, PackageCallbackKind.NamedCommand, handler),
            },
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var scheduler = new CombatScheduler();
        var frame = MakeFrame(1000, 100);
        scheduler.InstallPublication(proxy);

        var args = new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
        {
            ["durationMs"] = TimelineValue.FromDurationMs(7500),
        };
        var result = scheduler.InvokeNamedCommand("suppress", frame, proxy, args);
        Assert.Equal(NamedCommandOutcome.Completed, result.Outcome);
        Assert.NotNull(capturedArgs);
        Assert.True(hasDuration);
        Assert.Equal(7500L, capturedDuration);
        Assert.False(hasMissing);

        var plainResult = scheduler.InvokeNamedCommand("suppress", frame, proxy);
        Assert.Equal(NamedCommandOutcome.Completed, plainResult.Outcome);
        Assert.NotNull(capturedArgs);
        Assert.Empty(capturedArgs!);
        Assert.False(hasDuration);
        Assert.False(hasMissing);
    }

    private static CombatFrame MakeFrame(long sampledAtMs, long elapsedMs) =>
        default(CombatFrame) with
        {
            Header = new CombatFrameHeader(sampledAtMs, 1, 1),
            Encounter = new EncounterSnapshot(true, elapsedMs, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100),
            Player = new PlayerSnapshot(1, JobId.Bard, 100, System.Numerics.Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000),
        };
}
