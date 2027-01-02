using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 统一防击退与击退预定位仲裁评估器（纯计算、零堆分配）：
/// 同口径对比 Plan A（原地保输出 + 排程防击退，仅倒计时 &lt;1.2s 且未见免疫 Buff 时回退避险）
/// 与 Plan B（走位或利用击退直接顺推到 Boss 脚下/下一安全区），输出建议模式与净收益。
/// </summary>
public static class KnockbackArbitrator
{
    private const float KnockbackFlightDurationSec = 0.45f;
    private const float GcdCostWeightYalms = 10.0f;
    private const float CastInterruptGcdEquivalent = 0.75f;
    private const float MaxPlanBLaunchCandidates = 16;

    /// <summary>评估 Plan A 与 Plan B 并输出统一防击退仲裁方案（零堆分配）。</summary>
    public static KnockbackArbitrationPlan Evaluate(
        in KnockbackArbitrationInput input,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> concurrentHazards)
    {
        var kb = input.Knockback;
        if (MathF.Abs(kb.DistanceYalms) <= 1e-3f)
        {
            return new KnockbackArbitrationPlan
            {
                Mode = KnockbackArbitrationMode.None,
                ImmunityState = KnockbackImmunityState.NotImmune,
                PlanAPositionXZ = input.PlayerPositionXZ,
                PlanBLaunchPositionXZ = input.PlayerPositionXZ,
                PlanBLandingPositionXZ = input.PlayerPositionXZ
            };
        }

        var speed = input.PlayerMoveSpeedYps > 0.1f ? input.PlayerMoveSpeedYps : 6.0f;
        var gcdSec = input.EffectiveGcdSec > 0.1f ? input.EffectiveGcdSec : 2.5f;
        var margin = input.SafetyMarginYalms > 0f ? input.SafetyMarginYalms : 0.25f;
        var fallbackSec = input.FallbackThresholdSec > 0f
            ? input.FallbackThresholdSec
            : KnockbackArbitrationInput.DefaultFallbackThresholdSec;
        var latencySec = input.LatencyBufferSec > 0f ? input.LatencyBufferSec : 0.30f;
        var cdOppCost = input.AntiKbCooldownOpportunityCostYalms >= 0f
            ? input.AntiKbCooldownOpportunityCostYalms
            : KnockbackArbitrationInput.DefaultAntiKbOpportunityCostYalms;

        var timeToImpact = MathF.Max(0f, kb.ImpactSec - input.NowSec);
        var immunityState = KnockbackPreImage.EvaluateImmunityState(
            kb.CanBePreventedByAntiKnockback,
            input.HasObservedImmunityBuff,
            input.ObservedImmunityRemainingSec,
            timeToImpact,
            latencySec);

        // 1. 评估 Plan A（留场保持输出 + 防击退抵消位移）
        EvaluatePlanA(
            in input,
            in arena,
            concurrentHazards,
            speed,
            gcdSec,
            margin,
            cdOppCost,
            immunityState == KnockbackImmunityState.ImmuneCovered,
            out var planAPos,
            out var planAMove,
            out var planALostGcds,
            out var planACost,
            out var planAFeasible);

        // 2. 评估 Plan B（主动顺推或安全预定位）
        EvaluatePlanB(
            in input,
            in arena,
            concurrentHazards,
            speed,
            gcdSec,
            margin,
            timeToImpact,
            latencySec,
            out var planBLaunch,
            out var planBLanding,
            out var planBSafety,
            out var planBPreMove,
            out var planBPostMove,
            out var planBLostGcds,
            out var planBCost,
            out var planBFeasible,
            out var planBLandsInTarget);

        var planBTotalMove = planBPreMove + planBPostMove;
        var planANetBenefit = planBFeasible && planAFeasible
            ? planBCost - planACost
            : (planAFeasible ? 100f : -100f);

        // 3. 仲裁最终建议模式
        KnockbackArbitrationMode mode;
        bool shouldRequestAntiKb;
        bool suppressPreImage;
        bool shouldFallback;

        if (immunityState == KnockbackImmunityState.ImmuneCovered)
        {
            mode = KnockbackArbitrationMode.AlreadyImmuneStay;
            shouldRequestAntiKb = false;
            suppressPreImage = true;
            shouldFallback = false;
        }
        else if (!kb.CanBePreventedByAntiKnockback)
        {
            mode = KnockbackArbitrationMode.PlanB_PrePositionMandatory;
            shouldRequestAntiKb = false;
            suppressPreImage = false;
            shouldFallback = true;
        }
        else if (timeToImpact < fallbackSec)
        {
            // 倒计时 < 1.2s 且尚未观测到覆盖结算的免疫 Buff：硬性回退至击退预定位保命（严禁赌未上身技能）。
            mode = input.IsAntiKnockbackScheduled || input.IsAntiKnockbackSkillReady
                ? KnockbackArbitrationMode.PlanA_FallbackPrePosition
                : KnockbackArbitrationMode.PlanB_PrePositionMandatory;
            shouldRequestAntiKb = false;
            suppressPreImage = false;
            shouldFallback = true;
        }
        else if (!input.IsAntiKnockbackSkillReady && !input.IsAntiKnockbackScheduled)
        {
            mode = planBLandsInTarget && planBFeasible && planBPreMove <= 2.0f
                ? KnockbackArbitrationMode.PlanB_RideKnockback
                : KnockbackArbitrationMode.PlanB_PrePositionMandatory;
            shouldRequestAntiKb = false;
            suppressPreImage = false;
            shouldFallback = mode == KnockbackArbitrationMode.PlanB_PrePositionMandatory;
        }
        else if (planBFeasible && (!planAFeasible || (planBCost < planACost && (planBLandsInTarget || planBTotalMove + 0.5f < planAMove))))
        {
            // Plan B 更优（例如击退直接顺推到 Boss 脚下或下一安全区，既省跑动又省防击退冷却）。
            mode = KnockbackArbitrationMode.PlanB_RideKnockback;
            shouldRequestAntiKb = false;
            suppressPreImage = false;
            shouldFallback = false;
        }
        else
        {
            // Plan A 胜出：排程防击退并抑制击退逆像提前拉离输出位。
            mode = KnockbackArbitrationMode.PlanA_UseAntiKnockback;
            shouldRequestAntiKb = true;
            suppressPreImage = true;
            shouldFallback = false;
        }

        // 计算所选方案相对另一方案的净节省移动距离与净保住 GCD。
        var chosePlanA = mode is KnockbackArbitrationMode.AlreadyImmuneStay or KnockbackArbitrationMode.PlanA_UseAntiKnockback;
        var netSavedMove = chosePlanA
            ? MathF.Max(0f, planBTotalMove - planAMove)
            : MathF.Max(0f, planAMove - planBTotalMove);
        var netSavedGcds = chosePlanA
            ? MathF.Max(0f, planBLostGcds - planALostGcds)
            : MathF.Max(0f, planALostGcds - planBLostGcds);

        AntiKnockbackWindow antiKbWindow = default;
        if (mode == KnockbackArbitrationMode.PlanA_UseAntiKnockback)
        {
            const long minLeadMs = 400L;
            var maxLeadMs = Math.Clamp((long)MathF.Round((6.0f - MathF.Max(latencySec, 0.30f) - 0.50f) * 1000f), 3_000L, 5_200L);
            var targetLeadMs = Math.Clamp((long)MathF.Round((fallbackSec + gcdSec) * 1000f), minLeadMs + 500L, maxLeadMs);
            antiKbWindow = new AntiKnockbackWindow(minLeadMs, maxLeadMs, targetLeadMs);
        }

        return new KnockbackArbitrationPlan
        {
            Mode = mode,
            ImmunityState = immunityState,
            TimeToImpactSec = timeToImpact,
            ShouldRequestAntiKnockback = shouldRequestAntiKb,
            SuppressKnockbackPreImage = suppressPreImage,
            ShouldFallbackToAvoidance = shouldFallback,
            PlanAFeasible = planAFeasible,
            PlanAPositionXZ = planAPos,
            PlanAMoveDistanceYalms = planAMove,
            PlanALostGcds = planALostGcds,
            PlanATotalCost = planACost,
            PlanBFeasible = planBFeasible,
            PlanBLaunchPositionXZ = planBLaunch,
            PlanBLandingPositionXZ = planBLanding,
            PlanBLandingSafety = planBSafety,
            PlanBPreMoveDistanceYalms = planBPreMove,
            PlanBPostRecoveryMoveYalms = planBPostMove,
            PlanBTotalMoveDistanceYalms = planBTotalMove,
            PlanBLostGcds = planBLostGcds,
            PlanBTotalCost = planBCost,
            PlanBLandsInTargetOrNextSafeZone = planBLandsInTarget,
            NetSavedMoveDistanceYalms = netSavedMove,
            NetSavedGcds = netSavedGcds,
            PlanANetBenefitScore = planANetBenefit,
            AntiKnockbackWindow = antiKbWindow
        };
    }

