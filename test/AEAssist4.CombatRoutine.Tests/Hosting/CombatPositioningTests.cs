using System.Numerics;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// 4 人本非首领战斗走位、4 级运动主权仲裁与读条保护、同楼层 Navex 吸附、走廊可行走位图接入，
/// 以及避险阶段误报、陈旧方案误熔断与 Debug RPC 无穷大防护回归测试。
/// </summary>
public sealed class CombatPositioningTests
{
    private static readonly CombatPositioningDutyContext DefaultTrashContext = new(
        IsDutyFlowEnabled: true,
        IsActive: true,
        IsNonBossCombatHold: true,
        IsBossArena: false,
        IsInsideBossArena: false,
        AnchorPosition: Vector3.Zero,
        LeashRadiusYalms: 30f);

    [Fact]
    public void MeleeRoleAppliesEnterStopHysteresisAndHalfSecondStopHold()
    {
        var controller = new CombatPositioningController();
        // 玩家碰撞箱 0.5 + 目标 0.5 = 1.0：中心距 4.2y → 净距 3.2y (> 2.8y 触发近战接敌)。
        var frameFar = MakeFrame(
            JobRole.MeleeDps,
            Vector3.Zero,
            inCombat: true,
            currentTargetId: 200UL,
            entities: [MakeHostile(200UL, new Vector3(4.2f, 0f, 0f))]);

        var r1 = controller.Evaluate(in frameFar, in DefaultTrashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.True(r1.IsActive);
        Assert.False(r1.PreferNavex);
        Assert.False(r1.RequireCastProtection);

        // 进入滞后区间：中心距 3.2y → 净距 2.2y (介于 1.8y 与 2.8y 之间)，应继续保持移动直至 <= 1.8y。
        var frameMid = MakeFrame(
            JobRole.MeleeDps,
            new Vector3(1.0f, 0f, 0f),
            inCombat: true,
            currentTargetId: 200UL,
            entities: [MakeHostile(200UL, new Vector3(4.2f, 0f, 0f))]);
        var r2 = controller.Evaluate(in frameMid, in DefaultTrashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.1f);
        Assert.True(r2.IsActive);

        // 到达停止距离内：中心距 2.6y → 净距 1.6y (<= 1.8y)，停止移动并启动 0.5s 停稳锁。
        var frameInRange = MakeFrame(
            JobRole.MeleeDps,
            new Vector3(1.6f, 0f, 0f),
            inCombat: true,
            currentTargetId: 200UL,
            entities: [MakeHostile(200UL, new Vector3(4.2f, 0f, 0f))]);
        var r3 = controller.Evaluate(in frameInRange, in DefaultTrashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.2f);
        Assert.False(r3.IsActive);

        // 停稳后 0.2s 目标略微拉开到 3.1y (> 2.8y)：无超距反馈时仍受 0.5s 停稳锁抑制，不抽搐重启。
        var rHold = controller.Evaluate(in frameFar, in DefaultTrashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.4f);
        Assert.False(rHold.IsActive);

        // 满 0.5s 停稳锁后（t=1.75s >= 1.2 + 0.5），恢复接敌。
        var rResume = controller.Evaluate(in frameFar, in DefaultTrashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.75f);
        Assert.True(rResume.IsActive);
    }

    [Fact]
    public void TankRoleCentersOnTrashPackCentroid()
    {
        var controller = new CombatPositioningController();
        var frame = MakeFrame(
            JobRole.Tank,
            Vector3.Zero,
            inCombat: true,
            currentTargetId: 201UL,
            entities:
            [
                MakeHostile(201UL, new Vector3(5.0f, 0f, 0f)),
                MakeHostile(202UL, new Vector3(7.0f, 0f, 4.0f))
            ]);

        var req = controller.Evaluate(in frame, in DefaultTrashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.True(req.IsActive);
        Assert.False(req.RequireCastProtection);
        Assert.Equal("tank_engage", req.Reason);
        Assert.True(req.Destination3D.X > 2.5f);
        Assert.True(req.Destination3D.Z > 0.5f);
    }

    [Fact]
    public void CasterRoleUsesRangeBandWithCastProtectionAndRoutesFarViaNavex()
    {
        var controller = new CombatPositioningController();
        // 玩家在 (0,0,0)，敌人被亲信拉到 28y 外（净距 27y > 21y）。
        var frame = MakeFrame(
            JobRole.MagicDps,
            Vector3.Zero,
            inCombat: false, // 本地尚未进战，但敌对实体正在打亲信队友！
            currentTargetId: 0UL,
            party: [MakePartyMember(10UL, JobRole.Tank, new Vector3(26f, 0f, 0f), isNpc: true)],
            entities: [MakeHostile(201UL, new Vector3(28f, 0f, 0f), inCombat: true, targetId: 10UL)]);

        var req = controller.Evaluate(in frame, in DefaultTrashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.True(req.IsActive);
        Assert.True(req.RequireCastProtection);
        Assert.True(req.PreferNavex); // 位移 > 9y 走 Navex。
        Assert.True(req.Destination3D.X is > 8f and < 15f);

        // 走到 16y 内（净距 15y <= 17y）停止。
        var arrivedFrame = MakeFrame(
            JobRole.MagicDps,
            new Vector3(12f, 0f, 0f),
            inCombat: true,
            currentTargetId: 201UL,
            party: [MakePartyMember(10UL, JobRole.Tank, new Vector3(26f, 0f, 0f), isNpc: true)],
            entities: [MakeHostile(201UL, new Vector3(28f, 0f, 0f), inCombat: true, targetId: 10UL)]);
        var stopReq = controller.Evaluate(in arrivedFrame, in DefaultTrashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 2.0f);
        Assert.False(stopReq.IsActive);
    }

    [Fact]
    public void PhysRangedTightensRangeForCloseAoeOnThreePlusMobs()
    {
        var controller = new CombatPositioningController();
        var closeAoeAction = new ActionStateSnapshot(
            new ActionCatalogKey("dnc.windmill"),
            Availability.Available,
            15993u,
            15993u,
            IsUnlocked: true,
            IsUsable: true,
            CooldownDurationMs: 2500,
            CooldownRemainingMs: 0,
            CurrentCharges: 1,
            MaximumCharges: 1,
            NextChargeRemainingMs: 0,
            CastTimeMs: 0,
            AnimationLockMs: 600,
            RecastGroup: 57,
            RangeYalms: 5.0f,
            TargetCompatibility: ActionTargetCompatibility.Self);

        // 15y 距离：常规远敏（Enter=21y）不动，但 3+ 小怪且存在 <=12y 近距 AoE 时收紧至 Enter=11y / Stop=8y。
        var frame = MakeFrame(
            JobRole.RangedDps,
            Vector3.Zero,
            inCombat: true,
            currentTargetId: 201UL,
            entities:
            [
                MakeHostile(201UL, new Vector3(15f, 0f, 0f)),
                MakeHostile(202UL, new Vector3(16f, 0f, 1f)),
                MakeHostile(203UL, new Vector3(14f, 0f, -1f))
            ],
            actions: [closeAoeAction]);

        var req = controller.Evaluate(in frame, in DefaultTrashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.True(req.IsActive);
        Assert.False(req.RequireCastProtection);
        Assert.Equal("ranged_aoe_engage", req.Reason);
    }

    [Fact]
    public void SummonerWithClassJobRoleThreeResolvesAsMagicDpsWithCastProtectionAndNoCloseAoeTightening()
    {
        var controller = new CombatPositioningController();
        Assert.Equal(JobRole.MagicDps, CombatPositioningController.ResolveEffectiveRole(JobId.Summoner, JobRole.RangedDps));
        Assert.Equal(JobRole.MagicDps, CombatPositioningController.ResolveEffectiveRole(JobId.BlackMage, JobRole.RangedDps));
        Assert.Equal(JobRole.MagicDps, CombatPositioningController.ResolveEffectiveRole(JobId.RedMage, JobRole.RangedDps));
        Assert.Equal(JobRole.MagicDps, CombatPositioningController.ResolveEffectiveRole(JobId.Pictomancer, JobRole.RangedDps));
        Assert.Equal(JobRole.RangedDps, CombatPositioningController.ResolveEffectiveRole(JobId.Bard, JobRole.RangedDps));

        var closeAoeAction = new ActionStateSnapshot(
            new ActionCatalogKey("smn.close_aoe"),
            Availability.Available,
            25822u,
            25822u,
            IsUnlocked: true,
            IsUsable: true,
            CooldownDurationMs: 2500,
            CooldownRemainingMs: 0,
            CurrentCharges: 1,
            MaximumCharges: 1,
            NextChargeRemainingMs: 0,
            CastTimeMs: 0,
            AnimationLockMs: 600,
            RecastGroup: 57,
            RangeYalms: 5.0f,
            TargetCompatibility: ActionTargetCompatibility.Self);

        // 15y 距离 + 3 只小怪 + 近距 AoE：模拟游戏 ClassJob.Role==3（JobRole.RangedDps）上报的召唤师，
        // 必须解析为 MagicDps，不得按远敏收紧到 11y 近距 AoE 射程，因此 15y 处原地不动。
        var frameInRange = MakeFrame(
            JobRole.RangedDps,
            Vector3.Zero,
            inCombat: true,
            currentTargetId: 201UL,
            entities:
            [
                MakeHostile(201UL, new Vector3(15f, 0f, 0f)),
                MakeHostile(202UL, new Vector3(16f, 0f, 1f)),
                MakeHostile(203UL, new Vector3(14f, 0f, -1f))
            ],
            actions: [closeAoeAction],
            jobId: JobId.Summoner);

        var stayReq = controller.Evaluate(in frameInRange, in DefaultTrashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.False(stayReq.IsActive);
        Assert.Equal(JobRole.MagicDps, controller.LastDiagnostics.EffectiveRole);
        Assert.Equal("WithinRange", controller.LastDiagnostics.SkipReason);

        // 28y 超距时应走法系接敌并开启读条保护（RequireCastProtection == true）。
        var frameFar = MakeFrame(
            JobRole.RangedDps,
            Vector3.Zero,
            inCombat: true,
            currentTargetId: 201UL,
            entities: [MakeHostile(201UL, new Vector3(28f, 0f, 0f))],
            actions: [closeAoeAction],
            jobId: JobId.Summoner);

        var moveReq = controller.Evaluate(in frameFar, in DefaultTrashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 2.0f);
        Assert.True(moveReq.IsActive);
        Assert.True(moveReq.RequireCastProtection);
        Assert.Equal("caster_engage", moveReq.Reason);
        Assert.Equal("Active", controller.LastDiagnostics.SkipReason);
        Assert.Equal(JobRole.MagicDps, controller.LastDiagnostics.EffectiveRole);
    }

    [Fact]
    public void Pull2BehindAnchorEngagesEnemyListMobTargetingAmbientNpcAndFallsBackToNpcTankWithZeroHostiles()
    {
        var pull2Context = new CombatPositioningDutyContext(
            IsDutyFlowEnabled: true,
            IsActive: true,
            IsNonBossCombatHold: true,
            IsBossArena: false,
            IsInsideBossArena: false,
            AnchorPosition: new Vector3(24.575f, 302f, 109.58f),
            LeashRadiusYalms: 25f);
        var playerPos = new Vector3(27.97f, 302f, 70.17f); // 距 pull_2 锚点 39.55y。

        // 场景 A：目标在 pull_2 处、InCombat=false 且锁的是场景中立 NPC（9999），但已在 EnemyList 仇恨列表内。
        var controller = new CombatPositioningController();
        var frameEnemyList = MakeFrame(
            JobRole.RangedDps,
            playerPos,
            inCombat: true,
            currentTargetId: 0UL,
            entities: [MakeHostile(301UL, new Vector3(24.575f, 302f, 109.58f), inCombat: false, targetId: 9999UL)],
            jobId: JobId.Summoner,
            enemyListIds: [301UL]);

        var reqMob = controller.Evaluate(in frameEnemyList, in pull2Context, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.True(reqMob.IsActive);
        Assert.True(reqMob.PreferNavex);
        Assert.True(reqMob.RequireCastProtection);
        Assert.Equal("caster_engage", reqMob.Reason);
        Assert.Equal(301UL, controller.LastDiagnostics.SelectedTargetId);
        Assert.Equal("Active", controller.LastDiagnostics.SkipReason);
        Assert.True(reqMob.Destination3D.Z > playerPos.Z + 15f);

        // 场景 B：距离过远导致 0 只活体敌对在实体范围内，但本地玩家已进战 → 必须兜底跟随前方的亲信坦克。
        var controllerFallback = new CombatPositioningController();
        var frameNoHostiles = MakeFrame(
            JobRole.RangedDps,
            playerPos,
            inCombat: true,
            currentTargetId: 0UL,
            party: [MakePartyMember(10UL, JobRole.Tank, new Vector3(25.0f, 302f, 108.0f), isNpc: true)],
            entities: [],
            jobId: JobId.Summoner);

        var reqTank = controllerFallback.Evaluate(in frameNoHostiles, in pull2Context, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.True(reqTank.IsActive);
        Assert.True(reqTank.PreferNavex);
        Assert.True(reqTank.RequireCastProtection);
        Assert.Equal("npc_tank_fallback", reqTank.Reason);
        Assert.Equal(10UL, controllerFallback.LastDiagnostics.SelectedTargetId);
        Assert.Equal("Active", controllerFallback.LastDiagnostics.SkipReason);
        Assert.True(reqTank.Destination3D.Z > playerPos.Z + 20f);

        // 场景 C：已进战目标距 pull_2 锚点超过 leash+25y（>50y），但在玩家 35y 搜索半径内（如 25y）→ 仍须选中并接敌。
        var controllerNearPlayer = new CombatPositioningController();
        var frameNearPlayerMob = MakeFrame(
            JobRole.RangedDps,
            playerPos,
            inCombat: true,
            currentTargetId: 0UL,
            entities: [MakeHostile(302UL, new Vector3(27.97f, 302f, 45.17f), inCombat: false, targetId: 9999UL)],
            jobId: JobId.Summoner,
            enemyListIds: [302UL]);

        var reqNearMob = controllerNearPlayer.Evaluate(in frameNearPlayerMob, in pull2Context, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.True(reqNearMob.IsActive);
        Assert.Equal(302UL, controllerNearPlayer.LastDiagnostics.SelectedTargetId);
        Assert.Equal("Active", controllerNearPlayer.LastDiagnostics.SkipReason);
    }

    [Fact]
    public void HealerRoleRespectsDualConstraintBetweenTankAndTarget()
    {
        var controller = new CombatPositioningController();
        // 坦克跑到 24y 外（> 20y 治疗距离），即使目标就在 15y 内，治疗也应先靠向坦克。
        var frame = MakeFrame(
            JobRole.Healer,
            Vector3.Zero,
            inCombat: true,
            currentTargetId: 201UL,
            party: [MakePartyMember(10UL, JobRole.Tank, new Vector3(24f, 0f, 0f), isNpc: true)],
            entities: [MakeHostile(201UL, new Vector3(15f, 0f, 0f))]);

        var req = controller.Evaluate(in frame, in DefaultTrashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.True(req.IsActive);
        Assert.True(req.RequireCastProtection);
        Assert.Equal("healer_follow_tank", req.Reason);
        Assert.True(req.Destination3D.X > 8f);
    }

    [Fact]
    public void NpcTankFallbackFollowsAheadTankAndClampsToLeash()
    {
        var controller = new CombatPositioningController();
        var tightLeash = DefaultTrashContext with { AnchorPosition = Vector3.Zero, LeashRadiusYalms = 15f };
        // 敌人尚未标记 InCombat 且未选中目标，但亲信坦克已跑出 22y 准备开怪。
        var frame = MakeFrame(
            JobRole.MagicDps,
            Vector3.Zero,
            inCombat: false,
            currentTargetId: 0UL,
            party: [MakePartyMember(10UL, JobRole.Tank, new Vector3(22f, 0f, 0f), isNpc: true)],
            entities: [MakeHostile(201UL, new Vector3(25f, 0f, 0f), inCombat: false, targetId: 0UL)]);

        var req = controller.Evaluate(in frame, in tightLeash, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.True(req.IsActive);
        Assert.Equal("npc_tank_fallback", req.Reason);
        // 拴绳钳位 <= 15y。
        Assert.InRange(req.Destination3D.X, 14.9f, 15.05f);
    }

    [Fact]
    public void NonBossCorridorLeashDoesNotClampEngagedWallToWallTargetOutOfCasterRange()
    {
        // Issue #325 T1292 复现：非首领持战锚点仍停留在 pull_1 (58.473, -596.374, 154.84)（Leash=25y），
        // 真人坦克把怪群拉上坡至 (114.5, -585, 140.4)，玩家站在 25y 拴绳边沿 (82, -585, 146)（距怪 33y > 25y 射程）。
        // 必须放行落点进入法系射程，绝不得把落点钳回旧锚点 25y 圈内导致停步打不到怪。
        var controller = new CombatPositioningController();
        var pull1Context = new CombatPositioningDutyContext(
            IsDutyFlowEnabled: true,
            IsActive: true,
            IsNonBossCombatHold: true,
            IsBossArena: false,
            IsInsideBossArena: false,
            AnchorPosition: new Vector3(58.473f, -596.374f, 154.84f),
            LeashRadiusYalms: 25f);

        var playerAtLeash = new Vector3(82f, -585f, 146f);
        var mobAtRampTop = new Vector3(114.5f, -585f, 140.4f);
        var frame = MakeFrame(
            JobRole.RangedDps,
            playerAtLeash,
            inCombat: false,
            currentTargetId: 0UL,
            party: [MakePartyMember(10UL, JobRole.Tank, new Vector3(113.4f, -585f, 137.1f), isNpc: false)],
            entities: [MakeHostile(301UL, mobAtRampTop, inCombat: true, targetId: 10UL)],
            jobId: JobId.BlackMage);

        var req = controller.Evaluate(in frame, in pull1Context, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.True(req.IsActive);
        Assert.Equal("caster_engage", req.Reason);
        Assert.True(CorridorNavexRouter.HorizontalDistance(req.Destination3D, mobAtRampTop) <= 18.5f,
            $"Destination {req.Destination3D} must be inside caster engagement range of {mobAtRampTop}");
    }

    [Fact]
    public void NonBossCombatHoldFallsBackToHumanDutyFinderTankWhenEngagedMobsOutOfSearchRange()
    {
        // Issue #325 DutyFinder 复现：真人坦克（IsNpcBuddy=false）将怪群拉出玩家 35y 搜索半径与旧锚点 25y 拴绳，
        // 战斗走位应兜底跟进真人坦克而非报 NoTargetNoNpcTank 原地停住。
        var controller = new CombatPositioningController();
        var pull1Context = new CombatPositioningDutyContext(
            IsDutyFlowEnabled: true,
            IsActive: true,
            IsNonBossCombatHold: true,
            IsBossArena: false,
            IsInsideBossArena: false,
            AnchorPosition: new Vector3(58.473f, -596.374f, 154.84f),
            LeashRadiusYalms: 25f);

        var playerPos = new Vector3(55f, -596f, 155f);
        var humanTankPos = new Vector3(113.4f, -585f, 137.1f);
        var farEngagedMobPos = new Vector3(116.0f, -585f, 134.1f); // 距锚点 61y (> 50y) 且距玩家 64y (> 35y)
        var frame = MakeFrame(
            JobRole.RangedDps,
            playerPos,
            inCombat: false,
            currentTargetId: 0UL,
            party: [MakePartyMember(10UL, JobRole.Tank, humanTankPos, isNpc: false)],
            entities: [MakeHostile(301UL, farEngagedMobPos, inCombat: true, targetId: 10UL)],
            jobId: JobId.BlackMage);

        var req = controller.Evaluate(in frame, in pull1Context, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.True(req.IsActive);
        Assert.Equal("npc_tank_fallback", req.Reason);
        Assert.Equal(10UL, controller.LastDiagnostics.SelectedTargetId);
        Assert.True(CorridorNavexRouter.HorizontalDistance(req.Destination3D, humanTankPos) <= 6.0f,
            $"Should follow human DutyFinder tank without clamping back to pull_1 leash, got {req.Destination3D}");
    }

    [Fact]
    public void OverlayQuickReloadModeSwitchesToNearestNodeWhenFarOrOnDifferentFloor()
    {
        var nearSnap = new AEAssist4.DutyFlow.DutyFlowDebugSnapshot(
            AEAssist4.DutyFlow.DutyFlowState.RunningNode, false, 0, 18, "pull_1", "pull_1",
            AEAssist4.DutyFlow.DutyFlowNodeKind.PullAnchor, string.Empty, 0, 0,
            Vector3.Zero, 10f, 10f, 1f, 2.5f, AEAssist4.DutyFlow.DutyFlowWaitCondition.None,
            AEAssist4.DutyFlow.DutyFlowWaitPhase.None, 0f, 0f, 0f, 0UL, 0u, false, false, false, false,
            true, false, AEAssist4.DutyFlow.DutyFlowFailureReason.None, string.Empty, default);
        Assert.Equal(AEAssist4.DutyFlow.DutyFlowResumeMode.ByOriginalNodeId,
            AEAssist4.DutyFlow.DutyFlowOverlayRenderer.ResolveQuickReloadMode(in nearSnap));

        var farSnap = nearSnap with { HorizontalDistanceYalms = 180f };
        Assert.Equal(AEAssist4.DutyFlow.DutyFlowResumeMode.NearestValidNode,
            AEAssist4.DutyFlow.DutyFlowOverlayRenderer.ResolveQuickReloadMode(in farSnap));

        var differentFloorSnap = nearSnap with { HorizontalDistanceYalms = 12f, HeightDeltaYalms = 12.3f };
        Assert.Equal(AEAssist4.DutyFlow.DutyFlowResumeMode.NearestValidNode,
            AEAssist4.DutyFlow.DutyFlowOverlayRenderer.ResolveQuickReloadMode(in differentFloorSnap));
    }

    [Fact]
    public void NpcTankFollowLocksNearbyRouteOnlyWhileFloorRequiresVerification()
    {
        var controller = new CombatPositioningController();
        var mechanics = new CombatPositioningMechanicsContext(true, false, false, false, false);
        var original = Follow(Vector3.Zero, new Vector3(13f, 0f, 0f), 1.0f);
        Assert.True(original.IsActive);
        Assert.False(original.PreferNavex);
        Assert.Equal("npc_tank_fallback", original.Reason);

        mechanics = mechanics with { RequiresVerifiedPath = true };
        var initial = Follow(Vector3.Zero, new Vector3(13f, 0f, 0f), 1.1f);
        Assert.True(initial.PreferNavex);
        var follow = Follow(new Vector3(2f, 0f, 1f), new Vector3(13f, 0f, 0.25f), 1.6f);
        Assert.True(follow.PreferNavex);
        Assert.Equal(initial.Destination3D, follow.Destination3D);
        var shifted = Follow(new Vector3(2f, 0f, 1f), new Vector3(13f, 0f, 3f), 1.7f);
        Assert.True(shifted.PreferNavex);
        Assert.NotEqual(initial.Destination3D, shifted.Destination3D);

        mechanics = mechanics with { RequiresVerifiedPath = false };
        var cleared = Follow(new Vector3(4f, 0f, 1f), new Vector3(13f, 0f, 3f), 2f);
        Assert.True(cleared.IsActive);
        Assert.False(cleared.PreferNavex);

        CombatPositioningRequest Follow(Vector3 player, Vector3 tank, float now)
        {
            var frame = MakeFrame(JobRole.MagicDps, player, inCombat: false, currentTargetId: 0,
                party: [MakePartyMember(10UL, JobRole.Tank, tank, isNpc: true)],
                entities: [MakeHostile(201UL, new Vector3(25f, 0f, 0f), inCombat: false, targetId: 0)]);
            return controller.Evaluate(in frame, in DefaultTrashContext, default, default, null, now,
                mechanicsContext: in mechanics);
        }
    }

    [Fact]
    public void VerifiedApproachRecomputesAReachedWaypointIfTheEnemyIsStillOutOfRange()
    {
        var controller = new CombatPositioningController();
        var mechanics = new CombatPositioningMechanicsContext(true, false, false, false, false) { RequiresVerifiedPath = true };
        var initial = MakeFrame(JobRole.MagicDps, Vector3.Zero, false, 201UL,
            entities: [MakeHostile(201UL, new Vector3(24.5f, 0f, 0f))]);
        var first = controller.Evaluate(in initial, in DefaultTrashContext, default, default, null, 1f,
            mechanicsContext: in mechanics);
        Assert.True(first.IsActive && first.PreferNavex);

        // 锚点位移未达到平常重算阈值，但到达旧站位时目标仍在停步范围外。
        var next = MakeFrame(JobRole.MagicDps, first.Destination3D, false, 201UL,
            entities: [MakeHostile(201UL, new Vector3(26f, 0f, 0f))]);
        var arrived = new CombatPositioningNavexFeedback(MacroNavigationStatus.Arrived, 0, first.Destination3D);
        var second = controller.Evaluate(in next, in DefaultTrashContext, default, default, null, 2f,
            navexFeedback: in arrived, mechanicsContext: in mechanics);
        Assert.True(second.IsActive && second.PreferNavex);
        Assert.True(second.Destination3D.X > first.Destination3D.X + first.ArrivalToleranceYalms);
    }

    [Fact]
    public void DirectApproachNeverWalksIntoActiveAoeHazardAndUsesNavexWhenLosBlocked()
    {
        var controller = new CombatPositioningController();
        var frame = MakeFrame(
            JobRole.MeleeDps,
            Vector3.Zero,
            inCombat: true,
            currentTargetId: 201UL,
            entities: [MakeHostile(201UL, new Vector3(6f, 0f, 0f))]);

        // 巨大 AoE 覆盖整个目标周围：直接近距接敌绝不踩火，返回非活跃。
        ReadOnlySpan<HazardPrimitive> fullCoverHazard =
        [
            HazardPrimitive.CreateCircle(new Vector2(6f, 0f), 10f, startSec: 1.0f, endSec: 5.0f)
        ];
        var blockedByAoe = controller.Evaluate(in frame, in DefaultTrashContext, CombatPositioningRangeFeedback.None, fullCoverHazard, null, nowSec: 1.0f);
        Assert.False(blockedByAoe.IsActive);

        // 清晰场地但视线受阻（562 / QueryGroundHasLineOfSight=false）：强制切 Navex 绕柱。
        controller.Reset();
        var losReq = controller.Evaluate(
            in frame,
            in DefaultTrashContext,
            new CombatPositioningRangeFeedback(201UL, IsOutOfRange: false, IsLineOfSightBlocked: true, AtMs: 1_000L),
            default,
            hasLineOfSight: static (_, _) => false,
            nowSec: 1.0f);
        Assert.True(losReq.IsActive);
        Assert.True(losReq.PreferNavex);
        Assert.Equal("los_blocked", losReq.Reason);
    }

    [Fact]
    public void MovementArbiterEnforcesFourTierPriorityAndCastProtectionOnCombatAndMacro()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation);

        var macro = new MacroMovementRequest(true, new Vector3(30f, 0f, 0f));
        var combatDirect = new CombatPositioningRequest(true, new Vector3(6f, 0f, 0f), 0.5f, PreferNavex: false, RequireCastProtection: true, "caster_engage");
        var micro = new MicroMovementRequest(true, true, new Vector3(0f, 0f, 5f));

        // 1. MacroNavex 读条保护：滑步窗外读条时暂停宏移动。
        var dMacroCastHold = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, CombatPositioningRequest.None, in macro, nowSec: 1.0f, isCastingOutsideSlidecast: true);
        Assert.Equal(MovementOwner.MacroNavex, dMacroCastHold.Owner);
        Assert.Equal(MovementLockReason.MacroCastHold, arbiter.LastLockReason);
        Assert.False(movement.IsOverrideActive);

        // 2. CombatPositioning 抢占 MacroNavex，且读条外同样受保护。
        var dCombatCastHold = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in combatDirect, in macro, nowSec: 1.1f, isCastingOutsideSlidecast: true);
        Assert.Equal(MovementOwner.CombatPositioning, dCombatCastHold.Owner);
        Assert.Equal(MovementLockReason.CombatPositioningCastHold, arbiter.LastLockReason);
        Assert.False(movement.IsOverrideActive);

        // 3. 预读条刹停（StopFlush）同样暂停 CombatPositioning。
        var dCombatFlush = arbiter.Update(
            Vector3.Zero,
            MicroMovementRequest.None,
            in combatDirect,
            in macro,
            nowSec: 1.2f,
            isCastingOutsideSlidecast: false,
            gcdRemainingMs: 45f,
            needStopBeforeNextCast: true,
            stopFlushMarginMs: 60,
            plannedNextCastMs: 1500);
        Assert.Equal(MovementOwner.CombatPositioning, dCombatFlush.Owner);
        Assert.True(dCombatFlush.StopFlushActive);
        Assert.Equal(MovementLockReason.MicroStopFlush, arbiter.LastLockReason);
        Assert.False(movement.IsOverrideActive);

        // 4. 未读条时 CombatPositioning 正常接管并压制 MacroNavex。
        var dCombatMove = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in combatDirect, in macro, nowSec: 1.3f, isCastingOutsideSlidecast: false);
        Assert.Equal(MovementOwner.CombatPositioning, dCombatMove.Owner);
        Assert.Equal(MovementLockReason.CombatPositioningDirect, arbiter.LastLockReason);
        Assert.True(movement.IsOverrideActive);

        // 5. MicroSolver 立即抢占 CombatPositioning。
        var dMicro = arbiter.Update(Vector3.Zero, in micro, in combatDirect, in macro, nowSec: 1.4f);
        Assert.Equal(MovementOwner.MicroSolver, dMicro.Owner);
        Assert.True(movement.IsOverrideActive);

        // 6. UserManualOverride 立即抢占一切。
        movement.SimulatedUserManualOverride = true;
        var dManual = arbiter.Update(Vector3.Zero, in micro, in combatDirect, in macro, nowSec: 1.5f);
        Assert.Equal(MovementOwner.UserManualOverride, dManual.Owner);
        Assert.False(movement.IsOverrideActive);
    }

    [Fact]
    public void MacroNavexControllerSnapsSameFloorOffMeshTargetButNeverAcrossSubMaps()
    {
        var stub = new SnapTestNavigationStub();
        var ctrl = new MacroNavexController(stub);

        // 同楼层轻微越界目标：PlanCreate 原始坐标失败后，自动吸附 <= 3y 的可行走点并成功算路。
        var offMeshSameFloor = new Vector3(12f, 0f, 0f);
        stub.NearestPointResult = new Vector3(10.5f, 0f, 0f);
        Assert.True(ctrl.StartMoveTo(Vector3.Zero, offMeshSameFloor));
        Assert.Equal(MacroNavigationStatus.Moving, ctrl.Status);
        Assert.Equal(1, stub.NearestPointQueries);

        // 跨副地图/跨楼层目标（如 T1208 Map 906 Y=-504 到 Map 905 Y=308）：绝不吸附，直接失败。
        var crossSubMap = new Vector3(30f, 308f, 168.8f);
        var beforeQueries = stub.NearestPointQueries;
        Assert.False(ctrl.StartMoveTo(new Vector3(-179.5f, -504f, -3.1f), crossSubMap));
        Assert.Equal(MacroNavigationStatus.Failed, ctrl.Status);
        Assert.Equal(beforeQueries, stub.NearestPointQueries);
    }

    [Fact]
    public void SyncRealtimeGuardExpiresCompletedPlanInsteadOfSpuriousPlanStaleFallback()
    {
        var guard = new SyncRealtimeGuard();
        var budget = new LatencyBudgetModel(80f, hasRttSample: true);
        var oldPlan = new CommittedTrajectoryPlan
        {
            IsValid = true,
            Epoch = 1UL,
            Generation = 1L,
            InputSampledAtMs = 1_000L,
            SolvedAtSec = 1.0f,
            CommitAtSec = 1.0f,
            SegmentCount = 1,
            TargetPointXZ = Vector2.Zero
        };
        oldPlan.Segments[0] = new TrajectorySegment
        {
            StartXZ = Vector2.Zero,
            EndXZ = Vector2.Zero,
            ArriveAtSec = 1.5f,
            DepartAtSec = 1.5f,
            MoveMode = TrajectoryMoveMode.Stop
        };

        // 1.1s 时吸收旧方案。
        var input1 = new RealtimeGuardInput
        {
            CurrentEpoch = 1UL,
            SampledAtMs = 1_100L,
            NowSec = 1.1f,
            SelfPositionXZ = Vector2.Zero,
            MoveSpeedYalmsPerSec = 6.0f,
            LatencyBudget = budget,
            WalkableDomain = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded()),
            Goal = GoalSpec.None()
        };
        var d1 = guard.Evaluate(in input1, default, default, oldPlan);
        Assert.Equal(RealtimeGuardReason.TrackingCommittedPlan, d1.Reason);

        // 50s 后（远超 oldPlan.EndSec = 1.5s），新小怪读条 3s 远期 AoE：旧方案应自然过期，不误报 PlanStaleFallback。
        ReadOnlySpan<HazardPrimitive> freshHazard =
        [
            HazardPrimitive.CreateCircle(new Vector2(20f, 0f), 4f, startSec: 53.0f, endSec: 55.0f)
        ];
        var input2 = input1 with { SampledAtMs = 51_000L, NowSec = 51.0f };
        var d2 = guard.Evaluate(in input2, freshHazard, default, newlyPublishedPlan: null);
        Assert.NotEqual(RealtimeGuardReason.PlanStaleFallback, d2.Reason);
        Assert.Equal(RealtimeGuardReason.IdleSafe, d2.Reason);
    }

    [Fact]
    public void MechanicsDebugStateProviderSerializesUnboundedArenaWithoutInfinityException()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = false;
        config.Mechanics.Radar.Enabled = true;
        config.Mechanics.CustomDutiesDirectory = FindDutiesDirectory();
        var cacheDir = Path.Combine(Path.GetTempPath(), "ae4-pos-cache-" + Guid.NewGuid().ToString("N"));
        try
        {
            var clock = new ZeroClock();
            using var host = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: cacheDir);
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            var hints = new MechanicsWorldHintsChannel();
            using var coordinator = new MechanicsCoordinator(
                config,
                host,
                new AutoHazardSensor(new MockMemApiData()),
                dispatcher,
                hints,
                new MechanicsUnplannedHitTracker());

            // 1. 无声明式场地的区域（如未知地图/主城）：BossArenaGate.LastSignedDistanceInside == +Infinity。
            var unboundedFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(900L, 9999u, 1UL),
                Encounter = new EncounterSnapshot { TerritoryId = 9999u, InCombat = false },
                Player = new PlayerSnapshot { ObjectId = 1UL, PositionYalms = new Vector3(10f, 0f, 10f), InCombat = false },
                Entities = ReadOnlyMemory<EntitySnapshot>.Empty
            };
            coordinator.OnCombatFrame(in unboundedFrame, isCombatPaused: false, isCombatStopped: false);
            Assert.False(coordinator.IsBossEngaged);
            Assert.True(float.IsPositiveInfinity(coordinator.LastArenaSignedDistanceInside));

            var arbiter = new MovementArbiter(new NoopMovement(), new NoopNavigation());
            var provider = new MechanicsDebugStateProvider(config, coordinator, arbiter);
            var root = new JsonObject();
            Assert.True(provider.Project("mechanics", root, DebugProjectionLimits.Default));
            Assert.Null(root["arenaGate"]?["signedDistanceInside"]);

            // 必须能无异常序列化为合法 JSON。
            var json = root.ToJsonString();
            Assert.Contains("\"arenaGate\"", json, StringComparison.Ordinal);

            // 2. T1208 4 人本非首领小怪战与脱战重置：不误触发首领交战或阶段切换。
            var trashFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, 1208u, 1UL),
                Encounter = new EncounterSnapshot { TerritoryId = 1208u, InCombat = true },
                Player = new PlayerSnapshot { ObjectId = 1UL, PositionYalms = new Vector3(25f, 302f, 37f), InCombat = true },
                Entities = new[] { MakeHostile(200UL, new Vector3(26f, 302f, 38f), isBoss: false) }
            };
            coordinator.OnCombatFrame(in trashFrame, isCombatPaused: false, isCombatStopped: false);
            Assert.False(coordinator.IsBossEngaged);

            var postTrashFrame = trashFrame with
            {
                Header = new CombatFrameHeader(1_100L, 1208u, 1UL),
                Encounter = trashFrame.Encounter with { InCombat = false },
                Player = trashFrame.Player with { InCombat = false }
            };
            coordinator.OnCombatFrame(in postTrashFrame, isCombatPaused: false, isCombatStopped: false);
            Assert.False(coordinator.IsBossEngaged);
        }
        finally
        {
            try
            {
                if (Directory.Exists(cacheDir))
                    Directory.Delete(cacheDir, recursive: true);
            }
            catch
            {
                // 忽略临时脚本缓存目录清理时的延迟释放。
            }
        }
    }

    [Fact]
    public void CorridorRollingWalkablePatchConstrainsTrashAoeAvoidanceAwayFromWalls()
    {
        var patch = new RollingWalkablePatch { HasNavexSupport = true };
        patch.UpdateAnchor(Vector2.Zero, sessionEpoch: 1UL);
        // 东侧 (+X) 为不可行走墙壁，西侧 (-X) 为已采样可行走走廊。
        for (var x = -9.0f; x <= 0.0f; x += 1.5f)
        {
            for (var z = -6.0f; z <= 6.0f; z += 1.5f)
                patch.ApplyProbeResult(new Vector2(x, z), isWalkable: true);
        }
        for (var x = 1.5f; x <= 9.0f; x += 1.5f)
        {
            for (var z = -6.0f; z <= 6.0f; z += 1.5f)
                patch.MarkBlockedAt(new Vector2(x, z));
        }

        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        var clock = new ZeroClock();
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var hints = new MechanicsWorldHintsChannel();
        using var coordinator = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(new MockMemApiData()),
            dispatcher,
            hints,
            new MechanicsUnplannedHitTracker(),
            corridorPatch: patch);

        // 玩家在 (0,0)，AoE 圆心偏东在 (-0.5, 0) 半径 3.5y：如果不看走廊墙，往东走更近 (+3.3)；
        // 接入 RollingWalkablePatch 后，求解器必须避开东墙，选择向西/非墙侧可行走点。
        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), patch);
        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(-0.2f, 0f), 3.5f, startSec: 1.0f, endSec: 4.0f)
        ];
        var res = dispatcher.SolveFrame(in domain, hazards, GoalSpec.None(), SolverPlayerState.Standing(Vector2.Zero), nowSec: 1.0f);
        Assert.True(res.NeedsMove);
        Assert.True(patch.GetCellState(res.TargetPoint) != WalkableCellState.Blocked);
    }

    private static CombatFrame MakeFrame(
        JobRole role,
        Vector3 playerPos,
        bool inCombat,
        ulong currentTargetId,
        PartyMemberSnapshot[]? party = null,
        EntitySnapshot[]? entities = null,
        ActionStateSnapshot[]? actions = null,
        JobId? jobId = null,
        ulong[]? enemyListIds = null,
        bool aoeDisabled = false,
        byte? level = null) => new()
        {
            Header = new CombatFrameHeader(1_000L, 1208u, 1UL),
            AoeDisabled = aoeDisabled,
            Encounter = new EncounterSnapshot
            {
                TerritoryId = 1208u,
                InCombat = inCombat,
                DutyState = DutyState.InProgress,
                IsDutyStarted = true,
                IsDungeon = true,
                IsPvp = false
            },
            Player = new PlayerSnapshot
            {
                ObjectId = 1UL,
                JobId = jobId,
                Level = level,
                Role = role,
                PositionYalms = playerPos,
                HitboxRadiusYalms = 0.5f,
                InCombat = inCombat,
                IsDead = false,
                CurrentTargetObjectId = currentTargetId == 0UL ? null : currentTargetId
            },
            CurrentTarget = new CurrentTargetSnapshot(currentTargetId == 0UL ? null : currentTargetId),
            Party = party ?? [],
            Entities = entities ?? [],
            ActionStates = actions ?? [],
            EnemyList = enemyListIds is { Length: > 0 }
                ? new EnemyListSnapshot(
                    Availability.Available,
                    enemyListIds.Select(static id => new EnemyListEntry(id, 100)).ToArray())
                : default
        };

    private static PartyMemberSnapshot MakePartyMember(ulong id, JobRole role, Vector3 pos, bool isNpc) => new(
        Slot: 2,
        ObjectId: id,
        JobId: null,
        Level: 100,
        CurrentHp: 100_000,
        MaxHp: 100_000,
        CurrentMp: 10_000,
        MaxMp: 10_000,
        IsDead: false)
    {
        Role = role,
        PositionYalms = pos,
        HitboxRadiusYalms = 0.5f,
        IsTargetable = true,
        IsNpcBuddy = isNpc
    };

    private static EntitySnapshot MakeHostile(
        ulong id,
        Vector3 pos,
        bool inCombat = true,
        ulong targetId = 1UL,
        bool isBoss = false) => new()
        {
            ObjectId = id,
            DataId = (uint)(10000 + id),
            Category = CombatEntityCategory.Hostile,
            PositionYalms = pos,
            HitboxRadiusYalms = 0.5f,
            IsHostile = true,
            IsDead = false,
            IsTargetable = true,
            InCombat = inCombat,
            CurrentHp = 50_000,
            MaxHp = 50_000,
            CurrentTargetObjectId = targetId == 0UL ? null : targetId,
            IsBoss = isBoss
        };

    private static string FindDutiesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
            dir = dir.Parent;
        return Path.Combine(Assert.IsType<DirectoryInfo>(dir).FullName, "data", "packs", "_official");
    }

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class NoopMovement : IMemApiMovement
    {
        public bool IsOverrideActive => false;
        public Vector3? DesiredDirection => null;
        public Vector3? DesiredDestination => null;
        public void MoveInDirection(Vector3 worldDirection) { }
        public void MoveTowards(Vector3 worldDestination, float arrivalToleranceYalms = 0.3f) { }
        public void SetFacing(float radians) { }
        public void Stop() { }
        public bool TryJump() => false;
        public float? GetMovementSpeed() => 6f;
        public bool IsManualMovementActive() => false;
    }

    private sealed class NoopNavigation : IMemApiNavigation
    {
        public bool IsAvailable => false;
        public long SessionEpoch => 0L;
        public bool IsGroundReady => false;
        public bool QueryGroundContains(Vector3 point, float halfExtentY = 2.0f) => false;
        public Vector3? QueryGroundNearestPoint(Vector3 point, Vector3 halfExtents) => null;
        public bool QueryGroundIsConnected(Vector3 from, Vector3 to) => false;
        public bool QueryGroundHasLineOfSight(Vector3 from, Vector3 to) => false;
        public ulong PlanCreate(Vector3 from, Vector3 to, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f) => 0UL;
        public bool PlanCancel(ulong planId) => false;
        public NavigationPlanInfo? PlanGetInfo(ulong planId) => null;
        public void PlanRelease(ulong planId) { }
    }

    [Fact]
    public void CrossFloorHostilesAreExcludedFromCombatPositioningUntilPlayerReachesTheirFloor()
    {
        var controller = new CombatPositioningController();
        var lowerPos = new Vector3(-132.724f, 496f, 55.637f);
        var upperMobPos = new Vector3(-146.074f, 624.003f, 57.65f);
        var upperLandingPos = new Vector3(-155.835f, 624f, -2.537f);

        var lowerContext = new CombatPositioningDutyContext(
            IsDutyFlowEnabled: true,
            IsActive: true,
            IsNonBossCombatHold: false,
            IsBossArena: true,
            IsInsideBossArena: true,
            AnchorPosition: new Vector3(-144f, 496f, 49f),
            LeashRadiusYalms: 19.5f);

        var lowerFrame = MakeFrame(
            JobRole.MagicDps,
            lowerPos,
            inCombat: true,
            currentTargetId: 0UL,
            entities: [MakeHostile(1073746485UL, upperMobPos, inCombat: true, targetId: 1UL)]);
        var blockedReq = controller.Evaluate(in lowerFrame, in lowerContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.False(blockedReq.IsActive);
        Assert.Equal(0, controller.LastDiagnostics.CapturedHostileCount);

        var upperContext = lowerContext with
        {
            IsNonBossCombatHold = true,
            IsBossArena = false,
            IsInsideBossArena = false,
            AnchorPosition = new Vector3(-139.23f, 624.003f, 55.609f)
        };
        var upperFrame = MakeFrame(
            JobRole.MagicDps,
            upperLandingPos,
            inCombat: true,
            currentTargetId: 0UL,
            entities: [MakeHostile(1073746485UL, upperMobPos, inCombat: true, targetId: 1UL)]);
        var engagedReq = controller.Evaluate(in upperFrame, in upperContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 2.0f);
        Assert.True(engagedReq.IsActive);
        Assert.Equal(1, controller.LastDiagnostics.CapturedHostileCount);
        Assert.Equal(1073746485UL, controller.LastDiagnostics.SelectedTargetId);
    }

    [Fact]
    public void DancerEngagesIntoFiveYalmAoePackEvenWithZeroRangeSelfActionsAndRespectsAoeDisabled()
    {
        var controller = new CombatPositioningController();
        var zeroRangeAoe = new ActionStateSnapshot(
            new ActionCatalogKey("dnc.windmill"),
            Availability.Available,
            15990u,
            15990u,
            IsUnlocked: true,
            IsUsable: true,
            CooldownDurationMs: 2500,
            CooldownRemainingMs: 0,
            CurrentCharges: 1,
            MaximumCharges: 1,
            NextChargeRemainingMs: 0,
            CastTimeMs: 0,
            AnimationLockMs: 600,
            RecastGroup: 57,
            RangeYalms: 0f,
            TargetCompatibility: ActionTargetCompatibility.Self);

        // 2 只小怪距玩家约 7..8y（hitbox 净距 6..7y），自身圆 5y AoE 打不到；
        // 即使 RangeYalms==0，舞者也应向群怪质心贴近至 <= 2.8y 净距（稳在 5y 群攻圈内）。
        var frameAoeOn = MakeFrame(
            JobRole.RangedDps,
            Vector3.Zero,
            inCombat: true,
            currentTargetId: 201UL,
            entities:
            [
                MakeHostile(201UL, new Vector3(8.0f, 0f, 0f)),
                MakeHostile(202UL, new Vector3(9.0f, 0f, 2.0f))
            ],
            actions: [zeroRangeAoe],
            jobId: JobId.Dancer,
            level: 100);

        var req = controller.Evaluate(in frameAoeOn, in DefaultTrashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.True(req.IsActive);
        Assert.Equal("ranged_aoe_engage", req.Reason);
        var distToTarget = Vector2.Distance(new Vector2(req.Destination3D.X, req.Destination3D.Z), new Vector2(8.0f, 0f));
        Assert.True(distToTarget <= 3.81f, $"Expected dancer AoE destination within 2.8y hitbox distance (<=3.8y center), actual={distToTarget:F2}");

        // 关闭 AoE 时不拉入 5y 群怪圈，7y 净距已在 11.5..14y 单体舞步安全圈内，应原地不动。
        var controllerNoAoe = new CombatPositioningController();
        var frameAoeOff = frameAoeOn with { AoeDisabled = true };
        var reqNoAoe = controllerNoAoe.Evaluate(in frameAoeOff, in DefaultTrashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.False(reqNoAoe.IsActive);
        Assert.Equal("WithinRange", controllerNoAoe.LastDiagnostics.SkipReason);
    }

    [Fact]
    public void DancerApproachesBossWithinFifteenYalmFinishRangeWhileOtherRangedStayAtRange()
    {
        var dancerController = new CombatPositioningController();
        var dancerFrame = MakeFrame(
            JobRole.RangedDps,
            Vector3.Zero,
            inCombat: true,
            currentTargetId: 301UL,
            entities: [MakeHostile(301UL, new Vector3(17.0f, 0f, 0f), isBoss: true)],
            jobId: JobId.Dancer,
            level: 100);

        // 中心距 17y -> 净距 16y，超出 15y 舞步结束技射程，舞者应主动靠近至 <= 11.5y 净距（12.5y 中心距）。
        var dancerReq = dancerController.Evaluate(in dancerFrame, in DefaultTrashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.True(dancerReq.IsActive);
        Assert.Equal("ranged_engage", dancerReq.Reason);
        var dancerDestDist = Vector2.Distance(new Vector2(dancerReq.Destination3D.X, dancerReq.Destination3D.Z), new Vector2(17.0f, 0f));
        Assert.True(dancerDestDist <= 12.51f, $"Expected dancer boss destination within 11.5y hitbox distance (<=12.5y center), actual={dancerDestDist:F2}");

        var bardController = new CombatPositioningController();
        var bardFrame = MakeFrame(
            JobRole.RangedDps,
            Vector3.Zero,
            inCombat: true,
            currentTargetId: 301UL,
            entities: [MakeHostile(301UL, new Vector3(17.0f, 0f, 0f), isBoss: true)],
            jobId: JobId.Bard,
            level: 100);

        var bardReq = bardController.Evaluate(in bardFrame, in DefaultTrashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.False(bardReq.IsActive);
        Assert.Equal("WithinRange", bardController.LastDiagnostics.SkipReason);
    }

    [Fact]
    public void CombatObjectiveBuilderTightensDancerBossRangeWithinFifteenYalms()
    {
        var zones = SpatialValueZoneSet.Empty;
        var dancerFrame = MakeFrame(
            JobRole.RangedDps,
            Vector3.Zero,
            inCombat: true,
            currentTargetId: 301UL,
            entities: [MakeHostile(301UL, new Vector3(17.0f, 0f, 0f), isBoss: true)],
            jobId: JobId.Dancer,
            level: 100);

        Assert.True(CombatObjectiveBuilder.TryBuildCombatValueAndGoal(
            in dancerFrame, inCombat: true, directionalParryActive: false, hasExactParryArc: false,
            Vector2.Zero, 0f, 0f, isCasting: false, remainingCastSec: 0f, moveSpeedYps: 6f,
            in zones, softMarginYalms: 0.35f, positionalChannel: null, actions: null,
            out var dancerValue, out var dancerGoal, out _));
        Assert.False(dancerValue.IsWithinAttackRange(Vector2.Zero));
        Assert.True(dancerGoal.MaxRangeYalms <= 14.01f, $"Expected dancer ranged goal <= 14.0y, actual={dancerGoal.MaxRangeYalms:F2}");

        var bardFrame = MakeFrame(
            JobRole.RangedDps,
            Vector3.Zero,
            inCombat: true,
            currentTargetId: 301UL,
            entities: [MakeHostile(301UL, new Vector3(17.0f, 0f, 0f), isBoss: true)],
            jobId: JobId.Bard,
            level: 100);

        Assert.True(CombatObjectiveBuilder.TryBuildCombatValueAndGoal(
            in bardFrame, inCombat: true, directionalParryActive: false, hasExactParryArc: false,
            Vector2.Zero, 0f, 0f, isCasting: false, remainingCastSec: 0f, moveSpeedYps: 6f,
            in zones, softMarginYalms: 0.35f, positionalChannel: null, actions: null,
            out var bardValue, out _, out _));
        Assert.True(bardValue.IsWithinAttackRange(Vector2.Zero));
    }

    [Fact]
    public void DomaCastleInferredNpcTank_DragsCloseAggroToTankAndReleasesOnArrivalOrAggroTransfer()
    {
        var controller = new CombatPositioningController();
        var trashContext = DefaultTrashContext with
        {
            AnchorPosition = new Vector3(280f, 25f, -9f),
            LeashRadiusYalms = 30f
        };

        var gosetsuPos = new Vector3(287.6f, 24.75f, -8.7f);
        PartyMemberSnapshot[] party =
        [
            MakePartyMember(269439331UL, JobRole.Healer, new Vector3(278.5f, 27.0f, -9.3f), isNpc: false) with { JobId = JobId.Astrologian, MaxHp = 10640, CurrentHp = 6000 },
            MakePartyMember(1073792091UL, JobRole.MeleeDps, gosetsuPos, isNpc: true) with { JobId = JobId.Samurai, MaxHp = 16812, CurrentHp = 15000 },
            MakePartyMember(1073792090UL, JobRole.MeleeDps, new Vector3(297.4f, 24.75f, -7.7f), isNpc: true) with { JobId = JobId.Ninja, MaxHp = 12285, CurrentHp = 12285 },
            MakePartyMember(1073792089UL, JobRole.MeleeDps, new Vector3(297.2f, 24.75f, -7.8f), isNpc: true) with { JobId = JobId.Samurai, MaxHp = 12285, CurrentHp = 12285 }
        ];

        // 1. 3 只小怪在玩家 2y 内锁定玩家，玩家距豪雪 9.1y -> 识别豪雪为剧情辅助坦克并拖怪靠近至 <= 3.0y。
        var playerPos = new Vector3(278.5f, 27.0f, -9.3f);
        var frameAggroOnPlayer = MakeFrame(
            JobRole.Healer,
            playerPos,
            inCombat: true,
            currentTargetId: 1073792094UL,
            party: party,
            entities:
            [
                MakeHostile(1073792094UL, new Vector3(276.8f, 27.0f, -9.1f), inCombat: true, targetId: 1UL),
                MakeHostile(1073792092UL, new Vector3(277.0f, 27.0f, -10.5f), inCombat: true, targetId: 1UL),
                MakeHostile(1073792093UL, new Vector3(279.0f, 27.0f, -8.5f), inCombat: true, targetId: 1UL)
            ],
            jobId: JobId.Astrologian);
        frameAggroOnPlayer = frameAggroOnPlayer with { Player = frameAggroOnPlayer.Player with { ObjectId = 269439331UL } };
        frameAggroOnPlayer = frameAggroOnPlayer with
        {
            Entities = new[]
            {
                MakeHostile(1073792094UL, new Vector3(276.8f, 27.0f, -9.1f), inCombat: true, targetId: 269439331UL),
                MakeHostile(1073792092UL, new Vector3(277.0f, 27.0f, -10.5f), inCombat: true, targetId: 269439331UL),
                MakeHostile(1073792093UL, new Vector3(279.0f, 27.0f, -8.5f), inCombat: true, targetId: 269439331UL)
            }
        };

        var reqDrag = controller.Evaluate(in frameAggroOnPlayer, in trashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 1.0f);
        Assert.True(reqDrag.IsActive);
        Assert.Equal("drag_aggro_to_tank", reqDrag.Reason);
        Assert.True(CorridorNavexRouter.HorizontalDistance(reqDrag.Destination3D, gosetsuPos) <= 3.05f);

        // 2. 玩家已贴近豪雪 2.2y 内 -> 停止拖动，不再触发 drag_aggro_to_tank。
        var nearTankPos = new Vector3(285.4f, 24.75f, -8.7f);
        var frameNearTank = frameAggroOnPlayer with
        {
            Player = frameAggroOnPlayer.Player with { PositionYalms = nearTankPos },
            Entities = new[]
            {
                MakeHostile(1073792094UL, new Vector3(284.2f, 24.75f, -8.7f), inCombat: true, targetId: 269439331UL)
            }
        };
        var reqNear = controller.Evaluate(in frameNearTank, in trashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 2.0f);
        Assert.NotEqual("drag_aggro_to_tank", reqNear.Reason);

        // 3. 怪物仇恨已转移至豪雪 -> 即使距离豪雪 9.1y 也不再触发 drag_aggro_to_tank。
        var frameAggroOnTank = frameAggroOnPlayer with
        {
            Entities = new[]
            {
                MakeHostile(1073792094UL, new Vector3(276.8f, 27.0f, -9.1f), inCombat: true, targetId: 1073792091UL)
            }
        };
        var reqTransferred = controller.Evaluate(in frameAggroOnTank, in trashContext, CombatPositioningRangeFeedback.None, default, null, nowSec: 3.0f);
        Assert.NotEqual("drag_aggro_to_tank", reqTransferred.Reason);
    }

    [Fact]
    public void ResolveInferredNpcTankObjectId_RejectsWhenRealTankExistsOrPartyIsHumanOnly()
    {
        // 队伍中有正规坦克（即使已死亡）时不得误认 DPS 亲信为坦克。
        PartyMemberSnapshot[] partyWithDeadTank =
        [
            MakePartyMember(1UL, JobRole.Healer, Vector3.Zero, isNpc: false),
            MakePartyMember(2UL, JobRole.Tank, new Vector3(2f, 0f, 0f), isNpc: true) with { IsDead = true, MaxHp = 18000, CurrentHp = 0 },
            MakePartyMember(3UL, JobRole.MeleeDps, new Vector3(3f, 0f, 0f), isNpc: true) with { JobId = JobId.Samurai, MaxHp = 16812 },
            MakePartyMember(4UL, JobRole.MeleeDps, new Vector3(4f, 0f, 0f), isNpc: true) with { JobId = JobId.Ninja, MaxHp = 12285 }
        ];
        Assert.Equal(0UL, CombatPositioningController.ResolveInferredNpcTankObjectId(partyWithDeadTank, 1UL, JobRole.Healer));

        // 全真人小队（无 IsNpcBuddy）不得按血量推断 NPC 坦克。
        PartyMemberSnapshot[] humanOnlyParty =
        [
            MakePartyMember(1UL, JobRole.Healer, Vector3.Zero, isNpc: false),
            MakePartyMember(2UL, JobRole.MeleeDps, new Vector3(3f, 0f, 0f), isNpc: false) with { JobId = JobId.Samurai, MaxHp = 16812 },
            MakePartyMember(3UL, JobRole.MeleeDps, new Vector3(4f, 0f, 0f), isNpc: false) with { JobId = JobId.Ninja, MaxHp = 12285 }
        ];
        Assert.Equal(0UL, CombatPositioningController.ResolveInferredNpcTankObjectId(humanOnlyParty, 1UL, JobRole.Healer));

        // 玩家自身为坦克时不得推断。
        PartyMemberSnapshot[] playerTankParty =
        [
            MakePartyMember(1UL, JobRole.Tank, Vector3.Zero, isNpc: false),
            MakePartyMember(2UL, JobRole.MeleeDps, new Vector3(3f, 0f, 0f), isNpc: true) with { JobId = JobId.Samurai, MaxHp = 16812 },
            MakePartyMember(3UL, JobRole.MeleeDps, new Vector3(4f, 0f, 0f), isNpc: true) with { JobId = JobId.Ninja, MaxHp = 12285 }
        ];
        Assert.Equal(0UL, CombatPositioningController.ResolveInferredNpcTankObjectId(playerTankParty, 1UL, JobRole.Tank));
    }

    private sealed class SnapTestNavigationStub : IMemApiNavigation
    {
        private ulong _nextId = 1UL;
        private readonly Dictionary<ulong, Vector3> _plans = [];

        public Vector3? NearestPointResult { get; set; }
        public int NearestPointQueries { get; private set; }

        public bool IsAvailable => true;
        public long SessionEpoch => 1L;
        public bool IsGroundReady => true;
        public bool QueryGroundContains(Vector3 point, float halfExtentY = 2.0f) => point.X <= 11f;
        public Vector3? QueryGroundNearestPoint(Vector3 point, Vector3 halfExtents)
        {
            NearestPointQueries++;
            return NearestPointResult;
        }
        public bool QueryGroundIsConnected(Vector3 from, Vector3 to) => true;
        public bool QueryGroundHasLineOfSight(Vector3 from, Vector3 to) => true;
        public ulong PlanCreate(Vector3 from, Vector3 to, NavigationMoveMode mode = NavigationMoveMode.Ground, float tolerance = 0.25f)
        {
            if (to.X > 11f)
                return 0UL;
            var id = _nextId++;
            _plans[id] = to;
            return id;
        }
        public bool PlanCancel(ulong planId) => _plans.Remove(planId);
        public NavigationPlanInfo? PlanGetInfo(ulong planId) =>
            _plans.TryGetValue(planId, out var dest)
                ? new NavigationPlanInfo(NavigationPlanState.Ready, 0, 0, 1, 0, dest, [dest])
                : null;
        public void PlanRelease(ulong planId) => _plans.Remove(planId);
    }
}
