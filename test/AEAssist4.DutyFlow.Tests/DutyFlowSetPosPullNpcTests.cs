using System.Numerics;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>SetPos 直接传送模式下自动高空拉取滞后亲信 NPC 的状态机单元测试。</summary>
public sealed class DutyFlowSetPosPullNpcTests
{
    private sealed class StubFlowPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities =>
            DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn | DutyFlowCapabilities.DirectTeleport;
        public bool LastCombatActive { get; private set; }
        public bool LastSuspendAutoTarget { get; private set; }

        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) =>
            DutyFlowPortResult.Succeeded;

        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;

        public void SetCombatActive(bool active, bool suspendAutoTarget)
        {
            LastCombatActive = active;
            LastSuspendAutoTarget = suspendAutoTarget;
        }
    }

    private static DutyFlowContext CreateContext(
        float nowSec,
        Vector3 playerPos,
        bool enableSetPosPullNpc = true,
        bool inCombat = false,
        bool isCutscene = false,
        bool isBetweenAreas = false,
        bool wasMacroTeleportedLastFrame = false,
        float? setPosPullNpcCeilingY = null,
        DutyFlowRoleCategory playerRole = DutyFlowRoleCategory.Melee,
        DutyFlowActor[]? party = null,
        DutyFlowActor[]? nearby = null) => new()
    {
        NowSec = nowSec,
        TerritoryId = 1040u,
        InDuty = true,
        InCombat = inCombat,
        IsCutscene = isCutscene,
        IsBetweenAreas = isBetweenAreas,
        IsDutyStarted = true,
        PlayerRole = playerRole,
        PlayerGameObjectId = 1UL,
        PlayerPosition = playerPos,
        WasMacroTeleportedLastFrame = wasMacroTeleportedLastFrame,
        EnableSetPosPullNpc = enableSetPosPullNpc,
        SetPosPullNpcCeilingY = setPosPullNpcCeilingY,
        PartyActors = party ?? [],
        NearbyActors = nearby ?? []
    };

    private static DutyFlowActor NpcMember(
        ulong id,
        Vector3 pos,
        DutyFlowRoleCategory role = DutyFlowRoleCategory.Tank,
        bool isDead = false,
        bool inCombat = false,
        float mpRatio = 1f) => new()
    {
        GameObjectId = id,
        Kind = DutyFlowActorKind.PartyMember,
        Role = role,
        IsNpcBuddy = true,
        IsDead = isDead,
        InCombat = inCombat,
        HpRatio = isDead ? 0f : 1f,
        MpRatio = mpRatio,
        Position = pos
    };

    private static DutyFlowActor HumanMember(ulong id, Vector3 pos, DutyFlowRoleCategory role = DutyFlowRoleCategory.Tank) => new()
    {
        GameObjectId = id,
        Kind = DutyFlowActorKind.PartyMember,
        Role = role,
        IsNpcBuddy = false,
        HpRatio = 1f,
        MpRatio = 1f,
        Position = pos
    };

    private static DutyFlowDocument CreateDoc(params DutyFlowNode[] nodes) => new()
    {
        TerritoryId = 1040u,
        ContentFinderConditionId = 6u,
        DutyKey = "setpos_pull_npc_test",
        DisplayName = "SetPos Pull NPC Test",
        MinLevel = 28,
        PartySize = 4,
        Nodes = [.. nodes]
    };

    [Fact]
    public void PullAnchorTriggersHoverPullWhenNpcLagsAndDropsOnceGatheredIn3DWithoutLooping()
    {
        var port = new StubFlowPort();
        var engine = new DutyFlowEngine(port);
        var target = new Vector3(40f, 10f, 0f);
        var expectedHover = new Vector3(target.X, target.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, target.Z);
        var doc = CreateDoc(new DutyFlowNode
        {
            Id = "pull_1",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = DutyFlowVector3.FromVector3(target),
            ClearRadiusYalms = 15f
        });

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);

        var laggingNpcs = new[]
        {
            NpcMember(2UL, new Vector3(0f, 10f, 0f), DutyFlowRoleCategory.Tank),
            NpcMember(3UL, new Vector3(-2f, 10f, 0f), DutyFlowRoleCategory.Healer)
        };

        // 1. 首次准备落向 PullAnchor 时，NPC 距目标 40y > 15y：先切高空悬停拉取点并挂起自动战斗。
        var r0 = engine.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), party: laggingNpcs));
        Assert.Equal(DutyFlowState.WaitingTransition, r0.State);
        Assert.True(r0.MoveRequest.IsActive);
        Assert.Equal(expectedHover, r0.MoveRequest.TargetPosition);
        Assert.Equal(DutyFlowTravelMode.HoldPosition, r0.MoveRequest.TravelMode);
        Assert.False(port.LastCombatActive);
        Assert.True(port.LastSuspendAutoTarget);
        Assert.Equal(DutyFlowWaitPhase.SetPosPullNpc, engine.GetDebugSnapshot(new Vector3(0f, 10f, 0f), 0.5f).WaitPhase);

        // 2. 玩家已升空，但 NPC 仍在地面同 XZ（高度差 60y）：不得误判为已集合，继续维持高空悬停。
        var npcsDirectlyBelow = new[]
        {
            NpcMember(2UL, new Vector3(40f, 10f, 0f), DutyFlowRoleCategory.Tank),
            NpcMember(3UL, new Vector3(40f, 10f, 0f), DutyFlowRoleCategory.Healer)
        };
        var r1 = engine.Tick(CreateContext(1.0f, expectedHover, party: npcsDirectlyBelow));
        Assert.Equal(DutyFlowState.WaitingTransition, r1.State);
        Assert.True(r1.MoveRequest.IsActive);
        Assert.Equal(expectedHover, r1.MoveRequest.TargetPosition);

        // 3. 全部存活亲信 NPC 瞬移到高空点位附近：同一帧立即结束悬停并输出地面目标点。
        var npcsGatheredAtHover = new[]
        {
            NpcMember(2UL, expectedHover + new Vector3(1.5f, -1f, 0f), DutyFlowRoleCategory.Tank),
            NpcMember(3UL, expectedHover + new Vector3(-2f, 0.5f, 1f), DutyFlowRoleCategory.Healer)
        };
        var r2 = engine.Tick(CreateContext(2.0f, expectedHover, party: npcsGatheredAtHover));
        Assert.Equal(DutyFlowState.RunningNode, r2.State);
        Assert.True(r2.MoveRequest.IsActive);
        Assert.Equal(target, r2.MoveRequest.TargetPosition);
        Assert.True(port.LastCombatActive);
        Assert.False(port.LastSuspendAutoTarget);

        // 4. 玩家刚落回地面而 NPC 还在半空尚未落下时，不得重复拉回高空造成死循环。
        var r3 = engine.Tick(CreateContext(2.25f, target + new Vector3(5f, 0f, 0f), party: npcsGatheredAtHover));
        Assert.Equal(DutyFlowState.RunningNode, r3.State);
        Assert.True(r3.MoveRequest.IsActive);
        Assert.Equal(target, r3.MoveRequest.TargetPosition);
    }

    [Fact]
    public void HoverPullPausesTimerDuringCutsceneAndFallsBackCleanlyOnTimeout()
    {
        var port = new StubFlowPort();
        var engine = new DutyFlowEngine(port);
        var target = new Vector3(45f, 5f, 0f);
        var expectedHover = new Vector3(target.X, target.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, target.Z);
        var doc = CreateDoc(new DutyFlowNode
        {
            Id = "pull_timeout",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = DutyFlowVector3.FromVector3(target)
        });

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Ranged, new Vector3(0f, 5f, 0f), nowSec: 0f).IsValid);
        var farNpc = new[] { NpcMember(2UL, new Vector3(0f, 5f, 0f)) };

        var r0 = engine.Tick(CreateContext(0f, new Vector3(0f, 5f, 0f), party: farNpc));
        Assert.Equal(expectedHover, r0.MoveRequest.TargetPosition);

        // 过场期间暂停计时且不输出移动请求。
        var rCut1 = engine.Tick(CreateContext(2f, expectedHover, isCutscene: true, party: farNpc));
        Assert.Equal(DutyFlowState.WaitingTransition, rCut1.State);
        Assert.False(rCut1.MoveRequest.IsActive);

        var rCut2 = engine.Tick(CreateContext(7f, expectedHover, isCutscene: true, party: farNpc));
        Assert.Equal(DutyFlowState.WaitingTransition, rCut2.State);
        Assert.False(rCut2.MoveRequest.IsActive);

        // 过场持续 5s 被扣除后，t=12s 仅流逝 7s < 10s 超时，仍维持高空悬停。
        var rStillHover = engine.Tick(CreateContext(12f, expectedHover, party: farNpc));
        Assert.Equal(DutyFlowState.WaitingTransition, rStillHover.State);
        Assert.Equal(expectedHover, rStillHover.MoveRequest.TargetPosition);

        // 累计等待满 10s 后，超时放行至地面目标点而不进入 Failed。
        var rTimeout = engine.Tick(CreateContext(15.1f, expectedHover, party: farNpc));
        Assert.Equal(DutyFlowState.RunningNode, rTimeout.State);
        Assert.Equal(DutyFlowFailureReason.None, rTimeout.FailureReason);
        Assert.True(rTimeout.MoveRequest.IsActive);
        Assert.Equal(target, rTimeout.MoveRequest.TargetPosition);
    }

    [Fact]
    public void HoverPullLandsBackToGroundBeforeCombatHoldWhenPartyEntersCombatMidAir()
    {
        var port = new StubFlowPort();
        var engine = new DutyFlowEngine(port);
        var target = new Vector3(40f, 10f, 0f);
        var expectedHover = new Vector3(target.X, target.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, target.Z);
        var doc = CreateDoc(new DutyFlowNode
        {
            Id = "pull_combat_abort",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = DutyFlowVector3.FromVector3(target)
        });

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        var farNpc = new[] { NpcMember(2UL, new Vector3(0f, 10f, 0f)) };

        var r0 = engine.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), party: farNpc));
        Assert.Equal(expectedHover, r0.MoveRequest.TargetPosition);

        // 悬停在高空期间突然进战（如小怪圆柱仇恨判定触发）：必须先以 HoldPosition=false 立即落地回地面目标点，
        // 且落地前不得进入 CombatHold/产出非首领 CombatAnchor，防止 CombatPositioning 抢占或高空滞留卡死。
        var rLanding = engine.Tick(CreateContext(1f, expectedHover, inCombat: true, party: farNpc));
        Assert.Equal(DutyFlowState.RunningNode, rLanding.State);
        Assert.True(rLanding.MoveRequest.IsActive);
        Assert.Equal(target, rLanding.MoveRequest.TargetPosition);
        Assert.Equal(DutyFlowTravelMode.DirectWalkExplicit, rLanding.MoveRequest.TravelMode);
        Assert.False(rLanding.CombatAnchor.IsActive);
        Assert.False(port.LastCombatActive);
        Assert.True(port.LastSuspendAutoTarget);
        Assert.NotEqual(DutyFlowWaitPhase.SetPosPullNpc, engine.GetDebugSnapshot(expectedHover, 1f).WaitPhase);

        // 落地回到地面目标点后，下一帧立即交还 CombatHold 并恢复自动战斗。
        var rCombat = engine.Tick(CreateContext(1.05f, target, inCombat: true, party: farNpc));
        Assert.Equal(DutyFlowState.CombatHold, rCombat.State);
        Assert.False(rCombat.MoveRequest.IsActive);
        Assert.True(rCombat.CombatAnchor.IsNonBossCombatHold);
        Assert.True(port.LastCombatActive);
        Assert.False(port.LastSuspendAutoTarget);
    }

    [Fact]
    public void HoverPullEntersCombatHoldImmediatelyWithoutTeleportWhenStillOnGroundAtCombatEntry()
    {
        var port = new StubFlowPort();
        var engine = new DutyFlowEngine(port);
        var target = new Vector3(40f, 10f, 0f);
        var expectedHover = new Vector3(target.X, target.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, target.Z);
        var doc = CreateDoc(new DutyFlowNode
        {
            Id = "pull_combat_ground_abort",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = DutyFlowVector3.FromVector3(target)
        });

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        var farNpc = new[] { NpcMember(2UL, new Vector3(0f, 10f, 0f)) };

        var r0 = engine.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), party: farNpc));
        Assert.Equal(expectedHover, r0.MoveRequest.TargetPosition);

        // 尚未实际升空（仍在地面高度）即进战：不得强制传送，直接进入 CombatHold。
        var rCombat = engine.Tick(CreateContext(0.1f, new Vector3(5f, 10f, 0f), inCombat: true, party: farNpc));
        Assert.Equal(DutyFlowState.CombatHold, rCombat.State);
        Assert.False(rCombat.MoveRequest.IsActive);
        Assert.True(port.LastCombatActive);
        Assert.False(port.LastSuspendAutoTarget);
    }

    [Fact]
    public void CombatEntryRightAfterHoverGatherStillLandsPlayerIfStillElevatedAndTimesOutCleanly()
    {
        var port = new StubFlowPort();
        var engine = new DutyFlowEngine(port);
        var target = new Vector3(40f, 10f, 0f);
        var expectedHover = new Vector3(target.X, target.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, target.Z);
        var doc = CreateDoc(new DutyFlowNode
        {
            Id = "pull_combat_post_gather_race",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = DutyFlowVector3.FromVector3(target)
        });

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        var farNpc = new[] { NpcMember(2UL, new Vector3(0f, 10f, 0f)) };

        _ = engine.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), party: farNpc));

        // 1. 亲信 NPC 在高空集齐，悬停于 t=1.0s 结束并输出落地目标，但玩家坐标读取仍停留在高空。
        var gatheredNpc = new[] { NpcMember(2UL, expectedHover + new Vector3(1f, 0f, 0f)) };
        var rGathered = engine.Tick(CreateContext(1.0f, expectedHover, party: gatheredNpc));
        Assert.Equal(DutyFlowState.RunningNode, rGathered.State);
        Assert.Equal(target, rGathered.MoveRequest.TargetPosition);

        // 2. 下一帧玩家仍在高空尚未落地便触发进战：仍必须继续输出落地 SetPos 而非滞空进入 CombatHold。
        var rStillAirborneCombat = engine.Tick(CreateContext(1.1f, expectedHover, inCombat: true, party: gatheredNpc));
        Assert.Equal(DutyFlowState.RunningNode, rStillAirborneCombat.State);
        Assert.True(rStillAirborneCombat.MoveRequest.IsActive);
        Assert.Equal(target, rStillAirborneCombat.MoveRequest.TargetPosition);
        Assert.Equal(DutyFlowTravelMode.DirectWalkExplicit, rStillAirborneCombat.MoveRequest.TravelMode);
        Assert.False(rStillAirborneCombat.CombatAnchor.IsActive);

        // 3. 若极端情况下一直无法落地，达到落地超时后仍须退回 CombatHold 避免永久死锁。
        var rTimeout = engine.Tick(CreateContext(1.1f + DutyFlowEngine.SetPosPullNpcLandingTimeoutSec + 0.1f, expectedHover, inCombat: true, party: gatheredNpc));
        Assert.Equal(DutyFlowState.CombatHold, rTimeout.State);
        Assert.False(rTimeout.MoveRequest.IsActive);
        Assert.True(port.LastCombatActive);
    }

    [Fact]
    public void HoverPullDoesNotTriggerWhenDisabledOrWithoutNpcBuddies()
    {
        var target = new Vector3(40f, 10f, 0f);
        var doc = CreateDoc(new DutyFlowNode
        {
            Id = "pull_disabled",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = DutyFlowVector3.FromVector3(target)
        });

        // 1. EnableSetPosPullNpc = false（含 Navex 模式或手动关闭）时直奔地面目标点。
        var portDisabled = new StubFlowPort();
        var engineDisabled = new DutyFlowEngine(portDisabled);
        Assert.True(engineDisabled.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        var farNpc = new[] { NpcMember(2UL, new Vector3(0f, 10f, 0f)) };
        var rDisabled = engineDisabled.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), enableSetPosPullNpc: false, party: farNpc));
        Assert.Equal(DutyFlowState.RunningNode, rDisabled.State);
        Assert.Equal(target, rDisabled.MoveRequest.TargetPosition);

        // 2. 全队均为真人队友（IsNpcBuddy = false）时绝不触发高空拉取。
        var portHuman = new StubFlowPort();
        var engineHuman = new DutyFlowEngine(portHuman);
        Assert.True(engineHuman.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        var farHumans = new[]
        {
            HumanMember(2UL, new Vector3(0f, 10f, 0f), DutyFlowRoleCategory.Tank),
            HumanMember(3UL, new Vector3(0f, 10f, 0f), DutyFlowRoleCategory.Healer)
        };
        var rHuman = engineHuman.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), enableSetPosPullNpc: true, party: farHumans));
        Assert.Equal(DutyFlowState.RunningNode, rHuman.State);
        Assert.Equal(target, rHuman.MoveRequest.TargetPosition);
    }

    [Fact]
    public void HoverPullIgnoresDeadNpcBuddyForGatherCompletion()
    {
        var port = new StubFlowPort();
        var engine = new DutyFlowEngine(port);
        var target = new Vector3(40f, 10f, 0f);
        var expectedHover = new Vector3(target.X, target.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, target.Z);
        var doc = CreateDoc(new DutyFlowNode
        {
            Id = "pull_dead_npc",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = DutyFlowVector3.FromVector3(target)
        });

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);

        var party = new[]
        {
            NpcMember(2UL, new Vector3(0f, 10f, 0f), DutyFlowRoleCategory.Tank, isDead: false),
            NpcMember(3UL, new Vector3(-50f, 10f, 0f), DutyFlowRoleCategory.Healer, isDead: true)
        };
        var r0 = engine.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), party: party));
        Assert.Equal(expectedHover, r0.MoveRequest.TargetPosition);

        // 存活的亲信坦克到达高空点后，倒地的亲信治疗不得阻塞集合完成。
        var gatheredAliveOnly = new[]
        {
            NpcMember(2UL, expectedHover + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank, isDead: false),
            NpcMember(3UL, new Vector3(-50f, 10f, 0f), DutyFlowRoleCategory.Healer, isDead: true)
        };
        var r1 = engine.Tick(CreateContext(1.5f, expectedHover, party: gatheredAliveOnly));
        Assert.Equal(DutyFlowState.RunningNode, r1.State);
        Assert.Equal(target, r1.MoveRequest.TargetPosition);
    }

    [Fact]
    public void BossArenaPullsLaggingNpcBeforeLandingAtStagingAndEngagePositions()
    {
        var port = new StubFlowPort();
        var engine = new DutyFlowEngine(port);
        var bossPos = new Vector3(60f, 10f, 0f);
        var doc = CreateDoc(new DutyFlowNode
        {
            Id = "boss_1",
            Kind = DutyFlowNodeKind.BossArena,
            Position = DutyFlowVector3.FromVector3(bossPos),
            PrimaryBossDataId = 9001u,
            ArenaBounds = new DutyFlowArenaBounds
            {
                Shape = DutyArenaShape.Circle,
                Center = DutyFlowVector3.FromVector3(bossPos),
                Radius = 15f
            }
        });

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Tank, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        var farHealer = new[] { NpcMember(3UL, new Vector3(0f, 10f, 0f), DutyFlowRoleCategory.Healer) };
        var expectedHover = new Vector3(bossPos.X, bossPos.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, bossPos.Z);

        // 玩家为坦克进 Boss 房且亲信治疗滞后：先在 Boss 点位上方高空拉取，集齐后再落地开怪。
        var r0 = engine.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), playerRole: DutyFlowRoleCategory.Tank, party: farHealer));
        Assert.Equal(DutyFlowState.WaitingTransition, r0.State);
        Assert.Equal(expectedHover, r0.MoveRequest.TargetPosition);

        var gatheredHealer = new[] { NpcMember(3UL, expectedHover + new Vector3(0f, -1f, 2f), DutyFlowRoleCategory.Healer) };
        var r1 = engine.Tick(CreateContext(2f, expectedHover, playerRole: DutyFlowRoleCategory.Tank, party: gatheredHealer));
        Assert.Equal(DutyFlowState.RunningNode, r1.State);
        Assert.Equal(bossPos, r1.MoveRequest.TargetPosition);
    }

    [Fact]
    public void IntermediateWaypointUsesTransitThresholdUnlessHostilesAreNearby()
    {
        var wp = new Vector3(20f, 10f, 0f);
        var anchor = new Vector3(50f, 10f, 0f);
        var doc = CreateDoc(new DutyFlowNode
        {
            Id = "pull_wp",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = DutyFlowVector3.FromVector3(anchor),
            Waypoints = [DutyFlowVector3.FromVector3(wp)],
            ClearRadiusYalms = 15f
        });
        var npc20yBehind = new[] { NpcMember(2UL, new Vector3(0f, 10f, 0f), DutyFlowRoleCategory.Tank) };

        // 1. 中途路点附近无敌人且 NPC 距路点 20y (< 30y 过渡阈值)：不频繁升空，直接推进。
        var engineClear = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineClear.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        var rClear = engineClear.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), party: npc20yBehind));
        Assert.Equal(DutyFlowState.RunningNode, rClear.State);
        Assert.Equal(wp, rClear.MoveRequest.TargetPosition);

        // 2. 中途路点附近存在敌对小怪且 NPC 距路点 20y (> 15y 战斗阈值)：先高空拉取 NPC 再落地。
        var engineHostile = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineHostile.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        var nearbyMob = new[]
        {
            new DutyFlowActor
            {
                GameObjectId = 100UL,
                Kind = DutyFlowActorKind.Enemy,
                IsHostile = true,
                Position = wp + new Vector3(3f, 0f, 0f)
            }
        };
        var rHostile = engineHostile.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), party: npc20yBehind, nearby: nearbyMob));
        Assert.Equal(DutyFlowState.WaitingTransition, rHostile.State);
        Assert.Equal(new Vector3(wp.X, wp.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, wp.Z), rHostile.MoveRequest.TargetPosition);
    }

    [Fact]
    public void SkipsAutoHoverPullWhenFlowRequiresDirectTeleportOrNodeIgnoresCombat()
    {
        var target = new Vector3(60f, 10f, 0f);
        var laggingNpc = new[] { NpcMember(2UL, new Vector3(0f, 10f, 0f), DutyFlowRoleCategory.Tank) };

        // 1. 流程显式声明 RequiresDirectTeleport（自定义 TP 轴已自行编排高空等待点）时，不重复自动升空。
        var directTpDoc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            ContentFinderConditionId = 6u,
            DutyKey = "direct_tp_flow",
            DisplayName = "Direct TP Flow",
            MinLevel = 28,
            PartySize = 4,
            RequiresDirectTeleport = true,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "pull_tp",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = DutyFlowVector3.FromVector3(target),
                    ClearRadiusYalms = 15f
                }
            ]
        };
        var engineTp = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineTp.Start(directTpDoc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        var rTp = engineTp.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), party: laggingNpc));
        Assert.Equal(DutyFlowState.RunningNode, rTp.State);
        Assert.Equal(target, rTp.MoveRequest.TargetPosition);

        // 2. 普通流程中显式标注 IgnoreCombat 的过路节点也不触发自动高空拉取。
        var ignoreCombatDoc = CreateDoc(new DutyFlowNode
        {
            Id = "pull_ignore_combat",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = DutyFlowVector3.FromVector3(target),
            ClearRadiusYalms = 15f,
            IgnoreCombat = true
        });
        var engineIgnore = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineIgnore.Start(ignoreCombatDoc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        var rIgnore = engineIgnore.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), party: laggingNpc));
        Assert.Equal(DutyFlowState.RunningNode, rIgnore.State);
        Assert.Equal(target, rIgnore.MoveRequest.TargetPosition);
    }

    [Fact]
    public void NeedsHealerWaitDoesNotDropPlayerInMidAirAfterHoverTimeoutOrLowMpGather()
    {
        var target = new Vector3(45f, 5f, 0f);
        var expectedHover = new Vector3(target.X, target.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, target.Z);
        var doc = CreateDoc(new DutyFlowNode
        {
            Id = "pull_healer_regression",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = DutyFlowVector3.FromVector3(target),
            ClearRadiusYalms = 15f
        });

        // 1. 滞后亲信治疗（Healer）超时未拉回：必须立刻输出地面 target 落地，绝不得被 NeedsHealerWait 截胡返回 MoveRequest.None 高空自由落体。
        var portTimeout = new StubFlowPort();
        var engineTimeout = new DutyFlowEngine(portTimeout);
        Assert.True(engineTimeout.Start(doc, DutyFlowRoleCategory.Tank, new Vector3(0f, 5f, 0f), nowSec: 0f).IsValid);
        var laggingHealer = new[] { NpcMember(3UL, new Vector3(0f, 5f, 0f), DutyFlowRoleCategory.Healer, mpRatio: 0.10f) };

        var r0 = engineTimeout.Tick(CreateContext(0f, new Vector3(0f, 5f, 0f), playerRole: DutyFlowRoleCategory.Tank, party: laggingHealer));
        Assert.Equal(expectedHover, r0.MoveRequest.TargetPosition);

        var rTimeout = engineTimeout.Tick(CreateContext(10.5f, expectedHover, playerRole: DutyFlowRoleCategory.Tank, party: laggingHealer));
        Assert.Equal(DutyFlowState.RunningNode, rTimeout.State);
        Assert.True(rTimeout.MoveRequest.IsActive);
        Assert.Equal(target, rTimeout.MoveRequest.TargetPosition);
        Assert.NotEqual(DutyFlowTravelMode.HoldPosition, rTimeout.MoveRequest.TravelMode);
        Assert.True(portTimeout.LastCombatActive);
        Assert.False(portTimeout.LastSuspendAutoTarget);

        // 2. 亲信治疗低蓝（<20% MP）在高空完成集合：同样必须立刻落地而非在高空停等回蓝。
        var portLowMp = new StubFlowPort();
        var engineLowMp = new DutyFlowEngine(portLowMp);
        Assert.True(engineLowMp.Start(doc, DutyFlowRoleCategory.Tank, new Vector3(0f, 5f, 0f), nowSec: 0f).IsValid);
        var rStart = engineLowMp.Tick(CreateContext(0f, new Vector3(0f, 5f, 0f), playerRole: DutyFlowRoleCategory.Tank, party: laggingHealer));
        Assert.Equal(expectedHover, rStart.MoveRequest.TargetPosition);

        var gatheredLowMpHealer = new[]
        {
            NpcMember(3UL, expectedHover + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Healer, mpRatio: 0.05f)
        };
        var rGathered = engineLowMp.Tick(CreateContext(2.0f, expectedHover, playerRole: DutyFlowRoleCategory.Tank, party: gatheredLowMpHealer));
        Assert.Equal(DutyFlowState.RunningNode, rGathered.State);
        Assert.True(rGathered.MoveRequest.IsActive);
        Assert.Equal(target, rGathered.MoveRequest.TargetPosition);
        Assert.True(portLowMp.LastCombatActive);
        Assert.False(portLowMp.LastSuspendAutoTarget);
    }

    [Fact]
    public void CombatEntryDuringHoverClearsWaitPhaseAndDoesNotReYankAfterCombatEnds()
    {
        // 1. PullAnchor：悬停期间进入战斗，必须立即清除 SetPosPullNpc 活跃态（WaitPhase != SetPosPullNpc），
        //    且短战斗在 < 10s 结束后绝不能再次把玩家拉回 Y+60。
        var target = new Vector3(40f, 10f, 0f);
        var expectedHover = new Vector3(target.X, target.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, target.Z);
        var pullDoc = CreateDoc(new DutyFlowNode
        {
            Id = "pull_combat_stale",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = DutyFlowVector3.FromVector3(target),
            ClearRadiusYalms = 15f
        });
        var pullPort = new StubFlowPort();
        var pullEngine = new DutyFlowEngine(pullPort);
        Assert.True(pullEngine.Start(pullDoc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        var farNpc = new[] { NpcMember(2UL, new Vector3(0f, 10f, 0f)) };

        var r0 = pullEngine.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), party: farNpc));
        Assert.Equal(expectedHover, r0.MoveRequest.TargetPosition);
        Assert.Equal(DutyFlowWaitPhase.SetPosPullNpc, pullEngine.GetDebugSnapshot(expectedHover, 0.5f).WaitPhase);

        var rLanding = pullEngine.Tick(CreateContext(1.0f, expectedHover, inCombat: true, party: farNpc));
        Assert.Equal(DutyFlowState.RunningNode, rLanding.State);
        Assert.True(rLanding.MoveRequest.IsActive);
        Assert.Equal(target, rLanding.MoveRequest.TargetPosition);
        Assert.Equal(DutyFlowTravelMode.DirectWalkExplicit, rLanding.MoveRequest.TravelMode);
        Assert.NotEqual(DutyFlowWaitPhase.SetPosPullNpc, pullEngine.GetDebugSnapshot(expectedHover, 1.0f).WaitPhase);

        var rCombat = pullEngine.Tick(CreateContext(1.05f, target, inCombat: true, party: farNpc));
        Assert.Equal(DutyFlowState.CombatHold, rCombat.State);
        Assert.NotEqual(DutyFlowWaitPhase.SetPosPullNpc, pullEngine.GetDebugSnapshot(target, 1.5f).WaitPhase);

        // 短战斗在 t=2s 脱战，过 0.6s 脱战防抖后到 t=3s：应直接落向 target，绝不重新拉回 expectedHover。
        _ = pullEngine.Tick(CreateContext(2.0f, new Vector3(20f, 10f, 0f), inCombat: false, party: farNpc));
        var rPostCombat = pullEngine.Tick(CreateContext(3.0f, new Vector3(20f, 10f, 0f), inCombat: false, party: farNpc));
        Assert.Equal(DutyFlowState.RunningNode, rPostCombat.State);
        Assert.True(rPostCombat.MoveRequest.IsActive);
        Assert.Equal(target, rPostCombat.MoveRequest.TargetPosition);

        // 2. BossArena：悬停期间高空进战，必须先落回 bossPos，落地后进入 CombatHold 且 WaitPhase 脱离 SetPosPullNpc。
        var bossPos = new Vector3(60f, 10f, 0f);
        var bossHover = new Vector3(bossPos.X, bossPos.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, bossPos.Z);
        var bossDoc = CreateDoc(new DutyFlowNode
        {
            Id = "boss_combat_stale",
            Kind = DutyFlowNodeKind.BossArena,
            Position = DutyFlowVector3.FromVector3(bossPos),
            PrimaryBossDataId = 9001u,
            ArenaBounds = new DutyFlowArenaBounds
            {
                Shape = DutyArenaShape.Circle,
                Center = DutyFlowVector3.FromVector3(bossPos),
                Radius = 15f
            }
        });
        var bossEngine = new DutyFlowEngine(new StubFlowPort());
        Assert.True(bossEngine.Start(bossDoc, DutyFlowRoleCategory.Tank, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);

        var b0 = bossEngine.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), playerRole: DutyFlowRoleCategory.Tank, party: farNpc));
        Assert.Equal(bossHover, b0.MoveRequest.TargetPosition);

        var bLanding = bossEngine.Tick(CreateContext(1.0f, bossHover, inCombat: true, playerRole: DutyFlowRoleCategory.Tank, party: farNpc));
        Assert.Equal(DutyFlowState.RunningNode, bLanding.State);
        Assert.True(bLanding.MoveRequest.IsActive);
        Assert.Equal(bossPos, bLanding.MoveRequest.TargetPosition);
        Assert.Equal(DutyFlowTravelMode.DirectWalkExplicit, bLanding.MoveRequest.TravelMode);
        Assert.NotEqual(DutyFlowWaitPhase.SetPosPullNpc, bossEngine.GetDebugSnapshot(bossHover, 1.0f).WaitPhase);

        var bCombat = bossEngine.Tick(CreateContext(1.05f, bossPos, inCombat: true, playerRole: DutyFlowRoleCategory.Tank, party: farNpc));
        Assert.Equal(DutyFlowState.CombatHold, bCombat.State);
        Assert.NotEqual(DutyFlowWaitPhase.SetPosPullNpc, bossEngine.GetDebugSnapshot(bossPos, 2.0f).WaitPhase);
    }

    [Fact]
    public void PauseAndResumeShiftsSetPosPullNpcTimerWithoutImmediateTimeout()
    {
        var port = new StubFlowPort();
        var engine = new DutyFlowEngine(port);
        var target = new Vector3(45f, 5f, 0f);
        var expectedHover = new Vector3(target.X, target.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, target.Z);
        var doc = CreateDoc(new DutyFlowNode
        {
            Id = "pull_pause_resume",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = DutyFlowVector3.FromVector3(target)
        });

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 5f, 0f), nowSec: 0f).IsValid);
        var farNpc = new[] { NpcMember(2UL, new Vector3(0f, 5f, 0f)) };

        var r0 = engine.Tick(CreateContext(0f, new Vector3(0f, 5f, 0f), party: farNpc));
        Assert.Equal(expectedHover, r0.MoveRequest.TargetPosition);

        // 在 t=3s 暂停 15s，到 t=18s 恢复：暂停时长被平移扣除，恢复后仅累计 3s，不得立刻超时。
        engine.Pause(3f);
        engine.Resume(expectedHover, 18f);

        var rAfterResume = engine.Tick(CreateContext(20f, expectedHover, party: farNpc));
        Assert.Equal(DutyFlowState.WaitingTransition, rAfterResume.State);
        Assert.Equal(expectedHover, rAfterResume.MoveRequest.TargetPosition);
        Assert.Equal(DutyFlowWaitPhase.SetPosPullNpc, engine.GetDebugSnapshot(expectedHover, 20f).WaitPhase);

        // 累计有效等待满 10s（t=25.1s）后正常超时落地。
        var rTimeout = engine.Tick(CreateContext(25.1f, expectedHover, party: farNpc));
        Assert.Equal(DutyFlowState.RunningNode, rTimeout.State);
        Assert.Equal(target, rTimeout.MoveRequest.TargetPosition);
    }

    [Fact]
    public void ExternalFlowWithoutDirectTeleportFlagSkipsAutoHoverForManualSkyWaitAndElevatedWaypoints()
    {
        var laggingNpc = new[] { NpcMember(2UL, new Vector3(0f, 10f, 0f), DutyFlowRoleCategory.Tank) };

        // 1. 外部流程未标 RequiresDirectTeleport，但含 Wait(HoldPositionDuringWait=true, PartyGathered) 高空等待节点（水平错开 ≥5y 可通过校验器）：
        //    Wait 输出 HoldPosition=true，且后续 PullAnchor 不得再触发自动高空拉取与流程自身高空等待打架。
        var skyWaitPos = new Vector3(30f, 600f, 0f);
        var groundAnchor = new Vector3(40f, 10f, 0f);
        var manualSkyWaitDoc = CreateDoc(
            new DutyFlowNode
            {
                Id = "sky_wait",
                Kind = DutyFlowNodeKind.Wait,
                Position = DutyFlowVector3.FromVector3(skyWaitPos),
                WaitCondition = DutyFlowWaitCondition.PartyGathered,
                HoldPositionDuringWait = true,
                WaitTimeoutSec = 10f,
                ContinueOnTimeout = true
            },
            new DutyFlowNode
            {
                Id = "pull_after_sky_wait",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = DutyFlowVector3.FromVector3(groundAnchor),
                ClearRadiusYalms = 15f
            });

        var engineSky = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineSky.Start(manualSkyWaitDoc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        Assert.True(engineSky.IsSetPosPullNpcBypassedByDocument);

        // 在 sky_wait 到位但队友未齐时，输出 HoldPosition=true 维持高空持位。
        var rWaitHold = engineSky.Tick(CreateContext(1f, skyWaitPos, party: laggingNpc));
        Assert.Equal(DutyFlowState.WaitingTransition, rWaitHold.State);
        Assert.True(rWaitHold.MoveRequest.IsActive);
        Assert.Equal(skyWaitPos, rWaitHold.MoveRequest.TargetPosition);
        Assert.Equal(DutyFlowTravelMode.HoldPosition, rWaitHold.MoveRequest.TravelMode);

        // 队友集合到 skyWaitPos 后推进到 pull_after_sky_wait：直接落回 groundAnchor，绝不再次抬到 Y=70！
        var npcsAtSky = new[] { NpcMember(2UL, skyWaitPos + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank) };
        _ = engineSky.Tick(CreateContext(2f, skyWaitPos, party: npcsAtSky));
        var rDrop = engineSky.Tick(CreateContext(2.1f, skyWaitPos, party: npcsAtSky));
        Assert.Equal(1, rDrop.NodeIndex);
        Assert.Equal(DutyFlowState.RunningNode, rDrop.State);
        Assert.Equal(groundAnchor, rDrop.MoveRequest.TargetPosition);
        Assert.NotEqual(DutyFlowTravelMode.HoldPosition, rDrop.MoveRequest.TravelMode);

        // 2. 外部流程无 Wait 节点且未标 RequiresDirectTeleport，但在 PullAnchor 放了高空路点 (6, 600, 0)：
        //    严禁在 Y=600 上二次叠高到 Y=660。
        var elevatedWp = new Vector3(6f, 600f, 0f);
        var elevatedWpDoc = CreateDoc(new DutyFlowNode
        {
            Id = "pull_elevated_wp",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = DutyFlowVector3.FromVector3(groundAnchor),
            Waypoints = [DutyFlowVector3.FromVector3(elevatedWp)],
            ClearRadiusYalms = 15f
        });
        var engineElevated = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineElevated.Start(elevatedWpDoc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        var rElevated = engineElevated.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), party: laggingNpc));
        Assert.Equal(DutyFlowState.RunningNode, rElevated.State);
        Assert.Equal(elevatedWp, rElevated.MoveRequest.TargetPosition);
    }

    [Fact]
    public void Issue422_SetPosPullAnchorWaitsPostLandingSettleBeforeAdvancingAndEngagesDelayedSpawn()
    {
        var p1 = new Vector3(40f, 10f, 0f);
        var p2 = new Vector3(80f, 10f, 0f);
        var hover1 = new Vector3(p1.X, p1.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, p1.Z);
        var doc = CreateDoc(
            new DutyFlowNode
            {
                Id = "p1",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = DutyFlowVector3.FromVector3(p1),
                ClearRadiusYalms = 18f
            },
            new DutyFlowNode
            {
                Id = "p2",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = DutyFlowVector3.FromVector3(p2),
                ClearRadiusYalms = 18f
            });

        // 1. 落地后 0.05s 无敌对时必须停留在 p1 观察窗内；0.6s 刷出延迟小怪后立即进入 CombatHold，不得跳去 p2。
        var engineSpawn = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineSpawn.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        var farNpc = new[] { NpcMember(2UL, new Vector3(0f, 10f, 0f), DutyFlowRoleCategory.Tank) };
        var gatheredNpc = new[] { NpcMember(2UL, hover1 + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank) };
        var groundedNpc = new[] { NpcMember(2UL, p1 + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank) };

        Assert.Equal(hover1, engineSpawn.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), party: farNpc)).MoveRequest.TargetPosition);
        Assert.Equal(p1, engineSpawn.Tick(CreateContext(1.0f, hover1, party: gatheredNpc)).MoveRequest.TargetPosition);

        var rEarly = engineSpawn.Tick(CreateContext(1.05f, p1, party: groundedNpc));
        Assert.Equal(0, rEarly.NodeIndex);
        Assert.Equal(DutyFlowState.RunningNode, rEarly.State);
        Assert.False(rEarly.MoveRequest.IsActive);

        var delayedMob = new[]
        {
            new DutyFlowActor
            {
                GameObjectId = 200UL,
                Kind = DutyFlowActorKind.Enemy,
                IsHostile = true,
                Position = p1 + new Vector3(4f, 0f, 0f)
            }
        };
        var rDelayedSpawn = engineSpawn.Tick(CreateContext(1.6f, p1, party: groundedNpc, nearby: delayedMob));
        Assert.Equal(0, rDelayedSpawn.NodeIndex);
        Assert.Equal(DutyFlowState.CombatHold, rDelayedSpawn.State);
        Assert.False(rDelayedSpawn.MoveRequest.IsActive);

        // 2. 进战并脱战后不再重复等待落地观察窗（通过脱战防抖后立即推进至 p2）。
        _ = engineSpawn.Tick(CreateContext(2.0f, p1, inCombat: true, party: groundedNpc, nearby: delayedMob));
        _ = engineSpawn.Tick(CreateContext(3.0f, p1, inCombat: false, party: groundedNpc));
        var rAfterCombat = engineSpawn.Tick(CreateContext(3.65f, p1, inCombat: false, party: groundedNpc));
        Assert.Equal(1, rAfterCombat.NodeIndex);

        // 3. 无怪但亲信 NPC 仍高于地面时，1.3s 仍继续等待；NPC 落地后立即推进至 p2。
        var engineWaitNpc = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineWaitNpc.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        var elevatedNpc = new[] { NpcMember(2UL, p1 + new Vector3(0f, 30f, 0f), DutyFlowRoleCategory.Tank) };

        Assert.Equal(hover1, engineWaitNpc.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), party: farNpc)).MoveRequest.TargetPosition);
        Assert.Equal(p1, engineWaitNpc.Tick(CreateContext(0.5f, hover1, party: gatheredNpc)).MoveRequest.TargetPosition);

        var rAtArrival = engineWaitNpc.Tick(CreateContext(1.0f, p1, party: elevatedNpc));
        Assert.Equal(0, rAtArrival.NodeIndex);
        Assert.False(rAtArrival.MoveRequest.IsActive);

        var rStillAirborne = engineWaitNpc.Tick(CreateContext(2.3f, p1, party: elevatedNpc));
        Assert.Equal(0, rStillAirborne.NodeIndex);
        Assert.Equal(DutyFlowState.RunningNode, rStillAirborne.State);
        Assert.False(rStillAirborne.MoveRequest.IsActive);

        var rNpcLanded = engineWaitNpc.Tick(CreateContext(2.4f, p1, party: groundedNpc));
        Assert.Equal(1, rNpcLanded.NodeIndex);

        // 4. 若亲信 NPC 始终滞空，到达 SetPosPullNpcPostLandingMaxWaitSec 后自动放行推进至 p2。
        var engineMaxWait = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineMaxWait.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        Assert.Equal(hover1, engineMaxWait.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), party: farNpc)).MoveRequest.TargetPosition);
        Assert.Equal(p1, engineMaxWait.Tick(CreateContext(0.5f, hover1, party: gatheredNpc)).MoveRequest.TargetPosition);
        Assert.Equal(0, engineMaxWait.Tick(CreateContext(1.0f, p1, party: elevatedNpc)).NodeIndex);
        var rMaxWait = engineMaxWait.Tick(CreateContext(1.0f + DutyFlowEngine.SetPosPullNpcPostLandingMaxWaitSec + 0.05f, p1, party: elevatedNpc));
        Assert.Equal(1, rMaxWait.NodeIndex);
    }

    [Fact]
    public void Issue422_TowerOfBabilFirstSectionStaysInEastCorridorAndCoversHallBeforeBoss1()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? flowPath = null;
        while (dir is not null)
        {
            var cand = Path.Combine(dir.FullName, "data", "packs", "_official", "duties", "d02tower_of_babil", "flow.json");
            if (File.Exists(cand))
            {
                flowPath = cand;
                break;
            }
            dir = dir.Parent;
        }
        Assert.NotNull(flowPath);

        var doc = JsonSerializer.Deserialize(File.ReadAllText(flowPath!), DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(doc);
        var validation = DutyFlowValidator.Validate(doc!);
        Assert.True(validation.IsValid, string.Join("; ", validation.Issues.Select(i => $"{i.Code}:{i.Message}")));
        Assert.Empty(validation.Issues);

        var pull5 = Assert.Single(doc!.Nodes, n => n.Id == "pull_5");
        var pull6 = Assert.Single(doc.Nodes, n => n.Id == "pull_6");
        Assert.InRange(pull5.Position.X, -255f, -249f);
        Assert.InRange(pull6.Position.X, -255f, -249f);

        var pull7Idx = doc.Nodes.FindIndex(n => n.Id == "pull_7");
        var pull7bIdx = doc.Nodes.FindIndex(n => n.Id == "pull_7b");
        var pull7cIdx = doc.Nodes.FindIndex(n => n.Id == "pull_7c");
        var wp8Idx = doc.Nodes.FindIndex(n => n.Id == "wp_8");
        Assert.True(pull7Idx >= 0 && pull7bIdx == pull7Idx + 1 && pull7cIdx == pull7bIdx + 1 && wp8Idx == pull7cIdx + 1);

        for (var i = pull7Idx; i < wp8Idx; i++)
        {
            var a = doc.Nodes[i].Position;
            var b = doc.Nodes[i + 1].Position;
            var hDist = MathF.Sqrt(DutyFlowVector3.HorizontalDistanceSquared(a, b));
            Assert.True(hDist <= 55f, $"Segment {doc.Nodes[i].Id} -> {doc.Nodes[i + 1].Id} horizontal distance {hDist:F1}y exceeds 55y.");
        }
    }

    [Fact]
    public void Issue467_SetPosWaitsBrieflyAtKeyIntermediateWaypointAndEngagesDelayedSpawn()
    {
        var wp = new Vector3(23.3f, -183.7f, 433.2f);
        var anchor = new Vector3(29.498f, -185.077f, 424.869f);
        var doc = CreateDoc(new DutyFlowNode
        {
            Id = "pull_7",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = DutyFlowVector3.FromVector3(anchor),
            Waypoints = [DutyFlowVector3.FromVector3(wp)],
            ClearRadiusYalms = 18f
        });
        var npc = new[] { NpcMember(2UL, wp + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank) };

        // 1. 刚抵达距锚点 >= 5y 的中间路点且无敌怪时，应原地停留 SetPosPullNpcWaypointSettleSec 等待服务器触发刷怪。
        var engineWait = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineWait.Start(doc, DutyFlowRoleCategory.Caster, wp, nowSec: 0f).IsValid);
        var rArrive = engineWait.Tick(CreateContext(0.0f, wp, party: npc));
        Assert.Equal(DutyFlowState.RunningNode, rArrive.State);
        Assert.False(rArrive.MoveRequest.IsActive);

        var rHold = engineWait.Tick(CreateContext(DutyFlowEngine.SetPosPullNpcWaypointSettleSec - 0.1f, wp, party: npc));
        Assert.Equal(DutyFlowState.RunningNode, rHold.State);
        Assert.False(rHold.MoveRequest.IsActive);

        // 等待窗内若无刷怪且计时到期，自动推进至终锚点。
        var rAdvance = engineWait.Tick(CreateContext(DutyFlowEngine.SetPosPullNpcWaypointSettleSec + 0.05f, wp, party: npc));
        Assert.Equal(DutyFlowState.RunningNode, rAdvance.State);
        Assert.True(rAdvance.MoveRequest.IsActive);
        Assert.Equal(anchor, rAdvance.MoveRequest.TargetPosition);

        // 2. 等待窗内刷出敌怪则立即放行（或进战停步），不空等满窗。
        var engineSpawn = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineSpawn.Start(doc, DutyFlowRoleCategory.Caster, wp, nowSec: 0f).IsValid);
        var rEarly = engineSpawn.Tick(CreateContext(0.0f, wp, party: npc));
        Assert.False(rEarly.MoveRequest.IsActive);

        var mob = new[]
        {
            new DutyFlowActor
            {
                GameObjectId = 301UL,
                Kind = DutyFlowActorKind.Enemy,
                IsHostile = true,
                Position = anchor
            }
        };
        var rMobSpawned = engineSpawn.Tick(CreateContext(0.15f, wp, party: npc, nearby: mob));
        Assert.True(rMobSpawned.MoveRequest.IsActive);
        Assert.Equal(anchor, rMobSpawned.MoveRequest.TargetPosition);
    }

    [Fact]
    public void Issue467_D05AitiascopeCoversEventRangeTriggersAndSettlesAtPull7Waypoint()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? flowPath = null;
        while (dir is not null)
        {
            var cand = Path.Combine(dir.FullName, "data", "packs", "_official", "duties", "d05aitiascope", "flow.json");
            if (File.Exists(cand))
            {
                flowPath = cand;
                break;
            }
            dir = dir.Parent;
        }
        Assert.NotNull(flowPath);

        var doc = JsonSerializer.Deserialize(File.ReadAllText(flowPath!), DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(doc);
        var validation = DutyFlowValidator.Validate(doc!);
        Assert.True(validation.IsValid, string.Join("; ", validation.Issues.Select(i => $"{i.Code}:{i.Message}")));

        static bool InsideBox(Vector3 p, Vector3 center, float rotY, Vector3 scale)
        {
            var dx = p.X - center.X;
            var dy = p.Y - center.Y;
            var dz = p.Z - center.Z;
            var c = MathF.Cos(-rotY);
            var s = MathF.Sin(-rotY);
            var lx = (dx * c) - (dz * s);
            var lz = (dx * s) + (dz * c);
            return MathF.Abs(lx) <= scale.X * 0.5f
                && MathF.Abs(lz) <= scale.Z * 0.5f
                && MathF.Abs(dy) <= (scale.Y * 0.5f) + 2f;
        }

        var expectedBoxes = new (string NodeId, Vector3 Center, float RotY, Vector3 Scale)[]
        {
            ("pull_7", new Vector3(23.3f, -183.7f, 433.2f), -0.62f, new Vector3(10f, 4f, 3f)),
            ("pull_8", new Vector3(39.5f, -197.3f, 380.1f), 0.47f, new Vector3(10f, 4f, 3f)),
            ("pull_9", new Vector3(-8.5f, -204.2f, 299.3f), 0f, new Vector3(10f, 4f, 3f)),
            ("pull_10", new Vector3(-14.6f, -211.4f, 250.5f), 0f, new Vector3(10f, 4f, 3f)),
            ("pull_19", new Vector3(-8.3f, -238.3f, -368.3f), 0f, new Vector3(8f, 4f, 3f))
        };

        foreach (var (nodeId, center, rotY, scale) in expectedBoxes)
        {
            var node = Assert.Single(doc!.Nodes, n => n.Id == nodeId);
            var hit = node.Waypoints.Select(w => w.ToVector3()).Append(node.Position.ToVector3())
                .Any(p => InsideBox(p, center, rotY, scale));
            Assert.True(hit, $"Node {nodeId} does not pass through EventRange box at {center}.");
        }

        // 模拟 SetPos 从 trans_6 落点进入 pull_7，验证先落在 8881676 触发盒并在地面停顿等待刷怪。
        var pull7Idx = doc!.Nodes.FindIndex(n => n.Id == "pull_7");
        var trans6Dest = doc.Nodes[pull7Idx - 1].ExpectedDestination!.Value.ToVector3();
        var pull7Wp = doc.Nodes[pull7Idx].Waypoints[0].ToVector3();
        var npc = new[] { NpcMember(2UL, trans6Dest + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank) };

        var engine = new DutyFlowEngine(new StubFlowPort());
        var resumeCtx = CreateContext(0f, trans6Dest, party: npc);
        Assert.True(engine.ResumeWithDocument(doc, DutyFlowRoleCategory.Caster, pull7Idx, in resumeCtx).IsValid);
        var rFirst = engine.Tick(CreateContext(0f, trans6Dest, party: npc));
        Assert.Equal(pull7Idx, rFirst.NodeIndex);
        Assert.Equal(pull7Wp, rFirst.MoveRequest.TargetPosition);

        var rAtTrigger = engine.Tick(CreateContext(0.1f, pull7Wp, party: npc));
        Assert.Equal(pull7Idx, rAtTrigger.NodeIndex);
        Assert.False(rAtTrigger.MoveRequest.IsActive);
    }

    [Fact]
    public void Issue470_ManualSkyWaitAndDirectTeleportFlowsWaitPostLandingSettleAfterSetPos()
    {
        // 场景 A：带手动高空等待节点 wait_npc 的流程（IsSetPosPullNpcBypassedByDocument == true），
        // 从高空落到 pull_12 后首帧尚未同步敌怪，必须停留在 pull_12 观察窗内，等延迟敌怪同步后立即 CombatHold；
        // 打完脱战后不再重复等待，直接推进至下一节点。
        var skyPos = new Vector3(-30f, 76f, 10f);
        var pull12Pos = new Vector3(-20f, 16f, 10f);
        var nextWaitPos = new Vector3(-7f, 64f, 83f);
        var manualSkyDoc = CreateDoc(
            new DutyFlowNode
            {
                Id = "wait_npc_11",
                Kind = DutyFlowNodeKind.Wait,
                Position = DutyFlowVector3.FromVector3(skyPos),
                WaitCondition = DutyFlowWaitCondition.PartyGathered,
                WaitThreshold = 4f,
                WaitTimeoutSec = 5f,
                ContinueOnTimeout = true,
                HoldPositionDuringWait = true
            },
            new DutyFlowNode
            {
                Id = "pull_12",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = DutyFlowVector3.FromVector3(pull12Pos),
                ClearRadiusYalms = 18f
            },
            new DutyFlowNode
            {
                Id = "wait_npc_13",
                Kind = DutyFlowNodeKind.Wait,
                Position = DutyFlowVector3.FromVector3(nextWaitPos),
                WaitCondition = DutyFlowWaitCondition.PartyGathered,
                WaitThreshold = 4f,
                WaitTimeoutSec = 5f,
                ContinueOnTimeout = true,
                HoldPositionDuringWait = true
            });

        var engineSky = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineSky.Start(manualSkyDoc, DutyFlowRoleCategory.Healer, skyPos, nowSec: 0f).IsValid);
        Assert.True(engineSky.IsSetPosPullNpcBypassedByDocument);

        var npcAtSky = new[] { NpcMember(2UL, skyPos + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank) };
        var rWaitDone = engineSky.Tick(CreateContext(0f, skyPos, party: npcAtSky));
        Assert.Equal(1, rWaitDone.NodeIndex);
        Assert.Equal("pull_12", rWaitDone.NodeId);

        // 落地首帧（WasMacroTeleportedLastFrame=true）对象表尚未同步周边小怪：不得直接跳往 wait_npc_13。
        var rLand0 = engineSky.Tick(CreateContext(0.06f, pull12Pos, wasMacroTeleportedLastFrame: true, party: npcAtSky));
        Assert.Equal(1, rLand0.NodeIndex);
        Assert.Equal(DutyFlowState.RunningNode, rLand0.State);
        Assert.False(rLand0.MoveRequest.IsActive);

        // 落地 0.3s 仍无敌怪：继续保持在 pull_12 观察窗内。
        var npcGrounded = new[] { NpcMember(2UL, pull12Pos + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank) };
        var rHold = engineSky.Tick(CreateContext(0.36f, pull12Pos, party: npcGrounded));
        Assert.Equal(1, rHold.NodeIndex);
        Assert.False(rHold.MoveRequest.IsActive);

        // 0.4s 时服务器同步出甲板门控小怪：立即进入 CombatHold。
        var deckMob = new[]
        {
            new DutyFlowActor
            {
                GameObjectId = 6918UL,
                Kind = DutyFlowActorKind.Enemy,
                IsHostile = true,
                Position = pull12Pos + new Vector3(-2f, 0f, 6f)
            }
        };
        var rMobSynced = engineSky.Tick(CreateContext(0.46f, pull12Pos, party: npcGrounded, nearby: deckMob));
        Assert.Equal(1, rMobSynced.NodeIndex);
        Assert.Equal(DutyFlowState.CombatHold, rMobSynced.State);

        // 进战后清怪脱战：通过防抖后立即推进至 wait_npc_13，不再重复等待。
        _ = engineSky.Tick(CreateContext(1.0f, pull12Pos, inCombat: true, party: npcGrounded, nearby: deckMob));
        _ = engineSky.Tick(CreateContext(2.0f, pull12Pos, inCombat: false, party: npcGrounded));
        var rAfterClear = engineSky.Tick(CreateContext(2.65f, pull12Pos, inCombat: false, party: npcGrounded));
        Assert.Equal(2, rAfterClear.NodeIndex);
        Assert.Equal("wait_npc_13", rAfterClear.NodeId);

        // 场景 B：RequiresDirectTeleport = true 文档落地普通 PullAnchor 同样保留 1.2s（亲信滞空延长至 2.5s），
        // 但 IgnoreCombat = true 的中继 PullAnchor 仍立即推进。
        var relayPos = new Vector3(10f, 10f, 0f);
        var anchorPos = new Vector3(50f, 10f, 0f);
        var endPos = new Vector3(90f, 10f, 0f);
        var directTpDoc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            ContentFinderConditionId = 6u,
            DutyKey = "direct_tp_settle_test",
            DisplayName = "Direct TP Settle Test",
            MinLevel = 61,
            PartySize = 4,
            RequiresDirectTeleport = true,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "relay",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = DutyFlowVector3.FromVector3(relayPos),
                    IgnoreCombat = true
                },
                new DutyFlowNode
                {
                    Id = "pull_normal",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = DutyFlowVector3.FromVector3(anchorPos),
                    ClearRadiusYalms = 18f
                },
                new DutyFlowNode
                {
                    Id = "pull_end",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = DutyFlowVector3.FromVector3(endPos),
                    ClearRadiusYalms = 18f
                }
            ]
        };

        var engineTp = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineTp.Start(directTpDoc, DutyFlowRoleCategory.Healer, relayPos, nowSec: 0f).IsValid);
        var npcElevated = new[] { NpcMember(2UL, anchorPos + new Vector3(0f, 30f, 0f), DutyFlowRoleCategory.Tank) };
        var npcAtAnchor = new[] { NpcMember(2UL, anchorPos + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank) };

        // IgnoreCombat 中继节点即使刚经 SetPos 落地也必须立即推进。
        var rRelay = engineTp.Tick(CreateContext(0f, relayPos, wasMacroTeleportedLastFrame: true, party: npcElevated));
        Assert.Equal(1, rRelay.NodeIndex);
        Assert.Equal("pull_normal", rRelay.NodeId);

        // 普通 PullAnchor 落地后：0s~1.2s 等待；1.3s 亲信仍滞空继续等待；2.55s 达到上限后放行。
        Assert.Equal(1, engineTp.Tick(CreateContext(1.0f, anchorPos, wasMacroTeleportedLastFrame: true, party: npcElevated)).NodeIndex);
        Assert.Equal(1, engineTp.Tick(CreateContext(2.3f, anchorPos, party: npcElevated)).NodeIndex);
        Assert.Equal(2, engineTp.Tick(CreateContext(3.55f, anchorPos, party: npcElevated)).NodeIndex);

        // 若亲信在 1.3s 后落地，应立即放行不再等到 2.5s。
        var engineTpLand = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineTpLand.Start(directTpDoc, DutyFlowRoleCategory.Healer, anchorPos, nowSec: 0f).IsValid);
        Assert.Equal(1, engineTpLand.Tick(CreateContext(0f, relayPos, wasMacroTeleportedLastFrame: true, party: npcElevated)).NodeIndex);
        Assert.Equal(1, engineTpLand.Tick(CreateContext(1.0f, anchorPos, wasMacroTeleportedLastFrame: true, party: npcElevated)).NodeIndex);
        Assert.Equal(1, engineTpLand.Tick(CreateContext(2.3f, anchorPos, party: npcElevated)).NodeIndex);
        Assert.Equal(2, engineTpLand.Tick(CreateContext(2.35f, anchorPos, party: npcAtAnchor)).NodeIndex);
    }

    [Fact]
    public void Issue470_PureSetPosWithoutPullNpcStillSettlesAndNavexWalkingNeverTriggers()
    {
        var wp = new Vector3(20f, 10f, 0f);
        var anchor = new Vector3(40f, 10f, 0f);
        var next = new Vector3(80f, 10f, 0f);
        var doc = CreateDoc(
            new DutyFlowNode
            {
                Id = "pull_multi",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = DutyFlowVector3.FromVector3(anchor),
                Waypoints = [DutyFlowVector3.FromVector3(wp)],
                ClearRadiusYalms = 18f
            },
            new DutyFlowNode
            {
                Id = "pull_next",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = DutyFlowVector3.FromVector3(next),
                ClearRadiusYalms = 18f
            });

        var groundedNpc = new[] { NpcMember(2UL, wp + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank) };

        // 场景 C：EnableSetPosPullNpc = false 的纯 SetPos 模式，经由 WasMacroTeleportedLastFrame=true
        // 抵达关键中间路点（距锚点 20y >= 5y）和终锚点时，分别保留 0.45s / 1.2s 观察窗并立即响应刷新敌怪。
        var enginePureSetPos = new DutyFlowEngine(new StubFlowPort());
        Assert.True(enginePureSetPos.Start(doc, DutyFlowRoleCategory.Melee, wp, nowSec: 0f).IsValid);

        var rWpArrive = enginePureSetPos.Tick(CreateContext(0f, wp, enableSetPosPullNpc: false, wasMacroTeleportedLastFrame: true, party: groundedNpc));
        Assert.Equal(0, rWpArrive.NodeIndex);
        Assert.False(rWpArrive.MoveRequest.IsActive);

        var rWpHold = enginePureSetPos.Tick(CreateContext(DutyFlowEngine.SetPosPullNpcWaypointSettleSec - 0.1f, wp, enableSetPosPullNpc: false, party: groundedNpc));
        Assert.Equal(0, rWpHold.NodeIndex);
        Assert.False(rWpHold.MoveRequest.IsActive);

        var rWpAdvance = enginePureSetPos.Tick(CreateContext(DutyFlowEngine.SetPosPullNpcWaypointSettleSec + 0.05f, wp, enableSetPosPullNpc: false, party: groundedNpc));
        Assert.Equal(0, rWpAdvance.NodeIndex);
        Assert.True(rWpAdvance.MoveRequest.IsActive);
        Assert.Equal(anchor, rWpAdvance.MoveRequest.TargetPosition);

        var npcAtAnchor = new[] { NpcMember(2UL, anchor + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank) };
        var rAnchorArrive = enginePureSetPos.Tick(CreateContext(1.0f, anchor, enableSetPosPullNpc: false, wasMacroTeleportedLastFrame: true, party: npcAtAnchor));
        Assert.Equal(0, rAnchorArrive.NodeIndex);
        Assert.False(rAnchorArrive.MoveRequest.IsActive);

        var rAnchorHold = enginePureSetPos.Tick(CreateContext(1.0f + DutyFlowEngine.SetPosPullNpcPostLandingSettleSec - 0.1f, anchor, enableSetPosPullNpc: false, party: npcAtAnchor));
        Assert.Equal(0, rAnchorHold.NodeIndex);
        Assert.False(rAnchorHold.MoveRequest.IsActive);

        var rAnchorAdvance = enginePureSetPos.Tick(CreateContext(1.0f + DutyFlowEngine.SetPosPullNpcPostLandingSettleSec + 0.05f, anchor, enableSetPosPullNpc: false, party: npcAtAnchor));
        Assert.Equal(1, rAnchorAdvance.NodeIndex);

        // 场景 D：Navex 常规走路模式（EnableSetPosPullNpc=false, WasMacroTeleportedLastFrame=false, 普通文档），
        // 即使亲信 NPC 在高出 6y 的楼梯上，抵达空 PullAnchor 也必须立即推进，绝不误触发 SetPos 观察窗。
        var npcOnStairs = new[] { NpcMember(2UL, anchor + new Vector3(0f, 6f, 0f), DutyFlowRoleCategory.Tank) };
        var walkDoc = CreateDoc(
            new DutyFlowNode
            {
                Id = "walk_p1",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = DutyFlowVector3.FromVector3(anchor),
                ClearRadiusYalms = 18f
            },
            new DutyFlowNode
            {
                Id = "walk_p2",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = DutyFlowVector3.FromVector3(next),
                ClearRadiusYalms = 18f
            });
        var engineWalk = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineWalk.Start(walkDoc, DutyFlowRoleCategory.Melee, anchor, nowSec: 0f).IsValid);
        var rWalk = engineWalk.Tick(CreateContext(0f, anchor, enableSetPosPullNpc: false, wasMacroTeleportedLastFrame: false, party: npcOnStairs));
        Assert.Equal(1, rWalk.NodeIndex);
        Assert.Equal("walk_p2", rWalk.NodeId);
    }

    [Fact]
    public void Issue478_WorqorZormorPull7AndWp8_ClampHoverHeightBelowUpperCliffLedge()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? flowPath = null;
        while (dir is not null)
        {
            var cand = Path.Combine(dir.FullName, "data", "packs", "_official", "duties", "d02worqor_zormor", "flow.json");
            if (File.Exists(cand))
            {
                flowPath = cand;
                break;
            }
            dir = dir.Parent;
        }
        Assert.NotNull(flowPath);

        var doc = JsonSerializer.Deserialize(File.ReadAllText(flowPath!), DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(doc);

        var pull7Idx = doc!.Nodes.FindIndex(n => n.Id == "pull_7");
        var wp8Idx = doc.Nodes.FindIndex(n => n.Id == "wp_8");
        var pull1Idx = doc.Nodes.FindIndex(n => n.Id == "pull_1");
        Assert.True(pull7Idx >= 0 && wp8Idx >= 0 && pull1Idx >= 0);

        var pull7 = doc.Nodes[pull7Idx];
        var wp8 = doc.Nodes[wp8Idx];
        var pull1 = doc.Nodes[pull1Idx];
        var pull7Pos = pull7.Position.ToVector3();
        var wp8Pos = wp8.Position.ToVector3();
        var pull1Pos = pull1.Position.ToVector3();
        var farNpc = new[] { NpcMember(2UL, new Vector3(-130f, 20f, 70f), DutyFlowRoleCategory.Tank) };

        // pull_7：先让亲信同层抵达首个路点并完成观察窗，随后推进至 pull_7 终锚点触发终锚点悬停，验证高度严格低于二层悬崖 69.77。
        var pull7Wp = pull7.Waypoints[0].ToVector3();
        var npcAtPull7Wp = new[] { NpcMember(2UL, pull7Wp + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank) };
        var engine7 = new DutyFlowEngine(new StubFlowPort());
        var resume7 = CreateContext(0f, pull7Wp, party: npcAtPull7Wp);
        Assert.True(engine7.ResumeWithDocument(doc, DutyFlowRoleCategory.Melee, pull7Idx, in resume7).IsValid);
        var r7Wp = engine7.Tick(CreateContext(0f, pull7Wp, party: npcAtPull7Wp));
        Assert.Equal(DutyFlowState.RunningNode, r7Wp.State);
        Assert.False(r7Wp.MoveRequest.IsActive);
        var r7 = engine7.Tick(CreateContext(0.6f, pull7Wp, party: npcAtPull7Wp));
        Assert.Equal(DutyFlowState.WaitingTransition, r7.State);
        Assert.Equal(pull7Pos.X, r7.MoveRequest.TargetPosition.X, 3);
        Assert.Equal(pull7Pos.Z, r7.MoveRequest.TargetPosition.Z, 3);
        Assert.True(r7.MoveRequest.TargetPosition.Y > pull7Pos.Y + 8f);
        Assert.True(r7.MoveRequest.TargetPosition.Y < 69.77f, $"pull_7 hover Y={r7.MoveRequest.TargetPosition.Y:F2} must stay below upper cliff ledge 69.77.");

        // wp_8：同样必须压低在二层悬崖 69.77 下方。
        var engine8 = new DutyFlowEngine(new StubFlowPort());
        var resume8 = CreateContext(0f, pull7Pos, party: farNpc);
        Assert.True(engine8.ResumeWithDocument(doc, DutyFlowRoleCategory.Melee, wp8Idx, in resume8).IsValid);
        var r8 = engine8.Tick(CreateContext(0f, pull7Pos, party: farNpc));
        Assert.Equal(DutyFlowState.WaitingTransition, r8.State);
        Assert.Equal(wp8Pos.X, r8.MoveRequest.TargetPosition.X, 3);
        Assert.Equal(wp8Pos.Z, r8.MoveRequest.TargetPosition.Z, 3);
        Assert.True(r8.MoveRequest.TargetPosition.Y > wp8Pos.Y + 8f);
        Assert.True(r8.MoveRequest.TargetPosition.Y < 69.77f, $"wp_8 hover Y={r8.MoveRequest.TargetPosition.Y:F2} must stay below upper cliff ledge 69.77.");

        // pull_1（开阔无上层节点重叠）：保持精确默认 +60f 抬升高度不变。
        var engine1 = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engine1.Start(doc, DutyFlowRoleCategory.Melee, pull1.Waypoints[0].ToVector3(), nowSec: 0f).IsValid);
        var farNpc1 = new[] { NpcMember(2UL, new Vector3(250f, -10f, 177f), DutyFlowRoleCategory.Tank) };
        var r1 = engine1.Tick(CreateContext(0f, pull1.Waypoints[0].ToVector3(), party: farNpc1));
        Assert.Equal(DutyFlowState.WaitingTransition, r1.State);
        Assert.Equal(pull1.Waypoints[0].ToVector3().Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, r1.MoveRequest.TargetPosition.Y, 3);
    }

    [Fact]
    public void Issue478_CeilingRaycastClampsHoverHeightBelowSolidCeiling()
    {
        var port = new StubFlowPort();
        var engine = new DutyFlowEngine(port);
        var target = new Vector3(40f, 10f, 0f);
        var doc = CreateDoc(new DutyFlowNode
        {
            Id = "pull_ceiling",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = DutyFlowVector3.FromVector3(target),
            ClearRadiusYalms = 15f
        });

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 10f, 0f), nowSec: 0f).IsValid);
        var farNpc = new[] { NpcMember(2UL, new Vector3(0f, 10f, 0f), DutyFlowRoleCategory.Tank) };
        var ceilingY = target.Y + 18f;
        var expectedHover = new Vector3(target.X, target.Y + 15.5f, target.Z);

        // 天花板位于 target.Y + 18：悬停点应保留 2.5y 净空压低到 target.Y + 15.5。
        var r0 = engine.Tick(CreateContext(0f, new Vector3(0f, 10f, 0f), setPosPullNpcCeilingY: ceilingY, party: farNpc));
        Assert.Equal(DutyFlowState.WaitingTransition, r0.State);
        Assert.Equal(expectedHover, r0.MoveRequest.TargetPosition);

        // 玩家仍站在地面而亲信已聚集在地面：因未到达悬停高度（arrivalHeightTol=min(8, max(2, 15.5*0.4))=6.2 < 15.5），不得误判完成。
        var groundNpcs = new[] { NpcMember(2UL, target + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank) };
        var rStillLow = engine.Tick(CreateContext(0.5f, target, setPosPullNpcCeilingY: ceilingY, party: groundNpcs));
        Assert.Equal(DutyFlowState.WaitingTransition, rStillLow.State);
        Assert.Equal(expectedHover, rStillLow.MoveRequest.TargetPosition);

        // 玩家升至悬停高度后，地面聚集即刻放行。
        var rDone = engine.Tick(CreateContext(1.0f, expectedHover, setPosPullNpcCeilingY: ceilingY, party: groundNpcs));
        Assert.Equal(DutyFlowState.RunningNode, rDone.State);
        Assert.Equal(target, rDone.MoveRequest.TargetPosition);
    }

    [Fact]
    public void Issue478_GroundGatherCompletesHoverAndTrappedIntermediateNpcTriggersRelower()
    {
        var target = new Vector3(-89.658f, 39.794f, 61.999f);
        var defaultHover = new Vector3(target.X, target.Y + DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, target.Z);
        var doc = CreateDoc(new DutyFlowNode
        {
            Id = "pull_trapped",
            Kind = DutyFlowNodeKind.PullAnchor,
            Position = DutyFlowVector3.FromVector3(target),
            ClearRadiusYalms = 15f
        });

        // 1. 地面聚集（r=10, h=6）：仅在压低/重拉悬停（hoverDeltaY < 59）时生效，玩家到达悬停点且全部存活亲信已在地面 target 附近即刻放行落地。
        var engineGather = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineGather.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(-130f, 39.794f, 61.999f), nowSec: 0f).IsValid);
        var farNpc = new[] { NpcMember(2UL, new Vector3(-130f, 39.794f, 61.999f), DutyFlowRoleCategory.Tank) };
        var ceilingY = target.Y + 18f;
        var loweredCeilingHover = new Vector3(target.X, target.Y + 15.5f, target.Z);
        Assert.Equal(
            loweredCeilingHover,
            engineGather.Tick(CreateContext(0f, new Vector3(-130f, 39.794f, 61.999f), setPosPullNpcCeilingY: ceilingY, party: farNpc)).MoveRequest.TargetPosition);

        var npcsOnGround = new[]
        {
            NpcMember(2UL, target + new Vector3(8f, 0.5f, 0f), DutyFlowRoleCategory.Tank),
            NpcMember(3UL, target + new Vector3(-7f, -0.5f, 3f), DutyFlowRoleCategory.Healer)
        };
        var rGroundDone = engineGather.Tick(CreateContext(0.5f, loweredCeilingHover, setPosPullNpcCeilingY: ceilingY, party: npcsOnGround));
        Assert.Equal(DutyFlowState.RunningNode, rGroundDone.State);
        Assert.Equal(target, rGroundDone.MoveRequest.TargetPosition);

        // 2. 夹层截胡降高重拉：亲信卡在夹层 Y=69.77 满 3.1s 后自动降高至 ≈51.78 并重置计时，随后在较低悬停点聚集完成落地。
        var engineRelower = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineRelower.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(-130f, 39.794f, 61.999f), nowSec: 0f).IsValid);
        Assert.Equal(defaultHover, engineRelower.Tick(CreateContext(0f, new Vector3(-130f, 39.794f, 61.999f), party: farNpc)).MoveRequest.TargetPosition);

        var trappedNpc = new[]
        {
            NpcMember(2UL, new Vector3(-93.89f, 69.77f, 51.19f), DutyFlowRoleCategory.Tank),
            NpcMember(3UL, new Vector3(-92.00f, 69.77f, 52.00f), DutyFlowRoleCategory.Healer)
        };
        var rBeforeRetry = engineRelower.Tick(CreateContext(2.5f, defaultHover, party: trappedNpc));
        Assert.Equal(DutyFlowState.WaitingTransition, rBeforeRetry.State);
        Assert.Equal(defaultHover, rBeforeRetry.MoveRequest.TargetPosition);

        var rRelower = engineRelower.Tick(CreateContext(3.1f, defaultHover, party: trappedNpc));
        Assert.Equal(DutyFlowState.WaitingTransition, rRelower.State);
        var expectedLowerY = target.Y + Math.Clamp((69.77f - target.Y) * 0.40f, 8f, 18f);
        var loweredHover = new Vector3(target.X, expectedLowerY, target.Z);
        Assert.Equal(loweredHover.Y, rRelower.MoveRequest.TargetPosition.Y, 2);

        // 计时已重置：t=10.5s 仅过 7.4s < 10s 超时，仍保持较低悬停等待。
        var rTimerReset = engineRelower.Tick(CreateContext(10.5f, loweredHover, party: trappedNpc));
        Assert.Equal(DutyFlowState.WaitingTransition, rTimerReset.State);
        Assert.Equal(loweredHover.Y, rTimerReset.MoveRequest.TargetPosition.Y, 2);

        // 亲信在较低悬停点聚集后立即落地。
        var npcsAtLowerHover = new[]
        {
            NpcMember(2UL, loweredHover + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank),
            NpcMember(3UL, loweredHover + new Vector3(-1f, 0f, 1f), DutyFlowRoleCategory.Healer)
        };
        var rLand = engineRelower.Tick(CreateContext(11.0f, loweredHover, party: npcsAtLowerHover));
        Assert.Equal(DutyFlowState.RunningNode, rLand.State);
        Assert.Equal(target, rLand.MoveRequest.TargetPosition);
    }

    [Fact]
    public void ActiveHoverWithoutBetweenAreasDoesNotSkipPullAnchorEvenOutsideHoverZone()
    {
        var anchorPos = new Vector3(0f, 631.666f, -10.891f);
        var hoverPos = anchorPos + new Vector3(0f, DutyFlowEngine.SetPosPullNpcHeightOffsetYalms, 0f);
        var destPos = new Vector3(0.918f, -700.022f, 45.484f);

        var doc = new DutyFlowDocument
        {
            TerritoryId = 974u,
            DutyKey = "hover_no_between_areas_guard",
            DisplayName = "hover_no_between_areas_guard",
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "pull_before_trans",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = DutyFlowVector3.FromVector3(anchorPos),
                    ToleranceYalms = 2.5f,
                    ClearRadiusYalms = 14f
                },
                new DutyFlowNode
                {
                    Id = "trans_drop",
                    Kind = DutyFlowNodeKind.Transition,
                    Position = DutyFlowVector3.FromVector3(anchorPos),
                    ToleranceYalms = 2.5f,
                    ExpectedDestination = DutyFlowVector3.FromVector3(destPos),
                    TransitionMinDisplacementYalms = 12f,
                    TransitionTimeoutSec = 20f
                }
            ]
        };

        var laggingNpcs = new[] { NpcMember(2UL, new Vector3(0f, 631.666f, 20f)) };
        var guardMob = new DutyFlowActor[]
        {
            new()
            {
                GameObjectId = 10UL,
                DataId = 13621u,
                Kind = DutyFlowActorKind.Enemy,
                Position = anchorPos + new Vector3(3f, 0f, 0f),
                HpRatio = 1f,
                MpRatio = 1f,
                IsHostile = true
            }
        };

        var engine = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, anchorPos + new Vector3(0f, 0f, 10f), 0f).IsValid);

        // 触发高空悬停拉取亲信。
        var rHover = engine.Tick(CreateContext(0f, anchorPos + new Vector3(0f, 0f, 10f), party: laggingNpcs, nearby: guardMob));
        Assert.Equal(DutyFlowState.WaitingTransition, rHover.State);
        Assert.Equal(hoverPos, rHover.MoveRequest.TargetPosition);
        Assert.Equal(DutyFlowWaitPhase.SetPosPullNpc, engine.GetDebugSnapshot(anchorPos + new Vector3(0f, 0f, 10f), 0f).WaitPhase);

        // 未经历切图（SawBetweenAreas=false）但玩家坐标落在悬停容差带之外（甚至与下一节点目标楼层重合）时，不得误跳过 PullAnchor。
        var rNoTransition = engine.Tick(CreateContext(0.5f, destPos, party: laggingNpcs, nearby: []));
        Assert.Equal("pull_before_trans", engine.GetDebugSnapshot(destPos, 0.5f).NodeId);
        Assert.Equal(DutyFlowState.WaitingTransition, rNoTransition.State);
        Assert.Equal(DutyFlowWaitPhase.SetPosPullNpc, engine.GetDebugSnapshot(destPos, 0.5f).WaitPhase);

        // 确认发生过切图黑屏后，允许推进到下游转场节点。
        var ctxWithTransition = CreateContext(1.0f, destPos, party: laggingNpcs, nearby: []) with { SawBetweenAreas = true };
        _ = engine.Tick(ctxWithTransition);
        Assert.Equal("trans_drop", engine.GetDebugSnapshot(destPos, 1.0f).NodeId);
    }

    [Fact]
    public void Issue513_RemoteCombatBeforePullAnchorTeleport_DoesNotBypassPostLandingSettleAndWaitsForRemoteNpc()
    {
        var remotePos = new Vector3(281.0f, -110.0f, -585.1f);
        var pull3Pos = new Vector3(173.308f, 47.373f, 560.772f);
        var wait4Pos = new Vector3(281.0f, 100.0f, -585.1f);

        var doc = new DutyFlowDocument
        {
            TerritoryId = 1314u,
            ContentFinderConditionId = 1064u,
            DutyKey = "d12mistwake_issue513",
            DisplayName = "Mistwake Issue 513",
            MinLevel = 100,
            PartySize = 4,
            RequiresDirectTeleport = true,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "pull_3",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = DutyFlowVector3.FromVector3(pull3Pos),
                    ToleranceYalms = 2.5f,
                    ClearRadiusYalms = 18f
                },
                new DutyFlowNode
                {
                    Id = "wait_npc_4",
                    Kind = DutyFlowNodeKind.Wait,
                    Position = DutyFlowVector3.FromVector3(wait4Pos),
                    WaitCondition = DutyFlowWaitCondition.PartyGathered,
                    WaitTimeoutSec = 5f,
                    ContinueOnTimeout = true,
                    HoldPositionDuringWait = true
                }
            ]
        };

        var remoteNpcs = new[]
        {
            NpcMember(2UL, remotePos + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank),
            NpcMember(3UL, remotePos + new Vector3(-1f, 0f, 0f), DutyFlowRoleCategory.Healer)
        };
        var groundedNpcs = new[]
        {
            NpcMember(2UL, pull3Pos + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank),
            NpcMember(3UL, pull3Pos + new Vector3(-1f, 0f, 0f), DutyFlowRoleCategory.Healer)
        };
        var pack1Mobs = new DutyFlowActor[]
        {
            new() { GameObjectId = 1001UL, DataId = 19020u, Kind = DutyFlowActorKind.Enemy, IsHostile = true, Position = new Vector3(173.8f, 47.4f, 553.1f) },
            new() { GameObjectId = 1002UL, DataId = 19320u, Kind = DutyFlowActorKind.Enemy, IsHostile = true, Position = new Vector3(174.9f, 47.4f, 555.7f) },
            new() { GameObjectId = 1003UL, DataId = 19320u, Kind = DutyFlowActorKind.Enemy, IsHostile = true, Position = new Vector3(172.1f, 47.4f, 556.7f) }
        };

        // 场景 A：玩家仍在 1146y 外的集合点发生 2.9s 偶发战斗，脱战后瞬移落地 pull_3 且对象表尚未刷新小怪。
        var engineA = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineA.Start(doc, DutyFlowRoleCategory.Caster, remotePos, nowSec: 0f).IsValid);

        var rRemoteHold = engineA.Tick(CreateContext(0f, remotePos, inCombat: true, party: remoteNpcs));
        Assert.Equal(DutyFlowState.CombatHold, rRemoteHold.State);
        Assert.Equal(0, rRemoteHold.NodeIndex);

        _ = engineA.Tick(CreateContext(2.9f, remotePos, inCombat: false, party: remoteNpcs));
        var rMoveToPull3 = engineA.Tick(CreateContext(3.6f, remotePos, inCombat: false, party: remoteNpcs));
        Assert.Equal(0, rMoveToPull3.NodeIndex);
        Assert.True(rMoveToPull3.MoveRequest.IsActive);
        Assert.Equal(pull3Pos, rMoveToPull3.MoveRequest.TargetPosition);

        var rLand0 = engineA.Tick(CreateContext(4.0f, pull3Pos, wasMacroTeleportedLastFrame: true, party: groundedNpcs));
        Assert.Equal(0, rLand0.NodeIndex);
        Assert.Equal(DutyFlowState.RunningNode, rLand0.State);
        Assert.False(rLand0.MoveRequest.IsActive);

        var rLandHalf = engineA.Tick(CreateContext(4.5f, pull3Pos, party: groundedNpcs));
        Assert.Equal(0, rLandHalf.NodeIndex);
        Assert.False(rLandHalf.MoveRequest.IsActive);

        var rPackSynced = engineA.Tick(CreateContext(4.78f, pull3Pos, party: groundedNpcs, nearby: pack1Mobs));
        Assert.Equal(0, rPackSynced.NodeIndex);
        Assert.Equal(DutyFlowState.CombatHold, rPackSynced.State);

        _ = engineA.Tick(CreateContext(5.5f, pull3Pos, inCombat: true, party: groundedNpcs, nearby: pack1Mobs));
        _ = engineA.Tick(CreateContext(12.0f, pull3Pos, inCombat: false, party: groundedNpcs));
        var rCleared = engineA.Tick(CreateContext(12.7f, pull3Pos, inCombat: false, party: groundedNpcs));
        Assert.Equal(1, rCleared.NodeIndex);
        Assert.Equal("wait_npc_4", rCleared.NodeId);

        // 场景 B：落地后无怪，但亲信 NPC 滞留低层远端 (Y=-110 < 47.4)，延长等待至 2.5s 上限。
        var engineB = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineB.Start(doc, DutyFlowRoleCategory.Caster, pull3Pos, nowSec: 0f).IsValid);
        Assert.Equal(0, engineB.Tick(CreateContext(1.0f, pull3Pos, wasMacroTeleportedLastFrame: true, party: remoteNpcs)).NodeIndex);
        Assert.Equal(0, engineB.Tick(CreateContext(2.3f, pull3Pos, party: remoteNpcs)).NodeIndex);
        Assert.Equal(1, engineB.Tick(CreateContext(2.4f, pull3Pos, party: groundedNpcs)).NodeIndex);

        var engineBMax = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineBMax.Start(doc, DutyFlowRoleCategory.Caster, pull3Pos, nowSec: 0f).IsValid);
        Assert.Equal(0, engineBMax.Tick(CreateContext(1.0f, pull3Pos, wasMacroTeleportedLastFrame: true, party: remoteNpcs)).NodeIndex);
        Assert.Equal(0, engineBMax.Tick(CreateContext(2.3f, pull3Pos, party: remoteNpcs)).NodeIndex);
        Assert.Equal(1, engineBMax.Tick(CreateContext(1.0f + DutyFlowEngine.SetPosPullNpcPostLandingMaxWaitSec + 0.05f, pull3Pos, party: remoteNpcs)).NodeIndex);

        // 场景 C：多路点 PullAnchor 中途 wp[0] 打完怪后，推进到终锚点 anchor 仍保留 1.2s 落地观察窗。
        var wp0 = new Vector3(140f, 47.373f, 560.772f);
        var multiDoc = new DutyFlowDocument
        {
            TerritoryId = 1314u,
            ContentFinderConditionId = 1064u,
            DutyKey = "d12mistwake_issue513_multi",
            DisplayName = "Mistwake Issue 513 Multi",
            MinLevel = 100,
            PartySize = 4,
            RequiresDirectTeleport = true,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "pull_multi",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = DutyFlowVector3.FromVector3(pull3Pos),
                    Waypoints = [DutyFlowVector3.FromVector3(wp0)],
                    ToleranceYalms = 2.5f,
                    ClearRadiusYalms = 18f
                },
                new DutyFlowNode
                {
                    Id = "wait_npc_4",
                    Kind = DutyFlowNodeKind.Wait,
                    Position = DutyFlowVector3.FromVector3(wait4Pos),
                    WaitCondition = DutyFlowWaitCondition.PartyGathered,
                    WaitTimeoutSec = 5f,
                    ContinueOnTimeout = true,
                    HoldPositionDuringWait = true
                }
            ]
        };
        var npcAtWp0 = new[] { NpcMember(2UL, wp0 + new Vector3(1f, 0f, 0f), DutyFlowRoleCategory.Tank) };
        var engineC = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engineC.Start(multiDoc, DutyFlowRoleCategory.Caster, wp0, nowSec: 0f).IsValid);
        Assert.Equal(DutyFlowState.CombatHold, engineC.Tick(CreateContext(0f, wp0, inCombat: true, party: npcAtWp0)).State);
        _ = engineC.Tick(CreateContext(1.0f, wp0, inCombat: false, party: npcAtWp0));
        _ = engineC.Tick(CreateContext(1.7f, wp0, inCombat: false, party: npcAtWp0));
        var rToAnchor = engineC.Tick(CreateContext(2.3f, wp0, inCombat: false, party: npcAtWp0));
        Assert.Equal(pull3Pos, rToAnchor.MoveRequest.TargetPosition);

        var rAnchorLand0 = engineC.Tick(CreateContext(3.0f, pull3Pos, wasMacroTeleportedLastFrame: true, party: groundedNpcs));
        Assert.Equal(0, rAnchorLand0.NodeIndex);
        Assert.False(rAnchorLand0.MoveRequest.IsActive);

        var rAnchorHold = engineC.Tick(CreateContext(3.0f + DutyFlowEngine.SetPosPullNpcPostLandingSettleSec - 0.1f, pull3Pos, party: groundedNpcs));
        Assert.Equal(0, rAnchorHold.NodeIndex);
        Assert.False(rAnchorHold.MoveRequest.IsActive);

        var rAnchorAdvance = engineC.Tick(CreateContext(3.0f + DutyFlowEngine.SetPosPullNpcPostLandingSettleSec + 0.05f, pull3Pos, party: groundedNpcs));
        Assert.Equal(1, rAnchorAdvance.NodeIndex);
    }
}