    private static void EvaluatePlanA(
        in KnockbackArbitrationInput input,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> concurrentHazards,
        float speed,
        float gcdSec,
        float margin,
        float cdOppCost,
        bool alreadyImmune,
        out Vector2 planAPos,
        out float totalMoveYalms,
        out float lostGcds,
        out float totalCost,
        out bool feasible)
    {
        var self = input.PlayerPositionXZ;
        var impactSec = MathF.Max(input.NowSec, input.Knockback.ImpactSec);
        planAPos = self;
        var preDodgeMove = 0f;
        feasible = true;

        // 若当前站位在击退结算时刻本身处于非击退并发 AoE 内，评估最小躲避偏移。
        if (!IsPointClearOfConcurrentHazards(self, impactSec, concurrentHazards, margin, out var hitIdx))
        {
            Span<Vector2> proj = stackalloc Vector2[8];
            var n = concurrentHazards[hitIdx].AtTime(impactSec).EmitEscapeProjections(self, margin + 0.2f, proj);
            var bestD = float.PositiveInfinity;
            var found = false;
            for (var i = 0; i < n; i++)
            {
                var c = arena.IsUnbounded ? proj[i] : arena.ClampInside(proj[i], applyPlayerInset: true);
                if (!arena.IsUnbounded && arena.SignedDistanceInside(c, applyPlayerInset: true) < 0f)
                    continue;
                if (!IsPointClearOfConcurrentHazards(c, impactSec, concurrentHazards, margin, out _))
                    continue;
                var d = Vector2.Distance(self, c);
                if (d < bestD)
                {
                    bestD = d;
                    planAPos = c;
                    found = true;
                }
            }
            if (found)
                preDodgeMove = bestD;
            else
                feasible = false;
        }

        // 结算后如需前往下一安全区或返回攻击环的步行距离。
        var postMove = ComputePostPositionRecoveryDistance(in input, planAPos);
        totalMoveYalms = preDodgeMove + postMove;

        lostGcds = EstimateLostGcds(in input, planAPos, preDodgeMove, postMove, isKnockedBack: false, speed, gcdSec);
        var oppCost = alreadyImmune ? 0f : cdOppCost;
        var combatCost = input.CombatValue.IsActive
            ? input.CombatValue.EvaluateCost(planAPos, self, minHazardSdf: 1.0f, stage1CostToGo: postMove)
            : totalMoveYalms;

        totalCost = totalMoveYalms + (lostGcds * GcdCostWeightYalms) + oppCost + (input.CombatValue.IsActive ? combatCost * 0.35f : 0f);
        if (!feasible)
            totalCost += 500f;
    }

