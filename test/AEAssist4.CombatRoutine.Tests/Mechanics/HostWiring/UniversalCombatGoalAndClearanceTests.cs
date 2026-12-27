using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics.HostWiring;

/// <summary>
/// 全副本默认战斗攻击环、近战身位回灌与动态安全余量收敛测试（脱离 DutyFlow 独立运行）。
/// </summary>
public sealed class UniversalCombatGoalAndClearanceTests
{
    private const ulong PlayerId = 5001UL;
    private const ulong BossId = 6001UL;
    private const uint PointBlankActionId = 99001u;
    private const uint CasterPuddleActionId = 99002u;

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class StubActionGeometry : IMemApiData
    {
        public string? GetActionName(uint id) => null;
        public bool TryGetActionText(uint id, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }
        public string? GetItemName(uint id) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public bool TryGetActionGeometry(uint id, out ActionGeometryInfo info)
        {
            if (id == PointBlankActionId)
            {
                // 5.2y 自身圆 AoE：在 hitbox(3.0) + 3.0 = 6.0y 近战环内仍留有 5.45..6.0y 安全窄环。
                info = new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0);
                return true;
            }
            if (id == CasterPuddleActionId)
            {
                info = new ActionGeometryInfo(CastType: 2, EffectRange: 3, XAxisModifier: 0);
                return true;
            }
            info = default;
            return false;
        }
    }

    [Fact]
    public void DetachedFromDutyFlow_ConstructsMeleePositionalTankRingAndRangedCircleGoals()
    {
        // 1. 武士连击阵风（Jinpu）后下一击月光需背面身位 -> 构造 PositionalSector(Rear)。
        var samFrame = MakeFrame(
            JobId.Samurai,
            JobRole.MeleeDps,
            playerPos: new Vector3(4.0f, 0f, 0f),
            bossFacingRad: 0f,
            comboLastActionId: SamuraiActions.Jinpu.CanonicalId);
        Assert.True(MechanicsCoordinator.TryBuildDefaultCombatGoal(
            in samFrame, inCombat: true, directionalParryActive: false, softMarginYalms: 0.75f,
            out var samGoal, out var samInRing));
        Assert.Equal(GoalKind.PositionalSector, samGoal.Kind);
        Assert.Equal(PositionalSide.Rear, samGoal.DesiredPositional);
        Assert.True(samInRing);
        Assert.InRange(samGoal.MaxRangeYalms, 5.80f, 6.0f);

        // 2. 武士连击士风（Shifu）后下一击花车需侧面身位 -> PositionalSector(Flank)。
        var samFlankFrame = MakeFrame(
            JobId.Samurai,
            JobRole.MeleeDps,
            playerPos: new Vector3(0f, 0f, -4.0f),
            bossFacingRad: 0f,
            comboLastActionId: SamuraiActions.Shifu.CanonicalId);
        Assert.True(MechanicsCoordinator.TryBuildDefaultCombatGoal(
            in samFlankFrame, inCombat: true, directionalParryActive: false, softMarginYalms: 0.75f,
            out var flankGoal, out _));
        Assert.Equal(GoalKind.PositionalSector, flankGoal.Kind);
        Assert.Equal(PositionalSide.Flank, flankGoal.DesiredPositional);

        // 3. 坦克无身位要求 -> MeleeTargetRing。
        var tankFrame = MakeFrame(JobId.Paladin, JobRole.Tank, playerPos: new Vector3(0f, 0f, 4.0f), bossFacingRad: 0f);
        Assert.True(MechanicsCoordinator.TryBuildDefaultCombatGoal(
            in tankFrame, inCombat: true, directionalParryActive: false, softMarginYalms: 0.75f,
            out var tankGoal, out var tankInRing));
        Assert.Equal(GoalKind.MeleeTargetRing, tankGoal.Kind);
        Assert.True(tankInRing);

        // 4. 法系/远程 -> RangedCircle（24y 有效射程圆）。
        var casterFrame = MakeFrame(JobId.BlackMage, JobRole.MagicDps, playerPos: new Vector3(0f, 0f, 15.0f), bossFacingRad: 0f);
        Assert.True(MechanicsCoordinator.TryBuildDefaultCombatGoal(
            in casterFrame, inCombat: true, directionalParryActive: false, softMarginYalms: 0.75f,
            out var casterGoal, out var casterInRing));
        Assert.Equal(GoalKind.RangedCircle, casterGoal.Kind);
        Assert.True(casterInRing);
        Assert.InRange(casterGoal.MaxRangeYalms, 26.5f, 28.0f);
    }

    [Fact]
    public void CoordinatorKeepsMeleeInsideAttackRingUnderDefaultExtraClearanceAndDoesNotHijackIdleFrames()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        // 保持默认 ExtraSafetyClearanceYalms = 1.0f（旧行为会把近战从 5y 圆推出到 6.25y > 6.0y 断近战）。
        Assert.Equal(1.0f, config.Mechanics.Coop.ExtraSafetyClearanceYalms);

        var clock = new ZeroClock();
        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coord = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(new StubActionGeometry()),
            dispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(),
            combatGoalChannel: null); // 显式脱离 DutyFlow

        // 1a. 无危险平静帧且玩家已在背面安全身位内：保留 LastEffectiveGoal 诊断且绝不抢占玩家移动。
        var satisfiedIdleFrame = MakeFrame(
            JobId.Samurai,
            JobRole.MeleeDps,
            playerPos: new Vector3(0f, 0f, -4.0f),
            bossFacingRad: 0f,
            comboLastActionId: SamuraiActions.Jinpu.CanonicalId);
        coord.OnCombatFrame(in satisfiedIdleFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(GoalKind.PositionalSector, coord.LastEffectiveGoal.Kind);
        Assert.False(coord.LastTakeoverActive);

        // 1b. 无危险平静帧且玩家站在侧后交界短距范围（~1.6y <= 3.5y，GCD 剩余 1.2s <= 1.4s 触发窗）需背面身位：平静帧近战身位解锁接管微步，目标指向背面扇区。
        var idleFrame = MakeFrame(
            JobId.Samurai,
            JobRole.MeleeDps,
            playerPos: new Vector3(3.5f, 0f, -2.0f),
            bossFacingRad: 0f,
            comboLastActionId: SamuraiActions.Jinpu.CanonicalId,
            gcdRemainingMs: 1_200L);
        coord.OnCombatFrame(in idleFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(GoalKind.PositionalSector, coord.LastEffectiveGoal.Kind);
        Assert.True(coord.LastTakeoverActive);
        Assert.True(coord.LatestMicroRequest.TargetPoint3D.Z < -2.0f,
            $"Expected calm-frame positional steer toward Rear (-Z), got {coord.LatestMicroRequest.TargetPoint3D}");

        // 2. Boss 读条 5y 点名圆 AoE：动态收敛额外安全余量，落点必须保持在近战攻击环（hitbox 3.0 + 3.0 = 6.0y）内，且不篡改持久化设置。
        var bossCasting = new EntitySnapshot(
            BossId, 1002u, CombatEntityCategory.Hostile, Vector3.Zero, 3.0f, 0f,
            false, true, PointBlankActionId, 3_000L, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true,
            CastTotalMs = 3_000L
        };
        var aoeFrame = idleFrame with
        {
            Header = idleFrame.Header with { SampledAtMs = 10_100L },
            Player = idleFrame.Player with { PositionYalms = new Vector3(0f, 0f, -4.2f) },
            Entities = new[] { bossCasting }
        };
        coord.OnCombatFrame(in aoeFrame, isCombatPaused: false, isCombatStopped: false);

        Assert.True(coord.LastTakeoverActive);
        Assert.True(coord.LastEffectiveExtraClearanceYalms < 1.0f,
            $"Expected dynamic clearance convergence < 1.0f, got {coord.LastEffectiveExtraClearanceYalms:F3}");
        Assert.Equal(1.0f, config.Mechanics.Coop.ExtraSafetyClearanceYalms);

        var targetPt = coord.LatestMicroRequest.TargetPoint3D;
        var distFromBoss = MathF.Sqrt((targetPt.X * targetPt.X) + (targetPt.Z * targetPt.Z));
        Assert.True(distFromBoss >= 5.20f, $"Expected safe distance outside 5y AoE + 0.25y hard margin, got {distFromBoss:F3}y");
        Assert.True(distFromBoss <= 6.0f, $"Expected melee target within 6.0y attack ring (hitbox 3 + 3), got {distFromBoss:F3}y");
        // 武士阵风后需背面身位（Boss 面向 +Z，背面为 -Z）：落点应保持在 Boss 背面扇区。
        Assert.True(targetPt.Z < -3.0f, $"Expected Samurai rear positional escape (-Z), got ({targetPt.X:F2}, {targetPt.Z:F2})");

        // 3. 法系读条中在攻击环内遇危险时，额外安全余量收敛为 0，避免多挪 1y 打断读条。
        var casterGoal = GoalSpec.CreateRangedCircle(Vector2.Zero, 27.0f);
        ReadOnlySpan<HazardPrimitive> casterHazards = [HazardPrimitive.CreateCircle(new Vector2(0f, 13.5f), 3.0f, 10f, 13f, id: 1u)];
        var casterExtra = MechanicsCoordinator.ComputeDynamicExtraSafetyClearance(
            in casterGoal,
            new Vector2(0f, 15.0f),
            casterHazards,
            nowSec: 10f,
            hardMarginYalms: 0.25f,
            configuredExtraYalms: 1.0f,
            isTurretMode: true,
            isCasting: true,
            hasActiveStationAnchor: false,
            targetInAttackRing: true);
        Assert.Equal(0f, casterExtra);
    }

    private static CombatFrame MakeFrame(
        JobId jobId,
        JobRole role,
        Vector3 playerPos,
        float bossFacingRad,
        uint comboLastActionId = 0u,
        long gcdRemainingMs = 0L)
    {
        var boss = new EntitySnapshot(
            BossId, 1002u, CombatEntityCategory.Hostile, Vector3.Zero, 3.0f, bossFacingRad,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true
        };
        var combo = comboLastActionId > 0u ? new ComboSnapshot(comboLastActionId, 15_000L) : (ComboSnapshot?)null;
        return new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 100u, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = 100u, DutyState = DutyState.InProgress, InCombat = true, IsPvp = false },
            Player = new PlayerSnapshot(
                PlayerId, jobId, 100, playerPos, 0f, 100_000u, 100_000u, 10_000u, 10_000u,
                InCombat: true, IsDead: false)
            {
                Role = role,
                Combo = combo
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[] { boss },
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 2_150L,
                GcdRemainingMs: gcdRemainingMs,
                GcdQueueOpenMs: 500L,
                AnimationLockRemainingMs: 0L,
                EstimatedLatencyMs: 50L,
                SafetyMarginMs: 100L,
                WeaveLockBudgetMs: 600L,
                WeavesThatFit: 1,
                AllowedWeaves: 1,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: 0,
                RemainingWeaveCapacity: 1,
                CanSubmitGcd: gcdRemainingMs <= 500L,
                OgcdQueueOpen: true,
                CanSubmitOgcd: true,
                SecondHalfOpen: gcdRemainingMs <= 1_075L,
                ClosedForCycle: false)
        };
    }
}
