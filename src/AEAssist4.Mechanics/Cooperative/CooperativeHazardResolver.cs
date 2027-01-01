using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>队友引导动态危险三态协同状态机状态。</summary>
public enum CooperativeHazardState : byte
{
    /// <summary>信任站桩。</summary>
    TrustOwner = 0,
    /// <summary>预备滑步。</summary>
    AlertPrepare = 1,
    /// <summary>硬兜底撤离（0.4s 迟滞锁）。</summary>
    FallbackEvade = 2
}

/// <summary>SRD 协同评估参数（精简替代废弃的 PartyModeProfile）。</summary>
public readonly struct SrdResolverOptions
{
    /// <summary>多队友并发动态危险立即升格的默认前置窗（秒）。</summary>
    public const float DefaultMultiAllyImmediateLeadSec = 5.0f;

    /// <summary>默认高难/标准 SRD 参数。</summary>
    public static SrdResolverOptions Default => new()
    {
        Enabled = true,
        AlertLeadSec = 1.0f,
        SnapshotCushionSec = 0.45f,
        HysteresisSec = 0.4f,
        ReverseApproachExtraMarginSec = 0.3f,
        MinEffectiveEscapeSpeedYalmsPerSec = 1.5f,
        MultiAllyImmediateLeadSec = DefaultMultiAllyImmediateLeadSec
    };

    /// <summary>是否启用队友引导动态危险 SRD 评估。</summary>
    public bool Enabled { get; init; }
    /// <summary>预备滑步提前窗（秒）。</summary>
    public float AlertLeadSec { get; init; }
    /// <summary>快照与网络延迟缓冲（秒）。</summary>
    public float SnapshotCushionSec { get; init; }
    /// <summary>FallbackEvade 迟滞锁时长（秒）。</summary>
    public float HysteresisSec { get; init; }
    /// <summary>队友反向逼近额外提前余量（秒）。</summary>
    public float ReverseApproachExtraMarginSec { get; init; }
    /// <summary>最小有效逃生速率下限（yalms/s）。</summary>
    public float MinEffectiveEscapeSpeedYalmsPerSec { get; init; }
    /// <summary>多队友并发动态危险立即升格前置窗（秒）；为 0 时回落至 <see cref="DefaultMultiAllyImmediateLeadSec"/>，负数表示禁用多队友提前升格。</summary>
    public float MultiAllyImmediateLeadSec { get; init; }
}

/// <summary>单条队友引导危险的协同状态元信息。</summary>
public readonly struct CooperativeHazardVisual
{
    /// <summary>原语唯一标识。</summary>
    public uint HazardId { get; init; }
    /// <summary>引导者实体 ID。</summary>
    public ulong OwnerEntityId { get; init; }
    /// <summary>当前三态协同状态。</summary>
    public CooperativeHazardState State { get; init; }
    /// <summary>距 SRD 最后安全撤离截止时间的剩余秒数。</summary>
    public float TimeUntilSrdSec { get; init; }
    /// <summary>当前逃生所需秒数。</summary>
    public float EscapeTimeSec { get; init; }
    /// <summary>队友清理速率。</summary>
    public float ClearingRateYalmsPerSec { get; init; }
    /// <summary>外推至结算时是否预计自然安全。</summary>
    public bool PredictedClear { get; init; }
    /// <summary>是否物理上不可靠步行逃脱。</summary>
    public bool UnavoidableByWalking { get; init; }
    /// <summary>解析最短逃生单位方向。</summary>
    public Vector2 SuggestedEscapeDir { get; init; }
}

/// <summary>协同前置评估单帧汇总输出。</summary>
public readonly struct CooperativeResolveOutput
{
    /// <summary>输出有效危险原语数。</summary>
    public int ResolvedHazardCount { get; init; }
    /// <summary>输出视觉条目数。</summary>
    public int VisualCount { get; init; }
    /// <summary>推荐滑步方向。</summary>
    public Vector2 PreferredSlidecastDir { get; init; }
    /// <summary>是否存在预备滑步态危险。</summary>
    public bool AnyAlertPrepare { get; init; }
    /// <summary>是否存在硬兜底撤离态危险。</summary>
    public bool AnyFallbackEvade { get; init; }
    /// <summary>是否存在不可步行逃脱危险。</summary>
    public bool AnyUnavoidableByWalking { get; init; }
    /// <summary>最早 SRD 剩余秒数。</summary>
    public float EarliestSrdRemainingSec { get; init; }
}

