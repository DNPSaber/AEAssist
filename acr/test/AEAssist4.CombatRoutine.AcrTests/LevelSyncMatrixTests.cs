using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 全职业等级同步矩阵：按动作集合变化的等级边界加载生产包，验证等级同步下能持续出手，
/// 且不会提交当前等级未解锁的动作。单目标覆盖所有动作括号；三目标用于代表性等级。
/// </summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class LevelSyncMatrixTests
{
    private const ulong EnemyId = 10;
    private const ulong AllyId = 2;
    private const int RunDurationMs = 8_000;
    private const long StepMs = 100;
    private static readonly byte[] RepresentativeLevels = [1, 50, 70, 90, 100];

    public static TheoryData<JobId, JobRole, string, string, byte> JobCases { get; } = new()
    {
        { JobId.Astrologian, JobRole.Healer, "AstrologianAI", "ast", 100 },
        { JobId.Bard, JobRole.RangedDps, "BardAI", "bard", 100 },
        { JobId.Beastmaster, JobRole.MeleeDps, "BeastmasterAI", "bst", 50 },
        { JobId.BlackMage, JobRole.MagicDps, "BlackMageAI", "blm", 100 },
        { JobId.BlueMage, JobRole.MagicDps, "BlueMageAI", "blu", 80 },
        { JobId.Dancer, JobRole.RangedDps, "DancerAI", "dnc", 100 },
        { JobId.DarkKnight, JobRole.Tank, "DarkKnightAI", "drk", 100 },
        { JobId.Dragoon, JobRole.MeleeDps, "DragoonAI", "drg", 100 },
        { JobId.Gunbreaker, JobRole.Tank, "GunbreakerAI", "gnb", 100 },
        { JobId.Machinist, JobRole.RangedDps, "MachinistAI", "mch", 100 },
        { JobId.Monk, JobRole.MeleeDps, "MonkAI", "mnk", 100 },
        { JobId.Ninja, JobRole.MeleeDps, "NinjaAI", "nin", 100 },
        { JobId.Paladin, JobRole.Tank, "PaladinAI", "pld", 100 },
        { JobId.Pictomancer, JobRole.MagicDps, "PictomancerAI", "pct", 100 },
        { JobId.Reaper, JobRole.MeleeDps, "ReaperAI", "rpr", 100 },
        { JobId.RedMage, JobRole.MagicDps, "RedMageAI", "rdm", 100 },
        { JobId.Sage, JobRole.Healer, "SageAI", "sge", 100 },
        { JobId.Samurai, JobRole.MeleeDps, "SamuraiAI", "sam", 100 },
        { JobId.Scholar, JobRole.Healer, "ScholarAI", "sch", 100 },
        { JobId.Summoner, JobRole.MagicDps, "SummonerAI", "smn", 100 },
        { JobId.Viper, JobRole.MeleeDps, "ViperAI", "vpr", 100 },
        { JobId.Warrior, JobRole.Tank, "WarriorAI", "war", 100 },
        { JobId.WhiteMage, JobRole.Healer, "WhiteMageAI", "whm", 100 },
    };

    [Theory]
    [MemberData(nameof(JobCases))]
    public void RepresentativeLevelsArePlayable(JobId job, JobRole role, string folder, string key, byte maxLevel)
    {
        foreach (var level in RepresentativeLevels.Where(level => level <= maxLevel).Append(maxLevel).Distinct().Order())
        {
            AssertPlayable(job, role, folder, key, maxLevel, level, "st");
            AssertPlayable(job, role, folder, key, maxLevel, level, "aoe");
        }
    }

    [Theory]
    [MemberData(nameof(JobCases))]
    public void InvincibleEnemyStaysSelectedAndTakesDamageOnlyAfterRecovery(
        JobId job, JobRole role, string folder, string key, byte maxLevel)
    {
        var result = RunLevel(job, role, folder, key, maxLevel, maxLevel, "invincible", durationMs: 18_000);
        Assert.True(result.Selected);
        Assert.Empty(result.Failures);
        Assert.Equal(0u, result.LastFailureId);
    }

    [Theory]
    [MemberData(nameof(JobCases))]
    public void RepresentativeCountdownPullDoesNotSubmitInvalidActions(JobId job, JobRole role, string folder, string key, byte maxLevel)
    {
        foreach (var level in RepresentativeLevels.Where(level => level <= maxLevel).Append(maxLevel).Distinct().Order())
        {
            var result = RunLevel(job, role, folder, key, maxLevel, level, "pull");
            var label = $"{job} L{level} pull";
            Assert.True(result.Selected, $"{label}: failed to select {folder} rotation.");
            Assert.True(result.LastFailureId == 0, $"{label}: last failure action id = {result.LastFailureId}.");
            Assert.True(result.Failures.Length == 0, $"{label}: rejected/timed-out attempts = {string.Join("; ", result.Failures)}.");
        }
    }

    [Theory]
    [MemberData(nameof(JobCases))]
    [Trait("suite", "slow")]
    public void ActionBracketLevelsArePlayable(JobId job, JobRole role, string folder, string key, byte maxLevel)
    {
        var levels = Environment.GetEnvironmentVariable("AE4_LEVELSYNC_ALL_LEVELS") == "1"
            ? Enumerable.Range(1, maxLevel).Select(static level => (byte)level).ToArray()
            : BracketEndLevels(job, maxLevel);
        foreach (var level in levels)
        {
            AssertPlayable(job, role, folder, key, maxLevel, level, "st");
            AssertPlayable(job, role, folder, key, maxLevel, level, "aoe");
        }
    }

    [Theory]
    [MemberData(nameof(JobCases))]
    [Trait("suite", "slow")]
    public void RepresentativeLongAoeUsesAnAvailableAoeAction(JobId job, JobRole role, string folder, string key, byte maxLevel)
    {
        foreach (var level in RepresentativeLevels.Where(level => level <= maxLevel).Append(maxLevel).Distinct().Order())
        {
            var result = RunLevel(job, role, folder, key, maxLevel, level, "aoe", durationMs: 30_000);
            if (!result.AoeAvailable)
                continue;

            Assert.True(result.AoeUses > 0,
                $"{job} L{level}: an unconditional AoE GCD is available but no AoE GCD was used in 30s; actions = [{string.Join(",", result.ActionIds)}].");
        }
    }

    [Fact]
    public void BeastmasterAtFullTpOpensWithAnUpgradedAxeThatHitsAllThreeEnemies()
    {
        var gauge = new JobGaugePayload(JobGaugeKind.Beastmaster, 1, null)
        {
            Beastmaster = new BeastmasterGauge { TpGauge = 250, ActiveBattlehorn = 1 }
        };
        var result = RunLevel(JobId.Beastmaster, JobRole.MeleeDps, "BeastmasterAI", "bst", 50, 50, "aoe",
            durationMs: 2_000, initialGauge: gauge, verify: world =>
            {
                var axe = Assert.Single(world.UseLog, entry => entry.ActionId is >= 44930u and <= 44933u);
                Assert.Equal(new[] { EnemyId, EnemyId + 1, EnemyId + 2 },
                    world.DamageLog.Where(hit => hit.SourceId == axe.ActionId).Select(hit => hit.TargetObjectId).Order());
            });
        Assert.True(result.AoeAvailable);
        Assert.Equal(1, result.AoeUses);
        Assert.Empty(result.Failures);
        Assert.Equal(0u, result.LastFailureId);
    }

    [Theory]
    [MemberData(nameof(JobCases))]
    [Trait("suite", "slow")]
    public void RepresentativeLongSingleTargetAppliesAnAvailableDot(JobId job, JobRole role, string folder, string key, byte maxLevel)
    {
        // 青魔的技能池由装配决定，统一声明全部法术不代表有效装配，由青魔专项用例覆盖。
        if (job == JobId.BlueMage)
            return;

        foreach (var level in RepresentativeLevels.Where(level => level <= maxLevel).Append(maxLevel).Distinct().Order())
        {
            var result = RunLevel(job, role, folder, key, maxLevel, level, "st", durationMs: 30_000);
            if (!result.DotAvailable)
                continue;

            Assert.True(result.DotUses > 0,
                $"{job} L{level}: a single-target DoT GCD is available but no DoT was applied in 30s; actions = [{string.Join(",", result.ActionIds)}].");
        }
    }

    private static void AssertPlayable(JobId job, JobRole role, string folder, string key, byte maxLevel, byte level, string scenario)
    {
        var result = RunLevel(job, role, folder, key, maxLevel, level, scenario);
        var label = $"{job} L{level} {scenario}";
        Assert.True(result.Selected, $"{label}: failed to select {folder} rotation.");
        Assert.True(result.LastFailureId == 0, $"{label}: last failure action id = {result.LastFailureId}.");
        Assert.True(result.Failures.Length == 0, $"{label}: rejected/timed-out attempts = {string.Join("; ", result.Failures)}.");
        Assert.True(result.GcdAttempts > 0, $"{label}: no GCD attempt within {RunDurationMs}ms; actions = [{string.Join(",", result.ActionIds)}].");
    }

    private static byte[] BracketEndLevels(JobId job, byte maxLevel)
    {
        var definition = JobCatalog.For(job)!;
        var levels = new List<byte> { 1 };
        string? previous = null;
        for (var level = 1; level <= maxLevel; level++)
        {
            var signature = BuildSignature(definition.World.ActionsForLevel((byte)level));
            if (previous is not null && signature != previous)
                levels.Add((byte)(level - 1));
            previous = signature;
        }

        levels.Add(maxLevel);
        return [.. levels.Distinct().Order()];
    }

    private static string BuildSignature(IReadOnlyList<SimulatedActionSpec> specs) =>
        string.Join(",", specs
            .Select(static spec => $"{spec.ActionId}>{spec.ReplacementInto}:{spec.Kind}:{spec.Level}:{spec.ReplacementMinLevel}")
            .OrderBy(static item => item, StringComparer.Ordinal));

    private static RunResult RunLevel(JobId job, JobRole role, string folder, string key, byte maxLevel, byte level,
        string scenario, int durationMs = RunDurationMs, JobGaugePayload? initialGauge = null,
        Action<SimulatedCombatWorld>? verify = null)
    {
        var pull = scenario == "pull";
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with
        {
            Job = job,
            Level = maxLevel,
            Role = role,
            CurrentHp = 100_000,
            MaxHp = 100_000,
        });
        world.SetEncounter(world.Encounter with
        {
            InCombat = !pull,
            CombatElapsedMs = pull ? null : 0,
            CountdownRemainingMs = pull ? 5_000 : null,
            IsDutyStarted = true,
            DutyState = DutyState.InProgress,
            IsLevelSynced = level < maxLevel,
            SyncedLevel = level < maxLevel ? level : null,
        });
        var definition = JobCatalog.For(job)!;
        var specs = definition.World.ActionsForLevel(level);
        world.DeclareRange(specs);
        world.DeclareDamageModifiers([.. definition.World.DamageModifiers]);
        world.DeclareRateModifiers([.. definition.World.RateModifiers]);
        world.DeclareProcSeed(1);
        world.SetGauge(initialGauge ?? definition.World.CreateGaugeModel().GetPayload());
        world.SetCurrentTarget(EnemyId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, EnemyId, CombatEntityCategory.Hostile);

        var player = world.Player;
        world.SetParty([
            new PartyMemberSnapshot(1, player.ObjectId, job, maxLevel, 100_000, 100_000, 10_000, 10_000, false)
            {
                IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = Vector3.Zero, Role = role,
            },
            new PartyMemberSnapshot(2, AllyId, JobId.Dragoon, maxLevel, 100_000, 100_000, 10_000, 10_000, false)
            {
                IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(4, 0, 0), Role = JobRole.MeleeDps,
            },
        ]);
        var enemies = scenario == "aoe"
            ? new[]
            {
                Entity(EnemyId, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 10_000_000, dummy: true, inCombat: !pull),
                Entity(EnemyId + 1, CombatEntityCategory.Hostile, new Vector3(4, 0, 0), 10_000_000, dummy: true, inCombat: !pull),
                Entity(EnemyId + 2, CombatEntityCategory.Hostile, new Vector3(3, 0, 1), 10_000_000, dummy: true, inCombat: !pull),
            }
            : new[]
            {
                Entity(EnemyId, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 10_000_000, dummy: true, inCombat: !pull),
            };
        world.SetEntities([
            Entity(player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000, inCombat: !pull),
            Entity(AllyId, CombatEntityCategory.PartyMember, new Vector3(4, 0, 0), 100_000, inCombat: !pull),
            .. enemies,
        ]);
        if (scenario == "invincible")
            SetInvincible(world, true);

        using var directory = new TemporaryDirectory();
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
        });
        try
        {
            var config = App.Resolve<Configuration>();
            config.Probe.Enabled = false;
            config.TargetSelector.Enabled = false;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            host.MockFramework.TriggerFrame();
            var manager = App.Resolve<RotationManager>();
            var root = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
            manager.ReloadAll([root]);
            var selected = manager.SelectRotationByKey($"AEAssist.ACR.{folder}::ai.{key}");
            host.MockFramework.TriggerFrame();
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            combat.IsEnabled = true;
            // 按开场量谱判断条件替换是否生效。
            var aoeAvailable = specs.Any(spec => spec.Kind == SimulatedActionKind.Gcd
                && IsAoe(in spec) && (spec.Preconditions is null or { Count: 0 })
                && (spec.CanonicalId == 0 || spec.CanonicalId == spec.ActionId
                    || world.CheckActionChange(spec.CanonicalId) == spec.ActionId));
            var runDurationMs = pull ? 5_500 : durationMs;
            for (var elapsed = 0; elapsed < runDurationMs; elapsed += (int)StepMs)
            {
                if (scenario == "invincible" && elapsed == 6_000)
                {
                    Assert.Equal(EnemyId, world.CurrentTargetObjectId);
                    Assert.DoesNotContain(combat.Snapshot.Attempts, action => action.TargetObjectId == EnemyId);
                    Assert.Empty(world.DamageLog);
                    SetInvincible(world, false);
                }
                world.Advance(StepMs);
                if (!pull)
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }

            if (scenario == "invincible")
            {
                Assert.Equal(EnemyId, world.CurrentTargetObjectId);
                Assert.Contains(world.DamageLog, damage => damage.TargetObjectId == EnemyId);
            }
            var attempts = combat.Snapshot.Attempts;
            var gcdSpecs = new Dictionary<uint, SimulatedActionSpec>();
            foreach (var spec in specs)
            {
                if (spec.Kind != SimulatedActionKind.Gcd)
                    continue;
                gcdSpecs.TryAdd(spec.ActionId, spec);
                if (spec.ReplacementInto != 0)
                    gcdSpecs.TryAdd(spec.ReplacementInto, spec);
            }

            static bool IsAoe(in SimulatedActionSpec spec) =>
                spec.Potency > 0
                && (spec.AoeRadiusYalms > 0 || spec.AoeConeHalfAngleRadians > 0 || spec.AoeLineHalfWidthYalms > 0);

            static bool IsSingleTargetDot(in SimulatedActionSpec spec) =>
                spec.Potency > 0
                && spec.AoeRadiusYalms == 0 && spec.AoeConeHalfAngleRadians == 0 && spec.AoeLineHalfWidthYalms == 0
                && spec.AppliedStatuses is { } statuses
                && statuses.Any(static status =>
                    status.Side == SimulatedStatusSide.Target && status.Potency > 0 && !status.RefreshOnly);

            verify?.Invoke(world);
            var aoeUses = world.UseLog.Count(entry =>
                gcdSpecs.TryGetValue(entry.ActionId, out var spec) && IsAoe(in spec));
            var dotAvailable = gcdSpecs.Values.Any(static spec => IsSingleTargetDot(in spec));
            var dotUses = world.UseLog.Count(entry =>
                gcdSpecs.TryGetValue(entry.ActionId, out var spec) && IsSingleTargetDot(in spec));
            var failures = attempts
                .Where(static attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut)
                .Select(static attempt => $"{attempt.ActualId}:{attempt.ActionKey.Value}:{attempt.State}")
                .Distinct()
                .Take(6)
                .ToArray();
            var actionIds = world.UseLog.Select(static entry => entry.ActionId).Distinct().Take(12).ToArray();
            return new RunResult(
                selected,
                attempts.Count(static attempt => attempt.ActionKind == ActionKind.Gcd
                    && attempt.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted),
                failures,
                world.LastFailureActionId,
                actionIds,
                aoeAvailable,
                aoeUses,
                dotAvailable,
                dotUses);
        }
        finally
        {
            core.Dispose();
        }
    }

    private static void SetInvincible(SimulatedCombatWorld world, bool active)
    {
        var entities = world.Entities.ToArray();
        var index = Array.FindIndex(entities, e => e.Snapshot.ObjectId == EnemyId);
        var enemy = entities[index];
        entities[index] = enemy with { Snapshot = enemy.Snapshot with { IsInvincible = active } };
        world.SetEntities(entities);
    }

    private static SimEntity Entity(ulong id, CombatEntityCategory category, Vector3 position, uint hp, bool dummy = false, bool inCombat = true) =>
        new(new(id, (uint)id, category, position, 0.5f, 0, null, false, null, null, true,
            category == CombatEntityCategory.Hostile, false, inCombat, hp, Math.Max(100u, hp),
            10_000, 10_000, null, IsDummy: dummy), $"Actor {id}");

    private sealed record RunResult(
        bool Selected,
        int GcdAttempts,
        string[] Failures,
        uint LastFailureId,
        uint[] ActionIds,
        bool AoeAvailable,
        int AoeUses,
        bool DotAvailable,
        int DotUses);

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];

        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(IsFocused: true, IsTyping: false, IsPaused: isPaused, InCombat: inCombat,
                PressedKeys: NoKeys, Control: false, Shift: false, Alt: false);
    }
}
