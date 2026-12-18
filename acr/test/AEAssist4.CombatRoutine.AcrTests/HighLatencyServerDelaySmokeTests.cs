using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>全 23 职业在高延迟（EffectLandDelayMs = 650ms）下的端到端烟雾测试与防卡死/防重发门禁。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class HighLatencyServerDelaySmokeTests
{
    private const ulong PlayerObjectId = 1;
    private const ulong EnemyObjectId = 10;
    private const long HighDelayMs = 650;
    private const int StepMs = 100;

    private static readonly uint[] MultiChargeSelfBuffIds =
    [
        7421u, // BlackMage Triplecast
        2876u, // Machinist Reassemble
        7430u, // WhiteMage Thin Air
        7546u, // Melee True North
        7561u, // Caster Swiftcast
    ];

    [Theory]
    [InlineData("BardAI", "AEAssist.ACR.BardAI", "ai.bard", JobId.Bard, JobRole.RangedDps, (byte)100)]
    [InlineData("PictomancerAI", "AEAssist.ACR.PictomancerAI", "ai.pct", JobId.Pictomancer, JobRole.MagicDps, (byte)100)]
    [InlineData("MachinistAI", "AEAssist.ACR.MachinistAI", "ai.mch", JobId.Machinist, JobRole.RangedDps, (byte)100)]
    [InlineData("WhiteMageAI", "AEAssist.ACR.WhiteMageAI", "ai.whm", JobId.WhiteMage, JobRole.Healer, (byte)100)]
    [InlineData("WarriorAI", "AEAssist.ACR.WarriorAI", "ai.war", JobId.Warrior, JobRole.Tank, (byte)100)]
    [InlineData("PaladinAI", "AEAssist.ACR.PaladinAI", "ai.pld", JobId.Paladin, JobRole.Tank, (byte)100)]
    [InlineData("DarkKnightAI", "AEAssist.ACR.DarkKnightAI", "ai.drk", JobId.DarkKnight, JobRole.Tank, (byte)100)]
    [InlineData("GunbreakerAI", "AEAssist.ACR.GunbreakerAI", "ai.gnb", JobId.Gunbreaker, JobRole.Tank, (byte)100)]
    [InlineData("ScholarAI", "AEAssist.ACR.ScholarAI", "ai.sch", JobId.Scholar, JobRole.Healer, (byte)100)]
    [InlineData("AstrologianAI", "AEAssist.ACR.AstrologianAI", "ai.ast", JobId.Astrologian, JobRole.Healer, (byte)100)]
    [InlineData("SageAI", "AEAssist.ACR.SageAI", "ai.sge", JobId.Sage, JobRole.Healer, (byte)100)]
    [InlineData("DancerAI", "AEAssist.ACR.DancerAI", "ai.dnc", JobId.Dancer, JobRole.RangedDps, (byte)100)]
    [InlineData("BlackMageAI", "AEAssist.ACR.BlackMageAI", "ai.blm", JobId.BlackMage, JobRole.MagicDps, (byte)100)]
    [InlineData("SummonerAI", "AEAssist.ACR.SummonerAI", "ai.smn", JobId.Summoner, JobRole.MagicDps, (byte)100)]
    [InlineData("RedMageAI", "AEAssist.ACR.RedMageAI", "ai.rdm", JobId.RedMage, JobRole.MagicDps, (byte)100)]
    [InlineData("BlueMageAI", "AEAssist.ACR.BlueMageAI", "ai.blu", JobId.BlueMage, JobRole.MagicDps, (byte)80)]
    [InlineData("BeastmasterAI", "AEAssist.ACR.BeastmasterAI", "ai.bst", JobId.Beastmaster, JobRole.MeleeDps, (byte)50)]
    [InlineData("MonkAI", "AEAssist.ACR.MonkAI", "ai.mnk", JobId.Monk, JobRole.MeleeDps, (byte)100)]
    [InlineData("DragoonAI", "AEAssist.ACR.DragoonAI", "ai.drg", JobId.Dragoon, JobRole.MeleeDps, (byte)100)]
    [InlineData("NinjaAI", "AEAssist.ACR.NinjaAI", "ai.nin", JobId.Ninja, JobRole.MeleeDps, (byte)100)]
    [InlineData("SamuraiAI", "AEAssist.ACR.SamuraiAI", "ai.sam", JobId.Samurai, JobRole.MeleeDps, (byte)100)]
    [InlineData("ReaperAI", "AEAssist.ACR.ReaperAI", "ai.rpr", JobId.Reaper, JobRole.MeleeDps, (byte)100)]
    [InlineData("ViperAI", "AEAssist.ACR.ViperAI", "ai.vpr", JobId.Viper, JobRole.MeleeDps, (byte)100)]
    public void All23ProductionJobsExecuteSmoothlyUnder650msEffectLandDelay(
        string folder,
        string packageId,
        string rotationId,
        JobId job,
        JobRole role,
        byte level)
    {
        var confirmed = RunHighLatencySimulation(
            folder,
            $"{packageId}::{rotationId}",
            job,
            role,
            level,
            durationMs: 25_000,
            enemyCount: 1);

        var gcdCount = confirmed.Count(a => a.ActionKind == ActionKind.Gcd);
        Assert.True(gcdCount >= 4, $"Expected >= 4 confirmed GCDs for {folder} under {HighDelayMs}ms delay, got {gcdCount} (total confirmed={confirmed.Length}).");
        Assert.True(confirmed.Length >= 5, $"Expected >= 5 total confirmed actions for {folder} under {HighDelayMs}ms delay, got {confirmed.Length}.");

        for (var i = 1; i < confirmed.Length; i++)
        {
            if (Array.IndexOf(MultiChargeSelfBuffIds, confirmed[i].ActualId) >= 0)
            {
                Assert.NotEqual(confirmed[i - 1].ActualId, confirmed[i].ActualId);
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void BlackMageIceTransitionUnder650msDelayDoesNotDoubleCastIceMpSpells(int enemyCount)
    {
        var confirmed = RunHighLatencySimulation(
            "BlackMageAI",
            "AEAssist.ACR.BlackMageAI::ai.blm",
            JobId.BlackMage,
            JobRole.MagicDps,
            level: 100,
            durationMs: 20_000,
            enemyCount: enemyCount,
            configureWorld: world =>
            {
                world.SetPlayer(world.Player with { CurrentMp = 200, MaxMp = 10_000 });
                world.SetGauge(new JobGaugePayload(JobGaugeKind.BlackMage, 1, null)
                {
                    BlackMage = new BlackMageGauge(0, 3, 0, 0, 0, 12_000, false, true, false, true)
                });
            });

        var gcds = confirmed.Where(a => a.ActionKind == ActionKind.Gcd).ToArray();
        Assert.True(gcds.Length >= 4, $"Expected >= 4 BLM GCDs under {HighDelayMs}ms delay (enemies={enemyCount}), got {gcds.Length}.");

        for (var i = 1; i < gcds.Length; i++)
        {
            if (gcds[i].ActualId is 3576u or 159u or 142u or 154u or 25795u)
            {
                Assert.NotEqual(gcds[i - 1].ActualId, gcds[i].ActualId);
            }
        }
    }

    [Fact]
    public void NinjaMudraCompletesNinjutsuUnder650msDelay()
    {
        var confirmed = RunHighLatencySimulation(
            "NinjaAI",
            "AEAssist.ACR.NinjaAI::ai.nin",
            JobId.Ninja,
            JobRole.MeleeDps,
            level: 100,
            durationMs: 25_000,
            enemyCount: 1);

        Assert.True(confirmed.Count(a => a.ActionKind == ActionKind.Gcd) >= 4);
        Assert.Contains(confirmed, a => a.ActualId is 2259u or 2261u or 2263u);
        Assert.Contains(confirmed, a => a.ActualId is 2265u or 2267u or 2271u or 16491u or 16492u or 2260u);
    }

    [Fact]
    public void DancerStepsAndDanceFinishCompleteUnder650msDelay()
    {
        var confirmed = RunHighLatencySimulation(
            "DancerAI",
            "AEAssist.ACR.DancerAI::ai.dnc",
            JobId.Dancer,
            JobRole.RangedDps,
            level: 100,
            durationMs: 25_000,
            enemyCount: 1);

        Assert.True(confirmed.Count(a => a.ActionKind == ActionKind.Gcd) >= 4);
        Assert.Contains(confirmed, a => a.ActualId is 15997u or 15998u);
        Assert.Contains(confirmed, a => a.ActualId is 15999u or 16000u or 16001u or 16002u && a.ConfirmPolicy == ConfirmPolicy.LocalDispatch);
        Assert.Contains(confirmed, a => a.ActualId is 16003u or 16191u or 16192u or 16004u or 16193u or 16194u or 16195u or 16196u);
    }

    [Fact]
    public void SageLowMpRecoversAndExecutesWithoutDeadlockUnder650msDelay()
    {
        var confirmed = RunHighLatencySimulation(
            "SageAI",
            "AEAssist.ACR.SageAI::ai.sge",
            JobId.Sage,
            JobRole.Healer,
            level: 100,
            durationMs: 20_000,
            enemyCount: 1,
            configureWorld: world =>
            {
                world.SetPlayer(world.Player with { CurrentMp = 1_200, MaxMp = 10_000 });
            });

        var gcds = confirmed.Where(a => a.ActionKind == ActionKind.Gcd).ToArray();
        Assert.True(gcds.Length >= 4, $"Expected >= 4 Sage GCDs at low MP under {HighDelayMs}ms delay, got {gcds.Length}.");
        Assert.Contains(confirmed, a => a.ActualId == 7562u);
    }

    private static ActionAttempt[] RunHighLatencySimulation(
        string folder,
        string rotationKey,
        JobId job,
        JobRole role,
        byte level,
        int durationMs,
        int enemyCount,
        Action<SimulatedCombatWorld>? configureWorld = null)
    {
        var jobDefinition = JobCatalog.For(job)
            ?? throw new InvalidOperationException($"Missing job definition for {job}.");

        var world = new SimulatedCombatWorld
        {
            EffectLandDelayMs = HighDelayMs
        };
        world.DeclareProcSeed(1);
        world.SetPlayer(SimulatedPlayer.Default with { Job = job, Level = level, Role = role });
        world.DeclareParty(SimulatedPartySpec.Default);
        world.DeclareRange(jobDefinition.World.ActionsForLevel(level));
        world.DeclareGaugeRules([.. jobDefinition.World.GaugeRules]);
        world.DeclareDamageModifiers([.. jobDefinition.World.DamageModifiers]);
        world.DeclareRateModifiers([.. jobDefinition.World.RateModifiers]);
        world.DeclarePotencyScalings([.. jobDefinition.World.PotencyScalings]);
        world.DeclareLinearPotencyScalings([.. jobDefinition.World.LinearPotencyScalings]);
        world.DeclareHitScalings([.. jobDefinition.World.HitScalings]);
        if (jobDefinition.World.Potion is { } potion)
        {
            world.Declare(potion);
            world.SetPotionItemId(potion.ActionId);
        }

        if (job != JobId.BlueMage)
            world.SetGauge(jobDefinition.World.CreateGaugeModel().GetPayload());

        world.SetEncounter(world.Encounter with
        {
            InCombat = true,
            CombatElapsedMs = 0,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true,
            IsHighEndDuty = true
        });

        var party = BuildParty(job, role, level);
        world.SetParty(party);
        var hostiles = BuildHostiles(enemyCount);
        var self = new SimEntity(
            new EntitySnapshot(
                world.Player.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0f,
                false, false, null, null, true, false, false, true,
                world.Player.CurrentHp, world.Player.MaxHp, world.Player.CurrentMp, world.Player.MaxMp, null)
            {
                Role = role,
                IsPlayerCharacter = true
            },
            "Player");
        world.SetEntities([self, .. hostiles, .. BuildPartyEntities(party)]);
        world.SetEnemyList(hostiles.Select(e => e.Snapshot.ObjectId).ToArray());
        world.SetCurrentTarget(EnemyObjectId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, EnemyObjectId, CombatEntityCategory.Hostile);

        configureWorld?.Invoke(world);

        using var directory = new TemporaryDirectory();
        using var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessInput());
        });

        var config = App.Resolve<AEAssist4.Config.Configuration>();
        config.Probe.Enabled = false;
        config.TargetSelector.Enabled = false;

        var combat = App.Resolve<ICombatRoutineService>();
        combat.IsEnabled = false;
        // 先触发首帧在空临时目录上消耗掉一次性 _autoLoaded，避免误扫全部 23 个包。
        host.MockFramework.TriggerFrame();

        var manager = App.Resolve<RotationManager>();
        var packageDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
        manager.ReloadAll([packageDir]);
        Assert.True(manager.SelectRotationByKey(rotationKey), $"Failed to select rotation '{rotationKey}'.");
        host.MockFramework.TriggerFrame();

        combat.IsBurstEnabled = true;
        combat.IsAoeEnabled = true;
        combat.IsEnabled = true;

        var confirmed = new Dictionary<AttemptId, ActionAttempt>();
        for (var elapsed = 0; elapsed < durationMs; elapsed += StepMs)
        {
            world.Advance(StepMs);
            world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
            host.MockFramework.TriggerFrame();

            Assert.Equal(0u, world.LastFailureActionId);
            foreach (var attempt in combat.Snapshot.Attempts)
            {
                Assert.False(
                    attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut,
                    $"Unexpected {attempt.State} for {folder} action={attempt.ActualId} ({attempt.ActionKey.Value}) at {elapsed}ms.");
                if (attempt.State == ActionAttemptState.Confirmed)
                    confirmed.TryAdd(attempt.Id, attempt);
            }
        }

        return confirmed.Values
            .OrderBy(a => a.SubmittedAtMs)
            .ThenBy(a => a.Id.Epoch)
            .ThenBy(a => a.Id.Sequence)
            .ToArray();
    }

    private static PartyMemberSnapshot[] BuildParty(JobId playerJob, JobRole playerRole, byte level)
    {
        var tankJob = playerJob == JobId.Warrior ? JobId.Paladin : JobId.Warrior;
        var healerJob = playerJob == JobId.WhiteMage ? JobId.Scholar : JobId.WhiteMage;
        var meleeJob = playerJob == JobId.Dragoon ? JobId.Samurai : JobId.Dragoon;
        var rangedJob = playerJob == JobId.Bard ? JobId.Dancer : JobId.Bard;

        var list = new List<PartyMemberSnapshot>(4)
        {
            new(1, PlayerObjectId, playerJob, level, 100_000, 100_000, 10_000, 10_000, false) { Role = playerRole }
        };

        var slot = (byte)2;
        ulong nextId = 1002;
        if (playerRole != JobRole.Tank)
            list.Add(new(slot++, nextId++, tankJob, level, 150_000, 150_000, 10_000, 10_000, false) { Role = JobRole.Tank });
        if (playerRole != JobRole.Healer)
            list.Add(new(slot++, nextId++, healerJob, level, 95_000, 95_000, 10_000, 10_000, false) { Role = JobRole.Healer });
        if (playerRole != JobRole.RangedDps)
            list.Add(new(slot++, nextId++, rangedJob, level, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps });
        list.Add(new(slot, nextId, meleeJob, level, 105_000, 105_000, 10_000, 10_000, false) { Role = JobRole.MeleeDps });

        return [.. list];
    }

    private static SimEntity[] BuildPartyEntities(PartyMemberSnapshot[] party)
    {
        var list = new List<SimEntity>(party.Length);
        foreach (var member in party)
        {
            if (member.ObjectId == PlayerObjectId)
                continue;
            list.Add(new SimEntity(
                new EntitySnapshot(
                    member.ObjectId, 0, CombatEntityCategory.PartyMember, new Vector3(0, 0, 1), 0.5f, 0f,
                    null, null, null, null, true, false, false, true,
                    member.CurrentHp, member.MaxHp, member.CurrentMp, member.MaxMp, null)
                {
                    Role = member.Role,
                    IsPlayerCharacter = true
                },
                $"Party{member.Slot}"));
        }

        return [.. list];
    }

    private static SimEntity[] BuildHostiles(int count)
    {
        var list = new SimEntity[count];
        for (var i = 0; i < count; i++)
        {
            var id = EnemyObjectId + (ulong)i;
            var pos = new Vector3(i % 2, 0, 2f + i * 0.2f);
            list[i] = new SimEntity(
                new EntitySnapshot(
                    id, (uint)id, CombatEntityCategory.Hostile, pos, 0.5f, 0f,
                    false, false, null, null, true, true, false, true,
                    10_000_000, 10_000_000, 0, 0, PlayerObjectId, IsDummy: true),
                $"Enemy{i + 1}");
        }

        return list;
    }

    private sealed class HeadlessInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, false, false, false);
    }
}
