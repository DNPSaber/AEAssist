using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Mechanics;
using AEAssist4.TargetSelector;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 验证恩欧歼殛战（Territory 1362 / Content 1116）P2 踩塔「强制死斗/死斗」一对一独占强切规则与常规态排除行为。
/// </summary>
public sealed class EnuoExtremeTargetRuleTests
{
    private const uint TerritoryId = 1362;
    private const uint ContentId = 1116;
    private const ulong PlayerId = 268566687;
    private const ulong BossId = 1073743623;
    private const uint BossDataId = 19911;
    private const uint BossNameId = 14752;
    private const uint DefAddDataId = 19912;
    private const uint AtkAddDataId = 19913;
    private const uint HealAddDataId = 19914;
    private const uint BeaconDataId = 19915;
    private const uint AddNameId = 14756;

    [Fact]
    public void OutsideTerritoryOrWrongContent_DoesNotIntervene()
    {
        var rule = BuiltInDutyTargetRuleCatalog.CreateEnuoExtreme();
        Assert.Equal([TerritoryId], rule.TerritoryIds);

        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(100, 0, 100));
        var add = Hostile(1001, AtkAddDataId, AddNameId, new Vector3(105, 0, 100));
        StatusSnapshot[] statuses = [new(PlayerId, 5357, null, 0, null) { IsPermanent = true }, new(add.ObjectId, 5365, null, 0, null) { IsPermanent = true }];

        var wrongTerritory = BuildFrame(1000, 1000, 1361, 1115, new Vector3(100, 0, 105), BossId, [boss, add], statuses);
        Assert.Null(rule.GetExclusiveTarget(in wrongTerritory));
        Assert.False(rule.IsMechanicTarget(in wrongTerritory, in add));
        Assert.Equal(0, rule.GetPriority(in wrongTerritory, in boss));
        Assert.Equal(0, rule.GetPriority(in wrongTerritory, in add));

