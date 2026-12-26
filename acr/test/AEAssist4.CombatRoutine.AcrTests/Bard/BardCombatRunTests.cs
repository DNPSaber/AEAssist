using System.Numerics;
using AEAssist.ACR.BardAI;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Bard;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 诗人纯优先级全链路仿真测试：通过生产包加载、每帧调度与世界模拟，
/// 验收战歌 43/43/34 零断档循环、爆发对齐、爆发药、双 DoT 覆盖、绝峰/爆裂/共鸣/返场、
/// 切歌前泄 PP、双目标 DoT、三目标 AoE 与倒计时预拉守卫。
/// </summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class BardCombatRunTests
{
    private const ulong DummyId = 10;
    private const string PackageFolder = "BardAI";
    private const string RotationKey = "AEAssist.ACR.BardAI::ai.bard";
    private const byte MaxLevel = 100;

    [Fact]
    public void RunsFullSongCycleAndBurstAlignmentOverOneHundredFortyFiveSeconds()
    {
        var firstSongMs = -1L;
        var songSamplesAfterFirst = 0;
        var songActiveSamplesAfterFirst = 0;
        var songTransitions = new List<BardSong>();
        var lastSong = BardSong.None;
        var dotAppliedAfterFirstCast = 0;
        var dotSamplesAfterFirstCast = 0;
        var sawFirstStormbite = false;

        var trace = Run(
            durationMs: 145_000,
            enableBurst: true,
            prepare: world =>
            {
                world.Declare(BardActionTable.BardPotion);
                world.SetPotionItemId(BardActionTable.BardPotionItemId);
            },
            onFrame: (world, elapsedMs) =>
            {
                var song = world.ReadActiveSong();
                if (song != BardSong.None && firstSongMs < 0)
                    firstSongMs = elapsedMs;

                if (firstSongMs >= 0)
                {
                    songSamplesAfterFirst++;
                    if (song != BardSong.None)
                        songActiveSamplesAfterFirst++;
                }

                if (song != BardSong.None && song != lastSong)
                {
                    songTransitions.Add(song);
                    lastSong = song;
                }

                if (sawFirstStormbite)
                {
                    dotSamplesAfterFirstCast++;
                    var caustic = world.TryGetStatus(BardJobStatusIds.CausticBite, (uint)DummyId, out _);
                    var storm = world.TryGetStatus(BardJobStatusIds.Stormbite, (uint)DummyId, out _);
                    if (caustic && storm)
                        dotAppliedAfterFirstCast++;
                }
            },
            onAction: (_, actionId) =>
            {
                if (actionId == BardActionIds.Stormbite)
                    sawFirstStormbite = true;
            });

        // 1. 战歌零断档与 WM -> MB -> AP -> WM 顺序验证。
        Assert.True(firstSongMs is >= 0 and <= 2_500, $"First song started late at {firstSongMs}ms.");
        var songUptime = songActiveSamplesAfterFirst / (double)Math.Max(1, songSamplesAfterFirst);
        Assert.True(songUptime >= 0.98, $"Expected >= 98% song uptime after pull, got {songUptime:P2}.");
        Assert.Equal([BardSong.WanderersMinuet, BardSong.MagesBallad, BardSong.ArmysPaeon, BardSong.WanderersMinuet],
            songTransitions.Take(4).ToArray());

        // 2. 双爆发窗头对齐（起手与 2 分钟再开）：猛者 -> 战斗之声 -> 终曲 -> 纷乱箭 + 爆发药。
        var raging = trace.Where(x => x.Id == BardActionIds.RagingStrikes).ToArray();
        var bv = trace.Where(x => x.Id == BardActionIds.BattleVoice).ToArray();
        var rf = trace.Where(x => x.Id == BardActionIds.RadiantFinale).ToArray();
        var barrage = trace.Where(x => x.Id == BardActionIds.Barrage).ToArray();
        var potion = trace.Where(x => x.Id == BardActionTable.BardPotionItemId).ToArray();

        Assert.True(raging.Length >= 2, $"Expected >= 2 Raging Strikes casts, got {raging.Length}.");
        Assert.True(bv.Length >= 2, $"Expected >= 2 Battle Voice casts, got {bv.Length}.");
        Assert.True(rf.Length >= 2, $"Expected >= 2 Radiant Finale casts, got {rf.Length}.");
        Assert.True(barrage.Length >= 2, $"Expected >= 2 Barrage casts, got {barrage.Length}.");
        Assert.True(potion.Length == 1, $"Expected 1 Potion, got {potion.Length}. Trace head: {string.Join(", ", trace.Take(25).Select(static x => $"{x.Ms}:{x.Id}({x.Kind})"))}");

        // 首轮猛者后按顺序依次开出战斗之声、终曲与纷乱箭。
        Assert.True(raging[0].Ms <= bv[0].Ms);
        Assert.True(bv[0].Ms <= rf[0].Ms);
        Assert.True(rf[0].Ms <= barrage[0].Ms);

        // 3. DoT 高覆盖与主要输出技能全覆盖（绝峰/爆裂/共鸣/返场/九天/侧风/碎心/完美音调）。
        Assert.True(dotSamplesAfterFirstCast > 0);
        var dotUptime = dotAppliedAfterFirstCast / (double)dotSamplesAfterFirstCast;
        Assert.True(dotUptime >= 0.95, $"Expected >= 95% dual DoT uptime, got {dotUptime:P2}.");

        Assert.Contains(trace, x => x.Id == BardActionIds.Stormbite);
        Assert.Contains(trace, x => x.Id == BardActionIds.CausticBite);
        Assert.Contains(trace, x => x.Id == BardActionIds.IronJaws);
        Assert.Contains(trace, x => x.Id == BardActionIds.ApexArrow);
        Assert.Contains(trace, x => x.Id == BardActionIds.BlastArrow);
        Assert.Contains(trace, x => x.Id == BardActionIds.ResonantArrow);
        Assert.Contains(trace, x => x.Id == BardActionIds.RadiantEncore);
        Assert.Contains(trace, x => x.Id == BardActionIds.PitchPerfect);
        Assert.Contains(trace, x => x.Id == BardActionIds.EmpyrealArrow);
        Assert.Contains(trace, x => x.Id == BardActionIds.Sidewinder);
        Assert.Contains(trace, x => x.Id == BardActionIds.HeartbreakShot);
    }

    [Fact]
    public void LatePaeonMaintainsSongCoverageAcrossTwoBurstCycles()
    {
        var silentMs = 0;
        var trace = Run(
            durationMs: 240_000,
            enableBurst: true,
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 120_000 });
                world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
                    new BardGauge(BardSong.ArmysPaeon, 29_000, 4, 20,
                        BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));
                world.PutOnRecast(BardActionIds.ArmysPaeon, 16_000);
                world.PutOnRecast(BardActionIds.MagesBallad, 76_000);
            },
            onFrame: (world, _) =>
            {
                if (world.ReadActiveSong() == BardSong.None)
                    silentMs += 100;
            });

        var songs = trace.Where(x => x.Id is BardActionIds.WanderersMinuet or BardActionIds.MagesBallad or BardActionIds.ArmysPaeon).ToArray();
        Assert.True(silentMs == 0, $"Silent for {silentMs}ms. Songs: {string.Join(", ", songs.Select(x => $"{x.Ms}:{x.Id}"))}");
        Assert.Equal([BardActionIds.WanderersMinuet, BardActionIds.MagesBallad, BardActionIds.ArmysPaeon,
            BardActionIds.WanderersMinuet, BardActionIds.MagesBallad, BardActionIds.ArmysPaeon], songs.Select(x => x.Id));
        Assert.InRange(trace.First(x => x.Id == BardActionIds.RagingStrikes).Ms, 0, 5_000);
    }

    [Fact]
    public void PrePullGuardHoldsUntilFinalWindowAndNeverSubmitsOgcdsEarly()
    {
        // 倒计时 2500ms -> 推进 1200ms 时仍剩余 > 800ms，绝不能提前开怪。
        var earlyTrace = Run(
            durationMs: 1_200,
            enableBurst: true,
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = 2_500 });
            });
        Assert.Empty(earlyTrace);

        // 倒计时进入最后 600ms 窗口内（推进 300ms 时仍剩余 300ms）-> 允许发出一发预拉战技，禁止提前唱战歌/爆发。
        var pullWindowTrace = Run(
            durationMs: 300,
            enableBurst: true,
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = false, CombatElapsedMs = null, CountdownRemainingMs = 600 });
            });
        Assert.Contains(pullWindowTrace, x => x.Kind == SimulatedActionKind.Gcd);
        Assert.DoesNotContain(pullWindowTrace, x => x.Kind == SimulatedActionKind.Ogcd);
    }

    [Fact]
    public void TwoTargetCleaveMaintainsSecondaryDotsAndThreeTargetSwitchesToAoe()
    {
        // 2 目标顺劈：给主副双目标分别施加 DoT。
        var twoTargetTargets = new HashSet<ulong>();
        var twoTargetTrace = Run(
            durationMs: 12_000,
            enableBurst: false,
            prepare: world =>
            {
                world.SetEntities([
                    PlayerEntity(),
                    EnemyEntity(DummyId, new Vector3(0, 0, 3)),
                    EnemyEntity(DummyId + 1, new Vector3(1, 0, 3)),
                ]);
            },
            onFrame: (world, _) =>
            {
                if (world.TryGetStatus(BardJobStatusIds.Stormbite, (uint)DummyId, out _))
                    twoTargetTargets.Add(DummyId);
                if (world.TryGetStatus(BardJobStatusIds.Stormbite, (uint)(DummyId + 1), out _))
                    twoTargetTargets.Add(DummyId + 1);
            });

        Assert.Contains(DummyId, twoTargetTargets);
        Assert.Contains(DummyId + 1, twoTargetTargets);
        Assert.Contains(twoTargetTrace, x => x.Id == BardActionIds.Ladonsbite || x.Id == BardActionIds.RainOfDeath);

        // 3 目标群怪：GCD 使用百首龙牙箭/影噬箭，oGCD 使用死亡箭雨。
        var threeTargetTrace = Run(
            durationMs: 12_000,
            enableBurst: false,
            prepare: world =>
            {
                world.SetEntities(Pack(3));
            });

        Assert.Contains(threeTargetTrace, x => x.Id == BardActionIds.Ladonsbite);
        Assert.Contains(threeTargetTrace, x => x.Id == BardActionIds.RainOfDeath);
        Assert.DoesNotContain(threeTargetTrace, x => x.Id == BardActionIds.BurstShot);
    }

    [Fact]
    public void PreCutPitchPerfectFlushesBeforeCuttingWanderersMinuet()
    {
        var trace = Run(
            durationMs: 4_000,
            enableBurst: false,
            prepare: world =>
            {
                world.SetStatuses([
                    new StatusSnapshot(DummyId, BardJobStatusIds.CausticBite, world.Player.ObjectId, 30_000, 1),
                    new StatusSnapshot(DummyId, BardJobStatusIds.Stormbite, world.Player.ObjectId, 30_000, 1),
                ]);
                world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
                    new BardGauge(BardSong.WanderersMinuet, 2_400, 2, 0,
                        BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
                world.PutOnRecast(BardActionIds.WanderersMinuet, 77_400);
            });

        var ppIndex = Array.FindIndex(trace, x => x.Id == BardActionIds.PitchPerfect);
        var mbIndex = Array.FindIndex(trace, x => x.Id == BardActionIds.MagesBallad);
        Assert.True(ppIndex >= 0, "Expected Pitch Perfect to flush before song switch.");
        Assert.True(mbIndex > ppIndex, "Expected Mage's Ballad after pre-cut Pitch Perfect flush.");
    }

    [Fact]
    public void OpenerBurstRefreshesDotsBeforeRagingStrikesExpires()
    {
        // 起手预拉的狂风蚀箭施加于开窗之前，带不进猛者；旧版把续期拖到 42.6s（猛者 21.3s 已过期），
        // 新快照因此吃不到猛者。这里锁定两点：第一发铁颚箭落在首个猛者窗口尾段，且刷新后的 DoT 快照确实含猛者增伤。
        var openerSnapshotMultiplier = 0d;
        var trace = Run(
            durationMs: 90_000,
            enableBurst: true,
            prepare: world => world.DeclareDamageModifiers([.. BardActionTable.BardDamageModifiers]),
            onFrame: (world, elapsedMs) =>
            {
                if (elapsedMs is < 19_000 or > 20_000)
                    return;
                if (world.TryGetStatusSnapshotMultiplier(BardJobStatusIds.CausticBite, (uint)DummyId, out var multiplier))
                    openerSnapshotMultiplier = Math.Max(openerSnapshotMultiplier, multiplier);
            });

        var firstRagingMs = trace.First(x => x.Id == BardActionIds.RagingStrikes).Ms;
        var firstRefreshMs = trace.First(x => x.Id == BardActionIds.IronJaws).Ms;

        Assert.True(
            firstRefreshMs > firstRagingMs,
            $"Expected the opening DoT refresh after Raging Strikes ({firstRagingMs}ms), but got {firstRefreshMs}ms.");
        Assert.True(
            firstRefreshMs <= firstRagingMs + 20_000,
            $"Expected the opening DoT refresh inside the Raging Strikes window, but it landed at {firstRefreshMs}ms (Raging Strikes at {firstRagingMs}ms).");
        Assert.True(
            firstRefreshMs >= firstRagingMs + 15_000,
            $"Expected the opening DoT refresh in the burst tail, but it landed at {firstRefreshMs}ms.");
        Assert.True(
            openerSnapshotMultiplier > 1d,
            $"Expected the refreshed DoT snapshot to carry Raging Strikes, but the multiplier was {openerSnapshotMultiplier:0.###}.");
    }

    [Fact]
    public void SimulationSpecsExposeConservativeStatusesAndAoeFalloffs()
    {
        var pack = JobCatalog.For(JobId.Bard)!;
        Assert.NotNull(pack.World.Potion);
        Assert.Equal(BardActionTable.BardPotionItemId, pack.World.Potion!.Value.ActionId);

        var specs = pack.World.ActionsForLevel(MaxLevel).ToDictionary(s => s.ActionId);
        Assert.Contains(specs[BardActionIds.MagesBallad].AppliedStatuses!, s => s.StatusId == BardJobStatusIds.MagesBallad);
        Assert.Contains(specs[BardActionIds.ArmysPaeon].AppliedStatuses!, s => s.StatusId == BardJobStatusIds.ArmysPaeon);
        Assert.Contains(specs[BardActionIds.WanderersMinuet].AppliedStatuses!, s => s.StatusId == BardJobStatusIds.WanderersMinuet);

        Assert.Contains(specs[BardActionIds.Troubadour].AppliedStatuses!,
            s => s.StatusId == BardJobStatusIds.Troubadour && s.DurationMs == 15_000 && s.Side == SimulatedStatusSide.Self);
        Assert.Contains(specs[BardActionIds.NaturesMinne].AppliedStatuses!,
            s => s.StatusId == BardJobStatusIds.NaturesMinne && s.DurationMs == 15_000 && s.Side == SimulatedStatusSide.Self);
        Assert.Contains(specs[BardActionIds.ArmsLength].AppliedStatuses!,
            s => s.StatusId == BardJobStatusIds.ArmsLength && s.DurationMs == 6_000 && s.Side == SimulatedStatusSide.Self);

        var rfStatuses = specs[BardActionIds.RadiantFinale].AppliedStatuses!;
        Assert.Contains(rfStatuses, s => s.StatusId == BardJobStatusIds.RadiantFinaleSelf && s.DurationMs == 20_000 && s.Side == SimulatedStatusSide.Self);
        Assert.Contains(rfStatuses, s => s.StatusId == BardJobStatusIds.RadiantFinale);
        Assert.Contains(rfStatuses, s => s.StatusId == BardJobStatusIds.RadiantEncoreReady);

        Assert.Equal(25f, specs[BardActionIds.ApexArrow].AoeRadiusYalms);
        Assert.Equal(2f, specs[BardActionIds.ApexArrow].AoeLineHalfWidthYalms);
        Assert.Equal(1f, specs[BardActionIds.ApexArrow].AoeSecondaryPotencyMultiplier);
        Assert.Equal(25f, specs[BardActionIds.BlastArrow].AoeRadiusYalms);
        Assert.Equal(2f, specs[BardActionIds.BlastArrow].AoeLineHalfWidthYalms);
        Assert.Equal(1f, specs[BardActionIds.BlastArrow].AoeSecondaryPotencyMultiplier);

        foreach (var id in new[] { BardActionIds.ResonantArrow, BardActionIds.RadiantEncore, BardActionIds.PitchPerfect })
        {
            Assert.Equal(BardActionTable.BardAoeRadiusYalms, specs[id].AoeRadiusYalms);
            Assert.Equal(0.5f, specs[id].AoeSecondaryPotencyMultiplier);
        }
    }

    [Fact]
    public void HeartbreakNearCapSpendsBeforeCappingWhenBurstIsOverFiveSecondsAway()
    {
        // 军神期距下一波爆发 11s（<=18s 但 >5s），2 层碎心箭且第 3 层仅剩 2s；
        // 在 1500ms 模拟期内自然充能尚未满 3 层，近上限防溢出仍应提前交出 1 层以防卡充能。
        var trace = Run(
            durationMs: 1_500,
            enableBurst: true,
            prepare: world =>
            {
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
                world.SetStatuses([
                    new StatusSnapshot(DummyId, BardJobStatusIds.CausticBite, world.Player.ObjectId, 30_000, 1),
                    new StatusSnapshot(DummyId, BardJobStatusIds.Stormbite, world.Player.ObjectId, 30_000, 1),
                ]);
                world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
                    new BardGauge(BardSong.ArmysPaeon, 25_000, 0, 20,
                        BardCoda.Wanderer, BardCoda.Mage, BardCoda.Army)));
                world.PutOnRecast(BardActionIds.WanderersMinuet, 60_000);
                world.PutOnRecast(BardActionIds.RagingStrikes, 109_000);
                world.PutOnRecast(BardActionIds.EmpyrealArrow, 0);
                world.PutOnRecast(BardActionIds.Sidewinder, 0);
                world.PutOnRecast(BardActionIds.HeartbreakShot, 43_000);
            });

        Assert.Contains(trace, static x => x.Id == BardActionIds.HeartbreakShot);
    }

    private static (long Ms, uint Id, SimulatedActionKind Kind)[] Run(
        int durationMs,
        bool enableBurst,
        Action<SimulatedCombatWorld>? prepare = null,
        Action<SimulatedCombatWorld, long>? onFrame = null,
        Action<SimulatedCombatWorld, uint>? onAction = null,
        int stepMs = 100)
    {
        var world = new SimulatedCombatWorld();
        Seed(world);
        prepare?.Invoke(world);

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

            var targetSettings = config.TargetSelector;
            targetSettings.Enabled = false;
            targetSettings.PrioritizeAttackMarkers = false;
            targetSettings.KeepCurrentTarget = false;
            targetSettings.ExcludeTrainingDummies = false;
            targetSettings.Priority = TargetSelectorPriority.Nearest;

            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            combat.IsBurstEnabled = enableBurst;
            combat.IsAoeEnabled = true;
            combat.IsAutoPotionEnabled = true;
            // 先触发首帧在空临时目录上消耗掉一次性 _autoLoaded，再直接加载构建产物单包。
            host.MockFramework.TriggerFrame();

            var manager = App.Resolve<RotationManager>();
            var root = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);
            manager.ReloadAll([root]);
            Assert.True(manager.SelectRotationByKey(RotationKey));
            host.MockFramework.TriggerFrame();
            combat.IsEnabled = true;

            var trace = new List<(long, uint, SimulatedActionKind)>();
            var recorded = 0;
            var hasPending = false;
            for (var elapsed = 0; elapsed < durationMs; elapsed += stepMs)
            {
                onFrame?.Invoke(world, elapsed);
                RecordAction();
                world.Advance(stepMs);
                var hadPending = hasPending;
                var beforeRequests = world.ActionRequests;
                var beforeTarget = world.CurrentTargetObjectId;
                host.MockFramework.TriggerFrame();
                RecordAction();
                if (hadPending
                    || world.ActionRequests != beforeRequests
                    || world.LastFailureActionId != 0
                    || world.CurrentTargetObjectId != beforeTarget)
                {
                    host.MockFramework.TriggerFrame();
                    RecordAction();
                    hasPending = HasSubmittedAttempt(combat.Snapshot.Attempts);
                }
            }

            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts,
                static x => x.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return trace.ToArray();

            void RecordAction()
            {
                if (world.ActionRequests == recorded)
                    return;
                Assert.Equal(recorded + 1, world.ActionRequests);
                recorded = world.ActionRequests;
                var actionId = world.LastSuccessfulActionId;
                Assert.True(world.IsDeclared(actionId, out var kind));
                trace.Add((world.MonotonicTimeMs, actionId, kind));
                onAction?.Invoke(world, actionId);
            }
        }
        finally
        {
            core.Dispose();
        }
    }

    private static bool HasSubmittedAttempt(IReadOnlyList<ActionAttempt> attempts)
    {
        for (var i = attempts.Count - 1; i >= 0; i--)
        {
            if (attempts[i].State == ActionAttemptState.Submitted)
                return true;
        }
        return false;
    }

    private static void Seed(SimulatedCombatWorld world)
    {
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = MaxLevel, Role = JobRole.RangedDps });
        world.SetCurrentTarget(DummyId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, DummyId, CombatEntityCategory.Hostile);
        world.SetEntities([PlayerEntity(), EnemyEntity(DummyId, new Vector3(0, 0, 3))]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, default(BardGauge)));
        world.DeclareRange(BardActionTable.BardDefaults);
    }

    private static SimEntity PlayerEntity() => new(new EntitySnapshot(
        SimulatedPlayer.Default.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
        false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer");

    private static SimEntity EnemyEntity(ulong id, Vector3 position) => new(new EntitySnapshot(
        id, (uint)id, CombatEntityCategory.Hostile, position, 0.5f, 0,
        false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Training Dummy");

    private static SimEntity[] Pack(int count) =>
        [PlayerEntity(), .. Enumerable.Range(0, count).Select(static i =>
            EnemyEntity(DummyId + (ulong)i, new Vector3(i % 2, 0, 3f + i * 0.2f)))];

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(IsFocused: true, IsTyping: false, IsPaused: isPaused, InCombat: inCombat,
                PressedKeys: NoKeys, Control: false, Shift: false, Alt: false);
    }
}
