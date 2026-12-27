using System.Numerics;
using System.Runtime.Loader;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>B15b 实验事实收集器：记录 ACR 写入的命名事实（策略名/触发次数/每跳或每段收益）。</summary>
internal sealed class ExperimentFactSink : INamedValueSink
{
    private readonly Dictionary<string, SettingValue> _values = new(StringComparer.Ordinal);

    public void SetFact(string name, SettingValue value) => _values[name] = value;

    public bool TryGet(string name, out SettingValue value) => _values.TryGetValue(name, out value);

    public long Int64(string name) => TryGet(name, out var value) && value.Kind == SettingValueKind.Int64 ? value.Integer : 0L;

    public string Text(string name) => TryGet(name, out var value) && value.Kind == SettingValueKind.Text ? value.Text ?? string.Empty : string.Empty;
}

/// <summary>B15b 实验公共工具：设置字典、帧构造与真实包加载（加载 Output 下已构建 DLL，与既有测试同口径）。</summary>
internal static class ExperimentSupport
{
    public const ulong Enemy = 10;
    public const ulong Ally = 2;
    public const long SampledAtMs = 5_000;

    public const uint MeditateId = 7497;
    public const uint MeditateStatus = 1231;
    public const uint KaeshiSetsugekkaId = 16486;
    public const uint TendoKaeshiSetsugekkaId = 36968;
    public const uint YatenId = 7493;
    public const uint GyotenId = 7492;
    public const uint LeyLinesId = 3573;
    public const uint LeyLinesStatus = 737;

    public static IReadOnlyDictionary<string, SettingValue> Settings(params (string Key, bool Value)[] values)
    {
        var dict = new Dictionary<string, SettingValue>(StringComparer.Ordinal);
        foreach (var (key, value) in values)
            dict[key] = SettingValue.FromBool(value);
        return dict;
    }

    public static FrozenRotation Freeze(string folder, string assemblyName)
    {
        var packageDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
        var assemblyPath = Path.Combine(packageDir, assemblyName);
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    public static EntitySnapshot Hostile(ulong id, Vector3 position, bool targetable = true, bool isBoss = true)
        => new(
            id, (uint)id, CombatEntityCategory.Hostile, position, 0.5f, 0f,
            false, false, null, null, targetable, true, false, true,
            100_000, 100_000, 0, 0, null, IsDummy: false)
        {
            IsBoss = isBoss,
            IsPlayerCharacter = false,
        };
}

/// <summary>B15b 武士实验夹具：真实 SamuraiAI 包冻结、SAM 帧构造、真实宿主旋转运行。</summary>
internal static class SamExperiment
{
    private const string RotationKey = "AEAssist.ACR.SamuraiAI::ai.sam";

    public static FrozenRotation Freeze() => ExperimentSupport.Freeze("SamuraiAI", "SamuraiAI.dll");

    public static void Reset(FrozenRotation frozen) => frozen.Enter?.Invoke(new LifecycleContext(1, default));