    private static void EvaluatePlanB(
        in KnockbackArbitrationInput input,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> concurrentHazards,
        float speed,
        float gcdSec,
        float margin,
        float timeToImpact,
        float latencySec,
        out Vector2 bestLaunch,
        out Vector2 bestLanding,
        out KnockbackLandingSafety bestSafety,
        out float bestPreMove,
        out float bestPostMove,
        out float bestLostGcds,
        out float bestCost,
        out bool feasible,
        out bool landsInTargetOrNextSafe)
    {
        var kb = input.Knockback;
        var self = input.PlayerPositionXZ;
        var impactSec = MathF.Max(input.NowSec, kb.ImpactSec);
        var maxReachBeforeImpact = speed * MathF.Max(0f, timeToImpact - latencySec);

        Span<Vector2> candidates = stackalloc Vector2[(int)MaxPlanBLaunchCandidates];
        var candCount = 0;
        AddCandidate(candidates, ref candCount, self);
        AddCandidate(candidates, ref candCount, kb.ProjectToSafeLaunchPoint(self, in arena, margin));

        // 反向构造“顺势击退直达下一安全区/Boss 攻击环”的理想起跳点。
        if (input.HasNextSafeZoneTarget)
            EmitRideToDesiredLandingCandidates(in kb, input.NextSafeZoneCenterXZ, in arena, margin, candidates, ref candCount);

        if (input.CombatValue.IsActive && input.CombatValue.HasCombatTarget)
            EmitRideToDesiredLandingCandidates(in kb, input.CombatValue.TargetPositionXZ, in arena, margin, candidates, ref candCount);

        // 径向击退时围绕击退源补充 8 个方向的内环起跳点（避开落点侧毒池）。
        if (kb.Kind == KnockbackKind.RadialFromOrigin && kb.DistanceYalms > 0f)
        {
            var innerDist = MathF.Max(0.6f, MathF.Min(2.0f, Vector2.Distance(self, kb.OriginOrPushDirection)));
            for (var k = 0; k < 8 && candCount < candidates.Length; k++)
            {
                var ang = k * (MathF.PI * 0.25f);
                var pt = kb.OriginOrPushDirection + (MechanicsMath.DirectionFromFacing(ang) * innerDist);
                AddCandidate(candidates, ref candCount, kb.ProjectToSafeLaunchPoint(pt, in arena, margin));
            }
        }

        bestLaunch = kb.ProjectToSafeLaunchPoint(self, in arena, margin);
        bestLanding = kb.ComputeLandingPoint(bestLaunch);
        bestSafety = KnockbackPreImage.EvaluateLandingSafety(in kb, bestLaunch, in arena, concurrentHazards, input.NowSec, out bestLanding, out _, margin);
        bestPreMove = Vector2.Distance(self, bestLaunch);
        bestPostMove = ComputePostPositionRecoveryDistance(in input, bestLanding);
        bestLostGcds = EstimateLostGcds(in input, bestLanding, bestPreMove, bestPostMove, isKnockedBack: true, speed, gcdSec);
        bestCost = float.PositiveInfinity;
        feasible = false;
        landsInTargetOrNextSafe = false;

        for (var i = 0; i < candCount; i++)
        {
            var launch = arena.IsUnbounded ? candidates[i] : arena.ClampInside(candidates[i], applyPlayerInset: true);
            if (!arena.IsUnbounded && arena.SignedDistanceInside(launch, applyPlayerInset: true) < 0f)
                continue;
            if (!IsPointClearOfConcurrentHazards(launch, impactSec, concurrentHazards, margin, out _))
                continue;

            var safety = KnockbackPreImage.EvaluateLandingSafety(in kb, launch, in arena, concurrentHazards, input.NowSec, out var landing, out _, margin);
            if (safety != KnockbackLandingSafety.Safe)
                continue;

            var preMove = Vector2.Distance(self, launch);
            // 若在剩余时间内无法步行抵达该起跳点，则跳过（保留可达候选）。
            var reachable = preMove <= maxReachBeforeImpact + 0.25f;
            var postMove = ComputePostPositionRecoveryDistance(in input, landing);
            var totalMove = preMove + postMove;
            var lostGcds = EstimateLostGcds(in input, landing, preMove, postMove, isKnockedBack: true, speed, gcdSec);
            var inGoal = IsLandingDirectlyBeneficial(in input, landing);

            var cost = totalMove + (lostGcds * GcdCostWeightYalms);
            if (!reachable)
                cost += 60f + ((preMove - maxReachBeforeImpact) * 10f);
            if (inGoal)
                cost -= 1.0f;

            if (cost < bestCost)
            {
                bestCost = cost;
                bestLaunch = launch;
                bestLanding = landing;
                bestSafety = safety;
                bestPreMove = preMove;
                bestPostMove = postMove;
                bestLostGcds = lostGcds;
                feasible = reachable;
                landsInTargetOrNextSafe = inGoal;
            }
        }

        if (!float.IsFinite(bestCost))
        {
            bestCost = bestPreMove + bestPostMove + (bestLostGcds * GcdCostWeightYalms) + 500f;
            feasible = false;
        }
    }

