using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Bard;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;
// 两个同名枚举的数值不一样：Contracts 那个是 catalog 声明（Gcd/Ogcd/Item/Potion/Virtual），MemApi 那个是
// 提交时告诉宿主的种类（Action/Item/Potion）。两个都起别名。
using ContractsActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using MemApiActionKind = AEAssist4.Framework.MemApi.NativeActionKind;

namespace AEAssist4.CombatRoutine.Tests;

// 模拟战斗世界：时间由虚拟时钟推进、帧内外读数同源、分区失败不伪装成空集合、
// 提交过的动作在世界上留下后果并且按虚拟时间恢复。
public sealed class SimulatedCombatWorldTests
{
    // 无捕获的 lambda 虽然由编译器缓存，但这里是"稳态零分配"的断言，别把这份信任押在缓存实现上。
    private static readonly Action<CombatFrame> Noop = static _ => { };

    private const uint BurstShotId = 16495;
    private const uint RagingStrikesId = 101;
    private const uint PotionId = 49235;
    private const ulong PlayerObjectId = 1;
    private const ulong TargetObjectId = 7;

    // 一个可打的目标：敌对、可选中、没死、有血量（`ApplyDamage` 只动声明了血量的实体）。
    private static SimEntity Dummy(ulong objectId, uint hp = 10_000) =>
        DummyAt(objectId, Vector3.Zero, hp);

    // 同一份假人，位置可挪：射程判定要看玩家与目标的距离，不能让人和怪永远叠在原点。
    private static SimEntity DummyAt(ulong objectId, Vector3 position, uint hp = 10_000) =>
        new(new EntitySnapshot(objectId, 1, CombatEntityCategory.Hostile, position, 1, 0, null, null, null, null,
            true, true, false, true, hp, hp, null, null, null), "Training Dummy");