    public static CombatFrame Frame(
        ActionCatalog catalog,
        SamuraiGauge gauge,
        float edgeDistance = 2.5f,
        bool moving = false,
        byte level = 100,
        StatusSnapshot[]? statuses = null,
        WorldHints worldHints = default,
        long gcdRemainingMs = 0,
        int remainingWeaveCapacity = 2,
        EntitySnapshot[]? extraEntities = null,
        ulong? currentTarget = ExperimentSupport.Enemy,
        ExecutionHistory? executionHistory = null,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null,
        bool canSubmitGcd = true,
        bool canSubmitOgcd = true,
        bool canSubmitIdleOgcd = false,
        long nowMs = ExperimentSupport.SampledAtMs,
        Vector3? playerPosition = null,
        int gcdCycle = 1,
        MovementPlanIntent movementPlan = default,
        EntitySnapshot[]? entities = null,
        ulong runtimeSessionId = 0)
    {
        var harness = new HeadlessCombatHarness { NowMs = nowMs };
        harness.Player = new PlayerSnapshot(
            1, JobId.Samurai, level, playerPosition ?? Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: moving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: currentTarget)
        {
            HitboxRadiusYalms = 0.5f,
        };
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, 1, JobId.Samurai, level, 100_000, 100_000, 10_000, 10_000, false));
        harness.Gauge = new JobGaugePayload(JobGaugeKind.Samurai, 1, null) { Samurai = gauge };
        harness.Encounter = new EncounterSnapshot(
            InCombat: true,
            CombatElapsedMs: nowMs,
            CountdownRemainingMs: null,
            TerritoryId: 1,
            ContentId: 1,
            DutyState: DutyState.InProgress,
            WeatherId: 1,
            IsPvp: false,
            IsHighEndDuty: true,
            IsLevelSynced: level < 100,
            SyncedLevel: level < 100 ? level : null)
        {
            IsDungeon = false,
            InBossBattle = true,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(currentTarget is > 0 ? currentTarget : null);
        harness.Entities.Clear();
        if (entities is not null)
        {
            harness.Entities.AddRange(entities);
        }
        else
        {
            harness.Entities.Add(ExperimentSupport.Hostile(ExperimentSupport.Enemy, new Vector3(edgeDistance + 1.0f, 0f, 0f)));
            if (extraEntities is not null)
                harness.Entities.AddRange(extraEntities);
        }

        harness.Statuses.Clear();
        if (statuses is not null)
            harness.Statuses.AddRange(statuses);
        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        if (actionOverride is not null)
        {
            var overridden = captured.ActionStates.ToArray();
            for (var i = 0; i < overridden.Length; i++)
                overridden[i] = actionOverride(overridden[i]);
            captured = captured with { ActionStates = overridden };
        }

        return captured with
        {
            WorldHints = movementPlan.IsAvailable ? worldHints with { MovementPlan = movementPlan } : worldHints,
            ExecutionHistory = executionHistory ?? captured.ExecutionHistory,
            AutoTrueNorthEnabled = true,
            Header = captured.Header with { RuntimeSessionId = runtimeSessionId },
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: gcdCycle,
                GcdDurationMs: 2_500,
                GcdRemainingMs: gcdRemainingMs,
                GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0,
                EstimatedLatencyMs: 50,
                SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600,
                WeavesThatFit: 2,
                AllowedWeaves: 2,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: 0,
                RemainingWeaveCapacity: remainingWeaveCapacity,
                CanSubmitGcd: canSubmitGcd,
                OgcdQueueOpen: canSubmitOgcd || canSubmitIdleOgcd,
                CanSubmitOgcd: canSubmitOgcd,
                SecondHalfOpen: false,
                ClosedForCycle: false,
                PrePullOpenMs: null),
        };
    }

    public static Func<ActionStateSnapshot, ActionStateSnapshot> OnlyOgcd(params string[] enabledKeys)
        => state => state.ActionKey.Value is { Length: > 0 } key
            && key is not "potion"
            && key != "hakaze" && key != "jinpu" && key != "shifu" && key != "yukikaze"
            && key != "gekko" && key != "kasha" && key != "enpi" && key != "fuga" && key != "fuko"
            && key != "mangetsu" && key != "oka" && key != "higanbana" && key != "tenka-goken"
            && key != "midare-setsugekka" && key != "tendo-goken" && key != "tendo-setsugekka"
            && key != "kaeshi-goken" && key != "kaeshi-setsugekka" && key != "tendo-kaeshi-goken"
            && key != "tendo-kaeshi-setsugekka" && key != "ogi-namikiri" && key != "kaeshi-namikiri"
            && !enabledKeys.Contains(key)
            ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
            : state;

    public static ExecutionHistory History(params ExecutionHistoryEntry[] entries) => new(entries);

    public static ExecutionHistoryEntry Entry(
        string key,
        uint actualId,
        ExecutionHistoryState state,
        ExecutionEvidenceKind evidence,
        long occurredAtMs = 4_900,
        int seq = 1,
        int attempt = 1,
        ulong targetObjectId = ExperimentSupport.Enemy)
        => new(
            Sequence: seq,
            AttemptId: new AttemptId(1, attempt),
            RequestId: null,
            ActionKey: new ActionCatalogKey(key),
            ActualId: actualId,
            ActorObjectId: 1,
            TargetObjectId: targetObjectId,
            TargetLocationYalms: null,
            OccurredAtMs: occurredAtMs,
            State: state,
            Evidence: evidence);

    public static ExecutionHistoryEntry MeditateSubmitted(long atMs, int attempt = 1) =>
        Entry("meditate", ExperimentSupport.MeditateId, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted,
            occurredAtMs: atMs, attempt: attempt, targetObjectId: 1);

    public static LifecycleContext Lifecycle(IReadOnlyDictionary<string, SettingValue>? settings, out ExperimentFactSink sink)
    {
        sink = new ExperimentFactSink();
        return new LifecycleContext(1, default, settings, sink);
    }

    public static SimulatedCombatWorld World(float edgeDistance = 2.5f, bool enemyTargetable = true)
    {
        var pack = JobCatalog.For(JobId.Samurai)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Samurai, Level = 100, Role = JobRole.MeleeDps, CurrentHp = 100_000 });
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, DutyState = DutyState.InProgress, IsHighEndDuty = true });
        world.DeclareRange(pack.World.ActionsForLevel(100));
        world.DeclareDamageModifiers(pack.World.DamageModifiers.ToArray());
        world.SetGauge(pack.World.CreateGaugeModel().GetPayload());
        world.SetCurrentTarget(ExperimentSupport.Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, ExperimentSupport.Enemy, CombatEntityCategory.Hostile);
        world.SetEntities(Entities(world, edgeDistance, enemyTargetable));
        return world;
    }

    public static SimEntity[] Entities(SimulatedCombatWorld world, float edgeDistance, bool enemyTargetable)
        =>
        [
            new SimEntity(new EntitySnapshot(
                world.Player.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0f,
                false, false, null, null, true, false, false, true,
                100_000, 100_000, 10_000, 10_000, null)
            {
                IsPlayerCharacter = true,
                Role = JobRole.MeleeDps,
            }, "Player"),
            new SimEntity(new EntitySnapshot(
                ExperimentSupport.Enemy, (uint)ExperimentSupport.Enemy, CombatEntityCategory.Hostile,
                new Vector3(edgeDistance + 1.0f, 0f, 0f), 0.5f, 0f,
                false, false, null, null, enemyTargetable, true, false, true,
                100_000, 100_000, 0, 0, null, IsDummy: false)
            {
                IsBoss = true,
            }, "Actor 10"),
        ];

    public static void RunInRotation(
        SimulatedCombatWorld world,
        Action<MockDalamudHost, ICombatRoutineService> run,
        Action<LoadedRotation>? configure = null,
        TimelineSchedule? schedule = null)
    {
        using var directory = new TemporaryDirectory();
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
            for (var i = overrides.Count - 1; i >= 0; i--)
            {
                if (overrides[i].ServiceType == typeof(ICombatTimeline))
                    overrides.RemoveAt(i);
            }
            overrides.AddSingleton<ICombatTimeline>(new StaticTimeline(schedule));
        });
        try
        {
            var manager = App.Resolve<RotationManager>();
            SamuraiCombatRunTests.InstallBuiltSamuraiPackage(manager.AcrRootDirectory);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));
            var loaded = Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation);
            configure?.Invoke(loaded);
            App.Resolve<Configuration>().TargetSelector.Enabled = false;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            host.MockFramework.TriggerFrame();
            combat.IsEnabled = true;
            run(host, combat);
        }
        finally
        {
            core.Dispose();
        }
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, Control: false, Shift: false, Alt: false);
    }

    private sealed class StaticTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }
}

