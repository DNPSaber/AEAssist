using System.Numerics;
using System.Text.Json;
using AEAssist.ACR.BardAI;
using AEAssist.ACR.BardAI.Core;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs.Bard;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.Timeline.Validator.Generation.Encounter;
using AEAssist4.Timeline.Validator.Generation.Job;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 诗人时间轴全链路集成测试：验证 <see cref="ICombatTimeline"/> 爆发窗口暂缓与释放、
/// DoT 黑名单跳过黑名单敌对单位、停手期防浪费、宿主防御命令下发，以及受控 C# <c>ITimelineScript</c> 联动。
/// </summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class BardTimelineIntegrationTests
{
    private static readonly ulong PlayerId = SimulatedPlayer.Default.ObjectId;
    private const ulong PrimaryId = 10;
    private const ulong SecondaryId = 11;
    private const string PackageFolder = "BardAI";
    private const string RotationKey = "AEAssist.ACR.BardAI::ai.bard";

    [Fact]
    public void TimelineBurstWindowsHoldUntilAllowedWindowOpensAndSkipBlacklistedDots()
    {
        const uint blacklistedBossDataId = 9001;
        const uint normalAddDataId = 9002;

        // 0..10s 禁止爆发，10s..40s 允许爆发；同时把 9001 写入 DoT 黑名单，9002 正常可上毒。
        var schedule = new TimelineSchedule(
            lengthMs: 120_000,
            segments: [],
            dotBlacklist: [new TimelineDotBlacklistEntry(blacklistedBossDataId, "ImmuneBoss")],
            targets: [],
            burstWindows:
            [
                new TimelineBurstWindow(0, 10_000, TimelineBurstMode.Forbidden),
                new TimelineBurstWindow(10_000, 40_000, TimelineBurstMode.Allowed),
            ]);

        var world = CreateWorld(blacklistedBossDataId, normalAddDataId);
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. BardActions.Catalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        var timelineSource = new MutableTimeline(schedule);
        var control = new BardControl();
        var entry = new BardAiRotationEntry();
        entry.Timeline.Refresh(timelineSource);

        var appliedDotsOnBlacklisted = false;
        var appliedDotsOnNormalAdd = false;
        var burstActionsDuringForbidden = new List<ActionCatalogKey>();
        var burstActionsInAllowedWindow = new List<ActionCatalogKey>();

        for (var elapsed = 0; elapsed < 22_000; elapsed += 250)
        {
            world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = elapsed });
            if (world.TryGetStatus(BardJobStatusIds.Stormbite, (uint)PrimaryId, out _)
                || world.TryGetStatus(BardJobStatusIds.CausticBite, (uint)PrimaryId, out _))
            {
                appliedDotsOnBlacklisted = true;
            }
            if (world.TryGetStatus(BardJobStatusIds.Stormbite, (uint)SecondaryId, out _)
                || world.TryGetStatus(BardJobStatusIds.CausticBite, (uint)SecondaryId, out _))
            {
                appliedDotsOnNormalAdd = true;
            }

            Assert.True(publisher.TryPublish(frame =>
            {
                var openFrame = frame with { ExecutionWindow = OpenWindow() };
                var gcd = entry.ResolveGcd(openFrame, null, control);
                var ogcd = entry.ResolveOgcd(openFrame, null, control);

                if (gcd.Outcome == ResolverOutcome.Execute)
                {
                    if (gcd.Intent.Target.Value == PrimaryId
                        && (gcd.Intent.ActionKey == BardActions.Of(BardAction.Stormbite).Key
                            || gcd.Intent.ActionKey == BardActions.Of(BardAction.CausticBite).Key
                            || gcd.Intent.ActionKey == BardActions.Of(BardAction.IronJaws).Key))
                    {
                        appliedDotsOnBlacklisted = true;
                    }
                    if (gcd.Intent.Target.Value == SecondaryId
                        && (gcd.Intent.ActionKey == BardActions.Of(BardAction.Stormbite).Key
                            || gcd.Intent.ActionKey == BardActions.Of(BardAction.CausticBite).Key))
                    {
                        appliedDotsOnNormalAdd = true;
                    }
                    world.TryUseAction(
                        ResolveActionId(gcd.Intent.ActionKey),
                        AEAssist4.Framework.MemApi.NativeActionKind.Action,
                        AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(
                            gcd.Intent.Target.Kind == ActionTargetKind.ObjectId ? gcd.Intent.Target.Value : PrimaryId));
                }

                if (ogcd.Outcome == ResolverOutcome.Execute)
                {
                    if (IsBurstAction(ogcd.Intent.ActionKey))
                    {
                        if (elapsed < 10_000)
                            burstActionsDuringForbidden.Add(ogcd.Intent.ActionKey);
                        else
                            burstActionsInAllowedWindow.Add(ogcd.Intent.ActionKey);
                    }
                    world.TryUseAction(
                        ResolveActionId(ogcd.Intent.ActionKey),
                        AEAssist4.Framework.MemApi.NativeActionKind.Action,
                        AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(
                            ogcd.Intent.Target.Kind == ActionTargetKind.ObjectId ? ogcd.Intent.Target.Value : PlayerId));
                }
            }));

            world.Advance(250);
        }

        Assert.False(appliedDotsOnBlacklisted);
        Assert.True(appliedDotsOnNormalAdd);
        Assert.Empty(burstActionsDuringForbidden);
        Assert.Contains(BardActions.Of(BardAction.RagingStrikes).Key, burstActionsInAllowedWindow);
        Assert.Contains(BardActions.Of(BardAction.BattleVoice).Key, burstActionsInAllowedWindow);
    }

    [Fact]
    public void TimelineUntargetableDowntimeSkipsLowValueDotRefreshAndRecoversSongAfterward()
    {
        var schedule = new TimelineSchedule(
            lengthMs: 90_000,
            segments: [new TimelineSegment(20_000, 30_000, TimelineWindowFlags.Untargetable)],
            dotBlacklist: [],
            targets: [],
            burstWindows: []);

        var world = CreateWorld(9101, addSecondary: false);
        // 临近 20s 不可选中停手（当前 17.5s），目标 DoT 仅剩 3s：普通优先级也不应浪费 GCD 补毒，而在 17.5s 下放浪神先泄 PP。
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 17_500 });
        world.SetStatuses([
            new StatusSnapshot(PrimaryId, BardJobStatusIds.CausticBite, PlayerId, 3_000, 1),
            new StatusSnapshot(PrimaryId, BardJobStatusIds.Stormbite, PlayerId, 3_000, 1),
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 22_000, 1, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. BardActions.Catalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        var entry = new BardAiRotationEntry();
        entry.Timeline.Refresh(new MutableTimeline(schedule));
        var control = new BardControl();

        Assert.True(publisher.TryPublish(frame =>
        {
            var openFrame = frame with { ExecutionWindow = OpenWindow() };
            var gcd = entry.ResolveGcd(openFrame, null, control);
            var ogcd = entry.ResolveOgcd(openFrame, null, control);
            Assert.Equal(BardActions.Of(BardAction.BurstShot).Key, gcd.Intent.ActionKey);
            Assert.Equal(BardActions.Of(BardAction.PitchPerfect).Key, ogcd.Intent.ActionKey);
        }));

        // 停手期间歌掉光后 Boss 重新可选中：无歌应立刻衔接下一首战歌。
        world.Advance(13_000);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 30_500 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, default(BardGauge)));
        Assert.True(publisher.TryPublish(frame =>
        {
            var openFrame = frame with { ExecutionWindow = OpenWindow() };
            var ogcd = entry.ResolveOgcd(openFrame, null, control);
            Assert.Equal(BardActions.Of(BardAction.MagesBallad).Key, ogcd.Intent.ActionKey);
        }));
    }

    [Fact]
    public void CompiledTimelineScriptControlsBardViaBurstHoldMutationAndDefensiveCommand()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100, Role = JobRole.RangedDps });
        world.SetCurrentTarget(PrimaryId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, PrimaryId, CombatEntityCategory.Hostile);
        world.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(PrimaryId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 3), 0.5f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Boss"),
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, default(BardGauge)));
        world.DeclareRange(BardActionTable.BardDefaults);

        using var directory = new TemporaryDirectory();
        // 预先在隔离临时目录创建 Timelines，确保 RuntimePathLayout 绑定到此临时目录而非测试输出根目录。
        Directory.CreateDirectory(Path.Combine(directory.Path, "Timelines"));
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
        });

        string? encountersDir = null;
        string? jobDir = null;
        string? scriptsDir = null;
        try
        {
            // 构建受控 C# ITimelineJobScript + v4 .encounter/.job.json，验证宿主编译、装载并实时控制 BardAI。
            var timelineRoot = Path.Combine(App.OfficialPackDirectory, "timeline");
            encountersDir = Path.Combine(timelineRoot, "encounters", "default");
            jobDir = Path.Combine(timelineRoot, "jobs", "default", "ai.bard");
            scriptsDir = Path.Combine(jobDir, "scripts");
            Directory.CreateDirectory(encountersDir);
            Directory.CreateDirectory(scriptsDir);

            const string scriptSource = """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class BardTestHook : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnPhaseEnter("p1").ApplyMutation("dots.off");
                        plan.OnPhaseEnter("p1").HoldBurst(maxDurationMs: 15_000, phaseBound: true);
                        plan.AtPhaseTime("p1", 1_500, windowMs: 2_000).UseCommand("mit.party.troubadour");
                    }
                }
                """;

            File.WriteAllText(Path.Combine(scriptsDir, "BardTestHook.cs"), scriptSource);

            var encSchedule = new TimelineSchedule(
                60_000,
                [],
                [],
                [new TimelineTarget("boss", 1, TimelineTargetRole.Focus, 0, null, [], 54321, "Boss")],
                [],
                [],
                new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "Phase 1", null, [], [], [], [])]));
            var encResult = new EncounterGenerationResult("bard-script-e2e", "bard-script-e2e", 1, 1, 1, 1, "7.5", encSchedule, [], []);
            var encJson = MultiLogPhaseAnalyzer.SerializeEncounterJson(encResult);
            File.WriteAllText(Path.Combine(encountersDir, "bard-script-e2e.encounter.json"), encJson);

            var jobDoc = new JobTimelineDocument
            {
                SchemaVersion = 4,
                Kind = "job",
                AcrId = "ai.bard",
                Id = "bard-script-e2e-bard",
                Title = "Bard Script E2E",
                EncounterId = "bard-script-e2e",
                EncounterHash = TimelineScheduleHash.Of(encSchedule),
                Scripts = ["scripts/BardTestHook.cs"],
            };
            File.WriteAllText(
                Path.Combine(jobDir, "bard-script-e2e.job.json"),
                JobTimelineSerializer.Serialize(jobDoc));
            TimelinePackTestFixture.EnsureIndex(directory.Path);

            var config = App.Resolve<Configuration>();
            config.Probe.Enabled = false;
            config.TargetSelector.Enabled = false;

            var manager = App.Resolve<RotationManager>();
            PackageSessionTests.TestPackage.FromAi().InstallInto(manager.AcrRootDirectory, PackageFolder);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));

            var combat = App.Resolve<ICombatRoutineService>();
            combat.SelectTimeline("bard-script-e2e");
            world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
            // 首帧保留 1000ms GCD 余量让脚本 OnFightStart 在出第一发战技前先落盘 dots.off。
            world.PutOnRecast(BardActionIds.BurstShot, 1_500);
            combat.IsEnabled = true;

            var submittedActions = new List<uint>();
            var recorded = 0;
            for (var elapsed = 0; elapsed < 8_000; elapsed += 100)
            {
                world.Advance(100);
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = elapsed + 100 });
                for (var eval = 0; eval < 2; eval++)
                {
                    host.MockFramework.TriggerFrame();
                    if (world.ActionRequests != recorded)
                    {
                        recorded = world.ActionRequests;
                        submittedActions.Add(world.LastSuccessfulActionId);
                    }
                }
            }

            Assert.Equal("bard-script-e2e", combat.ActiveTimelineName);
            // SetBurstHold(true) 阻止猛者；ApplyMutation("dots.off") 阻止风毒；InvokeCommand("mit.party.troubadour") 下发行吟。
            Assert.DoesNotContain(BardActionIds.RagingStrikes, submittedActions);
            Assert.DoesNotContain(BardActionIds.Stormbite, submittedActions);
            Assert.Contains(BardActionIds.Troubadour, submittedActions);
            Assert.Contains(BardActionIds.WanderersMinuet, submittedActions);
        }
        finally
        {
            if (encountersDir is not null)
                TryDeleteFile(Path.Combine(encountersDir, "bard-script-e2e.encounter.json"));
            if (jobDir is not null)
                TryDeleteFile(Path.Combine(jobDir, "bard-script-e2e.job.json"));
            if (scriptsDir is not null)
                TryDeleteFile(Path.Combine(scriptsDir, "BardTestHook.cs"));
            core.Dispose();
        }
    }

    [Fact]
    public void CompiledTimelineScriptUsesParameterizedBardCommandsAndReadsAllFiveLiveFacts()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100, Role = JobRole.RangedDps });
        world.SetCurrentTarget(PrimaryId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, PrimaryId, CombatEntityCategory.Hostile);
        world.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(PrimaryId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 3), 0.5f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Primary"),
            new(new EntitySnapshot(SecondaryId, 2, CombatEntityCategory.Hostile, new Vector3(1, 0, 3), 0.5f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Secondary"),
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 25_000, 1, 90,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        world.DeclareRange(BardActionTable.BardDefaults);

        using var directory = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(directory.Path, "Timelines"));
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
        });

        string? encountersDir = null;
        string? jobDir = null;
        string? scriptsDir = null;
        try
        {
            var timelineRoot = Path.Combine(App.OfficialPackDirectory, "timeline");
            encountersDir = Path.Combine(timelineRoot, "encounters", "default");
            jobDir = Path.Combine(timelineRoot, "jobs", "default", "ai.bard");
            scriptsDir = Path.Combine(jobDir, "scripts");
            Directory.CreateDirectory(encountersDir);
            Directory.CreateDirectory(scriptsDir);

            const string scriptSource = """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class BardParamAndFactsHook : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.DeclareFlag("facts_verified", false);
                        plan.DeclareFlag("cut_issued", false);
                        plan.OnPhaseEnter("p1").Run(ConfigureOverrides);
                        plan.OnPhaseFrame("p1").Run(VerifyFactsAndCutSong);
                    }

                    private static void ConfigureOverrides(in CombatFrame frame, ITimelineJobContext context)
                    {
                        context.InvokeCommand("bard.suppress_burst", "seconds", TimelineValue.FromInt64(15));
                        context.InvokeCommand("bard.suppress_dot", "seconds", TimelineValue.FromInt64(15));
                        context.InvokeCommand("bard.set_dot_mode", "mode", TimelineValue.FromUtf8String("single"));
                        context.InvokeCommand("bard.hold_apex", "hold", TimelineValue.FromBool(true));
                    }

                    private static void VerifyFactsAndCutSong(in CombatFrame frame, ITimelineJobContext context)
                    {
                        if (!context.GetFlag("facts_verified")
                            && context.TryGetFact("bard.active_song", out var songFact)
                            && context.TryGetFact("bard.song_remaining_ms", out var remFact)
                            && context.TryGetFact("bard.soul_voice", out var svFact)
                            && context.TryGetFact("bard.repertoire", out var repFact)
                            && context.TryGetFact("bard.in_burst", out var burstFact)
                            && context.TryGetFact("bard.coda_count", out var codaFact))
                        {
                            if (songFact.Kind == TimelineValueKind.Utf8String
                                && songFact.Utf8String == "wm"
                                && remFact.Int64 > 0
                                && svFact.Int64 == 90
                                && repFact.Int64 == 1
                                && !burstFact.Bool
                                && codaFact.Int64 == 1)
                            {
                                context.SetFlag("facts_verified", true);
                            }
                        }

                        if (!context.GetFlag("cut_issued") && context.CombatElapsedMs >= 400)
                        {
                            context.SetFlag("cut_issued", true);
                            context.InvokeCommand("bard.cut_song", "target", TimelineValue.FromUtf8String("mb"));
                        }
                    }
                }
                """;

            File.WriteAllText(Path.Combine(scriptsDir, "BardParamAndFactsHook.cs"), scriptSource);

            var encSchedule = new TimelineSchedule(
                60_000,
                [],
                [],
                [new TimelineTarget("boss", 1, TimelineTargetRole.Focus, 0, null, [], 54321, "Boss")],
                [],
                [],
                new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "Phase 1", null, [], [], [], [])]));
            var encResult = new EncounterGenerationResult("bard-param-e2e", "bard-param-e2e", 1, 1, 1, 1, "7.5", encSchedule, [], []);
            var encJson = MultiLogPhaseAnalyzer.SerializeEncounterJson(encResult);
            File.WriteAllText(Path.Combine(encountersDir, "bard-param-e2e.encounter.json"), encJson);

            var jobDoc = new JobTimelineDocument
            {
                SchemaVersion = 4,
                Kind = "job",
                AcrId = "ai.bard",
                Id = "bard-param-e2e-bard",
                Title = "Bard Param E2E",
                EncounterId = "bard-param-e2e",
                EncounterHash = TimelineScheduleHash.Of(encSchedule),
                Scripts = ["scripts/BardParamAndFactsHook.cs"],
            };
            File.WriteAllText(
                Path.Combine(jobDir, "bard-param-e2e.job.json"),
                JobTimelineSerializer.Serialize(jobDoc));
            TimelinePackTestFixture.EnsureIndex(directory.Path);

            var config = App.Resolve<Configuration>();
            config.Probe.Enabled = false;
            config.TargetSelector.Enabled = false;

            var manager = App.Resolve<RotationManager>();
            PackageSessionTests.TestPackage.FromAi().InstallInto(manager.AcrRootDirectory, PackageFolder);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));

            var combat = App.Resolve<ICombatRoutineService>();
            combat.SelectTimeline("bard-param-e2e");
            world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
            world.PutOnRecast(BardActionIds.BurstShot, 1_500);
            combat.IsEnabled = true;

            var submittedActions = new List<uint>();
            var recorded = 0;
            for (var elapsed = 0; elapsed < 4_000; elapsed += 100)
            {
                world.Advance(100);
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = elapsed + 100 });
                for (var eval = 0; eval < 2; eval++)
                {
                    host.MockFramework.TriggerFrame();
                    if (world.ActionRequests != recorded)
                    {
                        recorded = world.ActionRequests;
                        submittedActions.Add(world.LastSuccessfulActionId);
                    }
                }
            }

            var interpreter = App.Resolve<TimelineInterpreter>();
            Assert.True(interpreter.Variables.TryGetValue("facts_verified", out var verified) && verified.Bool);
            Assert.DoesNotContain(BardActionIds.RagingStrikes, submittedActions);
            Assert.DoesNotContain(BardActionIds.Stormbite, submittedActions);
            Assert.DoesNotContain(BardActionIds.ApexArrow, submittedActions);
            Assert.Contains(BardActionIds.MagesBallad, submittedActions);

            // 验证 BardAI 导出的 timeline-api 文档覆盖全部新参数化命令与 5 项事实。
            var doc = AEAssist4.Jobs.AcrCapabilityExporter.ApiDocumentFromRotation(
                new PackageId("AEAssist.ACR.BardAI"),
                new RotationInfo(new RotationId(BardAiRotationEntry.RotationId), "AI Bard", "AEAssist4", [JobId.Bard], 100, 100),
                new BardAiRotationEntry().Create());
            var md = doc.ToMarkdown();
            var json = doc.ToJson();
            Assert.Contains("bard.cut_song", md);
            Assert.Contains("bard.suppress_burst", md);
            Assert.Contains("bard.suppress_dot", md);
            Assert.Contains("bard.set_dot_mode", md);
            Assert.Contains("bard.hold_apex", md);
            Assert.Contains("bard.emergency_ceasefire", md);
            Assert.Contains("bard.restore_defaults", md);
            Assert.Contains("bard.potion", md);
            Assert.Contains("bard.active_song", md);
            Assert.Contains("bard.song_remaining_ms", md);
            Assert.Contains("bard.soul_voice", md);
            Assert.Contains("bard.repertoire", md);
            Assert.Contains("bard.in_burst", md);
            Assert.Contains("bard.coda_count", md);
            Assert.Equal(6, doc.Facts.Count);
            Assert.Contains("\"bard.cut_song\"", json);
        }
        finally
        {
            if (encountersDir is not null)
                TryDeleteFile(Path.Combine(encountersDir, "bard-param-e2e.encounter.json"));
            if (jobDir is not null)
                TryDeleteFile(Path.Combine(jobDir, "bard-param-e2e.job.json"));
            if (scriptsDir is not null)
                TryDeleteFile(Path.Combine(scriptsDir, "BardParamAndFactsHook.cs"));
            core.Dispose();
        }
    }

    private static SimulatedCombatWorld CreateWorld(uint primaryDataId, uint secondaryDataId = 2, bool addSecondary = true)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100, Role = JobRole.RangedDps });
        world.SetCurrentTarget(PrimaryId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, PrimaryId, CombatEntityCategory.Hostile);

        var entities = new List<SimEntity>
        {
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(PrimaryId, primaryDataId, CombatEntityCategory.Hostile, new Vector3(0, 0, 3), 0.5f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Primary"),
        };
        if (addSecondary)
        {
            entities.Add(new(new EntitySnapshot(SecondaryId, secondaryDataId, CombatEntityCategory.Hostile, new Vector3(1, 0, 3), 0.5f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Secondary"));
        }

        world.SetEntities(entities.ToArray());
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, default(BardGauge)));
        world.DeclareRange(BardActionTable.BardDefaults);
        return world;
    }

    private static ExecutionWindow OpenWindow() => new(
        GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: 0, GcdQueueOpenMs: 500,
        AnimationLockRemainingMs: 0, EstimatedLatencyMs: 0, SafetyMarginMs: 0,
        WeaveLockBudgetMs: 600, WeavesThatFit: 2, AllowedWeaves: 2,
        ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
        RemainingWeaveCapacity: 2, CanSubmitGcd: true, OgcdQueueOpen: true,
        CanSubmitOgcd: true, SecondHalfOpen: false, ClosedForCycle: false);

    private static bool IsBurstAction(ActionCatalogKey key) =>
        key == BardActions.Of(BardAction.RagingStrikes).Key
        || key == BardActions.Of(BardAction.BattleVoice).Key
        || key == BardActions.Of(BardAction.RadiantFinale).Key
        || key == BardActions.Of(BardAction.Barrage).Key;

    private static uint ResolveActionId(ActionCatalogKey key)
    {
        foreach (var entry in BardActions.Catalog.Entries)
        {
            if (entry.Key == key)
                return entry.CanonicalId;
        }
        return 0;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
        }
    }

    private sealed class MutableTimeline(TimelineSchedule initial) : ICombatTimeline
    {
        public TimelineSchedule? Current { get; set; } = initial;
        public TimelinePhaseState PhaseState => default;
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(IsFocused: true, IsTyping: false, IsPaused: isPaused, InCombat: inCombat,
                PressedKeys: NoKeys, Control: false, Shift: false, Alt: false);
    }
}