    private static void EmitRideToDesiredLandingCandidates(
        in KnockbackPreImage kb,
        Vector2 desiredLanding,
        in ArenaBounds arena,
        float margin,
        Span<Vector2> dest,
        ref int count)
    {
        if (kb.Kind == KnockbackKind.Directional)
        {
            var launch = desiredLanding - (kb.OriginOrPushDirection * kb.DistanceYalms);
            AddCandidate(dest, ref count, arena.IsUnbounded ? launch : arena.ClampInside(launch, applyPlayerInset: true));
            return;
        }

        if (kb.Kind == KnockbackKind.SplitLeftRight)
        {
            var dirPlus = MechanicsMath.DirectionFromFacing(kb.ReferenceFacingRad + (MathF.PI * 0.5f));
            AddCandidate(dest, ref count, desiredLanding - (dirPlus * kb.DistanceYalms));
            AddCandidate(dest, ref count, desiredLanding + (dirPlus * kb.DistanceYalms));
            return;
        }

        // 径向击退：从源点朝期望落点方向反推起跳距离。
        var delta = desiredLanding - kb.OriginOrPushDirection;
        var dist = delta.Length();
        if (dist <= 1e-4f)
            return;
        var unit = delta / dist;
        if (kb.DistanceYalms > 0f && dist > kb.DistanceYalms + 0.35f)
        {
            var launch = kb.OriginOrPushDirection + (unit * (dist - kb.DistanceYalms));
            AddCandidate(dest, ref count, kb.ProjectToSafeLaunchPoint(launch, in arena, margin));
        }
        else if (kb.DistanceYalms > 0f)
        {
            // 贴近源点沿期望落点方向起跳，使落点尽可能接近目标方向。
            var launch = kb.OriginOrPushDirection + (unit * 0.5f);
            AddCandidate(dest, ref count, kb.ProjectToSafeLaunchPoint(launch, in arena, margin));
        }
    }

