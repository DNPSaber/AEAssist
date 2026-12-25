using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.TargetSelector;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.TargetSelector;

/// <summary>
/// 目标选择器系统性回归测试：覆盖 Issue #218 0089 黑魔 P2 死斗配对与时间轴 focus 抢目标、
/// 机制多槽同优先级并列保活、以及无决斗状态时手动点选不被被动时间轴 focus 抢回。
/// </summary>
public sealed class TargetSelectorSystemicRegressionTests
{
    private const uint Ex75TerritoryId = 1362;
    private const ulong PlayerId = 268566687;
    private const ulong BossId = 1073743623;
    private const uint BossDataId = 19911;
    private const uint BossNameId = 14752;
    private const ulong Wave2AddId = 1073743615;
    private const ulong OtherAddId = 1073743616;
    private const uint AddDataId = 19913;
    private const uint AddNameId = 14756;

    [Fact]
    public void Ex75_0089_BlmP2_AutoTargetPicksDuelAddAndManualClickHoldsPastManualGrace()
    {
        var gate = new StatusDamageGate(CreateDuelStatusData());
        var selectedIds = new List<ulong>();
        var selector = new TargetSelectorService(
            EnabledConfiguration(),
            CreateRecordingTargetApi(selectedIds),
            dutyRules: [],
            statusDamageGate: gate);

        // 复现 0089 P2 基线时间轴：19911 仍在 focus 窗口 [175704..235507]，19913 Wave 1 窗口 [186564..208040] 已过期。
        selector.SetTimelineSchedule(new TimelineSchedule(
            lengthMs: 600_000,
            segments: [],
            dotBlacklist: [],
            targets:
            [
                new TimelineTarget("looming_shadow", BossDataId, TimelineTargetRole.Focus, 175_704, 235_507, [], bnpcNameId: BossNameId),
                new TimelineTarget("aggressive_shadow", AddDataId, TimelineTargetRole.Focus, 186_564, 208_040, [], bnpcNameId: AddNameId),
            ],
            burstWindows: []));

        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(100f, 0f, 100f), hitbox: 12.5f, maxHp: 9_863_154);
        var myAdd = Hostile(Wave2AddId, AddDataId, AddNameId, new Vector3(123.1f, 0f, 109.56f), hitbox: 5f, maxHp: 318_227);
        var otherAdd = Hostile(OtherAddId, AddDataId, AddNameId, new Vector3(109.57f, 0f, 123.1f), hitbox: 5f, maxHp: 318_227);
        var playerPos = new Vector3(121.13f, 0f, 106.82f);
        StatusSnapshot[] duelStatuses =
        [
            new(PlayerId, 5364, null, 0, null),
            new(Wave2AddId, 5372, null, 0, null),
            new(OtherAddId, 5371, null, 0, null),
        ];

        // 1) 自动选敌：虽然 19911 有 +100 TimelineFocus，但 1073743615 (5372) 获得 +200 StatusMatched 且 1073743616 (5371) 被屏蔽。
        var initial = BuildFrame(
            sampledAtMs: 220_000,
            combatElapsedMs: 220_000,
            playerPos: playerPos,
            currentTargetId: BossId,
            entities: [boss, myAdd, otherAdd],
            statuses: duelStatuses);
        Assert.True(selector.TrySelectTarget(in initial, out var autoSelected));
        Assert.Equal(Wave2AddId, autoSelected);

        // 2) 客户端回写目标到 19913 后，超过 ManualSelectionHoldMs (+5000ms) 仍稳定留在 19913。
        var heldAfterAuto = BuildFrame(
            sampledAtMs: 225_500,
            combatElapsedMs: 225_500,
            playerPos: playerPos,
            currentTargetId: Wave2AddId,
            entities: [boss, myAdd, otherAdd],
            statuses: duelStatuses);
        Assert.False(selector.TrySelectTarget(in heldAfterAuto, out _));

