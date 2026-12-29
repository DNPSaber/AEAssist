using System.Runtime.CompilerServices;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 受控副本感知 C# 脚本（<see cref="ITimelineEncounterScript"/>）编译、缓存、静态分析、
/// 计划提取（<c>TLEN001</c>–<c>TLEN008</c>）与可回收 ALC 卸载回归测试。
/// </summary>
[Trait("suite", "slow")]
public sealed class TimelineEncounterScriptingTests
{
    private const string ValidEncounterScriptSource = """
        using AEAssist4.CombatRoutine.Contracts;

        namespace TestEncounterScripts;

        public sealed class SampleEncounterSensorScript : ITimelineEncounterScript
        {
            public void Configure(ITimelineEncounterPlan plan)
            {
                plan.Phases("p1", "p2");
                plan.DeclareVariable("arena_pattern", "unknown", "in", "out", "unknown");
                plan.DeclareFlag("saw_opener", false);
                plan.DeclareInt("cast_count", 0);

                plan.OnPhaseEnter("p1").Note("reset pattern").SetVariable("arena_pattern", "unknown");
                plan.OnBossCast("p1", 10001, TimelineCastStage.Start, occurrence: 1).Observe(OnPatternCast);
                plan.OnStatusApplied("p2", 2218, TimelineStatusScope.Boss, minStacks: 1).Observe(OnBossBuff);
                plan.OnCombatEvent("p2", CombatEventKind.MapEffect).Observe(OnMapChange);
                plan.OnPhaseFrame("p2").Observe(OnFrameTick);
            }

            private static void OnPatternCast(in CombatFrame frame, ITimelineEncounterContext context)
            {
                context.SetFlag("saw_opener", true);
                SetPatternHelper(context);
            }

            private static void SetPatternHelper(ITimelineEncounterContext context)
            {
                if (context.GetVariable("arena_pattern") == "unknown")
                    context.SetVariable("arena_pattern", "in");
            }

            private static void OnBossBuff(in CombatFrame frame, ITimelineEncounterContext context)
            {
                context.SetInt("cast_count", context.GetInt("cast_count") + 1);
            }

            private static void OnMapChange(in CombatFrame frame, ITimelineEncounterContext context)
            {
                if (context.GetFlag("saw_opener"))
                    context.SetVariable("arena_pattern", "out");
            }

            private static void OnFrameTick(in CombatFrame frame, ITimelineEncounterContext context)
            {
                _ = frame.Encounter.CombatElapsedMs;
                context.LogInfo("tick");
            }
        }
        """;

