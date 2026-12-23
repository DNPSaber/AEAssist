using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Bard;
using AEAssist4.Simulation;
using Xunit;
using MemApiActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

// 诗人技能效果数据的声明内容。
// 与另两组的分工：那两组验机制（世界照着声明怎么改），这一组验内容（表里到底声明了什么）——内容错了要在
// 声明这一层红，而不是等推演出一个怪读数才红，所以半数组表驱动直接查表、另半数跑一遍世界钉施加链路。
public class SimulatedBardEffectDataTests
{
    // ── 表驱动：声明本身 ─────────────────────────────────────────────

    // ── 跑一遍世界：声明真的接通了链路 ───────────────────────────────

    // 自身 buff 须提交给玩家自己（`ForObjectId(PlayerObjectId)`），否则状态会挂在训练假人上导致 `HasOwnedStatus` 读不到。
    // 鹰眼低等级来源是重射（20% = 200‰ 独立采样）；命中分布门在 `SimulatedCombatWorldTests.HawksEyeProcIsSampledNotScheduledOnEveryThirdUse`。
    [Fact]
    public void HeavyShotSamplesHawksEyeAtTwentyPercent()
    {
        var world = BardWorld();
        // 70 级起 98 解析成 7409（替换边）；重射是 1 级形态，76 级起解析成 burst-shot。
        world.SetPlayerLevel(69);

        var applied = BardActionTable.BardDefaults.Single(spec => spec.ActionId == 97).AppliedStatuses;
        Assert.NotNull(applied);
        var status = applied.Single(entry => entry.StatusId == 3861);
        Assert.Equal(200, status.ProcPermille);

        // 连打 20 发：20 × 0.2 = 4，±3 是 ±1.7σ，既防「永远不给」也防「每次必给」。数的是「施加/刷新」事件而
        // 不是「当前挂着」：鹰眼持续 30 秒，挂上之后后面每一发都在同一窗口里，「当前挂着」会把一次命中数成十几次。
        world.EnableStatusTimeline();
        for (var use = 0; use < 20; use++)
        {
            Assert.True(world.TryUseAction(97, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
            // 自身 buff 不得挂到训练假人身上（提交目标为玩家自己）。
            Assert.False(OwnsStatus(world, 7, 3861));
            world.Advance(2_500);
        }

        var grants = 0;
        foreach (var entry in world.StatusTimeline)
        {
            if (entry.StatusId == 3861 && entry.TargetObjectId == PlayerObjectId
                && entry.Change != DiagnosticStatusChange.Removed)
                grants++;
        }

        Assert.InRange(grants, 1, 7);
    }

    // 等级替换边：真机探针的 `resolvedId` 是 7409（70 级起 straight-shot 解析成 refulgent-arrow）。同时钉住
    // 「低级形态必须还在表里」——70 以下解析要停在 98。
    [Fact]
    public void StraightShotResolvesToRefulgentArrowAtSeventy()
    {
        var world = BardWorld();
        Assert.Equal(7409u, world.CheckActionChange(98));
        world.SetPlayerLevel(69);
        Assert.Equal(98u, world.CheckActionChange(98));
    }

    // 90 级下 100 解析成 caustic-bite（7406），所以声明落在升级形态上；这里断言的是解析之后的形态
    // 真的把 DoT 挂到了目标身上（挂到自己身上的话 ACR 的 `OwnedStatusRemaining` 读不到，DoT 规则会反复重打）。
    [Fact]
    public void CausticBitePutsItsDotOnTheTarget()
    {
        var world = BardWorld();
        Assert.True(world.TryUseAction(100, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(7)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs);  // 等 0.3s 状态落地
        Assert.True(OwnsStatus(world, 7, 1200));
        Assert.False(OwnsStatus(world, PlayerObjectId, 1200));
    }

    [Fact]
    public void RagingStrikesOpensTheBurstWindow()
    {
        var world = BardWorld();
        Assert.True(world.TryUseAction(101, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs);  // 等 0.3s 状态落地
        Assert.True(OwnsStatus(world, PlayerObjectId, 125));
    }

    // Apex Arrow 在灵魂之声 ≥ 20 时可打出并消耗全部灵魂之声，且仅当消耗前 ≥ 80 时才授予 Blast Arrow Ready；
    // 量谱扣减必须先于状态施加判定。提交目标为 `PlayerObjectId`（自身 buff 不判射程）。
    [Fact]
    public void ApexArrowGrantsBlastArrowReadyOnlyAtHighSoulVoice()
    {
        var world = BardWorld();
        world.SetGauge(LowSoulVoiceGauge);                   // 灵魂之声 20：够放，不够给 Blast Arrow Ready
        Assert.True(world.TryUseAction(16496, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        Assert.False(OwnsStatus(world, PlayerObjectId, 2692));

        var high = BardWorld();
        high.SetGauge(RichGauge);                            // 灵魂之声 90
        Assert.True(high.TryUseAction(16496, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        high.Advance(SimulatedCombatWorld.StatusLandDelayMs);  // 等 0.3s 状态落地
        Assert.True(OwnsStatus(high, PlayerObjectId, 2692));
    }

    // 官方 Soul Voice 特性（7.5）：灵魂之声 +5 跟着获得诗心走，不跟着 GCD 走。
    // 这里是世界链路的那一半：全局 3 秒 DoT 判定给一层诗心时灵魂之声 +5；同一段里打的 GCD 不加。
    [Fact]
    public void ARepertoireProcAddsSoulVoiceAndAWeaponSkillDoesNot()
    {
        var world = BardWorld();
        world.SetGauge(PaeonGauge);                          // 军神 / 诗心 2 / 灵魂之声 50

        Assert.True(world.TryUseAction(16495, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);
        var afterGcd = ReadBard(world);
        Assert.Equal(2, afterGcd.Repertoire);
        Assert.Equal(50, afterGcd.SoulVoice);                // GCD 不再加灵魂之声

        world.Advance(3_000);                                // 全局 DoT 节拍：4/5 节拍里的第 1 跳命中
        var afterProc = ReadBard(world);
        Assert.Equal(3, afterProc.Repertoire);
        Assert.Equal(55, afterProc.SoulVoice);               // 50 + 5
    }

    // 贤者的叙事谣下诗心不累积层数：真机整段 `rep=0`，它的诗心效果是「碎心箭/死亡箭雨的复唱时间缩短 7.5 秒」
    // （即时生效），不是 Pitch Perfect 的档数。灵魂之声不受影响：贤者歌的判定同样算「获得诗心」（+5）。
    [Fact]
    public void MagesBalladDoesNotAccumulateRepertoireFromWeaponSkills()
    {
        var world = BardWorld();
        world.SetGauge(MagesBalladGauge);                    // 贤者 / 诗心 2 / 灵魂之声 50

        Assert.True(world.TryUseAction(16495, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(PlayerObjectId)).Succeeded);

        var bard = ReadBard(world);
        Assert.Equal(2, bard.Repertoire);
        Assert.Equal(50, bard.SoulVoice);                    // 武器技能不再加灵魂之声
    }

    [Fact]
    public void StraightShotRequiresAndConsumesHawksEyeAtLowLevel()
    {
        var world = BardWorld();
        world.SetPlayerLevel(69);

        Assert.False(world.TryUseAction(98, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(7)).Succeeded);
        world.SetStatuses([new StatusSnapshot(PlayerObjectId, 3861, PlayerObjectId, 30_000, 1)]);
        Assert.True(world.TryUseAction(98, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(7)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs);
        Assert.False(OwnsStatus(world, PlayerObjectId, 3861));
    }

    [Fact]
    public void IronJawsRefreshesLowLevelDotsAtFiftySix()
    {
        var world = BardWorld();
        world.SetPlayerLevel(60);
        world.SetStatuses([
            new StatusSnapshot(7, 124, PlayerObjectId, 5_000, 1),
            new StatusSnapshot(7, 129, PlayerObjectId, 5_000, 1),
        ]);

        Assert.True(world.TryUseAction(3560, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(7)).Succeeded);
        world.Advance(10_000);
        Assert.True(OwnsStatus(world, 7, 124));
        Assert.True(OwnsStatus(world, 7, 129));
    }

// ── 夹具与 helper ────────────────────────────────────────────────

    private const ulong PlayerObjectId = 1;

    // 诗心 2 / 灵魂之声 50 的一首在唱的歌：与世界的 `DefaultGauge` 逐字段不同（那边是 30_000 / 诗心 2 / 灵魂之声 80），
    // 于是断言分得出"这里铺过"与"读到的是默认那份"。
    private static readonly JobGaugePayload MagesBalladGauge =
        new(JobGaugeKind.Bard, 1, new BardGauge(BardSong.MagesBallad, 30_000, 2, 50,
            BardCoda.None, BardCoda.None, BardCoda.None));

    private static readonly JobGaugePayload PaeonGauge =
        new(JobGaugeKind.Bard, 1, new BardGauge(BardSong.ArmysPaeon, 30_000, 2, 50,
            BardCoda.None, BardCoda.None, BardCoda.None));

    private static readonly JobGaugePayload LowSoulVoiceGauge =
        new(JobGaugeKind.Bard, 1, new BardGauge(BardSong.None, 0, 0, 20,
            BardCoda.None, BardCoda.None, BardCoda.None));

    private static readonly JobGaugePayload RichGauge =
        new(JobGaugeKind.Bard, 1, new BardGauge(BardSong.WanderersMinuet, 30_000, 1, 90,
            BardCoda.None, BardCoda.None, BardCoda.None));

    // 一整套环境表 + 那两条累积规则 + 一个可打的目标，等级 90（升级形态全部解锁）。
    private static SimulatedCombatWorld BardWorld()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayerLevel(90);
        world.DeclareRange(BardActionTable.BardDefaults);
        world.DeclareGaugeRules([.. BardActionTable.BardGaugeRules]);
        world.SetEntities([Dummy(7)]);
        return world;
    }

    private static SimEntity Dummy(ulong objectId, uint hp = 10_000) =>
        new(new EntitySnapshot(objectId, 1, CombatEntityCategory.Hostile, Vector3.Zero, 1, 0, null, null, null, null,
            true, true, false, true, hp, hp, null, null, null), "Training Dummy");

    private static bool OwnsStatus(SimulatedCombatWorld world, ulong targetObjectId, uint statusId)
    {
        Span<StatusSnapshot> buffer = stackalloc StatusSnapshot[16];
        if (!world.TryCopyStatuses(buffer, out var count)) return false;
        for (var index = 0; index < count; index++)
            if (buffer[index].TargetObjectId == targetObjectId && buffer[index].StatusId == statusId)
                return true;
        return false;
    }

    private static BardGauge ReadBard(SimulatedCombatWorld world)
    {
        Assert.True(world.TryReadGauge(out var gauge));
        Assert.NotNull(gauge.Bard);
        return gauge.Bard!.Value;
    }
}