        // 3) 玩家先点回 19911 再手动点选 19913，超过 ManualSelectionHoldMs (+5000ms) 仍不得弹回 19911。
        var clickBoss = BuildFrame(
            sampledAtMs: 226_000,
            combatElapsedMs: 226_000,
            playerPos: playerPos,
            currentTargetId: BossId,
            entities: [boss, myAdd, otherAdd],
            statuses: duelStatuses);
        _ = selector.TrySelectTarget(in clickBoss, out _);

        var clickAdd = BuildFrame(
            sampledAtMs: 226_300,
            combatElapsedMs: 226_300,
            playerPos: playerPos,
            currentTargetId: Wave2AddId,
            entities: [boss, myAdd, otherAdd],
            statuses: duelStatuses);
        Assert.False(selector.TrySelectTarget(in clickAdd, out _));

        var holdAddLong = BuildFrame(
            sampledAtMs: 231_500,
            combatElapsedMs: 231_500,
            playerPos: playerPos,
            currentTargetId: Wave2AddId,
            entities: [boss, myAdd, otherAdd],
            statuses: duelStatuses);
        Assert.False(selector.TrySelectTarget(in holdAddLong, out _));
        Assert.Single(selectedIds);
        Assert.Equal(Wave2AddId, selectedIds[0]);
    }

    [Fact]
    public void EqualPriorityMechanicTargets_PreserveCurrentTargetPastManualHold()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(10f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = BossId,
            DataId = BossDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 10,
            ReasonCode = "big_mob",
        });
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = Wave2AddId,
            DataId = AddDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 10,
            ReasonCode = "small_add",
        });

        var selectedIds = new List<ulong>();
        var selector = new TargetSelectorService(
            EnabledConfiguration(),
            CreateRecordingTargetApi(selectedIds),
            dutyRules: [],
            priorityTargetSource: sink);

        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(100f, 0f, 100f), hitbox: 12.5f, maxHp: 9_863_154);
        var add = Hostile(Wave2AddId, AddDataId, AddNameId, new Vector3(110f, 0f, 100f), hitbox: 5f, maxHp: 318_227);
        var playerPos = new Vector3(108f, 0f, 100f);

        // 首帧目标在 bigMob（index 0），同优先级下允许保留当前目标。
        var startBoss = BuildFrame(10_000, 10_000, playerPos, BossId, [boss, add], []);
        Assert.False(selector.TrySelectTarget(in startBoss, out _));

        // 玩家手动点击 smallAdd（index 1），超过 ManualSelectionHoldMs (+5000ms) 后仍保留 smallAdd，不弹回 specs[0]。
        var clickSmallAdd = BuildFrame(10_300, 10_300, playerPos, Wave2AddId, [boss, add], []);
        Assert.False(selector.TrySelectTarget(in clickSmallAdd, out _));

        var afterHold = BuildFrame(16_000, 16_000, playerPos, Wave2AddId, [boss, add], []);
        Assert.False(selector.TrySelectTarget(in afterHold, out _));
        Assert.Empty(selectedIds);
    }

    [Fact]
    public void ManualClick_IsNotOverriddenByPassiveTimelineFocus_WhileAutoAcquisitionStillUsesFocus()
    {
        var selectedIds = new List<ulong>();
        var selector = new TargetSelectorService(
            EnabledConfiguration(),
            CreateRecordingTargetApi(selectedIds),
            dutyRules: []);
        selector.SetTimelineSchedule(new TimelineSchedule(
            lengthMs: 600_000,
            segments: [],
            dotBlacklist: [],
            targets:
            [
                new TimelineTarget("boss", BossDataId, TimelineTargetRole.Focus, 0, 300_000, [], bnpcNameId: BossNameId),
            ],
            burstWindows: []));

        // Boss 更远（20y 中心距），Add 更近（3y 中心距），均无决斗状态。
        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(120f, 0f, 100f), hitbox: 5f, maxHp: 5_000_000);
        var closerAdd = Hostile(Wave2AddId, AddDataId, AddNameId, new Vector3(103f, 0f, 100f), hitbox: 1f, maxHp: 300_000);
        var playerPos = new Vector3(100f, 0f, 100f);

        // 1) 无目标时自动选敌：被动 TimelineFocus 正常生效，优先选中更远的 Boss。
        var noTarget = BuildFrame(10_000, 10_000, playerPos, currentTargetId: null, [boss, closerAdd], []);
        Assert.True(selector.TrySelectTarget(in noTarget, out var initialAuto));
        Assert.Equal(BossId, initialAuto);

        // 客户端回写到 Boss。
        var bossConfirmed = BuildFrame(10_100, 10_100, playerPos, BossId, [boss, closerAdd], []);
        Assert.False(selector.TrySelectTarget(in bossConfirmed, out _));

        // 2) 玩家手动点击更近的有效小怪，超过 ManualSelectionHoldMs (+5000ms) 后仍不得被被动 focus 抢回 Boss。
        var manualClickAdd = BuildFrame(11_000, 11_000, playerPos, Wave2AddId, [boss, closerAdd], []);
        Assert.False(selector.TrySelectTarget(in manualClickAdd, out _));

        var afterManualHold = BuildFrame(16_500, 16_500, playerPos, Wave2AddId, [boss, closerAdd], []);
        Assert.False(selector.TrySelectTarget(in afterManualHold, out _));
        Assert.Single(selectedIds);
        Assert.Equal(BossId, selectedIds[0]);

        // 3) 若小怪死亡，清除手动保留语义并恢复自动选中 Boss。
        var deadAdd = closerAdd with { IsDead = true, CurrentHp = 0, IsTargetable = false };
        var addDied = BuildFrame(17_000, 17_000, playerPos, Wave2AddId, [boss, deadAdd], []);
        Assert.True(selector.TrySelectTarget(in addDied, out var fallbackBoss));
        Assert.Equal(BossId, fallbackBoss);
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

    private static IMemApiData CreateDuelStatusData()
    {
        var texts = new List<StatusTextInfo>();
        for (uint i = 0; i < 8; i++)
        {
            texts.Add(new StatusTextInfo(5357 + i, "强制死斗", "被强制参与死斗，只能对死斗目标造成伤害", 214399));
            texts.Add(new StatusTextInfo(5365 + i, "死斗", "强制目标与自己死斗，未被赋予强制死斗状态的对象无法对自身造成伤害", 214400));
        }
        var array = texts.ToArray();
        return DispatchProxyStub.Create<IMemApiData>((method, _) => method.Name switch
        {
            nameof(IMemApiData.GetStatusTexts) => array,
            nameof(IMemApiData.GetBnpcName) => null,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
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
        Vector3 playerPos,
        ulong? currentTargetId,
        EntitySnapshot[] entities,
        StatusSnapshot[] statuses)
    {
        var enemyList = new EnemyListEntry[entities.Length];
        for (var i = 0; i < entities.Length; i++)
            enemyList[i] = new EnemyListEntry(entities[i].ObjectId, 100);

        return default(CombatFrame) with
        {
            Header = new CombatFrameHeader(sampledAtMs, Ex75TerritoryId, 1),
            Player = new PlayerSnapshot(
                PlayerId, JobId.BlackMage, 100, playerPos, 0f, 100_000, 100_000, 10_000, 10_000,
                IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
                IsDead: false, InCombat: true, CurrentTargetObjectId: currentTargetId)
            {
                HitboxRadiusYalms = 0.5f,
            },
            CurrentTarget = new CurrentTargetSnapshot(currentTargetId),
            Encounter = new EncounterSnapshot(true, combatElapsedMs, null, Ex75TerritoryId, 1116, DutyState.InProgress, 1, false, false, false, null),
            EnemyList = new EnemyListSnapshot(Availability.Available, enemyList),
            Entities = entities,
            Statuses = statuses,
        };
    }

    private static EntitySnapshot Hostile(ulong objectId, uint dataId, uint nameId, Vector3 pos, float hitbox, uint maxHp) =>
        new(
            objectId, dataId, CombatEntityCategory.Hostile, pos, hitbox, 0f,
            false, false, null, null, IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            maxHp, maxHp, 0, 0, null)
        {
            BattleNpcNameId = nameId,
        };
}