/// <summary>高难队友协同前置解析器（SRD 三态状态机 + 反向逼近修正 + 0.4s 迟滞锁）。</summary>
public sealed class CooperativeHazardResolver
{
    private const int MaxTrackedHazards = 32;
    private const float AllyBeamClearanceBufferYalms = 0.25f;
    private const float AllyConeClearanceBufferRad = 0.04f;
    private const float MaxProtectionConeHalfAngleRad = MathF.PI * 0.42f;
    private const uint SelfAimProtectionIdBase = 0x5341_0000u;
    private readonly HazardTrackSlot[] _trackSlots = new HazardTrackSlot[MaxTrackedHazards];

    /// <summary>重置全部跨帧迟滞追踪槽位。</summary>
    public void Reset() => Array.Clear(_trackSlots);

    /// <summary>将原始危险原语列表经 SRD 三态状态机转译为供给求解器的确定性原语集合。</summary>
    public CooperativeResolveOutput Resolve(
        ReadOnlySpan<HazardPrimitive> rawHazards,
        AllyKinematicsTracker kinematicsTracker,
        in SrdResolverOptions options,
        Vector2 selfPos,
        float selfSpeedYalmsPerSec,
        float nowSec,
        float safetyMarginYalms,
        Span<HazardPrimitive> outResolvedHazards,
        Span<CooperativeHazardVisual> outVisuals,
        ulong selfEntityId = 0UL)
    {
        var selfSpeed = selfSpeedYalmsPerSec > 0.1f ? selfSpeedYalmsPerSec : 6.0f;
        var resolvedCount = 0; var visualCount = 0;
        bool anyAlert = false, anyFallback = false, anyUnavoidable = false;
        var earliestSrd = float.PositiveInfinity;
        var bestAlertDir = Vector2.Zero;
        var bestAlertUrgency = float.PositiveInfinity;
        Span<int> deferredDynamicIndices = stackalloc int[64];
        var deferredDynamicCount = 0;

        // 统计本帧已进入多队友前置窗且并发持有动态危险的不同非零归属实体数：
        // 仅距激活/快照 <= multiAllyLeadSec 的多队友并发点名（分散/八方等）立即暴露给求解器协同避让，
        // 避免提前 8~12s 发射的远期预机制诱饵过早铺满场地并触发 ImminentHazardReflexFallback 抖动。
        var multiAllyLeadSec = ResolveEffectiveMultiAllyLeadSec(options.MultiAllyImmediateLeadSec);
        var siblingExposeLeadSec = MathF.Max(
            multiAllyLeadSec,
            MathF.Max(0f, options.AlertLeadSec) + MathF.Max(0f, options.SnapshotCushionSec) + 1.0f);
        Span<ulong> distinctOwners = stackalloc ulong[16];
        var distinctOwnerCount = 0;
        if (options.Enabled && multiAllyLeadSec > 0f)
        {
            for (var i = 0; i < rawHazards.Length; i++)
            {
                ref readonly var h = ref rawHazards[i];
                if (h.EndSec <= nowSec || h.DangerWeight <= 0f || h.Certainty != HazardCertainty.AllyOwnedDynamic || h.OwnerEntityId == 0UL)
                    continue;
                if (selfEntityId != 0UL && h.OwnerEntityId == selfEntityId)
                    continue;
                var activationSec = ComputeActivationSec(in h, nowSec);
                if ((activationSec - nowSec) > multiAllyLeadSec)
                    continue;
                var seen = false;
                for (var k = 0; k < distinctOwnerCount; k++)
                {
                    if (distinctOwners[k] == h.OwnerEntityId)
                    {
                        seen = true;
                        break;
                    }
                }
                if (!seen && distinctOwnerCount < distinctOwners.Length)
                    distinctOwners[distinctOwnerCount++] = h.OwnerEntityId;
            }
        }
        var multiAllySimultaneous = distinctOwnerCount >= 2;
        var hasTrackedAllies = kinematicsTracker.TrackedCount > 0;
        Span<AllyKinematics> trackedAllies = stackalloc AllyKinematics[AllyKinematicsTracker.MaxTrackedAllies];
        var trackedAllyCount = hasTrackedAllies ? kinematicsTracker.CopyActiveKinematics(trackedAllies) : 0;

        for (var i = 0; i < MaxTrackedHazards; i++)
            if (_trackSlots[i].Active && (nowSec - _trackSlots[i].LastSeenSec) > 5.0f) _trackSlots[i].Active = false;

        for (var i = 0; i < rawHazards.Length; i++)
        {
            ref readonly var h = ref rawHazards[i];
            if (h.EndSec <= nowSec || h.DangerWeight <= 0f) continue;

            // 自身携带的动态圆无法通过远离自身躲避；但从非玩家原点朝自身发射的定向直线/扇形，
            // 会因距离-角度不对称反扫近处队友，按闭式几何反投影为以原点为顶点的队友保护扇形。
            var isSelfOwned = h.Certainty == HazardCertainty.SelfOwnedDynamic
                || (h.Certainty == HazardCertainty.AllyOwnedDynamic && selfEntityId != 0UL && h.OwnerEntityId == selfEntityId);
            if (isSelfOwned)
            {
                if (options.Enabled
                    && trackedAllyCount > 0
                    && !h.IsInvertedSafeZone
                    && h.Kind is HazardKind.Rect or HazardKind.Cone
                    && h.Param1 > 0.5f
                    && h.Param2 > 0.05f
                    && Vector2.DistanceSquared(h.Origin, selfPos) > 0.25f
                    && multiAllyLeadSec > 0f
                    && (ComputeActivationSec(in h, nowSec) - nowSec) <= multiAllyLeadSec)
                {
                    var effectiveSelfId = selfEntityId != 0UL ? selfEntityId : h.OwnerEntityId;
                    EmitSelfAimedAllyProtectionCones(in h, trackedAllies[..trackedAllyCount], effectiveSelfId, outResolvedHazards, ref resolvedCount);
                }
                continue;
            }

            if (h.Certainty != HazardCertainty.AllyOwnedDynamic || !options.Enabled)
            {
                if (resolvedCount < outResolvedHazards.Length) outResolvedHazards[resolvedCount++] = h;
                continue;
            }

            ref var slot = ref _trackSlots[FindOrCreateTrackSlot(h.OwnerEntityId, h.Id, h.Kind, nowSec)];
            slot.LastSeenSec = nowSec;

            var activationSec = ComputeActivationSec(in h, nowSec);
            var remainingSec = activationSec - nowSec;
            var isCovered = h.SignedDistance(selfPos) < safetyMarginYalms;
            var exitDelta = isCovered ? h.ProjectOutside(selfPos, safetyMarginYalms) - selfPos : Vector2.Zero;
            var exitDist = isCovered ? exitDelta.Length() : 0f;
            var escapeDir = exitDist > 1e-4f ? exitDelta / exitDist : Vector2.Zero;

            var hasKin = kinematicsTracker.TryGetKinematics(h.OwnerEntityId, out var ownerKin);
            var ownerIncap = hasKin && ownerKin.IsIncapacitated;
            var ownerIsTank = hasKin && ownerKin.Role == JobRole.Tank;
            // 坦克圆形死刑（如 5y 顺劈死刑）立即升级为确定性障碍；
            // 坦克引导的大范围定向扇形/矩形/扇环（如青之冲击 100° 大三角）在远期交由 SRD 与队友运动学解析，避免开局误判方向折返，
            // 进入撤离前置窗后无论玩家位于内外均升级为确定性障碍，防止其他位置走位时踩进致死扇形。
            var ownerIsTankCircle = ownerIsTank && h.Kind == HazardKind.Circle;
            var tankDirectionalLeadSec = MathF.Max(0f, options.AlertLeadSec) + MathF.Max(0f, options.SnapshotCushionSec) + 1.0f;
            var ownerIsTankDirectionalActive = ownerIsTank && !ownerIsTankCircle && remainingSec <= tankDirectionalLeadSec;
            var ownerMissingOrNonAlly = h.OwnerEntityId == 0UL || (hasTrackedAllies && !hasKin);
            var multiAllyImmediate = multiAllySimultaneous && remainingSec <= multiAllyLeadSec;
            var immediateDeterministic = ownerIsTankCircle || ownerIsTankDirectionalActive || multiAllyImmediate || ownerMissingOrNonAlly;
            var clearingRate = hasKin ? kinematicsTracker.ComputeClearingRate(in h, h.OwnerEntityId, selfPos) : 0f;
            var predictedClear = hasKin && kinematicsTracker.PredictWillClear(in h, h.OwnerEntityId, selfPos, MathF.Max(0f, remainingSec), safetyMarginYalms);

            var effectiveClearingRate = predictedClear ? MathF.Max(0f, clearingRate) : clearingRate;
            var vEff = MathF.Max(options.MinEffectiveEscapeSpeedYalmsPerSec > 0.1f ? options.MinEffectiveEscapeSpeedYalmsPerSec : 1.5f,
                selfSpeed + MathF.Min(0f, effectiveClearingRate));
            var tEscape = isCovered ? (exitDist / vEff) + options.SnapshotCushionSec : options.SnapshotCushionSec;
            var tSrd = activationSec - tEscape;
            var timeUntilSrd = tSrd - nowSec;

            var sprintSpeed = MathF.Max(selfSpeed, 7.8f);
            var canReachWithSprint = !isCovered || (exitDist / sprintSpeed) <= remainingSec + 0.05f;
            if (slot.IsNewlyObserved)
            {
                slot.IsNewlyObserved = false;
                if (isCovered && !canReachWithSprint && ((exitDist / selfSpeed) + options.SnapshotCushionSec) > remainingSec + 0.05f)
                    slot.UnavoidableFromStart = true;
            }
            else if (slot.UnavoidableFromStart && canReachWithSprint)
            {
                // 若玩家开启疾跑或队友让位后重新变得可达，解除不可规避锁定（MECH-019）。
                slot.UnavoidableFromStart = false;
            }

            var inHysteresis = nowSec < slot.FallbackLockUntilSec;
            var impossible = isCovered && !inHysteresis && slot.LastState != CooperativeHazardState.FallbackEvade &&
                             !canReachWithSprint;
            var unavoidable = !immediateDeterministic && isCovered && (slot.UnavoidableFromStart || impossible);
            var reverseApproaching = !predictedClear && clearingRate < -0.5f;

            CooperativeHazardState nextState;
            var emitHard = false;
            if (immediateDeterministic)
            {
                // 坦克控 Boss 不主动让位、多队友并发点名（分散/八方）需主动避让、归属缺失/非队友无法信赖其移走，
                // 以上动态危险均立即对求解器可见以便提前自然远离。
                emitHard = true;
                nextState = isCovered ? CooperativeHazardState.FallbackEvade : CooperativeHazardState.TrustOwner;
            }
            else if (unavoidable)
            {
                // 纯步行无法逃出时仍保留进入求解器确定性障碍集合，确保离散位移边（MobilityEdgePlanner）与冲刺逻辑能感知并尝试救援。
                nextState = CooperativeHazardState.AlertPrepare;
                anyUnavoidable = true;
                emitHard = true;
            }
            else if (inHysteresis)
            {
                nextState = CooperativeHazardState.FallbackEvade;
                emitHard = true;
            }
            else if (!isCovered)
            {
                if (reverseApproaching && !predictedClear && remainingSec < (options.SnapshotCushionSec + options.ReverseApproachExtraMarginSec + 0.35f))
                {
                    nextState = CooperativeHazardState.FallbackEvade;
                    slot.FallbackLockUntilSec = nowSec + options.HysteresisSec;
                    emitHard = true;
                }
                else nextState = CooperativeHazardState.TrustOwner;
            }
            else if (ownerIncap || nowSec >= tSrd || (reverseApproaching && remainingSec < (tEscape + options.ReverseApproachExtraMarginSec)))
            {
                nextState = CooperativeHazardState.FallbackEvade;
                slot.FallbackLockUntilSec = nowSec + options.HysteresisSec;
                emitHard = true;
            }
            else if (nowSec >= (tSrd - options.AlertLeadSec) && !predictedClear)
                nextState = CooperativeHazardState.AlertPrepare;
            else
                nextState = CooperativeHazardState.TrustOwner;

            slot.LastState = nextState;
            if (emitHard && resolvedCount < outResolvedHazards.Length)
                outResolvedHazards[resolvedCount++] = h.WithCertainty(HazardCertainty.DeterministicStatic) with { SuppressSpatialPreemptionJitter = true };
            else if (!emitHard && !unavoidable && remainingSec <= siblingExposeLeadSec && deferredDynamicCount < deferredDynamicIndices.Length)
                deferredDynamicIndices[deferredDynamicCount++] = i;

            if (nextState == CooperativeHazardState.FallbackEvade) anyFallback = true;
            else if (nextState == CooperativeHazardState.AlertPrepare && !unavoidable)
            {
                anyAlert = true;
                if (timeUntilSrd < bestAlertUrgency && escapeDir.LengthSquared() > 1e-4f)
                {
                    bestAlertUrgency = timeUntilSrd;
                    bestAlertDir = escapeDir;
                }
            }

            if (isCovered && timeUntilSrd < earliestSrd) earliestSrd = timeUntilSrd;
            if (visualCount < outVisuals.Length)
            {
                outVisuals[visualCount++] = new CooperativeHazardVisual
                {
                    HazardId = h.Id, OwnerEntityId = h.OwnerEntityId, State = nextState,
                    TimeUntilSrdSec = timeUntilSrd, EscapeTimeSec = tEscape,
                    ClearingRateYalmsPerSec = clearingRate, PredictedClear = predictedClear,
                    UnavoidableByWalking = unavoidable, SuggestedEscapeDir = escapeDir
                };
            }
        }

        // 一旦进入任意队友动态危险硬撤离，必须将同帧其余队友动态圈一并暴露给求解器，防止躲开队友 A 时直接撞进队友 B 的分散/点名圈。
        if (anyFallback && deferredDynamicCount > 0)
        {
            for (var d = 0; d < deferredDynamicCount && resolvedCount < outResolvedHazards.Length; d++)
            {
                ref readonly var sibling = ref rawHazards[deferredDynamicIndices[d]];
                outResolvedHazards[resolvedCount++] = sibling.WithCertainty(HazardCertainty.DeterministicStatic) with { SuppressSpatialPreemptionJitter = true };
            }
        }

        return new CooperativeResolveOutput
        {
            ResolvedHazardCount = resolvedCount, VisualCount = visualCount, PreferredSlidecastDir = bestAlertDir,
            AnyAlertPrepare = anyAlert, AnyFallbackEvade = anyFallback, AnyUnavoidableByWalking = anyUnavoidable,
            EarliestSrdRemainingSec = earliestSrd
        };
    }