        var wrongContent = BuildFrame(1000, 1000, TerritoryId, 1115, new Vector3(100, 0, 105), BossId, [boss, add], statuses);
        Assert.Null(rule.GetExclusiveTarget(in wrongContent));
        Assert.False(rule.IsMechanicTarget(in wrongContent, in add));
        Assert.Equal(0, rule.GetPriority(in wrongContent, in boss));
        Assert.Equal(0, rule.GetPriority(in wrongContent, in add));
    }

    [Fact]
    public void AllEightDuelPairs_MatchOneToOneAndExcludeAllOtherTargets()
    {
        var rule = BuiltInDutyTargetRuleCatalog.CreateEnuoExtreme();
        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(100, 0, 100));
        var adds = new EntitySnapshot[8];
        var addStatuses = new List<StatusSnapshot>(9);
        for (var i = 0; i < 8; i++)
        {
            var dataId = (i % 3) switch { 0 => DefAddDataId, 1 => HealAddDataId, _ => AtkAddDataId };
            adds[i] = Hostile(2000UL + (ulong)i, dataId, AddNameId, new Vector3(100 + i, 0, 105));
            addStatuses.Add(new StatusSnapshot(adds[i].ObjectId, 5365u + (uint)i, null, 0, null) { IsPermanent = true });
        }

        EntitySnapshot[] entities = [boss, .. adds];
        for (var i = 0; i < 8; i++)
        {
            StatusSnapshot[] frameStatuses = [new(PlayerId, 5357u + (uint)i, null, 0, null) { IsPermanent = true }, .. addStatuses];
            var frame = BuildFrame(1000, 1000, TerritoryId, ContentId, new Vector3(100, 0, 102), BossId, entities, frameStatuses);

            Assert.Equal(adds[i].ObjectId, rule.GetExclusiveTarget(in frame));
            Assert.False(rule.IsMechanicTarget(in frame, in boss));
            Assert.Null(rule.GetPriority(in frame, in boss));

            for (var j = 0; j < 8; j++)
            {
                if (j == i)
                {
                    Assert.True(rule.IsMechanicTarget(in frame, in adds[j]));
                    Assert.Equal(1, rule.GetPriority(in frame, in adds[j]));
                }
                else
                {
                    Assert.False(rule.IsMechanicTarget(in frame, in adds[j]));
                    Assert.Null(rule.GetPriority(in frame, in adds[j]));
                }
            }
        }
    }

    [Fact]
    public void ForcedDuel_ForceSwitchesAtZeroMsAcrossManualHoldThrottleFocusLazyTurretCastAndUnlistedAdd()
    {
        var selectedIds = new List<ulong>();
        var selector = new TargetSelectorService(
            EnabledConfiguration(),
            CreateRecordingTargetApi(selectedIds),
            [BuiltInDutyTargetRuleCatalog.CreateEnuoExtreme()]);

        // 模拟 P2 时间轴 focus 仍挂在虚无巨影 19911 上，且策略为 LazyTurret。
        selector.SetTimelineSchedule(new TimelineSchedule(
            lengthMs: 600_000,
            segments: [],
            dotBlacklist: [],
            targets: [new TimelineTarget("looming_shadow", BossDataId, TimelineTargetRole.Focus, 100_000, 300_000, [], bnpcNameId: BossNameId)],
            burstWindows: []));
        selector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.LazyTurret, maxRangeYalms: 25f, phaseBound: true);

        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(100, 0, 100), hitbox: 12.5f);
        var myAdd = Hostile(3001, AtkAddDataId, AddNameId, new Vector3(115, 0, 100), hitbox: 5f);
        var otherAdd = Hostile(3002, AtkAddDataId, AddNameId, new Vector3(108, 0, 100), hitbox: 5f);
        var playerPos = new Vector3(112, 0, 100);

        // 先建立作用域并触发一次常规评估（将 _nextEvaluationAtMs 推后 150ms），同时玩家手动点在 Boss 上进入 1200ms 手动保留期且正在读条。
        var initFrame = BuildFrame(200_000, 200_000, TerritoryId, ContentId, playerPos, BossId, [boss], [], isCasting: true, listedIds: [BossId]);
        Assert.False(selector.TrySelectTarget(in initFrame, out _));

        // 50ms 后（仍在 150ms 节流与 1200ms 手动保留内），玩家获得 5364，配对小怪 3001 尚不在敌对列表中且正在读条。
        StatusSnapshot[] duelStatuses =
        [
            new(PlayerId, 5364, null, 0, null) { IsPermanent = true },
            new(myAdd.ObjectId, 5372, null, 0, null) { IsPermanent = true },
            new(otherAdd.ObjectId, 5371, null, 0, null) { IsPermanent = true },
        ];
        var duelSpawnFrame = BuildFrame(
            200_050, 200_050, TerritoryId, ContentId, playerPos, BossId,
            [boss, myAdd, otherAdd], duelStatuses,
            isCasting: true,
            listedIds: [BossId, otherAdd.ObjectId]);

        Assert.True(selector.TrySelectTarget(in duelSpawnFrame, out var selected));
        Assert.Equal(myAdd.ObjectId, selected);
        Assert.True(selector.LastSwitchTriggeredByDutyRule);
    }

    [Fact]
    public void ForcedDuel_SnapsBackAfterManualClickAway_AndTriggersZeroMsFromEmptyTarget()
    {
        var selectedIds = new List<ulong>();
        var selector = new TargetSelectorService(
            EnabledConfiguration(),
            CreateRecordingTargetApi(selectedIds),
            [BuiltInDutyTargetRuleCatalog.CreateEnuoExtreme()]);

        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(100, 0, 100), hitbox: 12.5f);
        var myAdd = Hostile(3001, AtkAddDataId, AddNameId, new Vector3(115, 0, 100), hitbox: 5f);
        var otherAdd = Hostile(3002, DefAddDataId, AddNameId, new Vector3(108, 0, 100), hitbox: 5f);
        var playerPos = new Vector3(112, 0, 100);
        StatusSnapshot[] duelStatuses =
        [
            new(PlayerId, 5360, null, 0, null) { IsPermanent = true },
            new(myAdd.ObjectId, 5368, null, 0, null) { IsPermanent = true },
            new(otherAdd.ObjectId, 5366, null, 0, null) { IsPermanent = true },
        ];

        // 1) 空目标先进行一次常规评估（将 _nextEvaluationAtMs 推至 100_150）。
        var emptyBeforeDuel = BuildFrame(100_000, 100_000, TerritoryId, ContentId, playerPos, null, [], []);
        Assert.False(selector.TrySelectTarget(in emptyBeforeDuel, out _));

        // 2) 50ms 后（节流期内）从空目标瞬锁配对小怪。
        var emptyWithDuel = BuildFrame(100_050, 100_050, TerritoryId, ContentId, playerPos, null, [boss, myAdd, otherAdd], duelStatuses);
        Assert.True(selector.TrySelectTarget(in emptyWithDuel, out var firstPick));
        Assert.Equal(myAdd.ObjectId, firstPick);

        // 客户端回写确认在配对小怪上。
        var confirmed = BuildFrame(100_100, 100_100, TerritoryId, ContentId, playerPos, myAdd.ObjectId, [boss, myAdd, otherAdd], duelStatuses);
        Assert.False(selector.TrySelectTarget(in confirmed, out _));

        // 3) 玩家手误点回虚无巨影 -> 同帧强切回配对小怪。
        var misclickBoss = BuildFrame(100_200, 100_200, TerritoryId, ContentId, playerPos, BossId, [boss, myAdd, otherAdd], duelStatuses);
        Assert.True(selector.TrySelectTarget(in misclickBoss, out var backFromBoss));
        Assert.Equal(myAdd.ObjectId, backFromBoss);

        // 确认回到配对小怪后，再手误点到他人小怪 -> 同帧强切回自己小怪。
        var confirmed2 = BuildFrame(100_250, 100_250, TerritoryId, ContentId, playerPos, myAdd.ObjectId, [boss, myAdd, otherAdd], duelStatuses);
        Assert.False(selector.TrySelectTarget(in confirmed2, out _));

        var misclickOther = BuildFrame(100_300, 100_300, TerritoryId, ContentId, playerPos, otherAdd.ObjectId, [boss, myAdd, otherAdd], duelStatuses);
        Assert.True(selector.TrySelectTarget(in misclickOther, out var backFromOther));
        Assert.Equal(myAdd.ObjectId, backFromOther);
    }

    [Fact]
    public void WithoutForcedDuel_ExcludesOtherDuelAddsFromHardAndAoeSelection_AndSelectsBoss()
    {
        var selectedIds = new List<ulong>();
        var selector = new TargetSelectorService(
            EnabledConfiguration(),
            CreateRecordingTargetApi(selectedIds),
            [BuiltInDutyTargetRuleCatalog.CreateEnuoExtreme()]);

        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(100, 0, 100), hitbox: 12.5f);
        var beacon = Hostile(4001, BeaconDataId, 14754, new Vector3(120, 0, 100), hitbox: 2f);
        var teammateAdd1 = Hostile(3001, DefAddDataId, AddNameId, new Vector3(104, 0, 100), hitbox: 5f);
        var teammateAdd2 = Hostile(3002, HealAddDataId, AddNameId, new Vector3(105, 0, 100), hitbox: 5f);
        var playerPos = new Vector3(106, 0, 100);
        StatusSnapshot[] otherStatuses =
        [
            new(teammateAdd1.ObjectId, 5365, null, 0, null) { IsPermanent = true },
            new(teammateAdd2.ObjectId, 5367, null, 0, null) { IsPermanent = true },
        ];

        var aoeProbe = new RecordingAoeProvider();
        var frame = BuildFrame(200_000, 200_000, TerritoryId, ContentId, playerPos, teammateAdd1.ObjectId, [boss, beacon, teammateAdd1, teammateAdd2], otherStatuses);
        Assert.True(selector.TrySelectTarget(in frame, aoeProbe, epoch: 1, out var selected, out _));
        Assert.Equal(BossId, selected);
        Assert.Contains(teammateAdd1.ObjectId, aoeProbe.LastExcludedIds);
        Assert.Contains(teammateAdd2.ObjectId, aoeProbe.LastExcludedIds);
        Assert.DoesNotContain(teammateAdd1.ObjectId, aoeProbe.LastEnemyIds);
        Assert.DoesNotContain(teammateAdd2.ObjectId, aoeProbe.LastEnemyIds);
    }

    [Fact]
    public void AfterPairedAddDefeated_ResumesNormalTargetingAndKeepsExcludingRemainingTeammateAdds()
    {
        var selectedIds = new List<ulong>();
        var selector = new TargetSelectorService(
            EnabledConfiguration(),
            CreateRecordingTargetApi(selectedIds),
            [BuiltInDutyTargetRuleCatalog.CreateEnuoExtreme()]);

        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(100, 0, 100), hitbox: 12.5f);
        var beacon = Hostile(4001, BeaconDataId, 14754, new Vector3(113, 0, 100), hitbox: 5f);
        var myAdd = Hostile(3001, AtkAddDataId, AddNameId, new Vector3(122, 0, 100), hitbox: 5f);
        var otherAdd = Hostile(3002, HealAddDataId, AddNameId, new Vector3(120, 0, 100), hitbox: 5f);
        var playerPos = new Vector3(120, 0, 100);

        // 死斗中选中自己小怪。
        StatusSnapshot[] duelStatuses =
        [
            new(PlayerId, 5364, null, 0, null) { IsPermanent = true },
            new(myAdd.ObjectId, 5372, null, 0, null) { IsPermanent = true },
            new(otherAdd.ObjectId, 5368, null, 0, null) { IsPermanent = true },
        ];
        var activeDuel = BuildFrame(200_000, 200_000, TerritoryId, ContentId, playerPos, BossId, [boss, myAdd, otherAdd], duelStatuses);
        Assert.True(selector.TrySelectTarget(in activeDuel, out var pickAdd));
        Assert.Equal(myAdd.ObjectId, pickAdd);

        // 自己小怪死亡、强制死斗解除；队友小怪仍在（更近）但必须继续排除，改选虚无巨影/光之征兆。
        var deadMyAdd = myAdd with { IsDead = true, CurrentHp = 0, IsTargetable = false };
        StatusSnapshot[] remainingOther = [new(otherAdd.ObjectId, 5368, null, 0, null) { IsPermanent = true }];
        var afterDuel = BuildFrame(201_000, 201_000, TerritoryId, ContentId, playerPos, myAdd.ObjectId, [boss, beacon, deadMyAdd, otherAdd], remainingOther);
        Assert.True(selector.TrySelectTarget(in afterDuel, out var resumed));
        Assert.Equal(beacon.ObjectId, resumed);
        Assert.NotEqual(otherAdd.ObjectId, resumed);
    }

    [Fact]
    public void PairedAddTemporarilyUntargetable_HoldsExclusivelyThenSelectsWhenTargetable()
    {
        var selectedIds = new List<ulong>();
        var selector = new TargetSelectorService(
            EnabledConfiguration(),
            CreateRecordingTargetApi(selectedIds),
            [BuiltInDutyTargetRuleCatalog.CreateEnuoExtreme()]);

        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(100, 0, 100), hitbox: 12.5f);
        var untargetableAdd = Hostile(3001, AtkAddDataId, AddNameId, new Vector3(115, 0, 100), hitbox: 5f) with { IsTargetable = false };
        var playerPos = new Vector3(112, 0, 100);
        StatusSnapshot[] duelStatuses =
        [
            new(PlayerId, 5364, null, 0, null) { IsPermanent = true },
            new(untargetableAdd.ObjectId, 5372, null, 0, null) { IsPermanent = true },
        ];

        // 配对小怪存活但暂不可选：空目标下等待，不误选大怪。
        var waitFrame = BuildFrame(200_000, 200_000, TerritoryId, ContentId, playerPos, null, [boss, untargetableAdd], duelStatuses);
        Assert.False(selector.TrySelectTarget(in waitFrame, out _));
        Assert.Empty(selectedIds);

        // 变为可选后立即选中。
        var readyAdd = untargetableAdd with { IsTargetable = true };
        var readyFrame = BuildFrame(200_050, 200_050, TerritoryId, ContentId, playerPos, null, [boss, readyAdd], duelStatuses);
        Assert.True(selector.TrySelectTarget(in readyFrame, out var picked));
        Assert.Equal(readyAdd.ObjectId, picked);
    }

    [Fact]
    public void CoexistsWithMechanicsPriorityTargetSource_DuringAndOutsideDuel()
    {
        var sink = new EncounterMechanicSink();
        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(100, 0, 100), hitbox: 12.5f);
        var myAdd = Hostile(3001, AtkAddDataId, AddNameId, new Vector3(115, 0, 100), hitbox: 5f);
        var otherAdd = Hostile(3002, HealAddDataId, AddNameId, new Vector3(108, 0, 100), hitbox: 5f);
        var playerPos = new Vector3(112, 0, 100);

        sink.BeginFrame(200f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = BossId, DataId = BossDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "looming" });
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = otherAdd.ObjectId, DataId = HealAddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 20, ReasonCode = "other_add" });
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = myAdd.ObjectId, DataId = AtkAddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 20, ReasonCode = "my_add" });

        var selectedIds = new List<ulong>();
        var selector = new TargetSelectorService(
            EnabledConfiguration(),
            CreateRecordingTargetApi(selectedIds),
            [BuiltInDutyTargetRuleCatalog.CreateEnuoExtreme()],
            priorityTargetSource: sink);

        // 死斗中：锁定自己小怪 3001（忽略高优先级列表里的 3002 和 19911）。
        StatusSnapshot[] duelStatuses =
        [
            new(PlayerId, 5364, null, 0, null) { IsPermanent = true },
            new(myAdd.ObjectId, 5372, null, 0, null) { IsPermanent = true },
            new(otherAdd.ObjectId, 5368, null, 0, null) { IsPermanent = true },
        ];
        var inDuel = BuildFrame(200_000, 200_000, TerritoryId, ContentId, playerPos, BossId, [boss, myAdd, otherAdd], duelStatuses);
        Assert.True(selector.TrySelectTarget(in inDuel, out var duelPick));
        Assert.Equal(myAdd.ObjectId, duelPick);

        // 非死斗中：队友小怪带 5368/5372 被排除，跳过它们改选 19911。
        StatusSnapshot[] otherOnlyStatuses =
        [
            new(myAdd.ObjectId, 5372, null, 0, null) { IsPermanent = true },
            new(otherAdd.ObjectId, 5368, null, 0, null) { IsPermanent = true },
        ];
        var outsideDuel = BuildFrame(201_000, 201_000, TerritoryId, ContentId, playerPos, null, [boss, myAdd, otherAdd], otherOnlyStatuses);
        Assert.True(selector.TrySelectTarget(in outsideDuel, out var normalPick));
        Assert.Equal(BossId, normalPick);
    }

    private sealed class RecordingAoeProvider : IAoeTargetingProvider
    {
        public HashSet<ulong> LastExcludedIds { get; } = [];
        public HashSet<ulong> LastEnemyIds { get; } = [];

        public AoeTargetingDecision SelectAoeTarget(in CombatFrame frame, AoeTargetingContext context, long epoch)
        {
            LastExcludedIds.Clear();
            LastEnemyIds.Clear();
            foreach (ref readonly var excluded in context.ExcludedEnemies.Span)
                LastExcludedIds.Add(excluded.ObjectId);
            foreach (ref readonly var enemy in context.Enemies.Span)
                LastEnemyIds.Add(enemy.ObjectId);
            return default;
        }
    }

    private static Configuration EnabledConfiguration() =>
        new()
        {
            TargetSelector = new TargetSelectorSettings
            {
                Enabled = true,
                KeepCurrentTarget = false,
                Priority = TargetSelectorPriority.Nearest,
            }
        };

    [Fact]
    public void PairedAddAtOneHp_DoesNotReturnExclusiveLock()
    {
        var rule = BuiltInDutyTargetRuleCatalog.CreateEnuoExtreme();
        var oneHpAdd = Hostile(3001, AtkAddDataId, AddNameId, new Vector3(110, 0, 100)) with { CurrentHp = 1 };
        StatusSnapshot[] statuses = [new(PlayerId, 5357, null, 0, null) { IsPermanent = true }, new(oneHpAdd.ObjectId, 5365, null, 0, null) { IsPermanent = true }];
        var frame = BuildFrame(1000, 1000, TerritoryId, ContentId, new Vector3(100, 0, 100), null, [oneHpAdd], statuses);

        Assert.Null(rule.GetExclusiveTarget(in frame));
    }

    [Fact]
    public void TargetSelectorIsDamageExcluded_BlocksOtherPlayersDuelAddsSoMultiDotSkipsThem()
    {
        // 复现 Issue #356 BRD3 03:06.25s：玩家无「强制死斗」，他人踩塔生成的「死斗」小怪 5365..5372 必须被判为伤害排除，
        // 避免诗人副目标 DoT（TargetSelection.Collect）给他人免疫小怪上毒。
        var selectedIds = new List<ulong>();
        var selector = new TargetSelectorService(
            EnabledConfiguration(),
            CreateRecordingTargetApi(selectedIds),
            [BuiltInDutyTargetRuleCatalog.CreateEnuoExtreme()]);

        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(100, 0, 100), hitbox: 12.5f);
        var otherAdd1 = Hostile(3001, AtkAddDataId, AddNameId, new Vector3(109.6f, 0, 123.1f));
        var otherAdd2 = Hostile(3002, HealAddDataId, AddNameId, new Vector3(90.4f, 0, 123.1f));

        // 场景 A：玩家未持有「强制死斗」→ 巨影可打，他人「死斗」小怪必须被排除。
        StatusSnapshot[] noDuelStatuses =
        [
            new(otherAdd1.ObjectId, 5365u, null, 0, null) { IsPermanent = true },
            new(otherAdd2.ObjectId, 5367u, null, 0, null) { IsPermanent = true },
        ];
        var frameNoDuel = BuildFrame(186_250, 186_250, TerritoryId, ContentId, new Vector3(90, 0, 100), BossId,
            [boss, otherAdd1, otherAdd2], noDuelStatuses);

        selector.TrySelectTarget(in frameNoDuel, out _);
        Assert.False(selector.IsDamageExcluded(in frameNoDuel, in boss));
        Assert.True(selector.IsDamageExcluded(in frameNoDuel, in otherAdd1));
        Assert.True(selector.IsDamageExcluded(in frameNoDuel, in otherAdd2));

        // 验证当宿主将 IsDamageExcluded 实体标为 IsInvincible=true 后，TargetSelection.Collect 仅保留虚无巨影。
        var projectedEntities = frameNoDuel.Entities.ToArray();
        for (var i = 0; i < projectedEntities.Length; i++)
        {
            if (selector.IsDamageExcluded(in frameNoDuel, in projectedEntities[i]))
                projectedEntities[i] = projectedEntities[i] with { IsInvincible = true };
        }
        var acrFrame = frameNoDuel with { Entities = projectedEntities };
        Span<ulong> collected = stackalloc ulong[8];
        var count = TargetSelection.Collect(in acrFrame, collected);
        Assert.Equal(1, count);
        Assert.Equal(BossId, collected[0]);

        // 场景 B：玩家持有「强制死斗」5357（配对 5365 / otherAdd1）→ 仅配对小怪放行，巨影与另一小怪均被排除。
        StatusSnapshot[] duelStatuses =
        [
            new(PlayerId, 5357u, null, 0, null) { IsPermanent = true },
            new(otherAdd1.ObjectId, 5365u, null, 0, null) { IsPermanent = true },
            new(otherAdd2.ObjectId, 5367u, null, 0, null) { IsPermanent = true },
        ];
        var frameInDuel = BuildFrame(212_000, 212_000, TerritoryId, ContentId, new Vector3(109, 0, 120), otherAdd1.ObjectId,
            [boss, otherAdd1, otherAdd2], duelStatuses);

        selector.TrySelectTarget(in frameInDuel, out _);
        Assert.False(selector.IsDamageExcluded(in frameInDuel, in otherAdd1));
        Assert.True(selector.IsDamageExcluded(in frameInDuel, in boss));
        Assert.True(selector.IsDamageExcluded(in frameInDuel, in otherAdd2));
    }

    [Fact]
    public void TargetSelectorIsDamageExcluded_RefreshesMechanicsForbiddenUnderKeepCurrentTargetAndClearsOutOfCombat()
    {
        var config = EnabledConfiguration();
        config.TargetSelector.KeepCurrentTarget = true;
        var forbiddenSource = new StubMechanicPriorityTargetSource();
        var selector = new TargetSelectorService(
            config,
            CreateRecordingTargetApi([]),
            dutyRules: [],
            priorityTargetSource: forbiddenSource);

        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(100, 0, 100), hitbox: 12.5f);
        var forbiddenAdd = Hostile(3001, AtkAddDataId, AddNameId, new Vector3(108, 0, 100));
        forbiddenSource.SetForbidden(
        [
            new PriorityTargetSpec
            {
                EntityId = forbiddenAdd.ObjectId,
                Kind = PriorityTargetKind.Forbidden,
                Priority = 100,
                ReasonCode = "gauntlet_forbidden"
            }
        ]);

        // KeepCurrentTarget = true 且无 AoE provider（!canScoreAoe）：仍须刷新机制禁打到 IsDamageExcluded。
        var combatFrame = BuildFrame(186_250, 186_250, TerritoryId, ContentId, new Vector3(90, 0, 100), BossId,
            [boss, forbiddenAdd], []);
        Assert.False(selector.TrySelectTarget(in combatFrame, aoe: null, epoch: 1, out _, out _));
        Assert.False(selector.IsDamageExcluded(in combatFrame, in boss));
        Assert.True(selector.IsDamageExcluded(in combatFrame, in forbiddenAdd));

        // 脱战且场内无敌对实体后，旧的 _damageExcludedTargets 必须清空，不残留至下一轮。
        forbiddenSource.SetForbidden([]);
        var outOfCombatFrame = combatFrame with
        {
            Header = new CombatFrameHeader(190_000, TerritoryId, 1),
            Player = combatFrame.Player with { InCombat = false, CurrentTargetObjectId = null },
            CurrentTarget = new CurrentTargetSnapshot(null),
            Encounter = combatFrame.Encounter with { InCombat = false },
            Entities = ReadOnlyMemory<EntitySnapshot>.Empty,
            EnemyList = new EnemyListSnapshot(Availability.Available, ReadOnlyMemory<EnemyListEntry>.Empty)
        };
        selector.TrySelectTarget(in outOfCombatFrame, aoe: null, epoch: 1, out _, out _);
        Assert.False(selector.IsDamageExcluded(in combatFrame, in forbiddenAdd));
    }

    [Fact]
    public void ForcedDuel_UnderKeepCurrentTarget_ReplacesLockedBossAndExcludesTeammateAdds()
    {
        var selectedIds = new List<ulong>();
        var config = EnabledConfiguration();
        config.TargetSelector.KeepCurrentTarget = true;
        var selector = new TargetSelectorService(
            config,
            CreateRecordingTargetApi(selectedIds),
            [BuiltInDutyTargetRuleCatalog.CreateEnuoExtreme()]);

        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(100, 0, 100), hitbox: 12.5f);
        var myAdd = Hostile(3001, AtkAddDataId, AddNameId, new Vector3(90.4f, 0, 123.1f), hitbox: 5f);
        var otherAdd = Hostile(3002, DefAddDataId, AddNameId, new Vector3(109.6f, 0, 123.1f), hitbox: 5f);
        var playerPos = new Vector3(92.6f, 0, 118.7f);

        // 先在 KeepCurrentTarget=true 下手动锁定虚无巨影并超过 1200ms 宽限期。
        var lockedBoss = BuildFrame(184_000, 184_000, TerritoryId, ContentId, playerPos, BossId, [boss], []);
        Assert.False(selector.TrySelectTarget(in lockedBoss, out _));

        // 185.353s 获得 5362（强制死斗），配对小怪 3001 获得 5370，队友小怪 3002 获得 5371：
        // 即使开启「当前有目标时不切换」，也必须自动转火到自己小怪，并将他人小怪标为禁打以免 AoE 计入。
        StatusSnapshot[] duelStatuses =
        [
            new(PlayerId, 5362u, null, 0, null) { IsPermanent = true },
            new(myAdd.ObjectId, 5370u, null, 0, null) { IsPermanent = true },
            new(otherAdd.ObjectId, 5371u, null, 0, null) { IsPermanent = true },
        ];
        var duelFrame = BuildFrame(185_353, 185_353, TerritoryId, ContentId, playerPos, BossId, [boss, myAdd, otherAdd], duelStatuses);
        Assert.True(selector.TrySelectTarget(in duelFrame, out var selected));
        Assert.Equal(myAdd.ObjectId, selected);
        Assert.True(selector.LastSwitchTriggeredByDutyRule);
        Assert.False(selector.IsDamageExcluded(in duelFrame, in myAdd));
        Assert.True(selector.IsDamageExcluded(in duelFrame, in otherAdd));

        // 切回自己小怪后保持锁定，不反复触发替换。
        var onOwnAdd = BuildFrame(185_500, 185_500, TerritoryId, ContentId, playerPos, myAdd.ObjectId, [boss, myAdd, otherAdd], duelStatuses);
        Assert.False(selector.TrySelectTarget(in onOwnAdd, out _));
    }

    private sealed class StubMechanicPriorityTargetSource : IMechanicPriorityTargetSource
    {
        private PriorityTargetSpec[] _forbidden = [];
        public ReadOnlySpan<PriorityTargetSpec> PriorityTargets => default;
        public int PriorityTargetCount => 0;
        public PriorityTargetSpec GetPriorityTarget(int index) => default;
        public ulong PriorityTargetsFingerprint => 0UL;
        public ulong PriorityTargetsGeneration => 0UL;
        public bool SuppressActions => false;
        public bool ForbidAllTargets => false;
        public ReadOnlySpan<PriorityTargetSpec> ForbiddenTargets => _forbidden;
        public void SetForbidden(PriorityTargetSpec[] specs) => _forbidden = specs;
    }

    private static IMemApiTarget CreateRecordingTargetApi(List<ulong> selectedIds) =>
        DispatchProxyStub.Create<IMemApiTarget>((method, args) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) or nameof(IMemApiTarget.TrySetMechanicTarget) =>
                Record(selectedIds, args?[0] is ulong id ? id : 0UL),
            nameof(IMemApiTarget.TryClearTarget) => true,
            nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

    private static bool Record(List<ulong> selectedIds, ulong objectId)
    {
        selectedIds.Add(objectId);
        return true;
    }

    private static CombatFrame BuildFrame(
        long sampledAtMs,
        long combatElapsedMs,
        uint territoryId,
        uint? contentId,
        Vector3 playerPos,
        ulong? currentTargetId,
        EntitySnapshot[] entities,
        StatusSnapshot[] statuses,
        bool isCasting = false,
        ulong[]? listedIds = null)
    {
        var ids = listedIds ?? entities.Select(static e => e.ObjectId).ToArray();
        var enemyList = new EnemyListEntry[ids.Length];
        for (var i = 0; i < ids.Length; i++)
            enemyList[i] = new EnemyListEntry(ids[i], 100);

        return default(CombatFrame) with
        {
            Header = new CombatFrameHeader(sampledAtMs, territoryId, 1),
            Player = new PlayerSnapshot(
                PlayerId, JobId.BlackMage, 100, playerPos, 0f, 100_000, 100_000, 10_000, 10_000,
                IsMoving: false, IsCasting: isCasting, CastActionId: isCasting ? 3577u : null, CastRemainingMs: isCasting ? 1500 : null,
                IsDead: false, InCombat: true, CurrentTargetObjectId: currentTargetId)
            {
                HitboxRadiusYalms = 0.5f,
            },
            CurrentTarget = new CurrentTargetSnapshot(currentTargetId),
            Encounter = new EncounterSnapshot(true, combatElapsedMs, null, territoryId, contentId, DutyState.InProgress, 1, false, false, false, null),
            EnemyList = new EnemyListSnapshot(Availability.Available, enemyList),
            Entities = entities,
            Statuses = statuses,
        };
    }

    private static EntitySnapshot Hostile(ulong objectId, uint dataId, uint nameId, Vector3 pos, float hitbox = 5f) =>
        new(
            objectId, dataId, CombatEntityCategory.Hostile, pos, hitbox, 0f,
            false, false, null, null, IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            318_227, 318_227, 0, 0, null)
        {
            BattleNpcNameId = nameId,
        };
}
