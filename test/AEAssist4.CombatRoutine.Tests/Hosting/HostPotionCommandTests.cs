using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Simulation;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// 验证宿主共通爆发药命令 <see cref="FrameworkHostCommands.Potion"/>（<c>host.potion</c>）在倒计时预拉、
/// 战斗/停手空转期、时间轴 HoldBurst、手动关闭爆发开关以及道具冷却/未持有场景下的完整执行链路。
/// </summary>
public sealed class HostPotionCommandTests
{
    private const uint TestTerritoryId = 1238;
    private const uint TestDexPotionItemId = 44163;

    [Fact]
    public async Task HostPotion_ExecutesDuringCountdownPrePullViaTimelineScriptWithoutAcrPotionCatalogEntry()
    {
        using var dir = new TemporaryDirectory();
        var timelinesRoot = TimelinePackTestFixture.TimelineRoot(dir.Path);
        WriteCountdownPotionTimeline(timelinesRoot);
        TimelinePackTestFixture.EnsureIndex(dir.Path);
        var (service, world, actionStub, uiSession, hotkeys, timeline, dispatcher) = CreateHarness(
            dir.Path,
            configurePotion: true,
            potionOwned: true,
            potionRecastMs: 0f,
            timelinesRoot: timelinesRoot);
        await using var _ = uiSession;
        using var __ = service;

        // 倒计时 2s 且未进战：通过时间轴 OnCountdown 脚本自动触发 host.potion（PrePull = true）。
        world.SetEncounter(world.Encounter with { InCombat = false, CountdownRemainingMs = 2_500, CombatElapsedMs = null });
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.NotNull(service.ActiveTimelineName);
        Assert.Empty(actionStub.UsedItems);

        world.Advance(500);
        world.SetEncounter(world.Encounter with { InCombat = false, CountdownRemainingMs = 2_000, CombatElapsedMs = null });
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        world.Advance(100);
        world.SetEncounter(world.Encounter with { InCombat = false, CountdownRemainingMs = 1_900, CombatElapsedMs = null });
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        Assert.Single(actionStub.UsedItems);
        Assert.Equal(TestDexPotionItemId, actionStub.UsedItems[0]);
    }

