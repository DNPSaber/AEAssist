using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;

using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;
// 两个同名枚举的数值不一样：Contracts 那个是 catalog 声明（Gcd/Ogcd/Item/Potion/Virtual），MemApi 那个是
// 提交时告诉宿主的种类（Action/Item/Potion）。下面只起别名、不引 `using AEAssist4.Framework.MemApi;`——
// 那个命名空间一进来，裸的 `ActionKind` 就歧义了。
using MemApiActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

using AEAssist4.Jobs.Bard;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>模拟器技能表的语义门：动作声明、等级门、替换链与条件在 `SimulatedCombatWorld` 上的读法。</summary>
public class SimulatedActionTableTests
{
    // 只钉等级门把三个读数整体翻面（锁定 → 解锁）。三读在「锁着」与「没这条」两种情形下同时是 false，
    // 「锁着 ≠ 没这条」由 `UndeclaredActionIsNotTheSameAnswerAsLocked` 与
    // `UpgradeFormIsLockedBelowItsOwnLevel` 负责。
    [Fact]
    public void LevelGateFlipsTheThreeReadings()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(36975) with { Level = 92 });   // heartbreak-shot

        world.SetPlayerLevel(90);
        Assert.False(world.IsUnlocked(36975));
        Assert.False(world.IsLevelEnough(36975));
        Assert.False(world.IsReady(36975));

        world.SetPlayerLevel(92);
        Assert.True(world.IsUnlocked(36975));
        Assert.True(world.IsLevelEnough(36975));
        Assert.True(world.IsReady(36975));
    }

    [Fact]
    public void LevelUpgradeResolvesOnlyAtOrAboveItsGate()
    {
        var world = new SimulatedCombatWorld();
        // heavy-shot 97 → burst-shot 16495，76 级起
        world.DeclareRange([
            SimulatedActionSpec.Gcd(97) with { ReplacementInto = 16495, ReplacementMinLevel = 76 },
            SimulatedActionSpec.Gcd(16495) with { Level = 76 },
        ]);

        world.SetPlayerLevel(75);
        Assert.Equal(97u, world.CheckActionChange(97));      // 门以下停在原形态

        world.SetPlayerLevel(76);
        Assert.Equal(16495u, world.CheckActionChange(97));   // 到门解析成升级形态
    }

    // 「表里有、但还没学会」与「不在表里」必须分辨得开：光断言 `IsUnlocked` 为 false 两者同时成立，
    // 所以这里按 `Availability` + `IsUnlocked` 的组合断言。比 `UndeclaredActionIsNotTheSameAnswerAsLocked`
    // 多一层：解析已落到升级形态 16495（替换门开着），但那形态自己的等级门还关着——「替换门」与
    // 「学会门」是两件事，前者开了不蕴含后者满足。
    [Fact]
    public void UpgradeFormIsLockedBelowItsOwnLevel()
    {
        const uint heavyShotId = 97;
        const uint burstShotId = 16495;

        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Gcd(burstShotId, canonicalId: heavyShotId) with
        {
            ReplacementMinLevel = 76,   // 替换门：76 起 97 解析成 16495
            Level = 90,                 // 学会门：这个形态自己要到 90 级才算学会
        });

        var entries = new[]
        {
            new ActionSamplerEntry(new("heavy-shot"), heavyShotId, (byte)ActionKind.Gcd, (byte)ActionTargetCompatibility.Hostile, true)
        };
        var states = new ActionStateSnapshot[entries.Length];

        // 76 级：替换门开了，解析落在 16495 上；但 16495 还没学会 → 条目可用（表里有）而没解锁。
        world.SetPlayerLevel(76);
        Assert.True(world.TryCopyActionStates(entries, states, out _));
        var lockedFrame = new CombatFrame() with { ActionStates = states.AsMemory() };
        Assert.Equal(burstShotId, lockedFrame.ActionStates.Span[0].ResolvedId);
        Assert.Equal(Availability.Available, lockedFrame.ActionStates.Span[0].Availability);
        Assert.False(lockedFrame.ActionStates.Span[0].IsUnlocked);
        Assert.Equal(ActionBlockReason.Locked, FrameQuery.ActionBlockedBy(lockedFrame, entries[0].Key));

        // 90 级：学会门也开了，同一个键上的读数整体翻面。
        world.SetPlayerLevel(90);
        Assert.True(world.TryCopyActionStates(entries, states, out _));
        var unlockedFrame = new CombatFrame() with { ActionStates = states.AsMemory() };
        Assert.True(unlockedFrame.ActionStates.Span[0].IsUnlocked);
        Assert.Equal(ActionBlockReason.None, FrameQuery.ActionBlockedBy(unlockedFrame, entries[0].Key));
    }

    // 等级门只决定「这条边走不走」，不改变链的结构：一条互指的边在门以下不会死循环。
    // 环取奇数长度（97 → 98 → 99 → 97）：`ReplacementChainLimit` 是 4，与环长互质，于是「门开着」与
    // 「门被忽略」必然落在不同 id 上。偶数环（97 ↔ 98）做不到——4 步正好绕回起点，两种情形返回同一个值。
    [Fact]
    public void CyclicEdgesTerminateUnderALevelGate()
    {
        var world = new SimulatedCombatWorld();
        world.DeclareRange([
            SimulatedActionSpec.Gcd(97) with { ReplacementInto = 98, ReplacementMinLevel = 90 },
            SimulatedActionSpec.Gcd(98) with { ReplacementInto = 99, ReplacementMinLevel = 90 },
            SimulatedActionSpec.Gcd(99) with { ReplacementInto = 97, ReplacementMinLevel = 90 },
        ]);

        world.SetPlayerLevel(50);
        var below = world.CheckActionChange(97);
        Assert.Equal(97u, below);   // 门以下一步都不走

        // 门以上会走，然后撞上既有防环逻辑停下：重点是它终止，落在链上哪个 id 由防环语义定，不钉死实现细节。
        world.SetPlayerLevel(90);
        var above = world.CheckActionChange(97);
        Assert.Contains(above, new[] { 97u, 98u, 99u });

        // 「门开着」与「门以下」必须不同：判定恒假（门被忽略）或恒真（门恒关）时上下两个答案会撞成一个值。
        Assert.NotEqual(below, above);
    }

    // 诗人规范边（`CanonicalId → ActionId`）须受 `ReplacementMinLevel` 门控（由 `EveryBardEdgeCarriesItsOwnGate` 校验）。
    // 本用例门关着时解析停在 97，只检 `CheckActionChange`；真表里低级形态也必须入表，否则停在原形态时会报 `NotDeclared`。
    [Fact]
    public void CanonicalEdgeIsGatedByItsLevel()
    {
        var world = new SimulatedCombatWorld();
        world.DeclareRange([
            SimulatedActionSpec.Gcd(16495, canonicalId: 97) with { ReplacementMinLevel = 76 },
        ]);

        world.SetPlayerLevel(75);
        Assert.Equal(97u, world.CheckActionChange(97));      // 门以下停在原形态

        world.SetPlayerLevel(76);
        Assert.Equal(16495u, world.CheckActionChange(97));   // 到门走规范边解析成升级形态
    }

    // design.md 那张三行表的可验收产物，逐行钉在帧上（`Availability` + `IsUnlocked` 的组合，以及
    // `ActionBlockedBy` 报什么）。光断言 `world.IsUnlocked(...)` 不够：「不在表里」与「在表里但等级不够」
    // 的共同答案都是 false，分辨它们靠帧上这两位的组合。
    [Fact]
    public void UndeclaredActionIsNotTheSameAnswerAsLocked()
    {
        const uint heartbreakShotId = 36975;
        const uint neverDeclaredId = 999999;

        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(heartbreakShotId) with { Level = 92 });

        var entries = new[]
        {
            new ActionSamplerEntry(new("heartbreak-shot"), heartbreakShotId, (byte)ActionKind.Ogcd, (byte)ActionTargetCompatibility.Hostile, false),
            new ActionSamplerEntry(new("never-declared"), neverDeclaredId, (byte)ActionKind.Ogcd, (byte)ActionTargetCompatibility.Hostile, false)
        };
        var states = new ActionStateSnapshot[entries.Length];

        // 第一行：在表里、等级不够 → 条目可用（表里有）但没解锁，作者侧报 Locked。帧只填动作分区——
        // `ActionBlockedBy` 只看动作条目，索引为空时回退线扫。
        world.SetPlayerLevel(50);
        Assert.True(world.TryCopyActionStates(entries, states, out var count));
        Assert.Equal(2, count);
        var lockedFrame = new CombatFrame() with { ActionStates = states.AsMemory() };
        Assert.Equal(Availability.Available, lockedFrame.ActionStates.Span[0].Availability);
        Assert.False(lockedFrame.ActionStates.Span[0].IsUnlocked);
        Assert.Equal(ActionBlockReason.Locked, FrameQuery.ActionBlockedBy(lockedFrame, entries[0].Key));

        // 第二行：从未声明 → 整条报"读不到"，`IsUnlocked` 是"读不到"（null，不是 false），作者侧报 NotDeclared。
        Assert.Equal(Availability.Unavailable, lockedFrame.ActionStates.Span[1].Availability);
        Assert.Null(lockedFrame.ActionStates.Span[1].IsUnlocked);
        Assert.Equal(ActionBlockReason.NotDeclared, FrameQuery.ActionBlockedBy(lockedFrame, entries[1].Key));

        // 第三行：在表里、等级够 → 解锁，其余判定照常（这一发没在冷却、MP 够 → None）。
        world.SetPlayerLevel(92);
        Assert.True(world.TryCopyActionStates(entries, states, out _));
        var unlockedFrame = new CombatFrame() with { ActionStates = states.AsMemory() };
        Assert.Equal(Availability.Available, unlockedFrame.ActionStates.Span[0].Availability);
        Assert.True(unlockedFrame.ActionStates.Span[0].IsUnlocked);
        Assert.Equal(ActionBlockReason.None, FrameQuery.ActionBlockedBy(unlockedFrame, entries[0].Key));
        // 未声明那一档不随等级变：它压根不在表里，90 级也不在。
        Assert.Equal(ActionBlockReason.NotDeclared, FrameQuery.ActionBlockedBy(unlockedFrame, entries[1].Key));
    }

    // ── 可用性前提 ──────────────────────────────────────────────────

    // 两个量谱：一个无歌，一个 Wanderer's Minuet 在身。`SimulatedCombatWorld.DefaultGauge` 是 private，
    // 测试里自己造（主构造器是 Kind/SchemaVersion/Bard）。
    private static readonly JobGaugePayload NoSong =
        new(JobGaugeKind.Bard, 1, default(BardGauge));

    private static readonly JobGaugePayload MinuetUp =
        new(JobGaugeKind.Bard, 1, new BardGauge(BardSong.WanderersMinuet, 30_000, 1, 60,
            BardCoda.None, BardCoda.None, BardCoda.None));

    [Fact]
    public void PreconditionBlocksUseAndNamesItself()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(7404) with {                  // pitch-perfect
            Preconditions = [SimulatedActionCondition.SongActive()],
        });
        world.SetGauge(NoSong);

        Assert.False(world.IsReady(7404));
        // 裸的 `ActionKind` 是 Contracts 那个；提交时给的是 MemApi 那个，所以是 `.Action` 而不是 `.Ogcd`。
        var result = world.TryUseAction(7404, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(1));
        Assert.False(result.Succeeded);
        Assert.Contains("前提", world.LastFailureReason);   // 原因要指名，不能是笼统的"不就绪"
    }

    [Fact]
    public void PreconditionSatisfiedLeavesEverythingElseAlone()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(7404) with {
            Preconditions = [SimulatedActionCondition.SongActive()],
        });
        world.SetGauge(MinuetUp);
        Assert.True(world.IsReady(7404));
    }

    // 空量谱须判为不满足且不抛异常，与 ACR 侧 `frame.JobGauge?.Bard is { } gauge` 口径一致。
    [Fact]
    public void PreconditionsAreUnmetWhenTheGaugeHasNoBardSlot()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(7404) with { Preconditions = [SimulatedActionCondition.SongActive()] });
        world.Declare(SimulatedActionSpec.Ogcd(7409) with { Preconditions = [SimulatedActionCondition.ActiveSongIs((int)BardSong.WanderersMinuet)] });
        world.Declare(SimulatedActionSpec.Ogcd(16496) with { Preconditions = [SimulatedActionCondition.GaugeAtLeast(SimulatedGaugeField.SoulVoice, 20)] });
        // Kind 仍是 Bard，但槽位是 null（宿主拿不到这一份量谱时的形状）。
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, null));

        Assert.False(world.IsReady(7404));
        Assert.False(world.IsReady(7409));
        Assert.False(world.IsReady(16496));
    }

    // 使用条件判定忽略复唱/读条/动画锁，但资源、等级与动作前提照常参与：热键图标据此与独立冷却分开压暗。
    [Fact]
    public void UseConditionsIgnoreRecastButFollowResourcesAndPreconditions()
    {
        const uint actionId = 101;   // raging-strikes
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Level = 100, CurrentMp = 10_000, MaxMp = 10_000 });
        world.Declare(SimulatedActionSpec.Ogcd(actionId) with { RecastMs = 120_000, ResourceCost = 2_000, Level = 100 });
        world.PutOnRecast(actionId, 30_000);

        Assert.False(world.IsReady(actionId));              // 复唱中：就绪判定为 false
        Assert.True(world.AreUseConditionsMet(actionId));   // 使用条件忽略复唱

        world.SetPlayer(SimulatedPlayer.Default with { Level = 100, CurrentMp = 1_000, MaxMp = 10_000 });
        Assert.False(world.AreUseConditionsMet(actionId));  // 资源不足

        world.SetPlayer(SimulatedPlayer.Default with { Level = 99, CurrentMp = 10_000, MaxMp = 10_000 });
        Assert.False(world.AreUseConditionsMet(actionId));  // 等级不足

        world.SetPlayer(SimulatedPlayer.Default with { Level = 100, CurrentMp = 10_000, MaxMp = 10_000 });
        world.Declare(SimulatedActionSpec.Ogcd(7404) with { Preconditions = [SimulatedActionCondition.SongActive()] });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, default(BardGauge)));
        Assert.False(world.AreUseConditionsMet(7404));      // 动作前提不满足
    }

    // `OwnsStatus` 须校验施加者为玩家自己（与 `FrameQuery` 对齐），施加者为他人或 null 时均不满足。
    [Fact]
    public void OwnsStatusRequiresThePlayerAsTheSource()
    {
        const ulong playerObjectId = 1;   // `SimulatedPlayer.Default.ObjectId`
        const ulong someoneElse = 2;

        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(7409) with { Preconditions = [SimulatedActionCondition.OwnsStatus(3861)] });

        // 玩家身上有 3861，施加者也是玩家 → 满足（这是唯一会走成 true 的那一档）。
        world.SetStatuses([new StatusSnapshot(playerObjectId, 3861, playerObjectId, 20_000, 1)]);
        Assert.True(world.IsReady(7409));

        // 同一个状态 id、同样挂在玩家身上，但施加者是别人 → 不满足。
        world.SetStatuses([new StatusSnapshot(playerObjectId, 3861, someoneElse, 20_000, 1)]);
        Assert.False(world.IsReady(7409));

        // 施加者读不到（null）→ 同样不算"自己有"。
        world.SetStatuses([new StatusSnapshot(playerObjectId, 3861, null, 20_000, 1)]);
        Assert.False(world.IsReady(7409));
    }

    // `SongRemainingMs` 是 long，阈值 `Value` 是 int：比的时候把阈值提升，不许把读数窄化。
    // 窄化会把超出 int 范围的读数读成负数，"歌还剩很久"这种声明就直接判反了。
    [Fact]
    public void PreconditionComparesSongRemainingInFullWidth()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(7404) with {
            Preconditions = [SimulatedActionCondition.GaugeAtLeast(SimulatedGaugeField.SongRemainingMs, int.MaxValue)],
        });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, long.MaxValue, 1, 60, BardCoda.None, BardCoda.None, BardCoda.None)));

        Assert.True(world.IsReady(7404));
    }

    // 失败原因要指名是哪一条前提：只报笼统的「不就绪」分不出「前提挡的」与「复唱没走完」，处置完全不同。
    // 渲染一律带载荷——状态 id、阈值、量谱字段的数值都要在场。量谱字段只报数值不报职业枚举名：
    // `SimulatedCombatWorld` 是宿主侧、不认识 `BardSong`，名字留给包的诊断行。
    [Fact]
    public void PreconditionFailureNamesItsOperand()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(7404) with { Preconditions = [SimulatedActionCondition.ActiveSongIs((int)BardSong.ArmysPaeon)] });
        world.Declare(SimulatedActionSpec.Ogcd(7409) with { Preconditions = [SimulatedActionCondition.OwnsStatus(3861)] });
        world.Declare(SimulatedActionSpec.Ogcd(16496) with { Preconditions = [SimulatedActionCondition.GaugeAtLeast(SimulatedGaugeField.SoulVoice, 80)] });
        world.SetGauge(NoSong);

        Assert.False(world.TryUseAction(7404, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(1)).Succeeded);
        Assert.Contains("活动歌 等于 2", world.LastFailureReason);

        Assert.False(world.TryUseAction(7409, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(1)).Succeeded);
        Assert.Contains("3861", world.LastFailureReason);

        Assert.False(world.TryUseAction(16496, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(1)).Succeeded);
        Assert.Contains("80", world.LastFailureReason);
    }

    // ── 诗人技能表的数据 ────────────────────────────────────────────
    // 真机上这些数值来自 Lumina 的 Action 表（模拟环境里那是物理墙），只能人工写进表里；「等级写错」就是
    // 「某个等级下哪些技能可学会」答错，没有第二处读数能纠正它。

    // 验收口径：跑满级 ACR 是主用例，所以 100 级下整套 catalog 必须全部解锁。这条同时是低级形态必须进表
    // 的理由：`ResolveActionId` 在替换门以下停在原形态，原形态不在表里就会被答成 `NotDeclared`。
    [Fact]
    public void MaxLevelUnlocksEveryCatalogEntry()
    {
        var world = new SimulatedCombatWorld();
        world.DeclareRange(BardActionTable.BardDefaults);
        world.SetPlayerLevel(100);

        foreach (var entry in AEAssist.ACR.BardAI.BardActions.Entries)
        {
            if (entry.CanonicalId == 0) continue;   // 药水条目由 SetPotionItemId 解析，另算
            Assert.True(world.IsUnlocked(entry.CanonicalId), $"100 级下 {entry.CanonicalId} 应当已解锁");
        }
    }

    // 反向的那一半（表 ⊆ catalog）不成立：技能表是环境那一份、按 1-100 替换链声明，替换源与工具动作都占行，
    // 条目本来就比单个包的 catalog 多。真正会漂的方向（catalog 里的 key/id 在表里找不到）由
    // `MaxLevelUnlocksEveryCatalogEntry` 与 `SimulatedActionKeyTableTests` 继续钉。

    // 上面那条断的是表；这条断的是 `Declare` 本身对任何输入都挡得住：两条边共用同一个
    // `ReplacementMinLevel`，两处都写就是「同一条边两个源头」。
    [Fact]
    public void DeclareRejectsARowCarryingBothEdgeKinds()
    {
        var world = new SimulatedCombatWorld();
        Assert.Throws<ArgumentException>(() =>
            world.Declare(SimulatedActionSpec.Gcd(97, canonicalId: 100, replacementInto: 98)));
    }

    // 75 级（替换门以下）97 不触发升级且仍在表内，帧上应报 `Available`、作者侧报 `None` 而非 `NotDeclared`。
    [Fact]
    public void BelowTheGateTheLowLevelFormIsStillDeclared()
    {
        const uint heavyShotId = 97;
        const uint burstShotId = 16495;

        var world = new SimulatedCombatWorld();
        world.DeclareRange(BardActionTable.BardDefaults);

        var entries = new[]
        {
            new ActionSamplerEntry(new("heavy-shot"), heavyShotId, (byte)ActionKind.Gcd, (byte)ActionTargetCompatibility.Hostile, true)
        };
        var states = new ActionStateSnapshot[entries.Length];

        // 75 级：Heavy Shot Mastery 的门是 76，所以解析停在原形态上，原形态必须答得出来。
        world.SetPlayerLevel(75);
        Assert.True(world.IsUnlocked(heavyShotId));   // 在表里 + 等级够（Gcd(97) 的 Level 是 1）

        Assert.True(world.TryCopyActionStates(entries, states, out _));
        var belowGate = new CombatFrame() with { ActionStates = states.AsMemory() };
        Assert.Equal(heavyShotId, belowGate.ActionStates.Span[0].ResolvedId);   // 门以下停在原形态
        Assert.Equal(Availability.Available, belowGate.ActionStates.Span[0].Availability);
        Assert.True(belowGate.ActionStates.Span[0].IsUnlocked);
        Assert.Equal(ActionBlockReason.None, FrameQuery.ActionBlockedBy(belowGate, entries[0].Key));

        // 到门翻面：解析成升级形态，仍然 Available——两档都不是 NotDeclared。
        world.SetPlayerLevel(76);
        Assert.True(world.TryCopyActionStates(entries, states, out _));
        var atGate = new CombatFrame() with { ActionStates = states.AsMemory() };
        Assert.Equal(burstShotId, atGate.ActionStates.Span[0].ResolvedId);
        Assert.Equal(Availability.Available, atGate.ActionStates.Span[0].Availability);
        Assert.True(atGate.ActionStates.Span[0].IsUnlocked);
        Assert.Equal(ActionBlockReason.None, FrameQuery.ActionBlockedBy(atGate, entries[0].Key));
    }

    // 五条 trait 驱动的替换链，逐条在门的两侧断言一次（design 第八节验收口径第 2 条）。
    // 表的形状：一条边只有一个源头——升级形态用 `CanonicalId` 指回低级形态，学会门与替换门都写在升级形态上，
    // 低级形态是不带边的普通条目。两边都写会让同一条边有两个可能各自变得不一致的源头。
    [Fact]
    public void BardUpgradeChainsMatchTheSourcedTable()
    {
        AssertUpgrade(97, 16495, 76);    // Heavy Shot Mastery
        AssertUpgrade(100, 7406, 64);    // Bite Mastery（毒）
        AssertUpgrade(113, 7407, 64);    // Bite Mastery（风）
        AssertUpgrade(36974, 16494, 72); // Wide Volley Mastery
        AssertUpgrade(106, 25783, 82);   // Quick Nock Mastery
        AssertUpgrade(110, 36975, 92);   // Bloodletter Mastery

        // 92 级只升级 Bloodletter，Rain of Death 一直是它自己：`RequiresReplacementResolution` 只是
        // 「宿主侧要走 `GetAdjustedActionId`」的提示，不等于它有等级升级边。本表的边只从升级形态的
        // `CanonicalId` 来，所以「顺手给 117 补一条链」会表现为某一条的 `CanonicalId == 117`。
        Assert.Equal(0u, Spec(117).ReplacementInto);
        Assert.DoesNotContain(BardActionTable.BardDefaults, spec => spec.CanonicalId == 117);
    }

    // 满级速度→GCD：2500 是 0 加成（面板 420）的基准，真机 1162 对应 2415ms。只钉公式，不把某个人的速度
    // 写进默认基线。
    [Fact]
    public void SkillSpeedShortensTheGcdAtLevel100()
    {
        Assert.Equal(2_500f, SimulatedActionTiming.GcdMsForSkillSpeed(SimulatedActionTiming.Level100BaseSkillSpeed));
        Assert.Equal(2_415f, SimulatedActionTiming.GcdMsForSkillSpeed(1_162));
        Assert.Equal(1_932f, SimulatedActionTiming.CastMsForSpellSpeed(2_000f, 1_162));
    }

    // ── 世界状态初始化面：把场景铺到战斗中途 ────────────────────────
    // 支持指定冷却/复唱的已过去时间，用于直接构造「爆发刚打完」或「打完一段时间后」等中途场景。

    [Fact]
    public void SetupCanParkAnActionMidRecast()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(101) with { RecastMs = 120_000 });   // raging-strikes

        world.PutOnRecast(101, 30_000);
        Assert.False(world.IsReady(101));
        Assert.Equal(90_000f, world.GetCooldownMs(101), 1f);      // 还要 90 秒

        world.PutOnRecast(101, 120_000);
        Assert.True(world.IsReady(101));                          // 铺成"早就转好了"
    }

    // 铺进去的就是 `Advance` 推的那一条时间轴上的一段，不是另记一本账。
    [Fact]
    public void SetupParkedRecastAgesOnTheSameTimeline()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(101) with { RecastMs = 120_000 });
        world.PutOnRecast(101, 30_000);

        world.Advance(60_000);
        Assert.False(world.IsReady(101));                         // 一共过去 90 秒，还差 30 秒

        world.Advance(30_000);
        Assert.True(world.IsReady(101));
    }

    // 钳位两侧都过一遍：超出总时长钳成"早就转好了"（场景说"铺得尽可能久"是一句正当的话，不该抛），
    // 负数钳成"刚打出去"。充能层数是从这一份 Elapsed 里算出来的，不是为铺中间态另开的一个字段。
    [Fact]
    public void SetupParkedElapsedIsClampedToTheRecastRange()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(110) with { RecastMs = 15_000, Charges = 3 });   // bloodletter

        world.PutOnRecast(110, 999_999);
        Assert.True(world.IsReady(110));
        Assert.Equal(3u, world.CurrentCharges(110));

        world.PutOnRecast(110, 30_000);                           // 攒了两层：已经能按，还剩一层没攒
        Assert.Equal(2u, world.CurrentCharges(110));
        Assert.Equal(0f, world.GetCooldownMs(110));

        world.PutOnRecast(110, -5_000);
        Assert.Equal(0u, world.CurrentCharges(110));
        Assert.Equal(15_000f, world.GetCooldownMs(110));
    }

    // 道具那侧的读数在 `_itemRecasts`（帧的药水条目也读它）。它的"转好了"是不留记录，
    // 不是留一条"剩余 0"的记录——留着的话 `RecastActive` 与"剩余 0"两个读数会互相打架。
    [Fact]
    public void SetupCanParkAnItemMidRecast()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Item(49235));           // 30 秒的爆发药
        world.SetPotionItemId(49235);

        world.PutItemOnRecast(49235, 10_000);
        var parked = world.ReadItemState(49235);
        Assert.True(parked.RecastActive);
        Assert.Equal(20_000f, parked.RecastRemainingMs);

        // 帧里的药水条目读的是同一份状态：铺中间态对作者侧可见。
        var entries = new[] { new ActionSamplerEntry(new("potion"), 0, (byte)ActionKind.Potion, (byte)ActionTargetCompatibility.Self, false) };
        var states = new ActionStateSnapshot[1];
        Assert.True(world.TryCopyActionStates(entries, states, out _));
        Assert.Equal(20_000L, states[0].CooldownRemainingMs);
        Assert.False(states[0].IsUsable);

        world.PutItemOnRecast(49235, 999_999);
        var ready = world.ReadItemState(49235);
        Assert.False(ready.RecastActive);
        Assert.Equal(0f, ready.RecastRemainingMs);
    }

    // 铺的是状态，不是历史：世界不会因此声称这个动作被提交过，于是基于历史的读数（ACR 侧的
    // `FrameQuery.RecentlyUsedAction`）在铺出来的环境里读不到那一段——可预期的差异，记在 `AGENTS.md` 里。
    [Fact]
    public void SetupDoesNotFabricateActionHistory()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(101));
        world.Declare(SimulatedActionSpec.Item(49235));
        var before = world.ActionRequests;
        world.ReadActionSequence();                               // 首次读只播种，之后的"推进"才算发生过动作

        world.PutOnRecast(101, 1_000);

        Assert.Equal(before, world.ActionRequests);               // 铺的是状态，不是历史
        Assert.Equal(0u, world.LastActionId);
        Assert.False(world.ReadActionSequence().Advanced);

        // 道具那条路同一个不变式：两张复唱表都是状态，提交计数与动作序号都不动。
        world.PutItemOnRecast(49235, 1_000);
        Assert.Equal(before, world.ActionRequests);
        Assert.False(world.ReadActionSequence().Advanced);
    }

    // 未声明的 id 当场抛，不静默 no-op：铺进一个没有任何读法会读的地方就是最坏的那种模拟。动作与道具
    // 两侧各一条，加上「类别对不上」的两条。
    [Fact]
    public void SetupRefusesUndeclaredActions()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(101));
        world.Declare(SimulatedActionSpec.Item(49235));

        Assert.Throws<InvalidOperationException>(() => world.PutOnRecast(999999, 1_000));
        Assert.Throws<InvalidOperationException>(() => world.PutItemOnRecast(999999, 1_000));

        // 类别也要对得上：动作的复唱铺进 `_recasts`，道具的铺进 `_itemRecasts`，两张表各有各的读法。
        Assert.Throws<InvalidOperationException>(() => world.PutItemOnRecast(101, 1_000));
        Assert.Throws<InvalidOperationException>(() => world.PutOnRecast(49235, 1_000));
    }

    // ── 状态施加：带条件的列表 ──────────────────────────────────────
    // 支持一条动作附带多条带条件状态（如 Iron Jaws 刷新双 DoT、Apex Arrow 灵魂之声 ≥ 80 授予 Blast Arrow Ready），条件判定复用 `ConditionMet`。

    // 有歌那一份刻意与世界的 DefaultGauge 逐字段不同——DefaultGauge 是 Wanderer's Minuet / 30_000 /
    // 诗心 2 / 灵魂之声 80，夹具若与它相同，断言就分不出「场景铺了」与「世界本来就是」。
    private static readonly JobGaugePayload RichGauge =
        new(JobGaugeKind.Bard, 1, new BardGauge(BardSong.WanderersMinuet, 30_000, 1, 90,
            BardCoda.None, BardCoda.None, BardCoda.None));             // 灵魂之声 90：接近上限，用来钉钳制

    // 无条件的条目必须真的挂上：列表里混进条件机制之后，最容易坏的就是「没写条件」这一档——被当成
    // 「条件不成立」挡掉的话，自身 buff 永远挂不上，而且没有任何别的东西会红。
    [Fact]
    public void UnconditionedStatusAlwaysApplies()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(3558) with {
            AppliedStatuses = [new SimulatedAppliedStatus(3861, 30_000)],
        });
        Assert.True(world.TryUseAction(3558, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(1)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs); // 等 0.3s 状态落地
        Assert.True(OwnsStatus(world, 1, 3861));
    }

    // Apex Arrow → Blast Arrow Ready 的形状：条件只管这条状态挂不挂，不管动作成不成功——灵魂之声不够时
    // 动作照打（它自己的前提是 ≥ 20，那是另一回事），状态不挂。
    [Fact]
    public void ConditionedStatusIsGatedByItsOwnCondition()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(3558) with {
            AppliedStatuses = [new SimulatedAppliedStatus(2692, 30_000,
                Condition: SimulatedActionCondition.GaugeAtLeast(SimulatedGaugeField.SoulVoice, 80))],
        });

        world.SetGauge(NoSong);                              // 灵魂之声 0 → 条件不成立
        Assert.True(world.TryUseAction(3558, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(1)).Succeeded);
        Assert.False(OwnsStatus(world, 1, 2692));            // 动作成功，状态没挂

        world.SetGauge(RichGauge);                           // 灵魂之声 90 → 条件成立
        world.Advance(60_000);                               // 让它复唱转好
        Assert.True(world.TryUseAction(3558, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(1)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs); // 等 0.3s 状态落地
        Assert.True(OwnsStatus(world, 1, 2692));
    }

    // Iron Jaws 的形状：一发同时刷两条 DoT。只能刷一条时会出现「被选中却不刷新」，两条 DoT 照常留在
    // 刷新窗口里，下一发还是 Iron Jaws。
    [Fact]
    public void TwoStatusesApplyFromOneAction()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Gcd(3560) with {
            AppliedStatuses = [new SimulatedAppliedStatus(1200, 30_000), new SimulatedAppliedStatus(1201, 30_000)],
        });
        world.SetEntities([Dummy(7)]);                       // 裸世界里目标 7 没有实体，先铺上（玩家 id 1 才有豁免支）
        Assert.True(world.TryUseAction(3560, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(7)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs); // 等 0.3s 状态落地
        Assert.True(OwnsStatus(world, 7, 1200));
        Assert.True(OwnsStatus(world, 7, 1201));
    }

    // `RefreshOnly`：目标身上没有这条状态时不施加，已经有才刷新（真机只续已有的狂风蚀箭/烈毒咬箭）。
    // 少了这一档，模拟器会给「没 DoT 时打 Iron Jaws」白送两条 45 秒 DoT，训练出来的策略会把它学成起手，
    // 而真机上那一发只有 100 威力。
    [Fact]
    public void RefreshOnlyStatusAppliesOnlyWhenItIsAlreadyPresent()
    {
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Gcd(3560) with {
            AppliedStatuses = [
                new SimulatedAppliedStatus(1200, 45_000, Potency: 20f, RefreshOnly: true),
                new SimulatedAppliedStatus(1201, 45_000, Potency: 25f, RefreshOnly: true),
            ],
        });
        world.Declare(SimulatedActionSpec.Gcd(7406) with {
            AppliedStatuses = [new SimulatedAppliedStatus(1200, 45_000, Potency: 20f)],
        });
        world.SetEntities([Dummy(7)]);

        // 一条 DoT 都没有：Iron Jaws 打得出去，但一条都不铺。
        Assert.True(world.TryUseAction(3560, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(7)).Succeeded);
        Assert.False(OwnsStatus(world, 7, 1200));
        Assert.False(OwnsStatus(world, 7, 1201));

        // 先用普通 DoT 动作铺上 1200，再打 Iron Jaws：只续 1200，1201 仍然不铺。
        world.Advance(3_000);
        Assert.True(world.TryUseAction(7406, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(7)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs); // 等 0.3s 状态落地
        Assert.True(OwnsStatus(world, 7, 1200));
        Assert.False(OwnsStatus(world, 7, 1201));

        world.Advance(10_000);
        Assert.Equal(35_000, StatusRemaining(world, 7, 1200));
        Assert.True(world.TryUseAction(3560, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(7)).Succeeded);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs); // 等 0.3s 状态落地
        Assert.Equal(45_000, StatusRemaining(world, 7, 1200));   // 刷回满时长
        Assert.False(OwnsStatus(world, 7, 1201));
    }

    // DoT 是两份快照：增伤倍率之外，暴击/直击的发动率也在施加那一刻锁住（真机上战斗之声 141 的
    // +20% 直击，挂上去的 DoT 每跳都吃）。判据用两个世界的比值而不是绝对数：唯一差别是挂 DoT 时有没有战斗之声。
    // 7 跳全吃 = 1.05；只有前 6 跳吃 = 1.0429（即「每跳按当下率重判」）。
    [Fact]
    public void DotTicksKeepTheHitRatesSnapshottedWhenTheDotWasApplied()
    {
        static SimulatedCombatWorld Build()
        {
            var world = new SimulatedCombatWorld();
            world.DeclareRateModifiers(new SimulatedRateModifier(
                SimulatedActionCondition.OwnsStatus(141), DirectHitRateBonus: 0.20));
            // 战斗之声：20 秒、挂自己（141 是自身 buff）。
            world.Declare(SimulatedActionSpec.Ogcd(999) with {
                AppliedStatuses = [new SimulatedAppliedStatus(141, 20_000, Side: SimulatedStatusSide.Self)],
            });
            world.Declare(SimulatedActionSpec.Gcd(7407) with {
                AppliedStatuses = [new SimulatedAppliedStatus(1201, 45_000, Potency: 25f)],
            });
            world.SetEntities([Dummy(7)]);
            return world;
        }

        var buffed = Build();
        Assert.True(buffed.TryUseAction(999, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(7)).Succeeded);
        // 让动画锁过去再上 DoT（oGCD 与 GCD 同一瞬间提交会被锁挡住）。
        buffed.Advance(1_000);
        Assert.True(buffed.TryUseAction(7407, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(7)).Succeeded);

        var plain = Build();
        plain.Advance(1_000);
        Assert.True(plain.TryUseAction(7407, MemApiActionKind.Action, ResolvedActionTarget.ForObjectId(7)).Succeeded);

        // 再跑 21 秒：DoT 共 7 跳（1+3 … 1+21 秒），最后一跳时战斗之声（20 秒）已经到期。
        buffed.Advance(21_000);
        plain.Advance(21_000);
        Assert.Equal(7, buffed.DamageEvents);
        Assert.Equal(7, plain.DamageEvents);
        var ratio = buffed.TotalExpectedDamage / plain.TotalExpectedDamage;
        Assert.InRange(ratio, 1.049, 1.051);
    }

    private static SimulatedActionSpec Spec(uint actionId) =>
        BardActionTable.BardDefaults.First(s => s.ActionId == actionId);

    // 门的两侧各断言一次：门以下停在原形态，达到门解析成升级形态。
    private static void AssertUpgrade(uint from, uint to, byte atLevel)
    {
        var upgraded = Spec(to);
        Assert.Equal(from, upgraded.CanonicalId);           // 边只有一个源头：升级形态指回低级形态
        Assert.Equal(atLevel, upgraded.Level);              // 学会门
        Assert.Equal(atLevel, upgraded.ReplacementMinLevel);// 替换门（与学会门同值，这一跳随 trait 一起来）
        Assert.Equal(0u, Spec(from).ReplacementInto);       // 低级形态只是一条普通条目，不带边

        var world = new SimulatedCombatWorld();
        world.DeclareRange(BardActionTable.BardDefaults);

        world.SetPlayerLevel((byte)(atLevel - 1));
        Assert.Equal(from, world.CheckActionChange(from));

        world.SetPlayerLevel(atLevel);
        Assert.Equal(to, world.CheckActionChange(from));
    }

    // 一个可打的目标：敌对、可选中、没死、有血量。提交给 `ForObjectId(7)` 的用例必须先铺实体
    // （`TryReadLiveEntity` 只对玩家 objectId 有豁免支）。
    private static SimEntity Dummy(ulong objectId, uint hp = 10_000) =>
        new(new EntitySnapshot(objectId, 1, CombatEntityCategory.Hostile, Vector3.Zero, 1, 0, null, null, null, null,
            true, true, false, true, hp, hp, null, null, null), "Training Dummy");

    // 问「某对象身上有某状态」走公开的状态表读数（世界的 `OwnsStatus(uint)` 是私有的）。判据：挂载目标是
    // 指定对象、状态 id 对上；不查施加者——本文件的用例里状态全部由玩家经 `TryUseAction` 施加
    // （要分施加者的用例是 `OwnsStatusRequiresThePlayerAsTheSource`）。
    private static bool OwnsStatus(SimulatedCombatWorld world, ulong targetObjectId, uint statusId)
    {
        Span<StatusSnapshot> buffer = stackalloc StatusSnapshot[16];
        if (!world.TryCopyStatuses(buffer, out var count)) return false;
        for (var index = 0; index < count; index++)
            if (buffer[index].TargetObjectId == targetObjectId && buffer[index].StatusId == statusId)
                return true;
        return false;
    }

    // 同一条状态表读法的另一半：问「还剩多少毫秒」，没有这条状态（或读数缺失）返回 -1——不能拿 0 顶替，
    // 0 是「正要到期」的合法值。
    private static long StatusRemaining(SimulatedCombatWorld world, ulong targetObjectId, uint statusId)
    {
        Span<StatusSnapshot> buffer = stackalloc StatusSnapshot[16];
        if (!world.TryCopyStatuses(buffer, out var count)) return -1;
        for (var index = 0; index < count; index++)
            if (buffer[index].TargetObjectId == targetObjectId && buffer[index].StatusId == statusId)
                return buffer[index].RemainingMs ?? -1;
        return -1;
    }
}
