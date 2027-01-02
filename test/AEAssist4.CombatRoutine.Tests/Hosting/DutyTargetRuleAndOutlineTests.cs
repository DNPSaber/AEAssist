using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.TargetSelector;
using Xunit;
using ActionTarget = AEAssist4.CombatRoutine.Contracts.ActionTarget;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 验证三个副本机制目标规则（<c>meso_terminal</c>、<c>mandragora_crew</c>、<c>titan_hard</c>）与 <see cref="TargetOutlineController"/> 的业务决策行为。
/// </summary>
public sealed class DutyTargetRuleAndOutlineTests
{
    [Fact]
    public void MesoTerminalRuleMatchesAssignedHeadsmanPrioritizesCellHellmakerAndBlocksHellmakerForFugitive()
    {
        var rule = BuiltInDutyTargetRuleCatalog.CreateMesoTerminal();
        Assert.Equal([1292u], rule.TerritoryIds);

        var headsmanAlpha = Hostile(10, 18576, new Vector3(0, 0, 0));
        var headsmanBeta = Hostile(11, 18577, new Vector3(30, 0, 0));
        var nearHellmaker = Hostile(20, 18642, new Vector3(5, 0, 0));
        var farHellmaker = Hostile(21, 18642, new Vector3(32, 0, 0));

        // 非目标副本：不干预优先级。
        var outsideFrame = BuildDutyFrame(999, 999, [headsmanAlpha, nearHellmaker], []);
        Assert.False(rule.IsMechanicTarget(in outsideFrame, in nearHellmaker));
        Assert.Equal(0, rule.GetPriority(in outsideFrame, in nearHellmaker));

        // 开场未分配状态前：无标记处刑人可打（0），已带捕快标记（4546）的处刑人暂不可打（null）。
        var unmarkedFrame = BuildDutyFrame(1292, 1028, [headsmanAlpha, nearHellmaker], []);
        Assert.True(rule.IsMechanicTarget(in unmarkedFrame, in nearHellmaker));
        Assert.Equal(0, rule.GetPriority(in unmarkedFrame, in headsmanAlpha));
        Assert.Null(rule.GetPriority(in unmarkedFrame, in nearHellmaker));

        var captorMarkedFrame = BuildDutyFrame(1292, 1028, [headsmanAlpha], [new StatusSnapshot(10, 4546, 10, 30_000, 1)]);
        Assert.Null(rule.GetPriority(in captorMarkedFrame, in headsmanAlpha));

        // 玩家带罪犯 α（4542）：近处焦热刑具优先级 1，远处刑具与处刑人 β 为 null，处刑人 α 为 0。
        var assignedAlphaFrame = BuildDutyFrame(
            1292,
            1028,
            [headsmanAlpha, headsmanBeta, nearHellmaker, farHellmaker],
            [new StatusSnapshot(1, 4542, 10, 0, 1) { IsPermanent = true }]);
        Assert.Equal(1, rule.GetPriority(in assignedAlphaFrame, in nearHellmaker));
        Assert.Null(rule.GetPriority(in assignedAlphaFrame, in farHellmaker));
        Assert.Equal(0, rule.GetPriority(in assignedAlphaFrame, in headsmanAlpha));
        Assert.Null(rule.GetPriority(in assignedAlphaFrame, in headsmanBeta));

        // 玩家破狱（4550）：不再攻击任何刑具（null），处刑人均可攻击（0）。
        var fugitiveFrame = BuildDutyFrame(
            1292,
            1028,
            [headsmanAlpha, headsmanBeta, nearHellmaker],
            [new StatusSnapshot(1, 4542, 10, 0, 1) { IsPermanent = true }, new StatusSnapshot(1, 4550, 1, 15_000, 1)]);
        Assert.Null(rule.GetPriority(in fugitiveFrame, in nearHellmaker));
        Assert.Equal(0, rule.GetPriority(in fugitiveFrame, in headsmanAlpha));
        Assert.Equal(0, rule.GetPriority(in fugitiveFrame, in headsmanBeta));
    }

    [Fact]
    public void MandragoraCrewRuleOrdersOnionToQueenSkipsDeadAndTieBreaksByObjectId()
    {
        var rule = BuiltInDutyTargetRuleCatalog.CreateMandragoraCrew();
        Assert.Contains(558u, rule.TerritoryIds);

        var deadOnion = Hostile(10, 100, Vector3.Zero, nameId: 5090, currentHp: 0, isDead: true);
        var eggplantHighId = Hostile(15, 101, Vector3.Zero, nameId: 5091);
        var eggplantLowId = Hostile(12, 101, Vector3.Zero, nameId: 5091);
        var queen = Hostile(11, 104, Vector3.Zero, nameId: 5094);
        var unrelated = Hostile(9, 200, Vector3.Zero, nameId: 5095);

        var frame = BuildDutyFrame(558, null, [deadOnion, queen, eggplantHighId, eggplantLowId, unrelated], []);
        Assert.True(rule.IsMechanicTarget(in frame, in queen));
        Assert.False(rule.IsMechanicTarget(in frame, in unrelated));
        Assert.Equal(12ul, rule.GetExclusiveTarget(in frame));

        var nonTreasureFrame = BuildDutyFrame(1292, null, [queen], []);
        Assert.Null(rule.GetExclusiveTarget(in nonTreasureFrame));
    }