/// <summary>B15b 黑魔实验夹具：真实 BlackMageAI 包冻结与 BLM 帧构造（含团辅队友/站位/机动提示）。</summary>
internal static class BlmExperiment
{
    public static FrozenRotation Freeze() => ExperimentSupport.Freeze("BlackMageAI", "BlackMageAI.dll");

    public static void Reset(FrozenRotation frozen) => frozen.Enter?.Invoke(new LifecycleContext(1, default));

    public static CombatFrame Frame(
        BlackMageGauge gauge,
        uint mp = 8_000,
        long nowMs = ExperimentSupport.SampledAtMs,
        StatusSnapshot[]? statuses = null,
        WorldHints worldHints = default,
        Vector3? playerPosition = null,
        bool withPartyBuffer = true,
        bool moving = false,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null,
        bool canSubmitGcd = false,
        bool canSubmitOgcd = true)
    {
        var harness = new HeadlessCombatHarness { NowMs = nowMs };
        harness.Player = new PlayerSnapshot(
            1, JobId.BlackMage, 100, playerPosition ?? Vector3.Zero, 0f, 100_000, 100_000, mp, 10_000,
            IsMoving: moving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: ExperimentSupport.Enemy)
        {
            HitboxRadiusYalms = 0.5f,
        };
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, 1, JobId.BlackMage, 100, 100_000, 100_000, 10_000, 10_000, false));
        if (withPartyBuffer)
            harness.Party.Add(new PartyMemberSnapshot((byte)2, ExperimentSupport.Ally, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false));
        harness.Gauge = new JobGaugePayload(JobGaugeKind.BlackMage, 1, null) { BlackMage = gauge };
        harness.Encounter = new EncounterSnapshot(true, nowMs, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        harness.CurrentTarget = new CurrentTargetSnapshot(ExperimentSupport.Enemy);
        harness.Entities.Clear();
        harness.Entities.Add(ExperimentSupport.Hostile(ExperimentSupport.Enemy, new Vector3(0, 0, 10)));
        harness.Statuses.Clear();
        if (statuses is not null)
            harness.Statuses.AddRange(statuses);
        harness.ConfigureActions(BlackMageActions.Catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        var profile = captured.ActionStates.ToArray();
        for (var i = 0; i < profile.Length; i++)
        {
            profile[i] = profile[i] with
            {
                CastTimeMs = profile[i].ActionKey.Value is "xenoglossy" or "foul" or "paradox" or "despair" or "scathe" or "umbral-soul"
                    or "high-thunder" or "high-thunder-ii"
                    ? 0
                    : 2_000,
            };
        }

        captured = captured with { ActionStates = profile };
        if (actionOverride is not null)
        {
            var overridden = captured.ActionStates.ToArray();
            for (var i = 0; i < overridden.Length; i++)
                overridden[i] = actionOverride(overridden[i]);
            captured = captured with { ActionStates = overridden };
        }

        return captured with
        {
            WorldHints = worldHints,
            ExecutionHistory = default,
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 2_400,
                GcdRemainingMs: canSubmitGcd ? 0 : 1_200,
                GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0,
                EstimatedLatencyMs: 50,
                SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600,
                WeavesThatFit: canSubmitOgcd ? 2 : 0,
                AllowedWeaves: canSubmitOgcd ? 2 : 0,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: 0,
                RemainingWeaveCapacity: canSubmitOgcd ? 2 : 0,
                CanSubmitGcd: canSubmitGcd,
                OgcdQueueOpen: canSubmitOgcd,
                CanSubmitOgcd: canSubmitOgcd,
                SecondHalfOpen: false,
                ClosedForCycle: false),
        };
    }

    /// <summary>第二锚点可用的机动/空间提示（两处锚点都是 18s 安全停留，已实际位移 2s）。</summary>
    public static CasterMobilityHints AnchorMobility(
        int expectedDwellMs = 18_000,
        int upcomingMoveDeadlineMs = 18_000,
        int stationDisplacedMs = 2_000,
        int timeUntilMandatoryMoveMs = 18_000)
        => new()
        {
            Flags = CasterMobilityFlags.IsAvailable
                | CasterMobilityFlags.HasActiveStationAnchor
                | CasterMobilityFlags.CanStayInStationAnchor
                | CasterMobilityFlags.IsStationAnchorCenterSafe
                | CasterMobilityFlags.IsStationReturnPathSafe,
            ExpectedSafeDwellAtCurrentMs = expectedDwellMs,
            ExpectedSafeDwellAtTargetMs = expectedDwellMs,
            UpcomingMoveDeadlineMs = upcomingMoveDeadlineMs,
            TimeUntilMandatoryMoveMs = timeUntilMandatoryMoveMs,
            StationDisplacedDurationMs = stationDisplacedMs,
        };

    public static ActionStateSnapshot OneChargeLeyLines(ActionStateSnapshot state) =>
        state.ActionKey.Value switch
        {
            "ley-lines" => state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 60_000, IsUsable = true },
            // 让 Amplifier 处于冷却中（下一次自身爆发不在 2.5s 内）：使基线黑魔纹在非爆发/非溢出/非冗余充能时不开启，
            // 从而实验分支可被独立观察；不改变实验本身的任何证明条件。
            "amplifier" => state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000, CooldownDurationMs = 120_000 },
            _ => state,
        };
}

/// <summary>B15b 实验指标产物：按 caseId/variant/seed/opportunityId 记录启用策略、触发次数与观测证据。</summary>
internal static class ExperimentMetrics
{
    public sealed record Record(
        string CaseId,
        string Variant,
        int Seed,
        string OpportunityId,
        string EnabledStrategy,
        long TriggerCount,
        string Evidence);

    public static string ArtifactPath()
    {
        var acrRoot = RepositoryRoots.Find();
        var repoRoot = Path.GetDirectoryName(acrRoot) ?? acrRoot;
        return Path.Combine(repoRoot, "artifacts", "collaboration", "b15b-experiments.json");
    }

    public static void Write(IReadOnlyList<Record> records)
    {
        var path = ArtifactPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var payload = new
        {
            suite = "B15b",
            generatedAtUtc = DateTime.UtcNow.ToString("O"),
            experimentCount = 4,
            defaultState = "all experiment switches default off",
            acceptedClosedLoop = new[] { "sam-auto-meditate (simulator ticks/interrupt/first-GCD comparison)" },
            unverifiedRealGame = new[] { "angles", "RTT", "safety margins", "Yaten backdash landing/enhanced-Enpi timing" },
            records,
        };
        File.WriteAllText(path, JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        }));
    }
}