    // 容忍世界时钟与协调器时钟换算（* 0.001f vs / 1000f）引入的浮点舍入微幅越界（如 +1 ULP），
    // 避免 StartSec == nowSec 被误判为未来起效时刻而在剩余时间 > MultiAllyImmediateLeadSec 时单帧误升格。
    private const float ActiveStartEpsilonSec = 0.01f;

    private static float ComputeActivationSec(in HazardPrimitive hazard, float nowSec) =>
        hazard.StartSec > nowSec + ActiveStartEpsilonSec ? hazard.StartSec : hazard.EndSec;

    private static float ResolveEffectiveMultiAllyLeadSec(float configuredLeadSec) =>
        float.IsNaN(configuredLeadSec) || configuredLeadSec == 0f
            ? SrdResolverOptions.DefaultMultiAllyImmediateLeadSec
            : configuredLeadSec;

    private static void EmitSelfAimedAllyProtectionCones(
        in HazardPrimitive selfHazard,
        ReadOnlySpan<AllyKinematics> trackedAllies,
        ulong effectiveSelfId,
        Span<HazardPrimitive> outResolvedHazards,
        ref int resolvedCount)
    {
        var range = selfHazard.Param1;
        for (var a = 0; a < trackedAllies.Length && resolvedCount < outResolvedHazards.Length; a++)
        {
            ref readonly var ally = ref trackedAllies[a];
            if (ally.EntityId == 0UL || ally.EntityId == effectiveSelfId)
                continue;
            if ((ally.StatusFlags & AllyStatusFlags.Dead) != 0)
                continue;

            var delta = ally.Position - selfHazard.Origin;
            var distSq = delta.LengthSquared();
            if (distSq <= 0.0625f || distSq > range * range)
                continue;

            var dist = MathF.Sqrt(distSq);
            float halfAngleRad;
            if (selfHazard.Kind == HazardKind.Rect)
            {
                var effectiveHalfWidth = selfHazard.Param2 + AllyBeamClearanceBufferYalms;
                halfAngleRad = effectiveHalfWidth >= dist
                    ? MaxProtectionConeHalfAngleRad
                    : MathF.Min(MaxProtectionConeHalfAngleRad, MathF.Asin(effectiveHalfWidth / dist));
            }
            else
            {
                halfAngleRad = MathF.Min(MaxProtectionConeHalfAngleRad, selfHazard.Param2 + AllyConeClearanceBufferRad);
            }

            if (halfAngleRad <= 1e-3f)
                continue;

            var facing = MathF.Atan2(delta.X, delta.Y);
            outResolvedHazards[resolvedCount++] = HazardPrimitive.CreateCone(
                selfHazard.Origin,
                facing,
                range,
                halfAngleRad,
                selfHazard.StartSec,
                selfHazard.EndSec,
                HazardCertainty.DeterministicStatic,
                ownerEntityId: ally.EntityId,
                id: unchecked(SelfAimProtectionIdBase ^ (selfHazard.Id * 17u) ^ (uint)(a + 1)),
                dangerWeight: selfHazard.DangerWeight) with
            {
                SuppressSpatialPreemptionJitter = true
            };
        }
    }