    [Fact]
    public void TitanHardRulePrioritizesGraniteGaolEvenWhenUnflaggedAsHostile()
    {
        var rule = BuiltInDutyTargetRuleCatalog.CreateTitanHard();
        Assert.Equal([293u], rule.TerritoryIds);

        var gaol = new EntitySnapshot(
            30, 1505, CombatEntityCategory.Friendly, new Vector3(2, 0, 0), 0.5f, 0f,
            false, false, null, null, IsTargetable: true, IsHostile: false, IsDead: false, InCombat: false,
            5_000, 5_000, 0, 0, null);
        var titan = Hostile(10, 1500, new Vector3(0, 0, 5));

        var titanFrame = BuildDutyFrame(293, 60, [titan, gaol], []);
        Assert.True(rule.IsMechanicTarget(in titanFrame, in gaol));
        Assert.Equal(1, rule.GetPriority(in titanFrame, in gaol));
        Assert.False(rule.IsMechanicTarget(in titanFrame, in titan));
        Assert.Equal(0, rule.GetPriority(in titanFrame, in titan));

        var wrongContentFrame = BuildDutyFrame(293, 61, [titan, gaol], []);
        Assert.False(rule.IsMechanicTarget(in wrongContentFrame, in gaol));
        Assert.Equal(0, rule.GetPriority(in wrongContentFrame, in gaol));
    }

    [Fact]
    public void TargetOutlineControllerTracksSecondaryAoeTargetAndClearsOnSwitchExpiryOrDisable()
    {
        var sink = new RecordingTargetOutline();
        var controller = new TargetOutlineController(sink);
        var aoeKey = new ActionCatalogKey("aoe-shot");

        var primary = Hostile(10, 1001, new Vector3(0, 0, 3));
        var splashCenter = Hostile(20, 1002, new Vector3(2, 0, 3));
        var frame = BuildDutyFrame(1292, 1028, [primary, splashCenter], []) with
        {
            Header = new CombatFrameHeader(1_000, 1292, 1),
            CurrentTarget = new CurrentTargetSnapshot(10),
            AoeTargeting = new AoeTargetingDecision(20, aoeKey, 320d, 2),
        };

        var intent = new ActionIntent(aoeKey, ActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(20));
        var resolved = ResolvedActionTarget.ForObjectId(20) with { FrozenDataId = 1002 };

        controller.ObserveSubmitted(in frame, intent, resolved, nowMs: 1_000);
        controller.Refresh(in frame, executionEnabled: true, isPaused: false, isStopped: false);
        Assert.Equal((20ul, 1002u), sink.LastTarget);

        // 玩家硬目标切到该 AoE 中心目标后，描边自动撤下。
        var switchedFrame = frame with
        {
            Header = new CombatFrameHeader(1_500, 1292, 1),
            CurrentTarget = new CurrentTargetSnapshot(20),
        };
        controller.Refresh(in switchedFrame, executionEnabled: true, isPaused: false, isStopped: false);
        Assert.Null(sink.LastTarget);
        Assert.Equal(2, sink.Updates.Count);

        // 重新记录后超过 2500ms 有效期时自动清除。
        controller.ObserveSubmitted(in frame, intent, resolved, nowMs: 2_000);
        var expiredFrame = frame with { Header = new CombatFrameHeader(4_500, 1292, 1) };
        controller.Refresh(in expiredFrame, executionEnabled: true, isPaused: false, isStopped: false);
        Assert.Null(sink.LastTarget);
    }

    private static CombatFrame BuildDutyFrame(
        uint territoryId,
        uint? contentId,
        EntitySnapshot[] entities,
        StatusSnapshot[] statuses) =>
        default(CombatFrame) with
        {
            Header = new CombatFrameHeader(1_000, territoryId, 1),
            Player = new PlayerSnapshot(
                1, JobId.Bard, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
                IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
                IsDead: false, InCombat: true, CurrentTargetObjectId: 10)
            {
                HitboxRadiusYalms = 0.5f,
            },
            CurrentTarget = new CurrentTargetSnapshot(10),
            Encounter = new EncounterSnapshot(true, 5_000, null, territoryId, contentId, DutyState.InProgress, 1, false, false, false, null),
            EnemyList = new EnemyListSnapshot(Availability.Unavailable, default),
            Entities = entities,
            Statuses = statuses,
        };

    private static EntitySnapshot Hostile(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        uint? nameId = null,
        uint currentHp = 100_000,
        bool isDead = false) =>
        new(
            objectId, dataId, CombatEntityCategory.Hostile, pos, 0.5f, 0f,
            false, false, null, null, IsTargetable: !isDead, IsHostile: true, IsDead: isDead, InCombat: true,
            currentHp, 100_000, 0, 0, null)
        {
            BattleNpcNameId = nameId,
        };

    private sealed class RecordingTargetOutline : IMemApiTargetOutline
    {
        public Vector2? MarkerPosition => null;

        public List<(ulong ObjectId, uint DataId)?> Updates { get; } = [];

        public (ulong ObjectId, uint DataId)? LastTarget { get; private set; }

        public void Update((ulong ObjectId, uint DataId)? target)
        {
            LastTarget = target;
            Updates.Add(target);
        }
    }
}