    [Fact]
    public void CompilesCachesAndExtractsEncounterScriptWithKindHashIsolation()
    {
        using var temp = new TemporaryDirectory();
        var cacheDir = Path.Combine(temp.Path, ".cache");
        var scriptPath = Path.Combine(temp.Path, "SampleSensor.cs");
        File.WriteAllText(scriptPath, ValidEncounterScriptSource);
        var source = new TimelineScriptSource("scripts/SampleSensor.cs", scriptPath, ValidEncounterScriptSource);

        var jobHashDefault = TimelineScriptCompiler.ComputeSourceHash([source]);
        var jobHashExplicit = TimelineScriptCompiler.ComputeSourceHash([source], TimelineScriptKind.Job);
        var encHash = TimelineScriptCompiler.ComputeSourceHash([source], TimelineScriptKind.Encounter);
        Assert.Equal(jobHashDefault, jobHashExplicit);
        Assert.NotEqual(jobHashDefault, encHash);

        var cold = TimelineScriptCompiler.CompileOrLoadFromCache(
            [source],
            cacheDir,
            TimelineScriptKind.Encounter,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(cold.Success, string.Join(" | ", cold.Diagnostics));
        Assert.False(cold.FromCache);
        Assert.NotNull(cold.Compiled);
        Assert.Equal(TimelineScriptKind.Encounter, cold.Compiled!.Kind);
        Assert.Empty(cold.Compiled.Scripts);
        Assert.Single(cold.Compiled.EncounterScripts);

        var metaPath = Path.ChangeExtension(cold.Compiled.CacheDllPath, ".meta.json");
        Assert.True(File.Exists(metaPath));
        var coldMetaJson = File.ReadAllText(metaPath);

        var schedule = CreateTwoPhaseSchedule();
        var coldExtraction = TimelineEncounterPlanExtractor.Extract(cold.Compiled, schedule);
        Assert.True(coldExtraction.Success, string.Join(" | ", coldExtraction.Diagnostics));
        var plan = coldExtraction.Plan!;
        Assert.Equal(["p1", "p2"], plan.DeclaredPhases);

        var variable = Assert.Single(plan.Variables);
        Assert.Equal("arena_pattern", variable.Name);
        Assert.Equal("unknown", variable.DefaultValue);
        Assert.Equal(["unknown", "in", "out"], variable.AllowedValues);
        Assert.Equal("saw_opener", Assert.Single(plan.Flags).Name);
        Assert.Equal("cast_count", Assert.Single(plan.Ints).Name);
        Assert.Equal(5, plan.Sensors.Count);

        var onPattern = plan.Sensors[1];
        Assert.Equal(TimelineEncounterSensorActionKind.Observe, onPattern.ActionKind);
        Assert.NotNull(onPattern.HandlerEffects);
        Assert.Equal(["arena_pattern"], onPattern.HandlerEffects!.VariablesRead ?? []);
        Assert.Equal([new ExtractedVariableWrite("arena_pattern", "in")], onPattern.HandlerEffects.VariablesWritten ?? []);
        Assert.Equal(["saw_opener"], onPattern.HandlerEffects.FlagsWritten);

        cold.Compiled.Dispose();

        // 命中缓存应返回相同静态元数据与变量副作用。
        var warm = TimelineScriptCompiler.CompileOrLoadFromCache(
            [source],
            cacheDir,
            TimelineScriptKind.Encounter,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(warm.Success, string.Join(" | ", warm.Diagnostics));
        Assert.True(warm.FromCache);
        Assert.Equal(TimelineScriptKind.Encounter, warm.Compiled!.Kind);
        Assert.Equal(cold.Compiled.StaticMetadata.Classes.Count, warm.Compiled.StaticMetadata.Classes.Count);
        Assert.Equal(cold.Compiled.StaticMetadata.Handlers.Count, warm.Compiled.StaticMetadata.Handlers.Count);

        var warmExtraction = TimelineEncounterPlanExtractor.Extract(warm.Compiled, schedule);
        Assert.True(warmExtraction.Success, string.Join(" | ", warmExtraction.Diagnostics));
        Assert.Equal(
            [new ExtractedVariableWrite("arena_pattern", "in")],
            warmExtraction.Plan!.Sensors[1].HandlerEffects!.VariablesWritten ?? []);
        warm.Compiled.Dispose();

        // 篡改 .meta.json 应按 Encounter 种类从源码重建完全一致的元数据。
        File.WriteAllText(metaPath, "{ broken");
        var repaired = TimelineScriptCompiler.CompileOrLoadFromCache(
            [source],
            cacheDir,
            TimelineScriptKind.Encounter,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(repaired.Success, string.Join(" | ", repaired.Diagnostics));
        Assert.True(repaired.FromCache);
        Assert.Equal(coldMetaJson, File.ReadAllText(metaPath));
        repaired.Compiled!.Dispose();
    }

    [Fact]
    public void LegacyStaticMetadataJsonWithoutVariableFieldsDeserializesCleanly()
    {
        const string legacyMetaJson = """
            {
              "classes": [
                {
                  "className": "Legacy.JobScript",
                  "phasesSpan": { "relativePath": "Legacy.cs", "startLine": 5, "endLine": 5 },
                  "flagDeclarationSpans": [],
                  "intDeclarationSpans": [],
                  "burstWindowSpans": [],
                  "registrationSpans": []
                }
              ],
              "handlers": [
                {
                  "handlerKey": "Legacy.JobScript::OnEnter",
                  "span": { "relativePath": "Legacy.cs", "startLine": 8, "endLine": 11 },
                  "effects": {
                    "commands": [],
                    "mutations": [],
                    "hotkeys": [],
                    "factsRead": [],
                    "flagsRead": [],
                    "flagsWritten": [],
                    "intsRead": [],
                    "intsWritten": [],
                    "callsHoldBurst": false,
                    "callsReleaseBurst": false
                  }
                }
              ]
            }
            """;

        var parsed = JsonSerializer.Deserialize<TimelineScriptStaticMetadata>(
            legacyMetaJson,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        Assert.NotNull(parsed);
        var cls = Assert.Single(parsed!.Classes);
        Assert.Null(cls.VariableDeclarationSpans);
        var effects = Assert.Single(parsed.Handlers).Effects;
        Assert.Null(effects.VariablesRead);
        Assert.Null(effects.VariablesWritten);
    }

    [Theory]
    [InlineData("using System.IO; public sealed class Bad : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Observe(H); } private static void H(in CombatFrame f, ITimelineEncounterContext c) { _ = File.Exists(\"a\"); } }", "SSEC003")]
    [InlineData("public sealed class Bad : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Observe(H); } private static unsafe void H(in CombatFrame f, ITimelineEncounterContext c) { int x = 0; int* ptr = &x; *ptr = 1; } }", "SSEC001")]
    [InlineData("public sealed class Bad : ITimelineEncounterScript { private async void H() { await System.Threading.Tasks.Task.Yield(); } public void Configure(ITimelineEncounterPlan p) { p.Phases(\"*\"); } }", "SSEC003")]
    public void CompilerRejectsDangerousApisInEncounterScripts(string body, string expectedCode)
    {
        using var temp = new TemporaryDirectory();
        var cacheDir = Path.Combine(temp.Path, ".cache");
        var code = "using AEAssist4.CombatRoutine.Contracts;\n" + body;
        var source = new TimelineScriptSource("BadEnc.cs", Path.Combine(temp.Path, "BadEnc.cs"), code);

        var result = TimelineScriptCompiler.CompileOrLoadFromCache(
            [source],
            cacheDir,
            TimelineScriptKind.Encounter,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(result.Success);
        Assert.Null(result.Compiled);
        Assert.Contains(result.Diagnostics, d => d.Severity == TimelineScriptDiagnosticSeverity.Error && d.Code == expectedCode);
        Assert.False(Directory.Exists(cacheDir) && Directory.EnumerateFiles(cacheDir, "*.dll").Any());
    }

    [Fact]
    public void CompilerAllowsSafeNonSealedEncounterScript()
    {
        using var temp = new TemporaryDirectory();
        var code = "using AEAssist4.CombatRoutine.Contracts;\npublic class GoodNonSealed : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan p) { p.Phases(\"*\"); } }";
        var source = new TimelineScriptSource("GoodEnc.cs", Path.Combine(temp.Path, "GoodEnc.cs"), code);

        var result = TimelineScriptCompiler.CompileOrLoadFromCache(
            [source],
            Path.Combine(temp.Path, ".cache"),
            TimelineScriptKind.Encounter,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Success, string.Join(" | ", result.Diagnostics));
        Assert.NotNull(result.Compiled);
        result.Compiled!.Dispose();
    }

    [Theory]
    [InlineData("internal sealed class NotPublic : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan p) { p.Phases(\"*\"); } }", "TLSC007")]
    [InlineData("public sealed class WrongKind : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); } }", "TLSC008")]
    public void EntryDiscoveryEnforcesPublicClassAndEncounterInterface(string body, string expectedCode)
    {
        using var temp = new TemporaryDirectory();
        var code = "using AEAssist4.CombatRoutine.Contracts;\n" + body;
        var source = new TimelineScriptSource("BadEnc.cs", Path.Combine(temp.Path, "BadEnc.cs"), code);

        var result = TimelineScriptCompiler.CompileOrLoadFromCache(
            [source],
            Path.Combine(temp.Path, ".cache"),
            TimelineScriptKind.Encounter,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(result.Success);
        Assert.Null(result.Compiled);
        Assert.Contains(result.Diagnostics, d => d.Severity == TimelineScriptDiagnosticSeverity.Error && d.Code == expectedCode);
    }

    [Theory]
    [InlineData("public sealed class Bad : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"*\"); plan.DeclareVariable(\"v\", \"a\", \"b\"); if (true) { plan.OnPhaseEnter(\"*\").SetVariable(\"v\", \"b\"); } } }", "TLSC001")]
    [InlineData("public sealed class Bad : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"*\"); plan.DeclareVariable(\"v\", \"a\", \"b\"); for (var i = 0; i < 1; i++) { plan.OnPhaseEnter(\"*\").SetVariable(\"v\", \"b\"); } } }", "TLSC001")]
    [InlineData("public sealed class Bad : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { var v = \"v\"; plan.Phases(\"*\"); plan.DeclareVariable(v, \"a\"); } }", "TLSC001")]
    [InlineData("public sealed class Bad : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"*\"); plan.OnPhaseEnter(\"*\").Note(\"dangling\"); } }", "TLSC002")]
    [InlineData("public sealed class Bad : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"*\"); plan.OnPhaseEnter(\"*\").Observe((in CombatFrame f, ITimelineEncounterContext c) => c.LogInfo(\"x\")); } }", "TLSC003")]
    [InlineData("public sealed class Bad : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"*\"); plan.DeclareVariable(\"v\", \"a\", \"\"); } }", "TLSC004")]
    [InlineData("public sealed class Bad : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"*\"); plan.DeclareVariable(\"v\", \"\", \"a\"); } }", "TLSC004")]
    [InlineData("public sealed class Bad : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"*\"); plan.DeclareVariable(\"v\", \"a\", \"b\"); plan.OnPhaseEnter(\"*\").SetVariable(\"v\", \"\"); } }", "TLSC004")]
    [InlineData("public sealed class Bad : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"*\"); plan.DeclareVariable(\"v\", \"a\", \"b\"); plan.OnPhaseEnter(\"*\").Observe(H); } private static void H(in CombatFrame f, ITimelineEncounterContext c) { var k = \"v\" + \"1\"; _ = c.GetVariable(k); } }", "TLSC004")]
    [InlineData("public sealed class Bad : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"*\"); plan.DeclareVariable(\"v\", \"a\", \"b\"); plan.OnPhaseEnter(\"*\").Observe(H); } private static void H(in CombatFrame f, ITimelineEncounterContext c) { var val = \"a\" + \"b\"; c.SetVariable(\"v\", val); } }", "TLSC004")]
    public void ShapeAnalyzerRejectsBranchesLambdasAndNonConstantStrings(string body, string expectedCode)
    {
        using var temp = new TemporaryDirectory();
        var code = "using AEAssist4.CombatRoutine.Contracts;\n" + body;
        var source = new TimelineScriptSource("BadShapeEnc.cs", Path.Combine(temp.Path, "BadShapeEnc.cs"), code);

        var result = TimelineScriptCompiler.CompileOrLoadFromCache(
            [source],
            Path.Combine(temp.Path, ".cache"),
            TimelineScriptKind.Encounter,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(result.Success);
        Assert.Null(result.Compiled);
        Assert.Contains(result.Diagnostics, d => d.Severity == TimelineScriptDiagnosticSeverity.Error && d.Code == expectedCode);
    }

    [Theory]
    [InlineData("public sealed class S : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { } }", "TLEN002")]
    [InlineData("public sealed class S : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"missing_phase\"); } }", "TLEN004")]
    [InlineData("public sealed class S : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"p1\"); plan.DeclareVariable(\"v\", \"a\", \"b\"); plan.OnPhaseEnter(\"p2\").SetVariable(\"v\", \"b\"); } }", "TLEN005")]
    [InlineData("public sealed class S : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"p1\"); plan.DeclareVariable(\"done_p1\", \"false\", \"true\", \"false\"); } }", "TLEN006")]
    [InlineData("public sealed class S : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"p1\"); plan.DeclareVariable(\"dup\", \"a\", \"b\"); plan.DeclareFlag(\"dup\"); } }", "TLEN006")]
    [InlineData("public sealed class S : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"p1\"); plan.OnPhaseEnter(\"p1\").SetVariable(\"undeclared\", \"x\"); } }", "TLEN007")]
    [InlineData("public sealed class S : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"p1\"); plan.OnPhaseEnter(\"p1\").Observe(H); } private static void H(in CombatFrame f, ITimelineEncounterContext c) { _ = c.GetVariable(\"undeclared\"); } }", "TLEN007")]
    [InlineData("public sealed class S : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"p1\"); plan.DeclareVariable(\"v\", \"a\", \"b\"); plan.OnPhaseEnter(\"p1\").SetVariable(\"v\", \"invalid_val\"); } }", "TLEN008")]
    [InlineData("public sealed class S : ITimelineEncounterScript { public void Configure(ITimelineEncounterPlan plan) { plan.Phases(\"p1\"); plan.DeclareVariable(\"v\", \"a\", \"b\"); plan.OnPhaseEnter(\"p1\").Observe(H); } private static void H(in CombatFrame f, ITimelineEncounterContext c) { c.SetVariable(\"v\", \"invalid_val\"); } }", "TLEN008")]
    public void ExtractorEnforcesEncounterPlanRules(string body, string expectedCode)
    {
        using var temp = new TemporaryDirectory();
        var code = "using AEAssist4.CombatRoutine.Contracts;\n" + body;
        var source = new TimelineScriptSource("PlanRule.cs", Path.Combine(temp.Path, "PlanRule.cs"), code);

        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [source],
            Path.Combine(temp.Path, ".cache"),
            TimelineScriptKind.Encounter,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        using var compiled = compile.Compiled!;

        var extraction = TimelineEncounterPlanExtractor.Extract(compiled, CreateTwoPhaseSchedule());
        Assert.False(extraction.Success);
        Assert.Null(extraction.Plan);
        Assert.Contains(extraction.Diagnostics, d => d.Severity == TimelinePlanDiagnosticSeverity.Error && d.Code == expectedCode);
    }

    [Fact]
    public void ExtractorRejectsStateCapacityOver256()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("using AEAssist4.CombatRoutine.Contracts;");
        sb.AppendLine("public sealed class HugeStateScript : ITimelineEncounterScript");
        sb.AppendLine("{");
        sb.AppendLine("    public void Configure(ITimelineEncounterPlan plan)");
        sb.AppendLine("    {");
        sb.AppendLine("        plan.Phases(\"*\");");
        for (var i = 0; i < 257; i++)
            sb.AppendLine($"        plan.DeclareFlag(\"f_{i}\");");
        sb.AppendLine("    }");
        sb.AppendLine("}");

        using var temp = new TemporaryDirectory();
        var source = new TimelineScriptSource("Huge.cs", Path.Combine(temp.Path, "Huge.cs"), sb.ToString());
        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [source],
            Path.Combine(temp.Path, ".cache"),
            TimelineScriptKind.Encounter,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        using var compiled = compile.Compiled!;

        var extraction = TimelineEncounterPlanExtractor.Extract(compiled);
        Assert.False(extraction.Success);
        Assert.Contains(extraction.Diagnostics, static d => d.Code == "TLEN006" && d.Message.Contains("256", StringComparison.Ordinal));
    }

    [Fact]
    public void CollectibleLoadContextUnloadsCleanlyOnDisposeForEncounterScript()
    {
        using var temp = new TemporaryDirectory();
        var weakRef = CompileExtractAndDisposeInIsolatedFrame(temp.Path);

        for (var i = 0; i < 12 && weakRef.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        Assert.False(weakRef.IsAlive);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CompileExtractAndDisposeInIsolatedFrame(string tempRoot)
    {
        var scriptPath = Path.Combine(tempRoot, "SampleSensor.cs");
        File.WriteAllText(scriptPath, ValidEncounterScriptSource);
        var source = new TimelineScriptSource("SampleSensor.cs", scriptPath, ValidEncounterScriptSource);

        var result = TimelineScriptCompiler.CompileOrLoadFromCache(
            [source],
            Path.Combine(tempRoot, ".cache"),
            TimelineScriptKind.Encounter);
        Assert.True(result.Success, string.Join(" | ", result.Diagnostics));

        using var compiled = result.Compiled!;
        var weakRef = compiled.CreateLoadContextWeakReference();
        Assert.True(weakRef.IsAlive);

        var extraction = TimelineEncounterPlanExtractor.Extract(compiled, CreateTwoPhaseSchedule());
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));
        Assert.Equal(5, extraction.Plan!.Sensors.Count);
        return weakRef;
    }

    private static TimelineSchedule CreateTwoPhaseSchedule()
        => new(
            60_000,
            [],
            [],
            [],
            [],
            [],
            new TimelinePhaseGraph(
                "p1",
                [
                    new TimelinePhase("p1", "Phase 1", null, [], [], [], []),
                    new TimelinePhase("p2", "Phase 2", null, [], [], [], []),
                ]));
}
