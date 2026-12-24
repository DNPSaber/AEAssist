using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 时间轴 v4 Wave 1 契约与脚本提取回归测试：覆盖 <c>WeatherChanged</c> 触发器解析/校验/哈希兼容、
/// <see cref="FrameworkAoe"/> / <see cref="FrameworkHostCommands"/> 能力暴露、
/// <c>DeclareOption</c> / <c>OnCountdown</c> / <c>OnPullInit</c> / <c>OnStatusRemoved</c> / <c>RetryUntilWindowEnd</c>
/// 静态形状与提取校验，以及 <see cref="TimelineFrameQuery"/> 零分配只读查询助手。
/// </summary>
public sealed class TimelineV4Wave1ContractsTests
{
    [Theory]
    [InlineData("weatherChanged")]
    [InlineData("WeatherChanged")]
    [InlineData("weather-changed")]
    public void WeatherChangedTriggerParsesAllAliasesAndValidates(string kindToken)
    {
        var json = $$"""
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "weather-test",
              "schedule": {
                "lengthMs": 120000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    {
                      "id": "p1",
                      "transitions": [
                        {
                          "targetPhaseId": "p2",
                          "trigger": { "kind": "{{kindToken}}", "weatherId": 105, "occurrence": 2 }
                        }
                      ]
                    },
                    { "id": "p2" }
                  ]
                }
              }
            }
            """;

        TimelineDocumentValidator.Validate(json, "weather.encounter.json");

        using var doc = JsonDocument.Parse(json);
        var schedule = TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), "weather.encounter.json");
        var trigger = Assert.Single(schedule.PhaseGraph!.Phases[0].Transitions).Trigger;

        Assert.Equal(TimelinePhaseTriggerKind.WeatherChanged, trigger.Kind);
        Assert.Equal((byte)105, trigger.WeatherId);
        Assert.Equal(2, trigger.Occurrence);
        Assert.Equal("weather 105x2", trigger.Describe());
    }

    [Theory]
    [InlineData("""{ "kind": "weatherChanged" }""")]
    [InlineData("""{ "kind": "weatherChanged", "weatherId": 0 }""")]
    [InlineData("""{ "kind": "weatherChanged", "weatherId": 256 }""")]
    [InlineData("""{ "kind": "weatherChanged", "weatherId": -1 }""")]
    public void WeatherChangedTriggerRejectsMissingOrOutOfRangeWeatherId(string triggerJson)
    {
        var json = $$"""
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "weather-bad",
              "schedule": {
                "lengthMs": 60000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    {
                      "id": "p1",
                      "transitions": [
                        { "targetPhaseId": "p2", "trigger": {{triggerJson}} }
                      ]
                    },
                    { "id": "p2" }
                  ]
                }
              }
            }
            """;

        Assert.Throws<FormatException>(() => TimelineDocumentValidator.Validate(json, "bad-weather.encounter.json"));
    }

    [Fact]
    public void WeatherChangedHashIsDeterministicAndPreservesNonWeatherScheduleHashes()
    {
        var nonWeather = new TimelineSchedule(
            120_000,
            [],
            [],
            [],
            [],
            [],
            phaseGraph: new TimelinePhaseGraph("p1",
            [
                new("p1", null, null, [], [], [new("p2", TimelinePhaseTrigger.AbilityCast(40100))], []),
                new("p2", null, null, [], [], [], []),
            ]));

        var weatherA = new TimelineSchedule(
            120_000,
            [],
            [],
            [],
            [],
            [],
            phaseGraph: new TimelinePhaseGraph("p1",
            [
                new("p1", null, null, [], [], [new("p2", TimelinePhaseTrigger.WeatherChanged(105))], []),
                new("p2", null, null, [], [], [], []),
            ]));

        var weatherB = new TimelineSchedule(
            120_000,
            [],
            [],
            [],
            [],
            [],
            phaseGraph: new TimelinePhaseGraph("p1",
            [
                new("p1", null, null, [], [], [new("p2", TimelinePhaseTrigger.WeatherChanged(108))], []),
                new("p2", null, null, [], [], [], []),
            ]));

        var weatherOcc2 = new TimelineSchedule(
            120_000,
            [],
            [],
            [],
            [],
            [],
            phaseGraph: new TimelinePhaseGraph("p1",
            [
                new("p1", null, null, [], [], [new("p2", TimelinePhaseTrigger.WeatherChanged(105, occurrence: 2))], []),
                new("p2", null, null, [], [], [], []),
            ]));

        var nonWeatherCopy = new TimelineSchedule(
            120_000,
            [],
            [],
            [],
            [],
            [],
            phaseGraph: new TimelinePhaseGraph("p1",
            [
                new("p1", null, null, [], [], [new("p2", TimelinePhaseTrigger.AbilityCast(40100))], []),
                new("p2", null, null, [], [], [], []),
            ]));

        var nonWeatherHash = TimelineScheduleHash.Of(nonWeather);
        var weatherAHash = TimelineScheduleHash.Of(weatherA);
        var weatherBHash = TimelineScheduleHash.Of(weatherB);
        var weatherOcc2Hash = TimelineScheduleHash.Of(weatherOcc2);

        Assert.Equal(16, nonWeatherHash.Length);
        Assert.Equal(nonWeatherHash, TimelineScheduleHash.Of(nonWeatherCopy));
        Assert.NotEqual(nonWeatherHash, weatherAHash);
        Assert.NotEqual(weatherAHash, weatherBHash);
        Assert.NotEqual(weatherAHash, weatherOcc2Hash);
    }

    [Fact]
    public void FrameworkAoeAndFrameworkHostCommandsAreExposedInManifestAndApiDocument()
    {
        Assert.True(FrameworkAoe.IsMutation("aoe.on"));
        Assert.True(FrameworkAoe.IsMutation("aoe.off"));
        Assert.False(FrameworkAoe.IsMutation("burst.on"));
        Assert.True(FrameworkHostCommands.IsCommand("host.sprint"));
        Assert.True(FrameworkHostCommands.IsCommand("host.potion"));
        Assert.True(FrameworkHostCommands.IsCommand("host.face.away"));
        Assert.NotNull(FrameworkHostCommands.TryGetSpec(FrameworkHostCommands.Sprint));
        Assert.NotNull(FrameworkHostCommands.TryGetSpec(FrameworkHostCommands.Potion));
        Assert.NotNull(FrameworkHostCommands.TryGetSpec(FrameworkHostCommands.FaceAway));

        var info = new RotationInfo(new("ai.demo"), "Demo", "Author", [JobId.Bard], 1, 100);
        var rotation = Rotation.Create()
            .ActionCatalog(ActionCatalog.Empty)
            .Command("demo.cmd", static (_, _) => NamedCommandResult.Completed)
            .Resolver(ResolverLane.Gcd, "gcd", static (_, _) => ResolverResult.NoDecision);

        var manifest = AcrCapabilityManifest.FromRotation(info, rotation);
        Assert.Contains(FrameworkAoe.Enable, manifest.MutationKeys);
        Assert.Contains(FrameworkAoe.Disable, manifest.MutationKeys);
        Assert.Contains(FrameworkHostCommands.Sprint, manifest.CommandNames);
        Assert.Contains(FrameworkHostCommands.Potion, manifest.CommandNames);
        Assert.Contains(FrameworkHostCommands.FaceAway, manifest.CommandNames);

        var apiDoc = AcrTimelineApiDocument.FromRotation(new PackageId("AEAssist.ACR.Demo"), info, rotation);
        Assert.Contains(apiDoc.Mutations, m => m.Key == FrameworkAoe.Enable && m.SettingKey == "framework.aoe");
        Assert.Contains(apiDoc.Mutations, m => m.Key == FrameworkAoe.Disable && m.SettingKey == "framework.aoe");
        Assert.Contains(apiDoc.Commands, c => c.Name == FrameworkHostCommands.Sprint && c.Spec?.Category == "host");
        Assert.Contains(apiDoc.Commands, c => c.Name == FrameworkHostCommands.Potion && c.Spec?.Category == "host");
        Assert.Contains(apiDoc.Commands, c => c.Name == FrameworkHostCommands.FaceAway && c.Spec?.Category == "host");
    }

    [Fact]
    [Trait("suite", "slow")]
    public void ExtractsOptionsCountdownPullInitStatusRemovedAndRetryUntilWindowEnd()
    {
        const string sourceText = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace TestWave1;

            public sealed class Wave1Script : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.DeclareOption("barrage_route", "Barrage Route", "9rf", "9rf", "10rf");
                    plan.DeclareOption("p4_mit", "P4 Mitigation", "Choose P4 mitigation plan", "standard", ["standard", "17y"]);

                    plan.OnPullInit().UseCommand("bard.set_opener");
                    plan.OnCountdown(1000, windowMs: 400).UseCommand("bard.potion").RetryUntilWindowEnd();
                    plan.AtPhaseTime("p1", 5000, windowMs: 2000)
                        .UseCommand("mit.party.troubadour")
                        .RetryUntilWindowEnd()
                        .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
                    plan.OnStatusRemoved(775, TimelineStatusScope.Boss).Run(OnInvulnDropped);
                    plan.OnStatusRemoved("p2", 2452, TimelineStatusScope.Player).UseCommand("host.sprint");
                }

                private static void OnInvulnDropped(in CombatFrame frame, ITimelineJobContext ctx)
                {
                    if (ctx.GetOptionEquals("barrage_route", "10rf"))
                    {
                        ctx.SuspendAutoTarget(phaseBound: true);
                        ctx.SetTargetSelectorPriority(TimelineTargetPriority.HighestCurrentHp, phaseBound: true);
                        ctx.RequestTarget(12345UL, ttlMs: 1500);
                        ctx.Notify("Switch crystal", TimelineNotifyKind.Warning);
                    }
                    _ = ctx.GetOption("p4_mit");
                }
            }
            """;

        var (compile, extract) = CompileAndExtract(sourceText);
        using var compiled = compile.Compiled;
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        Assert.True(extract!.Success, string.Join(" | ", extract.Diagnostics));

        var plan = extract.Plan!;
        Assert.Equal(2, plan.Options.Count);
        Assert.Equal("barrage_route", plan.Options[0].Key);
        Assert.Equal("Barrage Route", plan.Options[0].Label);
        Assert.Equal("9rf", plan.Options[0].DefaultValue);
        Assert.Equal(["9rf", "10rf"], plan.Options[0].AllowedValues);
        Assert.Null(plan.Options[0].Description);
        Assert.Equal("Choose P4 mitigation plan", plan.Options[1].Description);

        Assert.Equal(5, plan.Watches.Count);
        Assert.Equal(TimelineWatchKind.PullInit, plan.Watches[0].Kind);
        Assert.Equal(TimelineWatchKind.Countdown, plan.Watches[1].Kind);
        Assert.Equal(1000L, plan.Watches[1].CountdownRemainingMs);
        Assert.Equal(400L, plan.Watches[1].WindowMs);
        Assert.True(plan.Watches[1].RetryUntilWindowEnd);

        Assert.Equal(TimelineWatchKind.PhaseTime, plan.Watches[2].Kind);
        Assert.True(plan.Watches[2].RetryUntilWindowEnd);
        Assert.Equal("troubadour", plan.Watches[2].ConfirmActionKey);

        Assert.Equal(TimelineWatchKind.StatusRemoved, plan.Watches[3].Kind);
        Assert.Equal(775u, plan.Watches[3].StatusId);
        Assert.Equal(TimelineStatusScope.Boss, plan.Watches[3].StatusScope);
        Assert.Equal(string.Empty, plan.Watches[3].PhaseId);
        Assert.NotNull(plan.Watches[3].HandlerEffects?.OptionsRead);
        Assert.Equal(["barrage_route", "p4_mit"], plan.Watches[3].HandlerEffects!.OptionsRead);

        Assert.Equal(TimelineWatchKind.StatusRemoved, plan.Watches[4].Kind);
        Assert.Equal("p2", plan.Watches[4].PhaseId);
        Assert.Equal(2452u, plan.Watches[4].StatusId);
    }

    [Theory]
    [Trait("suite", "slow")]
    [InlineData("plan.DeclareOption(\"k\", \"Label\", \"bad\", \"a\", \"b\");", "TLPL015")]
    [InlineData("plan.DeclareOption(\"k\", \"Label\", \"a\", \"a\", \"a\");", "TLPL015")]
    [InlineData("plan.DeclareOption(\"k\", \"Label\", \"a\", \"a\"); plan.DeclareOption(\"k\", \"Label2\", \"b\", \"b\");", "TLPL015")]
    [InlineData("plan.OnCountdown(-100, 500).UseCommand(\"cmd\");", "TLPL013")]
    [InlineData("plan.OnCountdown(1000, 0).UseCommand(\"cmd\");", "TLPL013")]
    [InlineData("plan.OnStatusRemoved(0).UseCommand(\"cmd\");", "TLPL013")]
    public void RejectsInvalidOptionsCountdownAndStatusRemovedParameters(string snippet, string expectedCode)
    {
        var sourceText = $$"""
            using AEAssist4.CombatRoutine.Contracts;
            public sealed class BadPlanScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    {{snippet}}
                }
            }
            """;

        var (compile, extract) = CompileAndExtract(sourceText);
        using var compiled = compile.Compiled;
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        Assert.False(extract!.Success);
        Assert.Contains(extract.Diagnostics, d => d.Code == expectedCode);
    }

    [Fact]
    [Trait("suite", "slow")]
    public void RejectsUndeclaredOptionReadInHandlerAndNonConstantOptionKeys()
    {
        const string undeclaredOptionSource = """
            using AEAssist4.CombatRoutine.Contracts;
            public sealed class UndeclaredOptScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnPhaseEnter("p1").Run(OnEnter);
                }

                private static void OnEnter(in CombatFrame frame, ITimelineJobContext ctx)
                {
                    _ = ctx.GetOption("missing_opt");
                }
            }
            """;

        var (compile1, extract1) = CompileAndExtract(undeclaredOptionSource);
        using (compile1.Compiled)
        {
            Assert.True(compile1.Success, string.Join(" | ", compile1.Diagnostics));
            Assert.False(extract1!.Success);
            Assert.Contains(extract1.Diagnostics, d => d.Code == "TLPL016");
        }

        const string nonConstantOptionSource = """
            using AEAssist4.CombatRoutine.Contracts;
            public sealed class NonConstOptScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.DeclareOption("k", "Label", "a", "a");
                    plan.OnPhaseEnter("p1").Run(OnEnter);
                }

                private static void OnEnter(in CombatFrame frame, ITimelineJobContext ctx)
                {
                    var key = "k";
                    _ = ctx.GetOption(key);
                }
            }
            """;

        var (compile2, _) = CompileAndExtract(nonConstantOptionSource);
        using (compile2.Compiled)
        {
            Assert.False(compile2.Success);
            Assert.Contains(compile2.Diagnostics, d => d.Code == "TLSC004");
        }
    }

    [Fact]
    public void TimelineFrameQueryHelpersAreAccurateWithoutIndexAndWithMultipleStatuses()
    {
        var statuses = new StatusSnapshot[]
        {
            new(1UL, 2452u, 99UL, 3200L, 1),
            new(1UL, 2452u, 98UL, 4800L, 1),
            new(20UL, 775u, 20UL, 12500L, 1),
        };
        var entities = new EntitySnapshot[]
        {
            new(10UL, 17827u, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f, null, false, null, null,
                IsTargetable: false, IsHostile: true, IsDead: false, InCombat: true, CurrentHp: 50, MaxHp: 100, null, null, null),
            new(11UL, 17827u, CombatEntityCategory.Hostile, new Vector3(10f, 0f, 0f), 1f, 0f, null, false, null, null,
                IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true, CurrentHp: 755, MaxHp: 1000, null, null, null),
            new(12UL, 17829u, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f, null, false, null, null,
                IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true, CurrentHp: 100, MaxHp: 0, null, null, null),
        };

        var frame = new CombatFrame(
            new CombatFrameHeader(1000, 1, 1),
            new PlayerSnapshot(1UL, JobId.Bard, 100, Vector3.Zero, 0f, 1000, 1000, 10000, 10000),
            new CurrentTargetSnapshot(11UL),
            ReadOnlyMemory<PartyMemberSnapshot>.Empty,
            entities,
            statuses,
            null,
            ReadOnlyMemory<ActionStateSnapshot>.Empty,
            new EncounterSnapshot(true, 1000, null, 1, 1, DutyState.InProgress, 105, false, true, false, null),
            default,
            new CombatEventBatch(984, 1000, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty),
            default,
            default,
            default);

        Assert.Equal(4800L, frame.GetPlayerStatusRemainingMs(2452u));
        Assert.Equal(0L, frame.GetPlayerStatusRemainingMs(9999u));
        Assert.Equal(12500L, frame.GetEntityStatusRemainingMs(20UL, 775u));
        Assert.Equal(0L, frame.GetEntityStatusRemainingMs(0UL, 775u));

        Assert.True(frame.TryFindEnemyByDataId(17827u, out var crystal));
        Assert.Equal(11UL, crystal.ObjectId);
        Assert.False(frame.TryFindEnemyByDataId(99999u, out _));

        Assert.Equal(75.5, frame.GetEnemyHpPercent(11UL));
        Assert.Null(frame.GetEnemyHpPercent(12UL));
        Assert.Null(frame.GetEnemyHpPercent(99999UL));

        // 预热后取多轮最小值验证 TimelineFrameQuery 热路径零堆分配（TST-033 / CUI-011）。
        var minAllocated = long.MaxValue;
        for (var round = 0; round < 8; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            _ = frame.GetPlayerStatusRemainingMs(2452u);
            _ = frame.GetEntityStatusRemainingMs(20UL, 775u);
            _ = frame.TryFindEnemyByDataId(17827u, out _);
            _ = frame.GetEnemyHpPercent(11UL);
            minAllocated = Math.Min(minAllocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0L, minAllocated);
    }

    private static (TimelineScriptCompileResult Compile, TimelineScriptPlanExtractionResult? Extract) CompileAndExtract(string sourceText)
    {
        using var temp = new TemporaryDirectory();
        var cacheDir = Path.Combine(temp.Path, ".cache");
        var scriptPath = Path.Combine(temp.Path, "Wave1.cs");
        File.WriteAllText(scriptPath, sourceText);
        var source = new TimelineScriptSource("Wave1.cs", scriptPath, sourceText);

        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [source],
            cacheDir,
            cancellationToken: TestContext.Current.CancellationToken);

        if (!compile.Success || compile.Compiled is null)
            return (compile, null);

        var schedule = new TimelineSchedule(
            120_000,
            [],
            [],
            [],
            [],
            [],
            phaseGraph: new TimelinePhaseGraph("p1",
            [
                new("p1", null, null, [], [], [new("p2", TimelinePhaseTrigger.Time(60_000))], []),
                new("p2", null, null, [], [], [], []),
            ]));

        var extract = TimelineScriptPlanExtractor.Extract(compile.Compiled, schedule);
        return (compile, extract);
    }
}