    // 帧时间戳与虚拟时钟同源：不是"帧时间轴自有一套、时钟另有一套"。
    [Fact]
    public void FrameTimestampAndVirtualClockAreTheSameSource()
    {
        var world = new SimulatedCombatWorld();
        var publisher = new CombatFramePublisher(world, new TargetMemory());

        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.Equal(world.MonotonicTimeMs, frame.Header.SampledAtMs);
            Assert.Equal(world.Clock.ElapsedMs, frame.Header.SampledAtMs);
        }));

        world.Advance(5_000);
        Assert.Equal(5_000, world.MonotonicTimeMs);
        Assert.True(publisher.TryPublish(frame => Assert.Equal(5_000, frame.Header.SampledAtMs)));
    }

    // 推进量与期间渲染多少帧无关：推进是显式动作，不是「每帧涨一点」。同一串推进（5 × 1000ms），
    // 每步渲染 1 帧与 100 帧的读数序列完全一样。
    [Fact]
    public void AdvanceIsIndependentOfRenderedFrameCount()
    {
        var few = RenderWhileAdvancing(framesPerAdvance: 1);
        var many = RenderWhileAdvancing(framesPerAdvance: 100);

        Assert.Equal(5, few.Count);
        Assert.Equal(500, many.Count);
        Assert.Equal([1_000L, 2_000L, 3_000L, 4_000L, 5_000L], few);
        Assert.Equal(few.Distinct(), many.Distinct());
        Assert.Equal(few[^1], many[^1]);

        static List<long> RenderWhileAdvancing(int framesPerAdvance)
        {
            var world = new SimulatedCombatWorld();
            var publisher = new CombatFramePublisher(world, new TargetMemory());
            var timestamps = new List<long>();
            for (var step = 0; step < 5; step++)
            {
                world.Advance(1_000);
                for (var frameIndex = 0; frameIndex < framesPerAdvance; frameIndex++)
                    Assert.True(publisher.TryPublish(frame => timestamps.Add(frame.Header.SampledAtMs)));
            }
            return timestamps;
        }
    }

    // SourceLoss：每个分区都报"读不到"，没有一个分区被填成空集合——空集合会被读成"确实没有"。
    [Fact]
    public void SourceLossFailsEveryPartitionInsteadOfReportingEmptyOnes()
    {
        var world = new SimulatedCombatWorld();
        world.SetSourceLoss(true);

        Assert.Null(world.ReadPlayer());
        Assert.False(world.TryReadCurrentTarget(out _));
        Assert.False(world.TryReadGauge(out _));
        Assert.False(world.TryReadEncounter(out _));
        Assert.False(world.TryReadUserTargetObservation(out _));

        Span<EntitySnapshot> entities = stackalloc EntitySnapshot[8];
        Span<PartyMemberSnapshot> party = stackalloc PartyMemberSnapshot[8];
        Span<StatusSnapshot> statuses = stackalloc StatusSnapshot[8];
        Assert.False(world.TryCopyEntities(entities, out var entityCount));
        Assert.False(world.TryCopyParty(party, out var partyCount));
        Assert.False(world.TryCopyStatuses(statuses, out var statusCount));
        Assert.Equal(0, entityCount);
        Assert.Equal(0, partyCount);
        Assert.Equal(0, statusCount);

        var entries = new[] { new ActionSamplerEntry(new("burst-shot"), 16495, (byte)ContractsActionKind.Gcd, (byte)ActionTargetCompatibility.Hostile, true) };
        var states = new ActionStateSnapshot[entries.Length];
        Assert.False(world.TryCopyActionStates(entries, states, out _));

        var events = new CombatEvent[8];
        Assert.Equal(0, world.CopyEvents(0, 100, events, out var loss));
        Assert.Equal(EventLossKind.Unavailable, loss.Kind);

        // 分区读不到 → 发布器判定采样不连贯、整帧跳过，而不是发出一批空集合。
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        Assert.False(publisher.TryPublish(_ => { }));
        Assert.Equal(1, publisher.Diagnostics.SkippedNoPlayer);
    }

    // 时间真的走到能让 GCD 周期号前进：读数由复唱组派生，所以 GCD 必须真的打出去、真的走到复唱结束
    // （读数是常量的话周期号照样上不去）。接线与 `CombatRoutineService` 一致：帧给时刻、`IMemApiAction` 给读数。
    [Fact]
    public void AdvancedTimeActuallyMovesTheGcdCycleTracker()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Gcd(BurstShotId));
        world.SetEntities([Dummy(TargetObjectId)]);
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        var tracker = new GcdCycleTracker();
        var submitted = 0;

        // 30 秒，每步 500ms。单步推进量必须大于 GcdCycleTracker 的 250ms 新周期阈值。
        for (var step = 0; step < 60; step++)
        {
            world.Advance(500);
            // 每 5 步（2.5 秒 = 一个 GCD）打一发。打不出去直接断言掉——那说明复唱没走完。
            if (step % 5 == 4)
            {
                Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
                submitted++;
            }

            Assert.True(publisher.TryPublish(frame =>
                tracker.Advance(frame.Header.SampledAtMs, world.GetRemainingGCDMs(), world.GetGCDDurationMs())));
        }

        Assert.Equal(12, submitted);
        Assert.True(tracker.Cycle > 10, $"推进 30 秒后 GCD 周期号应当 > 10，实际是 {tracker.Cycle}");
    }

    // 帧外标量与帧里的分区同源：不存在"帧里说在战斗中、帧外读数说不在"。
    [Fact]
    public void FrameExternalScalarsShareTheFrameState()
    {
        var world = new SimulatedCombatWorld();
        Assert.True(world.IsInCombat);
        Assert.Equal(true, world.ReadPlayer()!.Value.InCombat);
        Assert.False(world.IsPlayerDead);

        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = false });
        Assert.False(world.IsInCombat);
        Assert.Equal(false, world.ReadPlayer()!.Value.InCombat);

        world.SetPlayer(world.Player with { IsDead = true });
        Assert.True(world.IsPlayerDead);
        Assert.True(world.ReadPlayer()!.Value.IsDead);
    }

    // 未声明的动作报不可用，不假定就绪——假就绪留着的话 false 分支永远验不到。
    [Fact]
    public void UndeclaredActionsAreUnavailable()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Gcd(BurstShotId));

        var entries = new[]
        {
            new ActionSamplerEntry(new("burst-shot"), BurstShotId, (byte)ContractsActionKind.Gcd, (byte)ActionTargetCompatibility.Hostile, true),
            new ActionSamplerEntry(new("ladonsbite"), 25783, (byte)ContractsActionKind.Gcd, (byte)ActionTargetCompatibility.Hostile, true)
        };
        var states = new ActionStateSnapshot[entries.Length];
        Assert.True(world.TryCopyActionStates(entries, states, out var count));

        Assert.Equal(2, count);
        Assert.Equal(Availability.Available, states[0].Availability);
        Assert.True(states[0].IsUsable);
        // 未声明那一条整条报「读不到」：Availability 不是 Available 时，`ActionBlockedBy` 报 NotDeclared、
        // `ActionReady` 为 false、宿主 Freeze 拿不到 ResolvedId——三处口径自然一致。
        Assert.Equal(Availability.Unavailable, states[1].Availability);
        Assert.Null(states[1].ResolvedId);
        Assert.Null(states[1].IsUsable);
    }

    // ── 提交动作产生后果，时间让后果演化 ──────────────────────────────
    // 动作提交后同一查询必须反映冷却/资源消耗变化，避免 ACR 内的 CD/充能判断全部退化为恒就绪。

    // 提交一个已声明、当前就绪的 GCD：紧接着问同一个问题，答案必须变了；推进之后回到就绪。
    [Fact]
    public void SubmittingAGcdChangesTheAnswersAndRecoversWithTime()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(BurstShotId));

        Assert.True(world.IsReady(BurstShotId));
        Assert.Equal(0f, world.GetRemainingGCDMs());
        var before = world.ReadActionSequence();

        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        Assert.False(world.IsReady(BurstShotId));
        Assert.False(world.IsActionOffCooldown(BurstShotId));
        Assert.Equal(2_500f, world.GetRemainingGCDMs());
        Assert.Equal(2_500f, world.GetGCDDurationMs());
        Assert.Equal(0u, world.CurrentCharges(BurstShotId));
        // 序号推进了，而且报得出来是哪个动作——帧侧的事件来源就靠它。
        var after = world.ReadActionSequence();
        Assert.True(after.Advanced);
        Assert.Equal(BurstShotId, after.ActionId);
        Assert.NotEqual(before.Sequence, after.Sequence);

        world.Advance(2_499);
        Assert.False(world.IsReady(BurstShotId));
        Assert.Equal(1f, world.GetRemainingGCDMs());

        world.Advance(1);
        Assert.True(world.IsReady(BurstShotId));
        Assert.Equal(0f, world.GetRemainingGCDMs());
        Assert.Equal(1u, world.CurrentCharges(BurstShotId));
    }

    // 咏唱速度缩放读条：2000ms 的读条在 1162 咏唱速度下是 1932ms（与 GCD 同一套满级等级修正）。
    [Fact]
    public void SpellSpeedShortensCastTime()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(BurstShotId, castMs: 2_000, animationLockMs: 0));
        world.SetSpellSpeed(1_162);

        Assert.Equal(1_932, world.GetCastTimeMs(BurstShotId));
        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(1_932, world.CastRemainingMs);
    }

    // 军神的赞美歌：每层 Repertoire 让 GCD 缩短 4%（2 层 = 8%，2500 → 2300）。这一发自己还会把层数加到 3，
    // 但已经落定的复唱组时长不能被事后重算，所以读组里的 `PerChargeMs` 而不是当前层数。
    // 真机军神段 GCD 2410 → 2310/2220/2120/2020，正是每层 4%。
    [Fact]
    public void RepertoireStacksShortenTheGcdByFourPercentEach()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(BurstShotId, animationLockMs: 0));
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.ArmysPaeon, 30_000, 2, 0,
                BardCoda.None, BardCoda.None, BardCoda.None)));

        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        Assert.Equal(2_300f, world.GetGCDDurationMs());
        Assert.Equal(2_300, world.GetRecastTime(BurstShotId).TotalMilliseconds);
        Assert.Equal(2_300f, world.GetRemainingGCDMs());
    }

    // 放浪神的小步舞曲的诗心是 Pitch Perfect 的档数，不是速度：真机上这一段的 GCD 仍是 2410/2500。
    [Fact]
    public void MinuetRepertoireDoesNotShortenTheGcd()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(BurstShotId, animationLockMs: 0));
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 30_000, 2, 0,
                BardCoda.None, BardCoda.None, BardCoda.None)));

        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        Assert.Equal(2_500f, world.GetGCDDurationMs());
        Assert.Equal(2_500, world.GetRecastTime(BurstShotId).TotalMilliseconds);
    }

    // 78 级特性「军神的赞美歌效果提高」（Action 200286）：在军神歌里带着诗心换歌时给「军神的加护」。
    // 曲线按官方 Job Guide 7.5：1/2/3/4 层 = 1%/2%/4%/12%（4 层：2500 → 2200）。这是 7.0 歌轴
    // 「旅→贤→军」把 120 秒爆发压在军神收尾上的那条机制：换歌那 10 秒正好是团辅窗口。
    [Fact]
    public void SwitchingOutOfPaeonGrantsArmysMuseAtTwelvePercentAtFourStacks()
    {
        var world = ReadyWorld(
            SimulatedActionSpec.Gcd(BurstShotId, animationLockMs: 0),
            BardActionTable.BardDefaults.Single(s => s.ActionId == 116),   // armys-paeon
            BardActionTable.BardDefaults.Single(s => s.ActionId == 114));  // mages-ballad
        world.SetPlayerLevel(100);
        SetBardSong(world, BardSong.ArmysPaeon, repertoire: 4);

        Assert.True(world.TryUseAction(114, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        world.Advance(1_000);
        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(2_200f, world.GetGCDDurationMs());

        // 加护到期（10 秒）之后回到基准。
        world.Advance(10_000);
        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(2_500f, world.GetGCDDurationMs());
    }

    // 1 层诗心换歌 = 1%：2500 → 2475。加护的层数取换歌那一刻的诗心，不随后续判定变。
    [Fact]
    public void OneRepertoireStackGivesOnePercentMuse()
    {
        var world = ReadyWorld(
            SimulatedActionSpec.Gcd(BurstShotId, animationLockMs: 0),
            BardActionTable.BardDefaults.Single(s => s.ActionId == 116),
            BardActionTable.BardDefaults.Single(s => s.ActionId == 114));
        world.SetPlayerLevel(100);
        SetBardSong(world, BardSong.ArmysPaeon, repertoire: 1);

        Assert.True(world.TryUseAction(114, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        world.Advance(1_000);
        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(2_475f, world.GetGCDDurationMs());
    }

    // 没有诗心时换歌不给加护（特性原文"身上有诗心"）；重唱军神自己也不是"换歌"。
    [Fact]
    public void MuseNeedsRepertoireAndADifferentSong()
    {
        var world = ReadyWorld(
            SimulatedActionSpec.Gcd(BurstShotId, animationLockMs: 0),
            BardActionTable.BardDefaults.Single(s => s.ActionId == 116),
            BardActionTable.BardDefaults.Single(s => s.ActionId == 114));
        world.SetPlayerLevel(100);
        SetBardSong(world, BardSong.ArmysPaeon, repertoire: 0);
        Assert.True(world.TryUseAction(114, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        world.Advance(1_000);
        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(2_500f, world.GetGCDDurationMs());

        var sameSong = ReadyWorld(
            SimulatedActionSpec.Gcd(BurstShotId, animationLockMs: 0),
            BardActionTable.BardDefaults.Single(s => s.ActionId == 116));
        sameSong.SetPlayerLevel(100);
        SetBardSong(sameSong, BardSong.ArmysPaeon, repertoire: 4);
        Assert.True(sameSong.TryUseAction(116, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        sameSong.Advance(1_000);
        Assert.True(sameSong.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(2_500f, sameSong.GetGCDDurationMs());
    }

    // 军神歌自然到期（没换歌）本身不给加速，但把当时的诗心存成 Army's Ethos（30 秒）：之后唱贤者歌照样
    // 拿到同层数的 Muse（Job Guide 7.5：1933 = 30s，xref `docs/ffxiv-brd-pve.md:135`）。这是「把 Muse 推迟到
    // 团辅窗口」的唯一途径；没有它，「晚点切歌」在推演里严格劣于「立刻切歌」。
    [Fact]
    public void PaeonExpiringNaturallyBanksArmysEthosForTheNextSongSwitch()
    {
        var world = ReadyWorld(
            SimulatedActionSpec.Gcd(BurstShotId, animationLockMs: 0),
            BardActionTable.BardDefaults.Single(s => s.ActionId == 116),   // armys-paeon
            BardActionTable.BardDefaults.Single(s => s.ActionId == 114),   // mages-ballad
            BardActionTable.BardDefaults.Single(s => s.ActionId == 3559)); // wanderers-minuet
        world.SetPlayerLevel(100);
        SetBardSong(world, BardSong.ArmysPaeon, repertoire: 4, remainingMs: 1_000);

        // 到期这一刻：诗心归零、不给加速（Muse 只由"唱贤者歌/放浪神歌"这个动作给）。
        world.Advance(1_000);
        Assert.Equal(0, world.ReadRepertoire());
        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(2_500f, world.GetGCDDurationMs());

        // 30 秒内唱贤者歌 → 按 Ethos 存下来的 4 层给 Muse（2500 → 2200）。
        world.Advance(2_500);
        Assert.True(world.TryUseAction(114, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        world.Advance(1_000);
        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(2_200f, world.GetGCDDurationMs());

        // Muse 10 秒到期之后回到基准。
        world.Advance(10_000);
        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(2_500f, world.GetGCDDurationMs());

        // Ethos 已经被那次换歌用掉：再唱放浪神歌不会又给一次 Muse（"一次换歌换一次 Muse"）。
        world.Advance(2_500);
        Assert.True(world.TryUseAction(3559, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        world.Advance(1_000);
        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(2_500f, world.GetGCDDurationMs());
    }

    // Army's Ethos 只活 30 秒（官方词条）：超过这个窗口再切歌，Muse 就没有了。
    [Fact]
    public void ArmysEthosExpiresAfterThirtySecondsWithoutASwitch()
    {
        var world = ReadyWorld(
            SimulatedActionSpec.Gcd(BurstShotId, animationLockMs: 0),
            BardActionTable.BardDefaults.Single(s => s.ActionId == 116),
            BardActionTable.BardDefaults.Single(s => s.ActionId == 114));
        world.SetPlayerLevel(100);
        SetBardSong(world, BardSong.ArmysPaeon, repertoire: 3, remainingMs: 1_000);

        world.Advance(1_000);      // 到期 → Ethos(3 层) 起算 30 秒
        world.Advance(30_000);     // 正好到期
        Assert.True(world.TryUseAction(114, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        world.Advance(1_000);
        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(2_500f, world.GetGCDDurationMs());
    }

    // 复唱条攒满之后再打，下一发的间隔必须还是一整格。若拿 `旧Total − 新perCharge` 当已过去量就会提前：
    // 军神加速 2 层→4 层处会出现 1900ms（2100 − 200）的间隔，`--ai-run` 的 2100..2700 断言会红。
    [Fact]
    public void GcdCastAfterAFullRecastStillTakesOneWholeGcd()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(BurstShotId, animationLockMs: 0));
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.ArmysPaeon, 30_000, 2, 0,
                BardCoda.None, BardCoda.None, BardCoda.None)));

        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(2_300f, world.GetRemainingGCDMs());

        // 攒满 + 加速从 2 层升到 4 层（2300 → 2100）之后再打。
        world.Advance(20_000);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.ArmysPaeon, 30_000, 4, 0,
                BardCoda.None, BardCoda.None, BardCoda.None)));
        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(2_100f, world.GetRemainingGCDMs());
    }

    // 三首战歌都按歌自己的 3 秒计时器给诗心：80% 用"每 5 次成功 4 次"的确定性节拍近似。
    [Fact]
    public void SongTickGrantsRepertoireEveryThreeSeconds()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(BurstShotId));
        SetBardSong(world, BardSong.ArmysPaeon);

        world.Advance(2_999);
        Assert.Equal(0, world.ReadRepertoire());
        world.Advance(1);
        Assert.Equal(1, world.ReadRepertoire());
        world.Advance(3_000);
        Assert.Equal(2, world.ReadRepertoire());
    }

    // 放浪神的诗心上限 3：15 秒里的 4 次成功也只攒到 3。
    [Fact]
    public void MinuetSongTicksStopAtThree()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(BurstShotId));
        SetBardSong(world, BardSong.WanderersMinuet);

        world.Advance(15_000);
        Assert.Equal(3, world.ReadRepertoire());
    }

    // 贤者的诗心不显示层数，而是每次成功判定把碎心箭那一组的复唱往前推 7.5 秒。
    [Fact]
    public void BalladSongTickReducesHeartbreakRecast()
    {
        var world = ReadyWorld(SimulatedActionSpec.Ogcd(36975, recastMs: 15_000) with
        {
            Level = 92,
            Charges = 3,
            RecastGroup = 9
        });
        world.SetPlayerLevel(100);
        SetBardSong(world, BardSong.MagesBallad);

        Assert.True(world.TryUseAction(36975, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(15_000f, world.GetNextChargeMs(36975));

        world.Advance(3_000);
        // 正常走 3 秒应剩 12000；一次诗心判定再推 7500 → 4500。
        Assert.Equal(4_500f, world.GetNextChargeMs(36975));
    }

    // 九天连箭的额外诗心只在有歌时发生（客户端说明："处于战歌状态中时，对自身附加诗心"）。
    [Fact]
    public void EmpyrealArrowGrantsRepertoireOnlyWhileASongIsUp()
    {
        // 用 `BardDefaults` 里那条（带 `GaugeEffects` 与条件），而不是现造一条不带效果的规格。
        var spec = BardActionTable.BardDefaults.Single(s => s.ActionId == 3558);
        var withoutSong = ReadyWorld(spec);
        withoutSong.SetPlayerLevel(100);
        Assert.True(withoutSong.TryUseAction(3558, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(0, withoutSong.ReadRepertoire());

        var withSong = ReadyWorld(spec);
        withSong.SetPlayerLevel(100);
        SetBardSong(withSong, BardSong.WanderersMinuet);
        Assert.True(withSong.TryUseAction(3558, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(1, withSong.ReadRepertoire());
    }

    // 满层诗心不阻止灵魂之声；自然判定和九天连箭都必须如此。
    [Theory]
    [InlineData(BardSong.ArmysPaeon, 4)]
    [InlineData(BardSong.WanderersMinuet, 3)]
    public void CappedRepertoireStillGrantsSoulVoice(BardSong song, int cap)
    {
        var world = ReadyWorld(BardActionTable.BardDefaults.Single(s => s.ActionId == 3558));
        world.SetPlayerLevel(100);
        SetBardSong(world, song, (byte)cap);
        world.DeclareProcScript(new SimulatedProcScript(repertoirePerSong: [[true]]));
        world.Advance(3_000);
        Assert.Equal(cap, world.ReadRepertoire());
        Assert.Equal(5, world.ReadSoulVoice());
        Assert.True(world.TryUseAction(3558, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(cap, world.ReadRepertoire());
        Assert.Equal(10, world.ReadSoulVoice());
    }

    // 贤者下九天连箭的减复唱必须提交当场兑现，不能等下一帧，也不能给可见诗心层数。
    [Fact]
    public void EmpyrealInBalladImmediatelyAdvancesTheBloodletterGroup()
    {
        var world = ReadyWorld(
            BardActionTable.BardDefaults.Single(s => s.ActionId == 3558),
            BardActionTable.BardDefaults.Single(s => s.ActionId == 36975));
        world.SetPlayerLevel(100);
        SetBardSong(world, BardSong.MagesBallad);
        Assert.True(world.TryUseAction(36975, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        world.Advance(600);
        Assert.Equal(14_400f, world.GetNextChargeMs(36975));
        Assert.True(world.TryUseAction(3558, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(6_900f, world.GetNextChargeMs(36975));
        Assert.Equal(0, world.ReadRepertoire());
        Assert.Equal(5, world.ReadSoulVoice());
        world.Advance(1);
        Assert.Equal(6_899f, world.GetNextChargeMs(36975));
    }

    // 直伤按当前增伤面板记账：Raging Strikes 在身时 220 × 1.15 = 253。
    [Fact]
    public void DirectDamageUsesTheLiveBuffMultiplier()
    {
        var world = ReadyWorld(
            SimulatedActionSpec.Gcd(16495, animationLockMs: 0) with { Level = 76, Potency = 220 },
            SimulatedActionSpec.Ogcd(101, recastMs: 120_000, animationLockMs: 0) with
            {
                Level = 4,
                AppliedStatuses = [new SimulatedAppliedStatus(125, 20_000)]
            });
        world.SetPlayerLevel(100);
        world.DeclareDamageModifiers(new SimulatedDamageModifier(125, SimulatedDamageSide.Player, 1.15f));

        Assert.True(world.TryUseAction(101, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs); // 等 125 落地再读实时倍率
        Assert.True(world.TryUseAction(16495, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        Assert.Equal(253, world.LastDamageAmount);
        Assert.Equal(253, world.TotalDamageDealt);
    }

    // DoT 锁面板：施加时 Raging 在身，buff 到期后每跳仍按 1.15 算；刷新时重拍，之后变回 1.0。
    [Fact]
    public void DotTicksUseTheSnapshotTakenWhenApplied()
    {
        var world = ReadyWorld(
            SimulatedActionSpec.Gcd(7406, animationLockMs: 0) with
            {
                Level = 64,
                Potency = 150,
                AppliedStatuses = [new SimulatedAppliedStatus(1200, 45_000, Potency: 20f)]
            },
            SimulatedActionSpec.Ogcd(101, recastMs: 120_000, animationLockMs: 0) with
            {
                Level = 4,
                AppliedStatuses = [new SimulatedAppliedStatus(125, 20_000)]
            });
        world.SetPlayerLevel(100);
        world.DeclareDamageModifiers(new SimulatedDamageModifier(125, SimulatedDamageSide.Player, 1.15f));

        Assert.True(world.TryUseAction(101, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs);
        Assert.True(world.TryUseAction(7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        world.Advance(3_000);
        Assert.Equal(23, world.LastDamageAmount);            // 20 × 1.15

        // 再过 18 秒：Raging 早已到期，但这条 DoT 的快照仍是 1.15。
        world.Advance(18_000);
        Assert.Equal(23, world.LastDamageAmount);

        // 刷新：新快照按当下的（无 buff）面板，下一跳回到 20。
        Assert.True(world.TryUseAction(7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        world.Advance(3_000);
        Assert.Equal(20, world.LastDamageAmount);
    }

    // DoT 是目标身上的全局 3 秒节拍，不是每条 DoT 从施加时刻起算：1 秒时补的 DoT 在 3 秒整
    // 就跳第一跳（真机服务器统一结算），4~5 秒之间没有第二跳，6 秒才跳第二跳。
    [Fact]
    public void DotTicksFollowTheGlobalThreeSecondClock()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(7406, animationLockMs: 0) with
        {
            Level = 64,
            Potency = 150,
            AppliedStatuses = [new SimulatedAppliedStatus(1200, 45_000, Potency: 20f)]
        });
        world.SetPlayerLevel(100);

        world.Advance(1_000);
        Assert.True(world.TryUseAction(7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        world.Advance(2_000);                                    // t=3000：全局第一跳
        Assert.Equal(20d, world.PotencyByStatus.GetValueOrDefault(1200u));
        world.Advance(2_000);                                    // t=5000：没有跳
        Assert.Equal(20d, world.PotencyByStatus.GetValueOrDefault(1200u));
        world.Advance(1_000);                                    // t=6000：全局第二跳
        Assert.Equal(40d, world.PotencyByStatus.GetValueOrDefault(1200u));
    }

    // 时间轴声明不可选中期间 DoT 跳不结算，但目标仍在且 DoT 不被移除；
    // 对照臂（无不可选中窗）须四跳全落，以确认少跳确实来自窗口屏蔽。
    [Fact]
    public void DotTicksDoNotLandInsideADeclaredUntargetableWindow()
    {
        static SimulatedActionSpec Dot() =>
            SimulatedActionSpec.Gcd(7406, animationLockMs: 0) with
            {
                Level = 64,
                Potency = 150,
                AppliedStatuses = [new SimulatedAppliedStatus(1200, 45_000, Potency: 20f)]
            };

        static int TicksIn(SimulatedActionSpec dot)
        {
            var world = ReadyWorld(dot);
            world.Advance(500);
            Assert.True(world.TryUseAction(
                7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
            world.Advance(13_000);
            return world.DamageLog.Count(row => row.IsDot);
        }

        var withWindow = ReadyWorld(Dot());
        withWindow.SetSchedule(new FightSchedule([new FightSegment(4_000, 10_000, FightWindow.Untargetable)]));
        withWindow.Advance(500);
        Assert.True(withWindow.TryUseAction(
            7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        withWindow.Advance(13_000);
        Assert.Equal(2, withWindow.DamageLog.Count(row => row.IsDot));
        // 两跳各按快照的 20 威力结算，被压掉的中间两跳一分不进。
        Assert.Equal(40d, withWindow.PotencyByStatus.GetValueOrDefault(1200u));

        Assert.Equal(4, TicksIn(Dot()));
    }

    // `UntargetableMs` 是 DoT 覆盖率分母要用的那本账：只有「目标在、但选不中」那段跳不结算，锁行动与
    // 死亡那两段照跳。同一条轴三段各 6 秒 ⇒ 被迫空转 18 000、不可选中 6 000。拿被迫空转当排除集会把这
    // 12 秒的白送时长也算进分母，读数虚高。
    [Fact]
    public void UntargetableMsCountsOnlyTheUntargetableSegmentNotTheWholeForcedIdle()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(BurstShotId));
        world.SetSchedule(new FightSchedule([
            new FightSegment(1_000, 7_000, FightWindow.Untargetable),
            new FightSegment(7_000, 13_000, FightWindow.ActionLocked),
            new FightSegment(13_000, 19_000, FightWindow.PlayerDead)]));
        world.Advance(20_000);

        Assert.Equal(18_000L, world.ForcedIdleMs);
        Assert.Equal(6_000L, world.UntargetableMs);
    }

    // DoT 存量 = 「还没跳的每一跳按快照折算成期望伤害」，45 秒 = 15 跳。它是 iron-jaws 收益的唯一计价
    // 口径：刷新后按新快照重算全部剩余跳数（规划器的估值就靠这个存量把差价补回来，见 `Rollout.cs`）。
    [Fact]
    public void RemainingDotExpectedDamageCountsTheTicksStillToCome()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(7406, animationLockMs: 0) with
        {
            Level = 64,
            Potency = 150,
            AppliedStatuses = [new SimulatedAppliedStatus(1200, 45_000, Potency: 20f)]
        });
        world.SetPlayerLevel(100);

        Assert.Equal(0d, world.RemainingDotExpectedDamage);
        Assert.True(world.TryUseAction(7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs); // 等 0.3s 状态落地
        var applied = world.RemainingDotExpectedDamage;
        Assert.True(applied > 0);

        var before = world.TotalExpectedDamage;
        world.Advance(3_000);                                    // 全局第一跳
        var tick = world.TotalExpectedDamage - before;
        Assert.True(tick > 0);
        // 15 跳 → 14 跳，且每一跳的期望与刚跳掉的那一跳逐位相同（同一份快照）。
        Assert.Equal(14d * tick, world.RemainingDotExpectedDamage, 6);
        Assert.True(world.RemainingDotExpectedDamage < applied);
    }

    // 刷新 = 用新的剩余时间重算存量。还剩 2 跳时打 iron-jaws，存量从 2 跳变回 15 跳；
    // 目标身上没有那条 DoT 时 iron-jaws 不铺（`RefreshOnly`），存量不动。
    [Fact]
    public void IronJawsRevaluesTheRemainingDotInventory()
    {
        var world = ReadyWorld(
            SimulatedActionSpec.Gcd(7406, animationLockMs: 0) with
            {
                Level = 64,
                Potency = 150,
                AppliedStatuses = [new SimulatedAppliedStatus(1200, 45_000, Potency: 20f)]
            },
            SimulatedActionSpec.Gcd(3560, animationLockMs: 0) with
            {
                Level = 56,
                Potency = 100,
                AppliedStatuses =
                [
                    new SimulatedAppliedStatus(1200, 45_000, Potency: 20f, RefreshOnly: true),
                    new SimulatedAppliedStatus(1201, 45_000, Potency: 25f, RefreshOnly: true)
                ]
            });
        world.SetPlayerLevel(100);

        Assert.True(world.TryUseAction(7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs); // 等 0.3s 状态落地
        world.Advance(39_000);                                   // 还剩 6 秒 = 2 跳
        var before = world.RemainingDotExpectedDamage;
        Assert.True(before > 0);

        Assert.True(world.TryUseAction(3560, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs); // 等 0.3s 状态落地
        // 2 跳 → 15 跳，快照没变，所以正好是 15/2 倍。
        Assert.Equal(15d * before / 2d, world.RemainingDotExpectedDamage, 6);
    }

    // 暴击/直击按发动率逐发判定（累加器节拍：50% = 隔一发、1/3 = 每 3 发一次）。
    [Fact]
    public void CriticalAndDirectHitsFollowTheHitRates()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(16495, animationLockMs: 0) with { Level = 76, Potency = 100 });
        world.SetPlayerLevel(100);
        world.SetHitRates(new SimulatedHitRates(CriticalHitRate: 0.5, CriticalHitMultiplier: 1.5,
            DirectHitRate: 1.0 / 3.0, DirectHitMultiplier: 1.25));

        Assert.True(world.TryUseAction(16495, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(100, world.LastDamageAmount);
        Assert.False(world.LastDamageWasCritical);

        world.Advance(2_500);
        Assert.True(world.TryUseAction(16495, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(150, world.LastDamageAmount);
        Assert.True(world.LastDamageWasCritical);

        world.Advance(2_500);
        Assert.True(world.TryUseAction(16495, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(125, world.LastDamageAmount);
        Assert.True(world.LastDamageWasDirectHit);

        // 原始威力 300；按实际判出的暴击/直击调整后是 100 + 150 + 125 = 375。
        Assert.Equal(300d, world.TotalPotency);
        Assert.Equal(375d, world.TotalAdjustedPotency);
    }

    // DoT 每跳也各自判暴击/直击——快照只锁增伤，不锁暴击结果。
    [Fact]
    public void DotTicksRollCriticalHitsPerTick()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(7406, animationLockMs: 0) with
        {
            Level = 64,
            AppliedStatuses = [new SimulatedAppliedStatus(1200, 45_000, Potency: 20f)]
        });
        world.SetPlayerLevel(100);
        world.SetHitRates(new SimulatedHitRates(CriticalHitRate: 0.5, CriticalHitMultiplier: 1.5,
            DirectHitRate: 0, DirectHitMultiplier: 1));

        Assert.True(world.TryUseAction(7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        world.Advance(3_000);
        Assert.Equal(20, world.LastDamageAmount);
        Assert.False(world.LastDamageWasCritical);

        world.Advance(3_000);
        Assert.Equal(30, world.LastDamageAmount);
        Assert.True(world.LastDamageWasCritical);
    }

    // 分段威力（线性）：绝峰箭按灵魂之声每一点 +7（20→140、25→175、40→280、100→700），
    // 判定用消耗之前的量谱。
    [Fact]
    public void ApexArrowPotencyScalesWithSoulVoice()
    {
        var apex = BardActionTable.BardDefaults.Single(s => s.ActionId == 16496);
        var world = ReadyWorld(apex);
        world.SetPlayerLevel(100);
        world.DeclareLinearPotencyScalings([.. BardActionTable.BardLinearPotencyScalings]);

        SetGaugeWithSoulVoice(world, 100);
        Assert.True(world.TryUseAction(16496, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(700, world.LastDamageAmount);

        world.Advance(2_500);
        SetGaugeWithSoulVoice(world, 40);
        Assert.True(world.TryUseAction(16496, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(280, world.LastDamageAmount);

        // 25 点：档表近似会算成 140（20 档），线性形式才是 175——这正是"每一点都涨"要建模的地方。
        world.Advance(2_500);
        SetGaugeWithSoulVoice(world, 25);
        Assert.True(world.TryUseAction(16496, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(175, world.LastDamageAmount);
    }

    // 完美音调按诗心档数取 100/220/360。
    [Fact]
    public void PitchPerfectPotencyScalesWithRepertoire()
    {
        var pitchPerfect = BardActionTable.BardDefaults.Single(s => s.ActionId == 7404);
        var world = ReadyWorld(pitchPerfect);
        world.SetPlayerLevel(100);
        world.DeclarePotencyScalings([.. BardActionTable.BardPotencyScalings]);
        SetBardSong(world, BardSong.WanderersMinuet, repertoire: 3);

        Assert.True(world.TryUseAction(7404, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(360, world.LastDamageAmount);
    }

    // 纷乱箭：下一发单体武器技能打 3 段（客户端说明："发动时造成3次伤害"）。
    // 段数是这一发的属性，每段各算一个伤害事件、各判一次暴击/直击；结算完成之后 128 才被消耗。
    [Fact]
    public void BarrageMakesTheNextSingleTargetWeaponSkillHitThreeTimes()
    {
        var world = ReadyWorld(
            BardActionTable.BardDefaults.Single(spec => spec.ActionId == 107),    // barrage
            BardActionTable.BardDefaults.Single(spec => spec.ActionId == 7409));  // refulgent-arrow
        world.SetPlayerLevel(100);
        world.DeclareHitScalings([.. BardActionTable.BardHitScalings]);

        Assert.True(world.TryUseAction(107, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs); // 等 0.3s 状态落地
        Assert.True(OwnsStatus(world, PlayerObjectId, 128));

        // oGCD 的动画锁还在：0.6 秒之后才轮得到 GCD。
        world.Advance(600);
        Assert.True(world.TryUseAction(7409, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        Assert.Equal(3, world.DamageEvents);
        Assert.Equal(840, world.TotalDamageDealt);           // 280 × 3
        Assert.Equal(840d, world.TotalPotency);
        Assert.Equal(840d, world.PotencyByAction[7409]);
        Assert.False(OwnsStatus(world, PlayerObjectId, 128));  // 这一发把纷乱箭吃掉
    }

    // FFLogs 双状态样本只移除纷乱箭；第二发才消耗保留的鹰眼。
    [Theory]
    [InlineData(7409u)]
    [InlineData(16494u)]
    public void BarrageTakesPriorityWithoutConsumingHawksEye(uint actionId)
    {
        var world = ReadyWorld(BardActionTable.BardDefaults.Single(s => s.ActionId == actionId));
        world.SetPlayerLevel(100);
        world.SetStatuses([
            new StatusSnapshot(PlayerObjectId, 128, PlayerObjectId, 10_000, 1),
            new StatusSnapshot(PlayerObjectId, 3861, PlayerObjectId, 30_000, 1)]);
        Assert.True(world.TryUseAction(actionId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.False(OwnsStatus(world, PlayerObjectId, 128));
        Assert.True(OwnsStatus(world, PlayerObjectId, 3861));
        world.Advance(2_500);
        Assert.True(world.TryUseAction(actionId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.False(OwnsStatus(world, PlayerObjectId, 3861));
        world.Advance(2_500);
        Assert.False(world.TryUseAction(actionId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
    }

    // 纷乱箭对 AoE 不是加段数，而是换威力：影噬箭 200 → 300（客户端说明原文）。
    // 把两条混成一条（也给影噬箭加 3 段）会让群怪循环凭空多出两倍段数，而伤害账面只会"更大"。
    [Fact]
    public void BarrageRaisesShadowbitePotencyInsteadOfAddingHits()
    {
        var world = ReadyWorld(
            BardActionTable.BardDefaults.Single(spec => spec.ActionId == 107),    // barrage
            BardActionTable.BardDefaults.Single(spec => spec.ActionId == 16494)); // shadowbite
        world.SetPlayerLevel(100);
        world.DeclareHitScalings([.. BardActionTable.BardHitScalings]);
        world.DeclarePotencyScalings([.. BardActionTable.BardPotencyScalings]);

        Assert.True(world.TryUseAction(107, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        world.Advance(600);
        Assert.True(world.TryUseAction(16494, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        Assert.Equal(1, world.DamageEvents);
        Assert.Equal(300, world.LastDamageAmount);
        Assert.Equal(300d, world.PotencyByAction[16494]);
        Assert.False(OwnsStatus(world, PlayerObjectId, 128));
    }

    // 鹰眼按 35% 真概率采样（`SimulatedProcSampler` 独立伯努利，键含动作自身提交次数），
    // 分别验证命中率、非固定第 3 次节拍以及同 seed 可复现 / 换 seed 不同。
    [Fact]
    public void HawksEyeProcIsSampledNotScheduledOnEveryThirdUse()
    {
        Assert.Equal(SampleHawksEye(seed: 1UL), SampleHawksEye(seed: 1UL));
        Assert.NotEqual(SampleHawksEye(seed: 1UL), SampleHawksEye(seed: 2UL));
    }

    private const int HawksEyeSamples = 40;

    // 连打 40 发爆裂箭（35%），返回"这一发是否挂上了鹰眼"。
    private static bool[] SampleHawksEye(ulong seed)
    {
        var world = ReadyWorld(BardActionTable.BardDefaults.Single(spec => spec.ActionId == 16495));
        world.SetPlayerLevel(100);
        world.DeclareProcSeed(seed);
        world.EnableStatusTimeline();

        var granted = new bool[HawksEyeSamples];
        var seen = 0;
        for (var use = 0; use < HawksEyeSamples; use++)
        {
            Assert.True(world.TryUseAction(16495, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
            var now = CountHawksEyeGrants(world);
            granted[use] = now > seen;
            seen = now;
            world.Advance(3_000);
        }

        var hits = 0;
        var matchesEveryThird = true;
        for (var use = 0; use < HawksEyeSamples; use++)
        {
            if (granted[use])
                hits++;
            // 确定性节拍是"每第 3 次成功提交"（1 起算），第一发必不挂。
            if (granted[use] != ((use + 1) % 3 == 0))
                matchesEveryThird = false;
        }

        // 40 × 0.35 = 14，σ = 3.0；±5 是 ±1.7σ，退化到"全给/全不给"或"退化成 0"都会红。
        Assert.InRange(hits, 9, 19);
        Assert.False(matchesEveryThird, "35% 被采样成'每第 3 次'说明节拍根本没被换掉。");
        return granted;
    }

    // 状态时间轴上这条鹰眼被挂上/刷新的次数（"移除"不算）。
    private static int CountHawksEyeGrants(SimulatedCombatWorld world)
    {
        var count = 0;
        foreach (var entry in world.StatusTimeline)
        {
            if (entry.StatusId == 3861 && entry.TargetObjectId == PlayerObjectId
                && entry.Change != DiagnosticStatusChange.Removed)
                count++;
        }

        return count;
    }

    // 威力账分两本：直伤按动作 id、DoT 按状态 id。两本加起来才是"这段推演的输出量"，
    // 而伤害合计是乘过增伤与暴击/直击之后的数——两者不该混成一个读数。
    [Fact]
    public void PotencyLedgerKeepsDirectHitsAndDotTicksSeparate()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(7406, animationLockMs: 0) with
        {
            Level = 64,
            Potency = 150,
            AppliedStatuses = [new SimulatedAppliedStatus(1200, 45_000, Potency: 20f)]
        });
        world.SetPlayerLevel(100);

        Assert.True(world.TryUseAction(7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        world.Advance(3_000);

        Assert.Equal(150d, world.PotencyByAction[7406]);
        Assert.Equal(20d, world.PotencyByStatus[1200]);
        Assert.Equal(170d, world.TotalPotency);
        Assert.Equal(170d, world.DirectPotency + world.DotPotency);
        Assert.Equal(2, world.DamageEvents);                 // 直伤 1 段 + DoT 1 跳
        Assert.Equal(170, world.TotalDamageDealt);           // 无增伤、无暴击/直击节拍
        Assert.Equal(1.0, world.DamageCoefficient, 6);        // 每 1 点威力换回 1 点伤害
        // 没声明队伍、也没有增伤修正时增伤倍率恒 1：加权威力与原始威力逐位相同。
        Assert.Equal(170d, world.TotalWeightedPotency);
        // 计权威力再乘期望发动率：裸装面板暴击 5% / ×1.4、直击 0 ⇒ e = 1 + 0.05×0.4 = 1.02。
        Assert.Equal(173.4, world.TotalRatedPotency, 6);
        Assert.Equal(world.DirectPotency, world.WeightedDirectPotency);
        Assert.Equal(world.DotPotency, world.WeightedDotPotency);
    }

    // 判据的唯一乘区：支援窗里的一次直伤，加权威力 = 原始威力 × 1.15；信念/暴击/直击/DoT 速度都不进它。
    [Fact]
    public void WeightedPotencyMultipliesTheSupportWindowIntoDirectHits()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(16495, animationLockMs: 0) with { Level = 76, Potency = 100 });
        world.SetPlayerLevel(100);
        world.DeclareParty(SimulatedPartySpec.Default);

        world.Advance(5_000);                            // 第一段支援窗 [5s, 25s)
        Assert.True(world.TryUseAction(16495, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        Assert.True(world.PartySupportActive);
        Assert.Equal(100d, world.TotalPotency);
        Assert.Equal(115d, world.TotalWeightedPotency, 4);   // 100 × 1.15
        Assert.Equal(world.WeightedDirectPotency, world.TotalWeightedPotency);
        Assert.Equal(0d, world.WeightedDotPotency);
    }

    // DoT 的增伤在施加那一刻锁进快照：窗口里铺的 3 跳吃 1.15，窗口外铺的 3 跳一跳都不吃。
    // 两边跳数相同、原始威力相同，所以加权威力之比就是快照里那份倍率。
    [Fact]
    public void WeightedPotencyLocksTheSupportWindowIntoTheDotSnapshot()
    {
        var spec = SimulatedActionSpec.Gcd(9_101, animationLockMs: 0) with
        {
            Level = 64,
            AppliedStatuses = [new SimulatedAppliedStatus(9_102, 45_000, Potency: 20f)]
        };

        var inside = ReadyWorld(spec);
        inside.SetPlayerLevel(100);
        inside.DeclareParty(SimulatedPartySpec.Default);
        inside.Advance(5_000);
        Assert.True(inside.TryUseAction(9_101, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        inside.Advance(9_000);                           // 3 跳

        var outside = ReadyWorld(spec);
        outside.SetPlayerLevel(100);
        outside.DeclareParty(SimulatedPartySpec.Default);
        outside.Advance(25_000);                         // 第一段窗口刚结束
        Assert.True(outside.TryUseAction(9_101, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        outside.Advance(9_000);                          // 同样 3 跳（全局 3 秒节拍的相位差一跳）

        Assert.Equal(60d, inside.PotencyByStatus[9_102]);
        Assert.Equal(60d, outside.PotencyByStatus[9_102]);
        Assert.Equal(0d, inside.WeightedDirectPotency);
        Assert.Equal(0d, outside.WeightedDirectPotency);
        Assert.Equal(69d, inside.WeightedDotPotency, 4);   // 3 × 20 × 1.15
        Assert.Equal(60d, outside.WeightedDotPotency, 4);  // 3 × 20 × 1.00
        Assert.Equal(1.15, inside.WeightedDotPotency / outside.WeightedDotPotency, 6);
    }

    // 速度对 DoT 的加成：满级 1162 技能速度 → DoT 强度 1.034；直伤不吃它——
    // 直伤的速度收益已经以"GCD 更短、打更多发"的形式存在，再乘一次就是重复计入。
    [Fact]
    public void SkillSpeedMultipliesDotTicksButNotDirectHits()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(7406, animationLockMs: 0) with
        {
            Level = 64,
            Potency = 100,
            AppliedStatuses = [new SimulatedAppliedStatus(1200, 45_000, Potency: 20f)]
        });
        world.SetPlayerLevel(100);
        world.SetSkillSpeed(1_162);

        Assert.Equal(1.034, SimulatedCombatStats.DotSpeedMultiplier(1_162), 3);
        Assert.True(world.TryUseAction(7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(100, world.LastDamageAmount);            // 直伤不乘速度强度
        world.Advance(3_000);
        Assert.Equal(21, world.LastDamageAmount);             // 20 × 1.034 = 20.68 → 21
        Assert.Equal(120.68, world.TotalAdjustedPotency, 2);  // 直伤 100 + DoT 20.68
    }

    private static void SetGaugeWithSoulVoice(SimulatedCombatWorld world, byte soulVoice)
    {
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.None, 0, 0, soulVoice,
                BardCoda.None, BardCoda.None, BardCoda.None)));
    }

    // 面板属性 → 发动率/倍率（100 级公式）。这一条钉的是公式本身，不是某次推演的结果。
    [Fact]
    public void CombatStatsConvertToLevel100HitRates()
    {
        var stats = new SimulatedCombatStats(CriticalHit: 3_200, DirectHit: 2_000, Determination: 3_220);
        Assert.Equal(0.25, stats.CriticalHitRate, 6);          // INT(200×2780/2780)=200 → (200+50)/1000
        Assert.Equal(1.6, stats.CriticalHitMultiplier, 6);     // (200+1400)/1000
        Assert.Equal(0.312, stats.DirectHitRate, 6);           // INT(550×1580/2780)=312
        Assert.Equal(1.25, stats.DirectHitMultiplier, 6);      // 直击倍率恒定
        Assert.Equal(1.14, stats.DeterminationMultiplier, 6);  // INT(140×2780/2780)=140

        var baseStats = SimulatedCombatStats.Level100Base;
        Assert.Equal(0.05, baseStats.CriticalHitRate, 6);
        Assert.Equal(1.4, baseStats.CriticalHitMultiplier, 6);
        Assert.Equal(0, baseStats.DirectHitRate, 6);
        Assert.Equal(1.0, baseStats.DeterminationMultiplier, 6);
    }

    // 发动率增益：直伤在判定那一刻叠上去，DoT 走施加那一刻的快照——buff 中途来了不改已经在跳的 DoT，
    // 只有刷新才换率。这正是「爆发里挂 DoT」值钱的原因。
    [Fact]
    public void RateBuffsApplyLiveToDirectHitsAndSnapshotForDots()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(7406, animationLockMs: 0) with
        {
            Level = 64,
            Potency = 150,
            AppliedStatuses = [new SimulatedAppliedStatus(1200, 45_000, Potency: 20f)]
        });
        world.SetPlayerLevel(100);
        world.SetHitRates(new SimulatedHitRates(0, 1.4, 0, 1.25));
        world.DeclareRateModifiers(new SimulatedRateModifier(
            SimulatedActionCondition.GaugeAtLeast(SimulatedGaugeField.SoulVoice, 50), DirectHitRateBonus: 1.0));

        // 挂 DoT 时灵魂之声 0：这一条 DoT 的每一跳都不直击，哪怕中途把灵魂之声抬起来。
        Assert.True(world.TryUseAction(7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        world.Advance(3_000);
        Assert.Equal(20, world.LastDamageAmount);       // 灵魂之声 0 → 增益不成立 → 不直击

        SetGaugeWithSoulVoice(world, 50);
        world.Advance(3_000);
        Assert.Equal(20, world.LastDamageAmount);       // 快照：这一跳仍然不直击
        Assert.False(world.LastDamageWasDirectHit);

        // 直伤吃的是当时的率：灵魂之声 50 时同一发直接按 100% 直击算。
        world.Advance(60_000);                          // DoT 到期、复唱与动画锁都转好
        Assert.True(world.TryUseAction(7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.True(world.LastDamageWasDirectHit);
        Assert.Equal(188, world.LastDamageAmount);      // 150 × 1.25 = 187.5 → 188
    }

    // `TotalRatedPotency`：直伤取结算当帧的率、DoT 每跳取施加那一刻的快照率。
    [Fact]
    public void RatedPotencyUsesSettlementRatesForDirectHitsAndSnapshotRatesForDots()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(7406, animationLockMs: 0) with
        {
            Level = 64,
            Potency = 150,
            AppliedStatuses = [new SimulatedAppliedStatus(1200, 45_000, Potency: 20f)]
        });
        world.SetPlayerLevel(100);
        world.SetHitRates(new SimulatedHitRates(0, 1.4, 0, 1.25));
        world.DeclareRateModifiers(new SimulatedRateModifier(
            SimulatedActionCondition.GaugeAtLeast(SimulatedGaugeField.SoulVoice, 50), DirectHitRateBonus: 1.0));

        Assert.True(world.TryUseAction(7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(150d, world.TotalRatedPotency, 6);      // 率还是 0：e = 1
        Assert.Equal(150d, world.DirectPotency);

        world.Advance(3_000);
        Assert.Equal(170d, world.TotalRatedPotency, 6);      // DoT 快照率 0 → 这一跳 e = 1

        SetGaugeWithSoulVoice(world, 50);                    // 抬到 100% 直击
        world.Advance(3_000);
        Assert.Equal(190d, world.TotalRatedPotency, 6);      // 已在跳的 DoT 仍用快照率 0，不是当帧的 1.25

        world.Advance(60_000);                               // DoT 到期、复唱与动画锁转好
        var before = world.TotalRatedPotency;
        Assert.True(world.TryUseAction(7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(before + 187.5, world.TotalRatedPotency, 6);   // 直伤用当帧率：150 × 1.25
    }

    // 信念不进计权威力：同一发 100 威力在 3200/2000/3220 面板下 rated = 100×1.15×1.078 = 123.97，
    // 而 TotalExpectedDamage 再乘信念 1.14 = 141.3258——两本账的差就是信念那一份。
    [Fact]
    public void RatedPotencyFoldsHitRatesButNotDetermination()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(7406, animationLockMs: 0) with { Level = 64, Potency = 100 });
        world.SetPlayerLevel(100);
        world.SetCombatStats(new SimulatedCombatStats(CriticalHit: 3_200, DirectHit: 2_000, Determination: 3_220));

        Assert.True(world.TryUseAction(7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        // e = (1 + 0.25 × 0.6) × (1 + 0.312 × 0.25) = 1.15 × 1.078 = 1.2397
        Assert.Equal(123.97, world.TotalRatedPotency, 6);
        Assert.Equal(123.97 * 1.14, world.TotalExpectedDamage, 6);
        Assert.Equal(100d, world.TotalWeightedPotency, 6);   // TotalWeightedPotency 不受发动率影响
    }

    // 唱歌累积尾声：三种歌各给一种；重复唱不重复给。`CodaCount` 是从三个槽位派生的字段。
    [Fact]
    public void SongsAccumulateOneCodaEach()
    {
        var world = ReadyWorld(
            BardActionTable.BardDefaults.Single(s => s.ActionId == 114),    // 贤者的叙事谣 (mages-ballad) → Mage
            BardActionTable.BardDefaults.Single(s => s.ActionId == 116),    // 军神的赞美歌 (armys-paeon) → Army
            BardActionTable.BardDefaults.Single(s => s.ActionId == 3559));  // 放浪神的小步舞曲 (wanderers-minuet) → Wanderer
        world.SetPlayerLevel(100);

        Assert.True(world.TryUseAction(114, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        Assert.Equal(1, CodaCount(world));
        world.Advance(600);
        Assert.True(world.TryUseAction(116, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        Assert.Equal(2, CodaCount(world));
        world.Advance(600);
        Assert.True(world.TryUseAction(3559, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        Assert.Equal(3, CodaCount(world));
    }

    // 光明神的最终乐章：需要 ≥1 种尾声；按种类数给 2964/3863 的层数并清空尾声。
    [Fact]
    public void RadiantFinaleConsumesCodasAndWritesTheirCountIntoTheStatusStacks()
    {
        var world = ReadyWorld(
            BardActionTable.BardDefaults.Single(s => s.ActionId == 25785),
            BardActionTable.BardDefaults.Single(s => s.ActionId == 36977));
        world.SetPlayerLevel(100);
        world.DeclarePotencyScalings([.. BardActionTable.BardPotencyScalings]);
        world.DeclareDamageModifiers([.. BardActionTable.BardDamageModifiers]);

        // 没有尾声时不可用（真机发动条件）。
        Assert.False(world.IsReady(25785));

        SetGaugeWithCodas(world, 3);
        Assert.True(world.TryUseAction(25785, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs); // 等 0.3s 状态落地
        Assert.Equal(0, CodaCount(world));                                  // 全部消耗
        Assert.Equal(3, StatusStacks(world, PlayerObjectId, 2964));         // 伤害 +6%
        Assert.Equal(3, StatusStacks(world, PlayerObjectId, 3863));         // 返场余音 1100

        world.Advance(600);
        Assert.True(world.TryUseAction(36977, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        // 威力按尾声种类数取档；伤害还要乘 2964 的 +6%，所以这里断威力而不是伤害。
        Assert.Equal(1_100d, world.PotencyByAction[36977]);
    }

    // 光明神的最终乐章 +2%/层尾声：1 种 2%、3 种 6%。按层数的倍率读的是状态的 `Stacks`。
    [Fact]
    public void RadiantFinaleDamageBuffScalesWithCodaStacks()
    {
        var radiantFinale = BardActionTable.BardDefaults.Single(s => s.ActionId == 25785);
        var filler = SimulatedActionSpec.Gcd(9002, animationLockMs: 0) with { Potency = 100 };

        foreach (var (codas, expected) in new[] { (1, 102), (3, 106) })
        {
            var world = ReadyWorld(radiantFinale, filler);
            world.SetPlayerLevel(100);
            world.DeclareDamageModifiers([.. BardActionTable.BardDamageModifiers]);
            SetGaugeWithCodas(world, codas);

            Assert.True(world.TryUseAction(25785, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
            world.Advance(600);
            Assert.True(world.TryUseAction(9002, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
            Assert.Equal(expected, world.LastDamageAmount);
            Assert.Equal(0, CodaCount(world));
        }
    }

    // 贤者的叙事谣 2217：歌在唱时伤害 +1%（唱出去的那一发自己就挂上状态）。
    [Fact]
    public void MagesBalladRaisesDamageByOnePercent()
    {
        var world = ReadyWorld(
            BardActionTable.BardDefaults.Single(s => s.ActionId == 114),
            SimulatedActionSpec.Gcd(9003, animationLockMs: 0) with { Potency = 100 });
        world.SetPlayerLevel(100);
        world.DeclareDamageModifiers([.. BardActionTable.BardDamageModifiers]);

        Assert.True(world.TryUseAction(114, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs); // 等 0.3s 状态落地
        Assert.True(OwnsStatus(world, PlayerObjectId, 2217));
        world.Advance(600);
        Assert.True(world.TryUseAction(9003, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(101, world.LastDamageAmount);
    }

    private static void SetGaugeWithCodas(SimulatedCombatWorld world, int count)
    {
        var gauge = new BardGauge(BardSong.None, 0, 0, 0, BardCoda.None, BardCoda.None, BardCoda.None);
        if (count >= 1) gauge = gauge with { Coda1 = BardCoda.Wanderer };
        if (count >= 2) gauge = gauge with { Coda2 = BardCoda.Mage };
        if (count >= 3) gauge = gauge with { Coda3 = BardCoda.Army };
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, gauge));
    }

    private static int CodaCount(SimulatedCombatWorld world)
    {
        Assert.True(world.TryReadGauge(out var gauge));
        Assert.NotNull(gauge.Bard);
        var bard = gauge.Bard!.Value;
        var count = 0;
        if (bard.Coda1 != BardCoda.None) count++;
        if (bard.Coda2 != BardCoda.None) count++;
        if (bard.Coda3 != BardCoda.None) count++;
        return count;
    }

    private static int StatusStacks(SimulatedCombatWorld world, ulong targetObjectId, uint statusId)
    {
        Span<StatusSnapshot> buffer = stackalloc StatusSnapshot[16];
        if (!world.TryCopyStatuses(buffer, out var count))
            return 0;
        for (var index = 0; index < count; index++)
            if (buffer[index].TargetObjectId == targetObjectId && buffer[index].StatusId == statusId)
                return buffer[index].Stacks ?? 1;
        return 0;
    }

    // 把量谱铺成指定战歌与诗心（只铺量谱，不铺复唱/状态）。
    private static void SetBardSong(SimulatedCombatWorld world, BardSong song, byte repertoire = 0, long remainingMs = 45_000)
    {
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(song, remainingMs, repertoire, 0,
                BardCoda.None, BardCoda.None, BardCoda.None)));
    }

    // oGCD 走自己的复唱组：GCD 在转不影响它，反过来也一样。它自己的复唱走完才回来。
    [Fact]
    public void SubmittingAnOgcdUsesItsOwnRecastGroup()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(BurstShotId, animationLockMs: 0), SimulatedActionSpec.Ogcd(RagingStrikesId, recastMs: 60_000, animationLockMs: 0));
        Assert.True(world.TryUseAction(RagingStrikesId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        Assert.False(world.IsReady(RagingStrikesId));
        Assert.Equal(60_000f, world.GetCooldownMs(RagingStrikesId));
        Assert.Equal(60_000, world.GetRecastTime(RagingStrikesId).TotalMilliseconds);
        // 它没碰 GCD 组，另一个动作照样就绪。
        Assert.True(world.IsReady(BurstShotId));

        world.Advance(30_000);
        Assert.Equal(30_000f, world.GetCooldownMs(RagingStrikesId));
        world.Advance(30_000);
        Assert.True(world.IsReady(RagingStrikesId));
        Assert.Equal(0f, world.GetCooldownMs(RagingStrikesId));
    }

    // 两层充能：用掉一层之后"还要多久能用"是 0（现在就能按），"还要多久再攒一层"才是单层时长。
    // 这是复唱口径的核心断言——拿 Total − Elapsed 当剩余的话，这里会报 30 秒，而动作其实立刻可用。
    [Fact]
    public void TwoChargeActionReportsZeroCooldownWhileAChargeRemains()
    {
        var charged = SimulatedActionSpec.Ogcd(RagingStrikesId, recastMs: 30_000, animationLockMs: 0) with { Charges = 2 };
        var world = ReadyWorld(charged);
        Assert.Equal(2, world.MaxCharges(RagingStrikesId));
        Assert.Equal(2u, world.CurrentCharges(RagingStrikesId));

        Assert.True(world.TryUseAction(RagingStrikesId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        Assert.Equal(1u, world.CurrentCharges(RagingStrikesId));
        Assert.Equal(0f, world.GetCooldownMs(RagingStrikesId));
        Assert.Equal(30_000f, world.GetNextChargeMs(RagingStrikesId));
        Assert.True(world.IsReady(RagingStrikesId));

        // 再打一发就用掉最后一层：这时"还要多久能用"才真的开始倒计时。
        Assert.True(world.TryUseAction(RagingStrikesId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(0u, world.CurrentCharges(RagingStrikesId));
        Assert.Equal(30_000f, world.GetCooldownMs(RagingStrikesId));
        Assert.Equal(30_000f, world.GetNextChargeMs(RagingStrikesId));

        world.Advance(30_000);
        Assert.Equal(1u, world.CurrentCharges(RagingStrikesId));
        Assert.Equal(0f, world.GetCooldownMs(RagingStrikesId));
        Assert.Equal(30_000f, world.GetNextChargeMs(RagingStrikesId));
        Assert.True(world.IsReady(RagingStrikesId));
    }

    // 失败的提交不改任何状态：未声明、资源不足、目标已死、目标解析不到各一条。
    // "什么都没做但报成功"会让调用方以为发出去了，那是最坏的一种模拟；"改了一半"同理。
    [Fact]
    public void FailedSubmissionsChangeNothing()
    {
        var expensive = SimulatedActionSpec.Gcd(BurstShotId) with { ResourceCost = 20_000 };
        var world = ReadyWorld(expensive, SimulatedActionSpec.Ogcd(RagingStrikesId));
        world.SetEntities([Dummy(TargetObjectId), Dummy(8, hp: 100)]);
        Assert.True(world.ApplyDamage(8, 100));

        var sequenceBefore = world.ReadActionSequence().Sequence;

        var undeclared = world.TryUseAction(999, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId));
        Assert.False(undeclared.Succeeded);
        Assert.Contains("999", undeclared.FailureReason);

        var poor = world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId));
        Assert.False(poor.Succeeded);
        Assert.Equal(BurstShotId, world.LastFailureActionId);

        var dead = world.TryUseAction(RagingStrikesId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(8));
        Assert.False(dead.Succeeded);

        var missing = world.TryUseAction(RagingStrikesId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(1234));
        Assert.False(missing.Succeeded);

        // 四次失败之后读数一个字都没动：序号、GCD、复唱组、资源。
        Assert.Equal(sequenceBefore, world.ReadActionSequence().Sequence);
        Assert.Equal(0f, world.GetRemainingGCDMs());
        Assert.Equal(0f, world.GetCooldownMs(RagingStrikesId));
        Assert.True(world.IsReady(RagingStrikesId));
        Assert.Equal(1u, world.CurrentCharges(RagingStrikesId));
        Assert.Equal(10_000u, world.Player.CurrentMp);
    }

    // 不在技能表里的动作在每一处读数上都报"读不到"，失败原因里带得出是哪个动作——表里少一条要当场看得见。
    [Fact]
    public void UndeclaredActionsFailEveryReadingWithTheirIdInTheReason()
    {
        var world = new SimulatedCombatWorld();

        Assert.False(world.IsUnlocked(999));
        Assert.False(world.IsReady(999));
        Assert.False(world.IsLevelEnough(999));
        Assert.False(world.IsActionOffCooldown(999));
        Assert.False(world.IsResourceSufficient(999));
        Assert.Equal(0u, world.CurrentCharges(999));
        Assert.Equal(0, world.MaxCharges(999));
        Assert.Equal(TimeSpan.Zero, world.GetRecastTime(999));
        Assert.Null(world.RecastGroup(999));
        Assert.Equal(0f, world.GetActionRange(999));
        // 两个"还要多久"报正无穷而不是 0：0 会被读成"现在就能按"。
        Assert.True(float.IsPositiveInfinity(world.GetCooldownMs(999)));
        Assert.True(float.IsPositiveInfinity(world.GetNextChargeMs(999)));

        var result = world.TryUseAction(999, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId));
        Assert.False(result.Succeeded);
        Assert.Contains("999", result.FailureReason);
        Assert.Contains("999", world.LastFailureReason);
    }

    // 状态：挂上 → 随推进递减 → 到期从可读状态里消失（不是留一条"剩余为 0"的记录）。
    [Fact]
    public void AppliedStatusesTickDownAndDisappearAtExpiry()
    {
        var dot = SimulatedActionSpec.Gcd(BurstShotId) with
        {
            AppliedStatuses = [new SimulatedAppliedStatus(1200, 20_000, 2, true)]
        };
        var world = ReadyWorld(dot);
        Assert.Equal(0, CountStatuses(world));

        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs); // 等 0.3s 状态落地

        var statuses = new StatusSnapshot[8];
        Assert.True(world.TryCopyStatuses(statuses, out var count));
        Assert.Equal(1, count);
        Assert.Equal(TargetObjectId, statuses[0].TargetObjectId);
        Assert.Equal(1200u, statuses[0].StatusId);
        Assert.Equal(20_000, statuses[0].RemainingMs);
        Assert.Equal((byte)2, statuses[0].Stacks);
        Assert.Equal(PlayerObjectId, statuses[0].SourceObjectId);
        Assert.True(statuses[0].CanDispel);

        world.Advance(5_000);
        Assert.True(world.TryCopyStatuses(statuses, out count));
        Assert.Equal(1, count);
        Assert.Equal(15_000, statuses[0].RemainingMs);

        world.Advance(15_000);
        Assert.Equal(0, CountStatuses(world));
    }

    // 血量按声明的量变化；归零的实体在帧上变成已死亡且不可选中，针对它的提交失败。世界不做伤害公式。
    [Fact]
    public void ZeroHpEntitiesBecomeDeadAndUntargetable()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(BurstShotId));
        world.SetEntities([Dummy(TargetObjectId, hp: 500)]);

        Assert.True(world.ApplyDamage(TargetObjectId, 200));
        var hurt = ReadEntity(world, TargetObjectId);
        Assert.Equal(300u, hurt.CurrentHp);
        Assert.False(hurt.IsDead);
        Assert.True(hurt.IsTargetable);

        Assert.True(world.ApplyDamage(TargetObjectId, 300));
        var dead = ReadEntity(world, TargetObjectId);
        Assert.Equal(0u, dead.CurrentHp);
        Assert.True(dead.IsDead);
        Assert.False(dead.IsTargetable);

        var result = world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId));
        Assert.False(result.Succeeded);
        Assert.Contains("已死亡或不可选中", result.FailureReason);

        // 回血回得来，它又能打了。
        Assert.True(world.ApplyHeal(TargetObjectId, 100));
        Assert.True(ReadEntity(world, TargetObjectId).IsTargetable);
        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        // 没声明血量的实体不吃伤害——"按声明变化"里的声明就是这个意思，世界不替它编一个。
        var noHp = new SimulatedCombatWorld();
        noHp.SetEntities([new SimEntity(new EntitySnapshot(9, 1, CombatEntityCategory.Hostile, Vector3.Zero, 1, 0,
            null, null, null, null, true, true, false, true, null, null, null, null, null), "NoHp")]);
        Assert.False(noHp.ApplyDamage(9, 100));
    }

    // 道具复唱走同一条时间轴：用下去就进复唱，剩余随推进减小，推过之后回到可使用。
    [Fact]
    public void ItemRecastRunsOnTheSameTimeline()
    {
        var world = ReadyWorld(SimulatedActionSpec.Item(PotionId));

        var before = world.ReadItemState(PotionId);
        Assert.True(before.Owned);
        Assert.False(before.RecastActive);
        Assert.Equal(0f, before.RecastRemainingMs);

        Assert.True(world.TryUseAction(PotionId, MemApiActionKind.Potion, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        var active = world.ReadItemState(PotionId);
        Assert.True(active.RecastActive);
        Assert.Equal(30_000f, active.RecastTotalMs);
        Assert.Equal(30_000f, active.RecastRemainingMs);

        world.Advance(10_000);
        Assert.Equal(20_000f, world.ReadItemState(PotionId).RecastRemainingMs);

        world.Advance(20_000);
        var recovered = world.ReadItemState(PotionId);
        Assert.False(recovered.RecastActive);
        Assert.Equal(0f, recovered.RecastRemainingMs);

        // 未声明的道具报"没有"（`Owned = false`），于是宿主的 ValidateLive 会报 ItemUnavailable。
        Assert.False(world.ReadItemState(777).Owned);
        Assert.False(world.ReadItemState(BurstShotId).Owned);
    }

    // 共享药 spec（`BardActionTable.BardPotion`）把四个建模值真的带进世界：800ms 动画锁、状态 49
    // 「强化药」挂自己 30 秒、×1.10 定时增伤、复唱 270 秒（HQ 口径，不是 `ItemRecastMs` 的 30 秒占位）。
    [Fact]
    public void TheSharedPotionSpecLocksBuffsAndRecastsPerTheHqModel()
    {
        var world = ReadyWorld(
            SimulatedActionSpec.Gcd(BurstShotId, animationLockMs: 0) with { Potency = 100 },
            BardActionTable.BardPotion);
        world.DeclareDamageModifiers([.. BardActionTable.BardDamageModifiers]);

        Assert.True(world.TryUseAction(BardActionTable.BardPotionItemId, MemApiActionKind.Potion,
            ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);

        // ① 动画锁 800ms：锁里别的动作不就绪（与 `AnimationLockBlocksReadinessUntilItElapses` 同一判据）。
        Assert.Equal(BardActionTable.BardPotionAnimationLockMs, world.AnimationLock);
        Assert.False(world.IsReady(BurstShotId));
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs); // 等 0.3s 状态落地

        // ② 状态 49 挂在自己身上，不许挂到木桩身上（`Side: Self` 的声明就是这件事）。
        Assert.True(OwnsStatus(world, PlayerObjectId, BardActionTable.BardPotionStatusId));
        Assert.False(OwnsStatus(world, TargetObjectId, BardActionTable.BardPotionStatusId));

        // ③ ×1.10 增伤进直伤账：100 × 1.10 = 110（裸装面板下暴击/直击累加器第一拍都不触发，就是精确乘积）。
        world.Advance(1_500);   // 锁走满
        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(110, world.LastDamageAmount);

        // ④ 复唱是 270 秒（HQ），不是 30 秒占位约定。
        var recast = world.ReadItemState(BardActionTable.BardPotionItemId);
        Assert.True(recast.RecastActive);
        Assert.Equal(270_000f, recast.RecastTotalMs);

        // ⑤ 30 秒后状态到期、增伤回 1.0（第二发同威力回到 100）；复唱仍在转（270 秒远没走完）。
        world.Advance(28_500);  // 距喝药共 30_000
        Assert.False(OwnsStatus(world, PlayerObjectId, BardActionTable.BardPotionStatusId));
        Assert.True(world.ReadItemState(BardActionTable.BardPotionItemId).RecastActive);
        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.Equal(100, world.LastDamageAmount);
    }

    // 帧里的药水条目：catalog 把规范 id 声明成 0（物品 id 由宿主按用户配置解析），模拟环境里由
    // `SetPotionItemId` 顶替那份配置；没配就报 `ResolvedId = null`——失败结果是「不吃药」而不是「吃错药」。
    [Fact]
    public void PotionEntryResolvesThroughTheDeclaredItemId()
    {
        var world = ReadyWorld(SimulatedActionSpec.Item(PotionId));
        var entries = new[] { new ActionSamplerEntry(new("potion"), 0, (byte)ContractsActionKind.Potion, (byte)ActionTargetCompatibility.Self, false) };
        var states = new ActionStateSnapshot[1];

        Assert.True(world.TryCopyActionStates(entries, states, out _));
        Assert.Equal(Availability.Unavailable, states[0].Availability);
        Assert.Null(states[0].ResolvedId);

        world.SetPotionItemId(PotionId);
        Assert.True(world.TryCopyActionStates(entries, states, out _));
        Assert.Equal(Availability.Available, states[0].Availability);
        Assert.Equal(PotionId, states[0].ResolvedId);
        Assert.True(states[0].IsUsable);

        // 喝下去之后条目报复唱中，剩余跟着推进减小。
        Assert.True(world.TryUseAction(PotionId, MemApiActionKind.Potion, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
        Assert.True(world.TryCopyActionStates(entries, states, out _));
        Assert.False(states[0].IsUsable);
        Assert.Equal(30_000, states[0].CooldownRemainingMs);

        world.Advance(10_000);
        Assert.True(world.TryCopyActionStates(entries, states, out _));
        Assert.Equal(20_000, states[0].CooldownRemainingMs);
    }

    // 声明的类别与提交时说的类别必须对得上：对不上就是场景声明错了，当场报出来而不是照着一个错的走。
    [Fact]
    public void ActionKindMismatchIsRejected()
    {
        var world = ReadyWorld(SimulatedActionSpec.Gcd(BurstShotId));

        var result = world.TryUseAction(BurstShotId, MemApiActionKind.Item, ResolvedActionTarget.ForObjectId(TargetObjectId));
        Assert.False(result.Succeeded);
        Assert.Contains("类别与声明不符", result.FailureReason);
        Assert.True(world.IsReady(BurstShotId));
    }

    // 同一 setup + 同一推进/交互序列 → 逐帧读数与动作结果全等。世界里没有随机数、墙钟、并行，
    // 所以"跑两遍不一样"只可能是引入了一个不来自声明的东西。
    [Fact]
    public void TheSameScriptProducesTheSameFramesAndResults()
    {
        var first = RunScript();
        var second = RunScript();

        Assert.Equal(first.Timestamps, second.Timestamps);
        Assert.Equal(first.RemainingGcd, second.RemainingGcd);
        Assert.Equal(first.Submissions, second.Submissions);
        // 也确认这条脚本真的走进了成功与失败两条路，而不是"两遍都什么都没发生"。
        Assert.Contains(true, first.Submissions);
        Assert.Contains(false, first.Submissions);

        static Timeline RunScript()
        {
            var world = new SimulatedCombatWorld();
            world.DeclareRange([.. BardActionTable.BardDefaults, SimulatedActionSpec.Item(PotionId)]);
            world.SetEntities([Dummy(TargetObjectId), Dummy(8, hp: 100)]);
            var publisher = new CombatFramePublisher(world, new TargetMemory());
            var timestamps = new List<long>();
            var remainingGcd = new List<float>();
            var submissions = new List<bool>();

            for (var step = 0; step < 40; step++)
            {
                world.Advance(400);
                if (step == 20)
                    world.ApplyDamage(8, 100);
                if (step == 10)
                    submissions.Add(world.TryUseAction(PotionId, MemApiActionKind.Potion, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

                // 固定脚本：GCD 与 oGCD 交替打，每七步打一次那个会死掉的目标，把成功与失败两条路都走上。
                var target = step % 7 == 0 ? 8 : TargetObjectId;
                var actionId = step % 2 == 0 ? BurstShotId : RagingStrikesId;
                submissions.Add(world.TryUseAction(actionId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(target)).Succeeded);

                Assert.True(publisher.TryPublish(frame =>
                {
                    timestamps.Add(frame.Header.SampledAtMs);
                    remainingGcd.Add(world.GetRemainingGCDMs());
                }));
            }

            return new Timeline(timestamps, remainingGcd, submissions);
        }
    }

    private sealed record Timeline(List<long> Timestamps, List<float> RemainingGcd, List<bool> Submissions);

    // 120 秒长推演确定性（1200 步 / 100ms 步长，覆盖歌到期、累积上限与状态过期重挂），
    // 同一声明与交互序列执行两遍须逐帧读数与动作结果全等。
    [Fact]
    public void TheSameLongScriptProducesTheSameFramesAndReadings()
    {
        var first = RunLongScript();
        var second = RunLongScript();

        Assert.Equal(first.Timestamps, second.Timestamps);
        Assert.Equal(first.GaugeReadings, second.GaugeReadings);
        Assert.Equal(first.Submissions, second.Submissions);
        Assert.Equal(first.UsedActions, second.UsedActions);
        // 脚本必须真的走进量谱的两种状态（有歌 / 歌到期后无歌），而不是两遍都恒为初值。
        Assert.Contains(first.GaugeReadings, reading => reading.Song != BardSong.None);
        Assert.Contains(first.GaugeReadings, reading => reading.Song == BardSong.None);
        Assert.Contains(true, first.Submissions);

        static LongTimeline RunLongScript()
        {
            var world = new SimulatedCombatWorld();
            world.SetPlayerLevel(90);
            world.DeclareRange(BardActionTable.BardDefaults);
            world.DeclareGaugeRules([.. BardActionTable.BardGaugeRules]);
            world.SetEntities([Dummy(TargetObjectId)]);
            world.SetCurrentTarget(TargetObjectId);
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, default(BardGauge)));

            var timestamps = new List<long>();
            var gaugeReadings = new List<GaugeReading>();
            var submissions = new List<bool>();
            var usedActions = new List<int>();

            for (var step = 0; step < 1_200; step++)
            {
                world.Advance(100);

                // 固定脚本：每 25 步（2.5 秒 = 一个 GCD 周期）交替提交 GCD 与 oGCD，中间几步唱一次歌。
                // 序列本身不重要，重要的是它固定。
                var actionId = (uint)(step % 50) switch
                {
                    0 => 97u,      // 强力射击 (heavy-shot) → 爆裂射击 (burst-shot)
                    25 => 3558u,   // empyreal-arrow（oGCD）
                    10 => 3559u,   // wanderers-minuet（量谱：设歌）
                    40 => 101u,    // raging-strikes（状态 + 爆发窗口）
                    _ => 0u,
                };
                if (actionId != 0)
                {
                    var target = actionId is 3559u or 101u ? 1UL : TargetObjectId;
                    submissions.Add(world.TryUseAction(actionId, MemApiActionKind.Action,
                        ResolvedActionTarget.ForObjectId(target)).Succeeded);
                }

                var song = world.ReadActiveSong();
                gaugeReadings.Add(new GaugeReading(song, world.ReadSoulVoice(), world.ReadRepertoire()));

                for (var index = 0; index < BardActionTable.BardDefaults.Count; index++)
                {
                    var declared = BardActionTable.BardDefaults[index].ActionId;
                    var count = world.UsedActionCount(declared);
                    if (index < usedActions.Count)
                        usedActions[index] = count;
                    else
                        usedActions.Add(count);
                }
            }

            return new LongTimeline(timestamps, gaugeReadings, submissions, usedActions);
        }
    }

    private sealed record LongTimeline(
        List<long> Timestamps,
        List<GaugeReading> GaugeReadings,
        List<bool> Submissions,
        List<int> UsedActions);

    // 量谱的三个标量读数——`--combat-run` 的"歌切换过 / 灵魂之声到过阈值 / 诗心到过非零"读的就是这三个。
    private sealed record GaugeReading(BardSong Song, byte SoulVoice, byte Repertoire);

    // 一个"能打"的起点：声明给定的规格、摆一个可打的目标、玩家满血满蓝。
    private static SimulatedCombatWorld ReadyWorld(params SimulatedActionSpec[] specs)
    {
        var world = new SimulatedCombatWorld();
        // 默认量谱带 Wanderer's Minuet + 2 层 Repertoire。这一族用例关心复唱/动画锁/读条本身，先清成
        // 无歌，免得 4%/层的 GCD 加速把 2500/2000ms 的期望改掉。
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, default(BardGauge)));
        world.DeclareRange(specs);
        world.SetEntities([Dummy(TargetObjectId)]);
        world.SetCurrentTarget(TargetObjectId);
        return world;
    }

    private static EntitySnapshot ReadEntity(SimulatedCombatWorld world, ulong objectId)
    {
        Assert.True(world.TryReadLiveEntity(objectId, out var entity));
        return entity;
    }

    private static int CountStatuses(SimulatedCombatWorld world)
    {
        var buffer = new StatusSnapshot[16];
        Assert.True(world.TryCopyStatuses(buffer, out var count));
        return count;
    }

    // 某个（目标, 状态）在不在。不判施加者：这里问的是「挂上/吃掉了没有」，而「算不算自己的 proc」
    // （施加者必须是自己）由世界的 `OwnsStatus` 判据负责。
    private static bool OwnsStatus(SimulatedCombatWorld world, ulong targetObjectId, uint statusId)
    {
        Span<StatusSnapshot> buffer = stackalloc StatusSnapshot[16];
        if (!world.TryCopyStatuses(buffer, out var count))
            return false;
        for (var index = 0; index < count; index++)
            if (buffer[index].TargetObjectId == targetObjectId && buffer[index].StatusId == statusId)
                return true;
        return false;
    }

    // 咏唱状态在 `IMemApiAction.CurrentCastingActionId`、帧玩家分区与对象层必须完全一致，
    // 且读条期间 `IsReady`（对应 `GetActionStatus(...) == 0`）必须返回 false。
    [Fact]
    public void CastingAdvancesAndIsVisibleFromEveryReadout()
    {
        const long castMs = 2_000;
        var world = ReadyWorld(SimulatedActionSpec.Gcd(7406, castMs: castMs));

        Assert.True(world.TryUseAction(7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        // ① 动作侧
        Assert.Equal(7406u, world.CurrentCastingActionId());
        Assert.Equal(castMs, world.GetCastTimeMs(7406));
        Assert.False(world.IsReady(7406));

        // ② 帧里的玩家分区
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.True(frame.Player.IsCasting);
            Assert.Equal(7406u, frame.Player.CastActionId);
            Assert.Equal(castMs, frame.Player.CastRemainingMs);
        }));

        // ③ 对象层
        var chara = new WorldBattleChara(world, PlayerObjectId);
        Assert.True(chara.IsCasting);
        Assert.Equal(7406u, chara.CastActionId);
        Assert.Equal(0f, chara.CurrentCastTime);
        Assert.Equal(castMs / 1000f, chara.TotalCastTime);

        // 推进到读到一半：剩余跟着走，已读时长推进到一半，仍然在读条。
        world.Advance(castMs / 2);
        Assert.True(publisher.TryPublish(frame => Assert.Equal(castMs / 2, frame.Player.CastRemainingMs)));
        var midCastChara = new WorldBattleChara(world, PlayerObjectId);
        Assert.True(midCastChara.IsCasting);
        Assert.Equal((castMs / 2) / 1000f, midCastChara.CurrentCastTime);

        // 推完读条 + 复唱：读条清掉，三条路一起报"没在读条"，动作也重新就绪。
        world.Advance(castMs);
        Assert.Equal(0u, world.CurrentCastingActionId());
        Assert.True(publisher.TryPublish(frame => Assert.False(frame.Player.IsCasting)));
        Assert.False(new WorldBattleChara(world, PlayerObjectId).IsCasting);
        Assert.True(world.IsReady(7406));
    }

    // 动画锁：提交之后置位、挡住别的动作的就绪读数与提交，随时间递减到 0 后放开。「挡住就绪」这一档
    // 必须钉：真实适配器的 `IsReady` 是 catch-all，动画锁期间不是 0，而没有任何场景声明过
    // `AnimationLockMs`（动作规格的工厂不暴露它），只能在这里验。
    [Fact]
    public void AnimationLockBlocksReadinessUntilItElapses()
    {
        const float lockMs = 600;
        var world = ReadyWorld(
            SimulatedActionSpec.Gcd(BurstShotId),
            SimulatedActionSpec.Ogcd(RagingStrikesId, animationLockMs: lockMs));

        Assert.True(world.TryUseAction(RagingStrikesId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        Assert.Equal(lockMs, world.AnimationLock);
        // GCD 自己的复唱组还没被碰过，所以挡住它就只可能是动画锁——这一条把两档分开了。
        Assert.False(world.IsReady(BurstShotId));
        Assert.False(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);

        world.Advance(300);
        Assert.Equal(300f, world.AnimationLock);
        Assert.False(world.IsReady(BurstShotId));

        world.Advance(300);
        Assert.Equal(0f, world.AnimationLock);
        Assert.True(world.IsReady(BurstShotId));
        Assert.True(world.TryUseAction(BurstShotId, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(TargetObjectId)).Succeeded);
    }

    // 世界按帧回填固定容量快照的稳态不分配：容量稳定后连发若干帧，托管分配应当是 0。
    [Fact]
    public void SteadyStatePublishingDoesNotAllocate()
    {
        var world = new SimulatedCombatWorld();
        world.DeclareRange(BardActionTable.BardDefaults);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100 });
        world.SetEntities(
        [
            Dummy(1, 100_000) with { Snapshot = Dummy(1, 100_000).Snapshot with { Category = CombatEntityCategory.Friendly, IsHostile = false } },
            Dummy(7, 1_000_000),
            Dummy(8, 1_000_000),
            Dummy(9, 1_000_000),
        ]);
        world.SetCurrentTarget(7);
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([new(new("burst-shot"), 16495, (byte)ContractsActionKind.Gcd, (byte)ActionTargetCompatibility.Hostile, true)]);

        // 先跑一轮把 JIT 与首次分配的账记在预热里。
        for (var warmup = 0; warmup < 16; warmup++)
        {
            world.Advance(100);
            Assert.True(publisher.TryPublish(Noop));
        }

        // 多轮测量取最小值以排除并行测试与 tiered JIT 在线程分配计数上的干扰；发布路径本身须严格为 0。
        var minAllocated = long.MaxValue;
        for (var round = 0; round < 8; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var frameIndex = 0; frameIndex < 64; frameIndex++)
            {
                world.Advance(100);
                Assert.True(publisher.TryPublish(Noop));
            }

            minAllocated = Math.Min(minAllocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, minAllocated);
    }

    [Fact]
    public void LindwurmScheduleMatchesTheCalibratedFflogsWindow()
    {
        // 实战标定轴：cn.fflogs.com encounter 104「林德布鲁姆」，aDPS 前 20 诗人施法序列对齐
        // （数据文件 `Schedules/lindwurm.json`，重标定方法见 `.agents/skills/fflogs-cn-data/SKILL.md`）。
        FightSchedules.LoadDirectory(RepositoryRoots.HostSchedulesDirectory);
        var schedule = FightSchedules.Resolve("lindwurm");

        var segment = Assert.Single(schedule.Segments);
        Assert.Equal(209_900, segment.StartMs);
        Assert.Equal(221_500, segment.EndMs);
        Assert.Equal(FightWindow.Untargetable, segment.Window);
        Assert.Equal(390_000, schedule.LengthMs);

        // 与观测的一致性边界：停手前对 boss 的最后一发最晚 209602ms（窗口起点必须晚于它），恢复后
        // 第一发最早 222025ms（窗口终点不得晚于它）。
        Assert.True(segment.StartMs > 209_602);
        Assert.True(segment.EndMs <= 222_025);

        // 半开区间语义：[209900, 221500)。
        Assert.Equal(FightWindow.None, schedule.WindowAt(segment.StartMs - 1));
        Assert.Equal(FightWindow.Untargetable, schedule.WindowAt(segment.StartMs));
        Assert.Equal(FightWindow.Untargetable, schedule.WindowAt(segment.EndMs - 1));
        Assert.Equal(FightWindow.None, schedule.WindowAt(segment.EndMs));

        // 注册表加载幂等，Resolve 返回同一实例；声明总长优先（390_000 恰好落在 30 秒格点上，不进位）。
        Assert.Same(schedule, FightSchedules.Resolve("lindwurm"));
        Assert.Equal(390_000, FightSchedules.DurationFor(schedule));
    }

    // 敌对列表默认由「在场、敌对、未死」的实体推出：时间轴目标因此自动入列，模拟器/FFLogs 重放/
    // 机制轴不用各写一份「谁算敌人」。
    [Fact]
    public void EnemyListDefaultsToHostileLivingEntitiesAndCanBeOverridden()
    {
        var world = new SimulatedCombatWorld();
        world.SetEntities([Dummy(TargetObjectId), Dummy(8)]);
        var publisher = new CombatFramePublisher(world, new TargetMemory());

        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.True(frame.EnemyList.IsAvailable);
            Assert.Equal(2, frame.EnemyList.Entries.Length);
            Assert.True(frame.EnemyList.Contains(TargetObjectId));
            Assert.True(frame.EnemyList.Contains(8));
        }));

        world.SetEnemyList([TargetObjectId]);
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.True(frame.EnemyList.IsAvailable);
            Assert.Equal(1, frame.EnemyList.Entries.Length);
            Assert.True(frame.EnemyList.Contains(TargetObjectId));
            Assert.False(frame.EnemyList.Contains(8));
        }));

        // 显式空列表 = 真的没有敌人（与"来源不支持"是两件事）。
        world.SetEnemyList([]);
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.True(frame.EnemyList.IsAvailable);
            Assert.Equal(0, frame.EnemyList.Entries.Length);
        }));
    }

    // 真机由 562 回答视线；世界侧用声明模拟同一件事，`CheckActionRange` 报同码。
    [Fact]
    public void DeclaredLineOfSightBlockedTurnsTheRangeCheckIntoTheSameCode()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Gcd(BurstShotId));
        world.SetEntities([Dummy(TargetObjectId)]);
        var target = ResolvedActionTarget.ForObjectId(TargetObjectId);

        Assert.Equal(ActionRangeCheck.Ok, world.CheckActionRange(BurstShotId, target));
        world.DeclareLineOfSightBlocked(TargetObjectId, true);
        Assert.Equal(ActionRangeCheck.LineOfSightBlocked, world.CheckActionRange(BurstShotId, target));
        world.DeclareLineOfSightBlocked(TargetObjectId, false);
        Assert.Equal(ActionRangeCheck.Ok, world.CheckActionRange(BurstShotId, target));
    }

    // 射程 0 自身技对远处敌人校验返回 OutOfRange (566)，锁到玩家自身（距离 0）返回 Ok；
    // 与目录侧 `RealSongCatalogEntryLocksDeclaredTargetToSelf` / `SongTargetDeclarationAgreesWithFactsTable` 共同覆盖此不变量。
    [Theory]
    [InlineData(3559u)]
    [InlineData(114u)]
    [InlineData(116u)]
    public void RangeZeroSelfCastRejectsADistantEnemyButAcceptsThePlayer(uint songId)
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(songId, rangeYalms: 0f));
        world.SetEntities([DummyAt(TargetObjectId, new Vector3(8.51f, 0f, 0f))]);

        var onEnemy = ResolvedActionTarget.ForObjectId(TargetObjectId);
        var onPlayer = ResolvedActionTarget.ForObjectId(PlayerObjectId);

        Assert.Equal(0f, world.GetActionRange(songId));
        Assert.Equal(ActionRangeCheck.OutOfRange, world.CheckActionRange(songId, onEnemy));
        Assert.Equal(ActionRangeCheck.Ok, world.CheckActionRange(songId, onPlayer));
    }
}