    private static float ComputePostPositionRecoveryDistance(in KnockbackArbitrationInput input, Vector2 postImpactPos)
    {
        var recovery = 0f;
        if (input.HasNextSafeZoneTarget)
        {
            var distSafe = Vector2.Distance(postImpactPos, input.NextSafeZoneCenterXZ);
            recovery = MathF.Max(0f, distSafe - MathF.Max(0f, input.NextSafeZoneRadiusYalms));
        }

        if (input.CombatValue.IsActive && input.CombatValue.HasCombatTarget)
        {
            var distTarget = Vector2.Distance(postImpactPos, input.CombatValue.TargetPositionXZ);
            var outOfRange = MathF.Max(0f, distTarget - input.CombatValue.EffectiveMaxAttackRangeYalms);
            recovery = MathF.Max(recovery, outOfRange);
        }

        return recovery;
    }

    private static bool IsLandingDirectlyBeneficial(in KnockbackArbitrationInput input, Vector2 landing)
    {
        var self = input.PlayerPositionXZ;
        var safeRadius = MathF.Max(0.5f, input.NextSafeZoneRadiusYalms) + 0.25f;
        var inNextSafe = input.HasNextSafeZoneTarget
            && Vector2.Distance(landing, input.NextSafeZoneCenterXZ) <= safeRadius;
        var alreadyInNextSafe = input.HasNextSafeZoneTarget
            && Vector2.Distance(self, input.NextSafeZoneCenterXZ) <= safeRadius;
        var hasTarget = input.CombatValue.IsActive && input.CombatValue.HasCombatTarget;
        var inAttack = hasTarget && input.CombatValue.IsWithinAttackRange(landing);
        var alreadyInAttack = hasTarget && input.CombatValue.IsWithinAttackRange(self);

        if (input.HasNextSafeZoneTarget && hasTarget)
            return inNextSafe && inAttack && (!alreadyInNextSafe || !alreadyInAttack);
        if (input.HasNextSafeZoneTarget)
            return inNextSafe && !alreadyInNextSafe;
        if (hasTarget)
            return inAttack && !alreadyInAttack;
        return false;
    }