    [Fact]
    public async Task HostPotion_ExecutesDuringCombatDowntimeWithAllowIdleOgcd()
    {
        using var dir = new TemporaryDirectory();
        var (service, world, actionStub, uiSession, hotkeys, timeline, dispatcher) = CreateHarness(
            dir.Path,
            configurePotion: true,
            potionOwned: true,
            potionRecastMs: 0f);
        await using var _ = uiSession;
        using var __ = service;

        // 战中停手空转（GcdRemainingMs == 0，GcdDurationMs == 2500，常规 CanSubmitOgcd 为 false）：
        // 依赖 AllowIdleOgcd = true 仍能直接出手。
        world.SetEncounter(world.Encounter with { InCombat = true, CountdownRemainingMs = null, CombatElapsedMs = 120_000 });
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(service.InvokeNamedCommand(FrameworkHostCommands.Potion, "tl.downtime.potion"));

        world.Advance(100);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 120_100 });
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        Assert.Single(actionStub.UsedItems);
        Assert.Equal(TestDexPotionItemId, actionStub.UsedItems[0]);
    }

    [Fact]
    public async Task HostPotion_AllowedDuringTimelineHoldBurstButBlockedByManualBurstOff()
    {
        using var dir = new TemporaryDirectory();
        var timelinesRoot = TimelinePackTestFixture.TimelineRoot(dir.Path);
        WriteHoldBurstAndPotionTimeline(timelinesRoot);
        TimelinePackTestFixture.EnsureIndex(dir.Path);

        var (service, world, actionStub, uiSession, hotkeys, timeline, dispatcher) = CreateHarness(
            dir.Path,
            configurePotion: true,
            potionOwned: true,
            potionRecastMs: 0f,
            timelinesRoot: timelinesRoot);
        await using var _ = uiSession;
        using var __ = service;

        // 1) 时间轴启用 HoldBurst 时，用户爆发总开关开启：host.potion 必须放行并实际执行。
        world.SetEncounter(world.Encounter with { InCombat = true, CountdownRemainingMs = null, CombatElapsedMs = 0 });
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.NotNull(service.ActiveTimelineName);

        world.Advance(100);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 100 });
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(service.Snapshot.LastFrame.BurstDisabled);

        world.Advance(350);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 450 });
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        world.Advance(100);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 550 });
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        Assert.Single(actionStub.UsedItems);
        Assert.Equal(TestDexPotionItemId, actionStub.UsedItems[0]);

        // 2) 手动关闭用户爆发总开关（IsBurstEnabled = false）：显式 host.potion 必须被彻底拦截。
        actionStub.UsedItems.Clear();
        service.IsBurstEnabled = false;
        world.Advance(100);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 700 });
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        Assert.False(service.InvokeNamedCommand(FrameworkHostCommands.Potion));
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Empty(actionStub.UsedItems);
    }

    [Fact]
    public async Task HostPotion_RejectsWhenOnCooldownNotOwnedOrUnconfigured()
    {
        using var dir = new TemporaryDirectory();

        // 1) 冷却中：拒绝。
        var (cdService, cdWorld, cdStub, cdUi, cdHotkeys, cdTimeline, cdDispatcher) = CreateHarness(
            dir.Path,
            configurePotion: true,
            potionOwned: true,
            potionRecastMs: 45_000f);
        await using (cdUi)
        using (cdService)
        {
            cdWorld.SetEncounter(cdWorld.Encounter with { InCombat = true, CombatElapsedMs = 1_000 });
            cdService.ProcessFrame(cdHotkeys, cdTimeline, cdDispatcher);
            Assert.False(cdService.InvokeNamedCommand(FrameworkHostCommands.Potion));
            cdWorld.Advance(100);
            cdService.ProcessFrame(cdHotkeys, cdTimeline, cdDispatcher);
            Assert.Empty(cdStub.UsedItems);
        }

        // 2) 背包未持有：拒绝。
        var (unownedService, unownedWorld, unownedStub, unownedUi, unownedHotkeys, unownedTimeline, unownedDispatcher) = CreateHarness(
            dir.Path,
            configurePotion: true,
            potionOwned: false,
            potionRecastMs: 0f);
        await using (unownedUi)
        using (unownedService)
        {
            unownedWorld.SetEncounter(unownedWorld.Encounter with { InCombat = true, CombatElapsedMs = 1_000 });
            unownedService.ProcessFrame(unownedHotkeys, unownedTimeline, unownedDispatcher);
            Assert.False(unownedService.InvokeNamedCommand(FrameworkHostCommands.Potion));
            unownedWorld.Advance(100);
            unownedService.ProcessFrame(unownedHotkeys, unownedTimeline, unownedDispatcher);
            Assert.Empty(unownedStub.UsedItems);
        }

        // 3) 未配置爆发药：拒绝。
        var (unconfiguredService, unconfiguredWorld, unconfiguredStub, unconfiguredUi, unconfiguredHotkeys, unconfiguredTimeline, unconfiguredDispatcher) = CreateHarness(
            dir.Path,
            configurePotion: false,
            potionOwned: true,
            potionRecastMs: 0f);
        await using (unconfiguredUi)
        using (unconfiguredService)
        {
            unconfiguredWorld.SetEncounter(unconfiguredWorld.Encounter with { InCombat = true, CombatElapsedMs = 1_000 });
            unconfiguredService.ProcessFrame(unconfiguredHotkeys, unconfiguredTimeline, unconfiguredDispatcher);
            Assert.False(unconfiguredService.InvokeNamedCommand(FrameworkHostCommands.Potion));
            unconfiguredWorld.Advance(100);
            unconfiguredService.ProcessFrame(unconfiguredHotkeys, unconfiguredTimeline, unconfiguredDispatcher);
            Assert.Empty(unconfiguredStub.UsedItems);
        }
    }

    private static (
        CombatRoutineService Service,
        SimulatedCombatWorld World,
        PotionActionStub ActionStub,
        IRotationUiSession UiSession,
        CombatRoutineHotkeys Hotkeys,
        TimelineInterpreter Timeline,
        IBindingDispatcher Dispatcher) CreateHarness(
        string rootDir,
        bool configurePotion,
        bool potionOwned,
        float potionRecastMs,
        string? timelinesRoot = null)
    {
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings
            {
                IsEnabled = true,
                BurstEnabled = true,
                AoeEnabled = true,
            }
        };
        if (configurePotion)
            config.CombatRoutine.PotionChoices[PotionStat.Dexterity] = TestDexPotionItemId;

        var world = new SimulatedCombatWorld();
        world.SetHeader(TestTerritoryId, 1);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Machinist, Role = JobRole.RangedDps, Level = 100 });
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with
        {
            TerritoryId = TestTerritoryId,
            InCombat = false,
            CountdownRemainingMs = null,
            CombatElapsedMs = null,
            IsPvp = false,
            DutyState = DutyState.InProgress,
        });

        var actionStub = new PotionActionStub(TestDexPotionItemId, potionOwned, potionRecastMs);
        var auras = CombatRoutineServiceStubs.Aura();
        var timelineSnapshot = new CombatTimelineService();
        var service = new CombatRoutineService(
            actionStub,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            timelineSnapshot,
            new WorldProbe(config, actionStub, auras),
            pathLayout: TimelinePackTestFixture.CreateLayout(rootDir));

        // 构造零 ActionCatalog 条目的纯最小 ACR，证明不依赖任何职业自定义药水目录或命令。
        var identity = new RotationIdentity(new("host-potion-pkg"), new("mch"));
        var rotationHost = new EmptyCatalogRotationHost(JobId.Machinist);
        var uiService = new RotationUiService();
        var uiSession = uiService.CreateSession(
            identity,
            rotationHost.SessionKey,
            Path.Combine(rootDir, "settings", "mch"),
            new RotationUi([], [], []),
            new HashSet<string>(StringComparer.Ordinal));
        uiService.SetCurrent(uiSession);
        var loaded = new LoadedRotation("host-potion-pkg", "host-potion-pkg.dll", rotationHost, uiSession, identity, rotationHost.SessionKey);
        ((ICombatRoutineHost)service).SetCurrentRotation(loaded);

        var dispatcher = new BindingDispatcher(service, uiService);
        var hotkeys = new CombatRoutineHotkeys(
            new RotationUiService(),
            dispatcher,
            DispatchProxyStub.Create<ICombatHotkeyInput>((method, _) => DispatchProxyStub.Default(method.ReturnType)),
            new HotkeyCapture());
        var timeline = new TimelineInterpreter();
        return (service, world, actionStub, uiSession, hotkeys, timeline, dispatcher);
    }

    private static void WriteCountdownPotionTimeline(string timelinesRoot)
    {
        const string encounterJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "countdown-potion",
              "schedule": {
                "lengthMs": 120000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "name": "P1" }
                  ]
                }
              }
            }
            """;
        var encounterDir = Path.Combine(timelinesRoot, "encounters", "default");
        Directory.CreateDirectory(encounterDir);
        var encPath = Path.Combine(encounterDir, "countdown-potion.encounter.json");
        File.WriteAllText(encPath, encounterJson);
        using var encDoc = JsonDocument.Parse(encounterJson);
        var hash = TimelineScheduleHash.Of(
            TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encPath));

        var jobDir = Path.Combine(timelinesRoot, "jobs", TestTerritoryId.ToString(), "mch");
        var scriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(scriptsDir);
        File.WriteAllText(Path.Combine(scriptsDir, "CountdownPotion.cs"), """
            using AEAssist4.CombatRoutine.Contracts;
            namespace HostPotionCountdownScripts;
            public sealed class CountdownPotionScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnCountdown(2_000, windowMs: 500).UseCommand("host.potion");
                }
            }
            """);
        File.WriteAllText(Path.Combine(jobDir, "countdown-potion.job.json"), $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "mch",
              "encounterId": "countdown-potion",
              "encounterHash": "{{hash}}",
              "scripts": [ "scripts/CountdownPotion.cs" ]
            }
            """);
    }

    private static void WriteHoldBurstAndPotionTimeline(string timelinesRoot)
    {
        const string encounterJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "hold-potion",
              "schedule": {
                "lengthMs": 120000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "name": "P1" }
                  ]
                }
              }
            }
            """;
        var encounterDir = Path.Combine(timelinesRoot, "encounters", "default");
        Directory.CreateDirectory(encounterDir);
        var encPath = Path.Combine(encounterDir, "hold-potion.encounter.json");
        File.WriteAllText(encPath, encounterJson);
        using var encDoc = JsonDocument.Parse(encounterJson);
        var hash = TimelineScheduleHash.Of(
            TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encPath));

        var jobDir = Path.Combine(timelinesRoot, "jobs", TestTerritoryId.ToString(), "mch");
        var scriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(scriptsDir);
        File.WriteAllText(Path.Combine(scriptsDir, "HoldAndPotion.cs"), """
            using AEAssist4.CombatRoutine.Contracts;
            namespace HostPotionScripts;
            public sealed class HoldAndPotionScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.AtPhaseTime("p1", 50, windowMs: 300).HoldBurst(10_000);
                    plan.AtPhaseTime("p1", 400, windowMs: 400).UseCommand("host.potion");
                }
            }
            """);
        File.WriteAllText(Path.Combine(jobDir, "hold-potion.job.json"), $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "mch",
              "encounterId": "hold-potion",
              "encounterHash": "{{hash}}",
              "scripts": [ "scripts/HoldAndPotion.cs" ]
            }
            """);
    }

    private sealed class EmptyCatalogRotationHost(JobId job) : IRotationCallbackHost
    {
        public string Name => "host-potion-empty";
        public string Author => "test";
        public IReadOnlyList<JobId> SupportedJobs => [job];
        public PackageSessionKey SessionKey { get; } = PackageSessionKey.Create("host-potion-empty");
        public IReadOnlyDictionary<string, SettingValue>? SettingsValues { get; set; }
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public void Dispose() { }
    }

    private sealed class PotionActionStub(uint expectedItemId, bool owned, float recastMs) : IMemApiAction
    {
        public List<uint> UsedItems { get; } = [];
        public float AnimationLock => 0f;
        public uint? SkillSpeed => 420;
        public uint? SpellSpeed => 420;
        public uint? CriticalHit => 2000;
        public uint? DirectHit => 1500;
        public uint? Determination => 1500;
        public bool IsUnlocked(uint spellId) => true;
        public bool IsReady(uint spellId) => true;
        public bool AreUseConditionsMet(uint spellId, bool targetSelf = false) => true;
        public bool IsLevelEnough(uint spellId) => true;
        public bool IsActionOffCooldown(uint spellId) => true;
        public bool IsResourceSufficient(uint spellId) => true;
        public float GetGCDDurationMs() => 2500f;
        public float GetRemainingGCDMs() => 0f;
        public float GetCooldownMs(uint spellId) => 0f;
        public float GetNextChargeMs(uint spellId) => 0f;
        public TimeSpan GetRecastTime(uint spellId) => TimeSpan.FromSeconds(60);
        public uint CurrentCharges(uint spellId) => 1;
        public int MaxCharges(uint spellId) => 1;
        public uint CheckActionChange(uint spellId) => spellId;
        public ActionRangeCheck CheckActionRange(uint spellId, ResolvedActionTarget frozenTarget) => ActionRangeCheck.Ok;
        public float GetActionRange(uint spellId) => 25f;
        public ushort? RecastGroup(uint spellId) => 57;
        public uint CurrentCastingActionId() => 0;
        public long GetCastTimeMs(uint spellId) => 0;
        public ItemStateRead ReadItemState(uint itemId)
            => itemId == expectedItemId
                ? new(owned, recastMs > 0f, 270_000f, MathF.Max(0f, 270_000f - recastMs))
                : new(false, false, 0f, 0f);
        public ActionSequenceRead ReadActionSequence() => new(true, false, 0, 0);
        public ActionUseResult TryUseAction(uint actionId, NativeActionKind actionKind, ResolvedActionTarget target)
        {
            if (actionKind is NativeActionKind.Item or NativeActionKind.Potion)
                UsedItems.Add(actionId);
            return new(true, ActionUseFailureKind.None, null);
        }
    }
}