    private int FindOrCreateTrackSlot(ulong ownerEntityId, uint hazardId, HazardKind kind, float nowSec)
    {
        var freeIdx = -1;
        var oldestIdx = -1;
        var oldestSeen = float.PositiveInfinity;
        for (var i = 0; i < MaxTrackedHazards; i++)
        {
            if (_trackSlots[i].Active)
            {
                if (_trackSlots[i].OwnerEntityId == ownerEntityId
                    && _trackSlots[i].HazardId == hazardId
                    && _trackSlots[i].Kind == kind)
                {
                    return i;
                }
                // 优先淘汰非本帧活跃的最旧槽位，避免同帧超过 32 个时互相挤出震荡（MECH-019）。
                if (_trackSlots[i].LastSeenSec < nowSec && _trackSlots[i].LastSeenSec < oldestSeen)
                {
                    oldestSeen = _trackSlots[i].LastSeenSec;
                    oldestIdx = i;
                }
            }
            else if (freeIdx < 0)
            {
                freeIdx = i;
            }
        }
        var chosen = freeIdx >= 0 ? freeIdx : (oldestIdx >= 0 ? oldestIdx : 0);
        _trackSlots[chosen] = new HazardTrackSlot
        {
            Active = true, OwnerEntityId = ownerEntityId, HazardId = hazardId, Kind = kind, LastSeenSec = nowSec,
            FallbackLockUntilSec = float.NegativeInfinity, IsNewlyObserved = true, LastState = CooperativeHazardState.TrustOwner
        };
        return chosen;
    }

    private struct HazardTrackSlot
    {
        public bool Active;
        public ulong OwnerEntityId;
        public uint HazardId;
        public HazardKind Kind;
        public float LastSeenSec;
        public float FallbackLockUntilSec;
        public bool IsNewlyObserved;
        public bool UnavoidableFromStart;
        public CooperativeHazardState LastState;
    }
}