    private static float EstimateLostGcds(
        in KnockbackArbitrationInput input,
        Vector2 postImpactPos,
        float preMoveYalms,
        float postRecoveryYalms,
        bool isKnockedBack,
        float speed,
        float gcdSec)
    {
        var lost = 0f;

        // 1. 读条职业：被击退必然中断当前读条；或移动超出滑步距离也会中断读条。
        if (input.IsCasting)
        {
            var slideReach = input.CombatValue.IsActive ? input.CombatValue.SlidecastReachYalms : 0f;
            if (isKnockedBack || (preMoveYalms > MathF.Max(0.15f, slideReach)))
                lost += CastInterruptGcdEquivalent;
        }
        else if (isKnockedBack
            && input.CombatValue.IsActive
            && input.CombatValue.RangeProfile == CombatRangeProfile.Caster)
        {
            // 插入帧被强制击退飞行会推迟/打断后续读条，避免 isCasting 在真/假间抖动导致计划翻转。
            lost += KnockbackFlightDurationSec / gcdSec;
        }

        // 2. 近战职业：脱出攻击环期间（含击退飞行与跑回）的停手时间折算 GCD 损失。
        if (input.CombatValue.IsActive && input.CombatValue.HasCombatTarget && input.CombatValue.IsMelee)
        {
            var outSec = 0f;
            if (postRecoveryYalms > 0.1f)
            {
                outSec += postRecoveryYalms / speed;
                if (isKnockedBack)
                    outSec += KnockbackFlightDurationSec;
            }
            if (preMoveYalms > 0.1f && !input.CombatValue.IsWithinAttackRange(input.PlayerPositionXZ))
                outSec += preMoveYalms / speed;
            lost += outSec / gcdSec;
        }
        else if (input.CombatValue.IsActive && input.CombatValue.HasCombatTarget && !input.CombatValue.IsWithinAttackRange(postImpactPos))
        {
            lost += (postRecoveryYalms / speed) / gcdSec;
        }
        else if (isKnockedBack && input.CombatValue.DidLeavePrimarySelfAnchor(input.PlayerPositionXZ, postImpactPos))
        {
            // 被击退出自身驻留锚点带来额外输出损失估算。
            lost += 0.35f;
        }

        return lost;
    }

    private static bool IsPointClearOfConcurrentHazards(
        Vector2 point,
        float impactSec,
        ReadOnlySpan<HazardPrimitive> hazards,
        float margin,
        out int firstHitIndex)
    {
        firstHitIndex = -1;
        var winStart = MathF.Max(0f, impactSec - 0.10f);
        var winEnd = impactSec + 0.60f;
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                continue;
            if (h.EndSec <= winStart || h.StartSec > winEnd)
                continue;
            var hs = MathF.Max(winStart, h.StartSec);
            var he = MathF.Min(winEnd, h.EndSec);
            if (!HazardSweep.IsPointSafeAcross(in h, point, hs, he, margin, margin))
            {
                firstHitIndex = i;
                return false;
            }
        }
        return true;
    }

    private static void AddCandidate(Span<Vector2> dest, ref int count, Vector2 pt)
    {
        if (count >= dest.Length || !float.IsFinite(pt.X) || !float.IsFinite(pt.Y))
            return;
        for (var i = 0; i < count; i++)
        {
            if (Vector2.DistanceSquared(dest[i], pt) <= 0.04f)
                return;
        }
        dest[count++] = pt;
    }
}
