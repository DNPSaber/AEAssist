using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>预分配后台战术求解输入槽（支持计算边沿抢占指纹）。</summary>
public sealed class TacticalInputSlot
{
    /// <summary>最大队友数。</summary>
    public const int MaxAllies = 8;
    /// <summary>最大危险原语数。</summary>
    public const int MaxHazards = 64;
    /// <summary>最大未来前瞻危险原语数。</summary>
    public const int MaxFutureHazards = 32;
    /// <summary>最大后续阶段槽位锚点数。</summary>
    public const int MaxNextStageSlots = 4;
    /// <summary>最大禁止弧数。</summary>
    public const int MaxForbiddenArcs = 8;
    /// <summary>最大随机分支安全区数。</summary>
    public const int MaxBranches = 8;
    /// <summary>最大离散平台岛屿数。</summary>
    public const int MaxPlatformIslands = 12;
    /// <summary>最大并发非平面交互物数。</summary>
    public const int MaxAffordances = 16;

    /// <summary>战斗/阶段纪元号。</summary>
    public ulong Epoch;
    /// <summary>提交代际号。</summary>
    public long Generation;
    /// <summary>取消代际号。</summary>
    public long CancelGeneration;
    /// <summary>采样时间戳（毫秒）。</summary>
    public long InputSampledAtMs;
    /// <summary>逻辑时间（秒）。</summary>
    public float NowSec;
    /// <summary>触发优先级。</summary>
    public ComputeTriggerPriority TriggerPriority;
    /// <summary>前向预测起算时刻。</summary>
    public float SolveOriginTimeSec;
    /// <summary>前向预测起点坐标。</summary>
    public Vector2 ExtrapolatedSelfXZ;
    /// <summary>是否显式设置了起算点。</summary>
    public bool HasExplicitSolveOrigin;
    /// <summary>估算求解耗时（秒）。</summary>
    public float EstimatedSolveLatencySec;
    /// <summary>自身位置。</summary>
    public Vector2 SelfPositionXZ;
    /// <summary>自身速度。</summary>
    public Vector2 SelfVelocityXZ;
    /// <summary>自身朝向。</summary>
    public float SelfFacingRad;
    /// <summary>自身移速。</summary>
    public float MoveSpeedYalmsPerSec = 6.0f;
    /// <summary>是否正在读条。</summary>
    public bool IsCasting;
    /// <summary>剩余读条秒数。</summary>
    public float RemainingCastSec;
    /// <summary>是否滑步窗口。</summary>
    public bool SlidecastWindowActive;
    /// <summary>是否已观测到防击退免疫。</summary>
    public bool HasObservedAntiKnockbackImmunity;
    /// <summary>防击退免疫剩余秒数。</summary>
    public float AntiKnockbackImmunityRemainingSec;
    /// <summary>当前有效 GCD 时长（秒）。</summary>
    public float EffectiveGcdSec = 2.5f;
    /// <summary>多槽并存空间价值区集合（统一表达自身驻留锚点、友方增益阵与软预站位引力）。</summary>
    public SpatialValueZoneSet ValueZones;
    /// <summary>当前读条总时长（秒，0 表示未知或瞬发）。</summary>
    public float CurrentCastTotalSec;
    /// <summary>下一步计划动作的读条时长（秒，null 表示未知，0 表示瞬发）。</summary>
    public float? NextCastDurationSec;
    /// <summary>下一步计划读条是否确认可滑步。</summary>
    public bool NextCastSlidecastEligible;
    /// <summary>下一发硬读条前的刹停冲刷余量（秒，0 表示采用默认 0.06s）。</summary>
    public float StopFlushMarginSec;
    /// <summary>当前目标规约。</summary>
    public GoalSpec Goal;
    /// <summary>分层硬约束多槽缓冲（非空时优先于单 <see cref="Goal"/> 生效，支持多硬约束求交集与优先级裁决）。</summary>
    public HardConstraintBuffer HardConstraints;
    /// <summary>全职业连续战斗输出价值场（<see cref="CombatValueField.IsActive"/> 为 true 时启用）。</summary>
    public CombatValueField CombatValue;
    /// <summary>可用离散位移能力定长缓冲（为空时与纯步行求解 100% 等价）。</summary>
    public MobilityOptionBuffer MobilityOptions;
    /// <summary>当前目标绝对截止时刻（秒；正无穷表示无截止死线）。</summary>
    public float GoalDeadlineSec = float.PositiveInfinity;
    /// <summary>延迟预算模型。</summary>
    public LatencyBudgetModel LatencyBudget;
    /// <summary>求解器配置。</summary>
    public SolverConfig SolverConfig;
    /// <summary>场地摘要。</summary>
    public TacticalArenaSummary ArenaSummary;
    /// <summary>可选走廊滚动可行走位图快照（预分配复用，避免跨线程争用）。</summary>
    public readonly RollingWalkablePatch CorridorPatch = new();
    /// <summary>可选动态地面物理拓扑网格快照（与三缓冲槽位 1:1 独占绑定，零跨槽撕裂）。</summary>
    public readonly DynamicFloorGrid FloorGrid = new();
    /// <summary>本槽已缓存的动态地面拓扑版本号（哨兵值 ulong.MaxValue 表示失效/待拷贝）。</summary>
    public ulong CachedFloorTopologyVersion = ulong.MaxValue;
    /// <summary>本槽已缓存的动态地面完整 64 位拓扑指纹。</summary>
    public ulong CachedFloorTopologyHash;
    /// <summary>本槽已缓存的走廊滚动位图版本号（哨兵值 int.MinValue 表示失效/待拷贝）。</summary>
    public int CachedCorridorPatchVersion = int.MinValue;
    /// <summary>调用方是否已预计算完整与核心抢占边沿哈希。</summary>
    public bool HasPrecomputedEdgeHash;
    /// <summary>预计算的完整抢占边沿哈希（含动态地面拓扑指纹）。</summary>
    public ulong PrecomputedEdgeHash;
    /// <summary>预计算的核心抢占边沿哈希（不含动态地面拓扑指纹）。</summary>
    public ulong PrecomputedCoreEdgeHash;
    /// <summary>静止/热病时间窗。</summary>
    public StillnessWindowSpec StillnessWindow;
    /// <summary>队友位姿缓冲。</summary>
    public readonly TacticalAllyPose[] Allies = new TacticalAllyPose[MaxAllies];
    /// <summary>有效队友数。</summary>
    public int AllyCount;
    /// <summary>危险原语缓冲。</summary>
    public readonly HazardPrimitive[] Hazards = new HazardPrimitive[MaxHazards];
    /// <summary>有效危险数。</summary>
    public int HazardCount;
    /// <summary>未来阶段/延迟串行队列危险原语缓冲（仅用于多段前瞻，不参与 P0 边沿抢占）。</summary>
    public readonly HazardPrimitive[] FutureHazards = new HazardPrimitive[MaxFutureHazards];
    /// <summary>有效未来前瞻危险数。</summary>
    public int FutureHazardCount;
    /// <summary>后续阶段槽位目标锚点缓冲（供多阶段前瞻使用）。</summary>
    public readonly Vector2[] NextStageSlotAnchors = new Vector2[MaxNextStageSlots];
    /// <summary>后续阶段槽位截止时刻缓冲（秒）。</summary>
    public readonly float[] NextStageSlotDeadlines = new float[MaxNextStageSlots];
    /// <summary>有效后续阶段槽位数。</summary>
    public int NextStageSlotCount;
    /// <summary>凝视禁止弧缓冲。</summary>
    public readonly ForbiddenFacingArc[] ForbiddenArcs = new ForbiddenFacingArc[MaxForbiddenArcs];
    /// <summary>有效禁止弧数。</summary>
    public int ForbiddenArcCount;
    /// <summary>随机分支安全区定长内联缓冲（最多 8 个）。</summary>
    public BranchSafeRegionBuffer8 BranchRegions;
    /// <summary>当前未排除的随机分支位掩码（bit b 对应 branch b）。</summary>
    public byte ActiveBranchMask;
    /// <summary>是否已显式坍缩锁定到 <see cref="ResolvedBranchId"/>（允许锁定分支 0）。</summary>
    public bool HasResolvedBranch;
    /// <summary>已坍缩锁定的分支 ID（仅当 <see cref="HasResolvedBranch"/> 为 true 时有效）。</summary>
    public byte ResolvedBranchId;
    /// <summary>是否存在外部权威已承诺安全目标（用于同步与异步核共享唯一迟滞承诺源）。</summary>
    public bool HasCommittedTarget;
    /// <summary>外部权威已承诺安全目标坐标 XZ。</summary>
    public Vector2 CommittedTargetXZ;
    /// <summary>外部权威已承诺安全目标时间戳（秒）。</summary>
    public float CommittedTargetTimestampSec;
    /// <summary>外部权威已承诺安全目标是否包含等待段（Aftermath / SIPP Wait）。</summary>
    public bool CommittedTargetHasWait;
    /// <summary>外部权威已承诺安全目标的求解层级。</summary>
    public SolveTier CommittedTargetTier;
    /// <summary>是否存在外部权威已承诺应急逃生目标。</summary>
    public bool HasCommittedEmergencyTarget;
    /// <summary>外部权威已承诺应急逃生目标坐标 XZ。</summary>
    public Vector2 CommittedEmergencyTargetXZ;
    /// <summary>外部权威已承诺应急逃生目标时间戳（秒）。</summary>
    public float CommittedEmergencyTimestampSec;
    /// <summary>离散平台岛屿缓冲（多岛/多层拓扑）。</summary>
    public readonly PlatformIslandSpec[] PlatformIslands = new PlatformIslandSpec[MaxPlatformIslands];
    /// <summary>有效平台岛屿数。</summary>
    public int PlatformIslandCount;
    /// <summary>非平面遍历/状态切换交互物缓冲。</summary>
    public readonly AffordanceSpec[] Affordances = new AffordanceSpec[MaxAffordances];
    /// <summary>有效交互物数。</summary>
    public int AffordanceCount;
    /// <summary>玩家当前非平面遍历状态、所在岛屿、高度及特殊技能快照。</summary>
    public TraversalStateSnapshot TraversalState;

    /// <summary>
    /// 计算顺序无关的拓扑/危险/场地/目标/禁止弧/静止窗/队友存活/多岛可通行性与交互物边沿指纹（零堆分配）。
    /// 不包含逐帧漂移的 <c>EndSec</c> 与未赋值前可能不同的 <c>Epoch</c>，
    /// 供 <see cref="AsyncTacticalComputeHost"/> 判断是否发生真实拓扑边沿变化。
    /// </summary>
    public ulong ComputePreemptionEdgeHash(bool includeFloorGrid = true)
    {
        const ulong basis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        var h = basis;

        // 1. 完整场地几何摘要（含中心、尺寸、旋转、凸多边形顶点、所有洞几何、走廊补丁标志与可选动态地面拓扑指纹）。
        var arena = ArenaSummary.Arena;
        h = (h ^ (ulong)arena.Kind) * prime;
        h = (h ^ (ArenaSummary.HasCorridorPatch ? 1UL : 0UL)) * prime;
        if (includeFloorGrid)
        {
            h = (h ^ (ArenaSummary.HasFloorGrid ? 1UL : 0UL)) * prime;
            h = (h ^ (ArenaSummary.HasFloorGrid ? FloorGrid.TopologyHash : 0UL)) * prime;
        }
        var learned = ArenaSummary.LearnedDeathwall;
        h = (h ^ (ulong)learned.Kind) * prime;
        if (!learned.IsUnbounded)
        {
            h = (h ^ PackQuantized2(learned.Center.X, learned.Center.Y, 2f)) * prime;
            h = (h ^ PackQuantized2(learned.Param1, learned.Param2, 2f)) * prime;
            h = (h ^ Quantize(learned.RotationRadians, 5f)) * prime;
        }
        if (!arena.IsUnbounded)
        {
            h = (h ^ PackQuantized2(arena.Center.X, arena.Center.Y, 2f)) * prime;
            h = (h ^ PackQuantized2(arena.Param1, arena.Param2, 2f)) * prime;
            h = (h ^ Quantize(arena.RotationRadians, 5f)) * prime;
            var outerVerts = arena.Vertices;
            h = (h ^ (ulong)outerVerts.Length) * prime;
            for (var v = 0; v < outerVerts.Length; v++)
                h = (h ^ PackQuantized2(outerVerts[v].X, outerVerts[v].Y, 2f)) * prime;
            var holes = arena.Holes;
            h = (h ^ (ulong)holes.Length) * prime;
            for (var hi = 0; hi < holes.Length; hi++)
            {
                var hole = holes[hi];
                h = (h ^ (ulong)hole.Kind) * prime;
                h = (h ^ PackQuantized2(hole.Center.X, hole.Center.Y, 2f)) * prime;
                h = (h ^ PackQuantized2(hole.Param1, hole.Param2, 2f)) * prime;
                h = (h ^ Quantize(hole.RotationRadians, 5f)) * prime;
                var hVerts = hole.Vertices;
                h = (h ^ (ulong)hVerts.Length) * prime;
                for (var hv = 0; hv < hVerts.Length; hv++)
                    h = (h ^ PackQuantized2(hVerts[hv].X, hVerts[hv].Y, 2f)) * prime;
            }
        }

        // 2. 目标规约核心参数（分摊/踩塔/槽位/近战环/多硬约束变更均应触发边沿）。
        h = (h ^ (ulong)Goal.Kind) * prime;
        if (Goal.Kind != GoalKind.None)
        {
            h = (h ^ PackQuantized2(Goal.TargetPosition.X, Goal.TargetPosition.Y, 2f)) * prime;
            h = (h ^ PackQuantized2(Goal.MinRangeYalms, Goal.MaxRangeYalms, 2f)) * prime;
            h = (h ^ Quantize(Goal.DeadbandYalms, 4f)) * prime;
            if (Goal.Kind == GoalKind.SoakCorridor)
            {
                h = (h ^ Quantize(Goal.TargetFacingRadians, 5f)) * prime;
                h = (h ^ Quantize(Goal.CorridorLengthYalms, 2f)) * prime;
            }
            var goalFlags = (Goal.RequiresExactOccupancy ? 1UL : 0UL)
                | ((ulong)Goal.DesiredPositional << 1);
            h = (h ^ goalFlags) * prime;
            if (Goal.IsPartyStack)
                h = (h ^ Goal.TargetEntityId) * prime;
        }
        if (!HardConstraints.IsEmpty)
        {
            var hcCount = HardConstraints.Count;
            h = (h ^ (ulong)hcCount) * prime;
            for (var i = 0; i < hcCount; i++)
            {
                var e = HardConstraints[i];
                h = (h ^ (((ulong)e.Priority << 16) | ((ulong)e.Goal.Kind << 8) | (e.HasForbiddenFacingArc ? 1UL : 0UL) | (e.EnforcePositionOutsideFacingArc ? 2UL : 0UL))) * prime;
                h = (h ^ PackQuantized2(e.Goal.TargetPosition.X, e.Goal.TargetPosition.Y, 2f)) * prime;
                h = (h ^ PackQuantized2(e.Goal.MinRangeYalms, e.Goal.MaxRangeYalms, 2f)) * prime;
                if (e.Goal.IsPartyStack)
                    h = (h ^ e.Goal.TargetEntityId) * prime;
                if (e.Goal.Kind == GoalKind.SoakCorridor)
                {
                    h = (h ^ Quantize(e.Goal.TargetFacingRadians, 5f)) * prime;
                    h = (h ^ Quantize(e.Goal.CorridorLengthYalms, 2f)) * prime;
                }
                if (e.HasForbiddenFacingArc)
                {
                    h = (h ^ PackQuantized2(e.ForbiddenFacingArc.CenterAngleRad, e.ForbiddenFacingArc.HalfAngleRad, 5f)) * prime;
                    if (e.EnforcePositionOutsideFacingArc)
                        h = (h ^ PackQuantized2(e.FacingSourcePosition.X, e.FacingSourcePosition.Y, 2f)) * prime;
                }
            }
        }

        // 2b. 近战身位与目标朝向（>= 15° 桶量化）：仅在无活跃危险且无硬约束的平静帧参与边沿哈希，
        // 严禁机制避险期间因身位、拐角或 Boss 朝向抖动抢占取消在途 P0Critical 异步求解。
        if (HazardCount == 0
            && HardConstraints.IsEmpty
            && CombatValue.IsActive
            && CombatValue.IsMelee
            && CombatValue.HasCombatTarget
            && !CombatValue.TargetIsOmnidirectional
            && (CombatValue.DesiredPositional != PositionalSide.Any || CombatValue.SecondaryPositional != PositionalSide.Any))
        {
            var posBits = ((ulong)CombatValue.DesiredPositional)
                | ((ulong)CombatValue.SecondaryPositional << 4)
                | (CombatValue.TrueNorthSuppressed ? (1UL << 8) : 0UL)
                | (CombatValue.TrueNorthAvailableWeight >= 0.99f ? (1UL << 9) : 0UL)
                | ((ulong)(CombatValue.PreferredCornerSign + 1) << 10);
            h = (h ^ posBits) * prime;

            if (float.IsFinite(CombatValue.TargetFacingRad))
            {
                var normFacing = MechanicsMath.NormalizePositiveAngle(CombatValue.TargetFacingRad);
                var facingBucket = (ulong)((int)MathF.Floor(normFacing * (12f / MathF.PI)) % 24);
                h = (h ^ (0x504F5300UL | facingBucket)) * prime;
            }
        }

        // 3. 静止/热病/冻结保护窗状态。
        var stillnessBits = (StillnessWindow.IsActive ? 1UL : 0UL)
            | ((ulong)StillnessWindow.Mode << 1)
            | (StillnessWindow.StatusRemovedOrResolved ? (1UL << 8) : 0UL);
        h = (h ^ stillnessBits) * prime;

        // 4. 活跃危险原语：顺序无关的双累加（sum + xor）归约，移除逐帧漂移的 EndSec；
        //    仅对移动队友携带型分散/点名圈（Circle/Capsule 且显式标记/AllyOwnedDynamic/归属小队成员）省略 0.5y 连续位移，
        //    防止 7 名移动队友反复打断在途 P0Critical 求解，同时对所有敌方读条与定向 AoE（即便 OwnerEntityId != 0）保留完整空间哈希。
        var hc = Math.Clamp(HazardCount, 0, MaxHazards);
        h = (h ^ (ulong)hc) * prime;
        var hzSum = 0UL;
        var hzXor = 0UL;
        for (var i = 0; i < hc; i++)
        {
            ref readonly var hz = ref Hazards[i];
            var item = basis;
            item = (item ^ hz.Id) * prime;
            item = (item ^ (((ulong)hz.Kind) | ((ulong)hz.Certainty << 8) | ((ulong)hz.KnockbackMode << 16))) * prime;
            if (hz.BlinkBarrier.IsDefined)
                item = (item ^ (NowSec >= hz.BlinkBarrier.StartSec && NowSec < hz.BlinkBarrier.EndSec ? 1UL : 0UL)) * prime;
            var suppressMovingAllyJitter = hz.OwnerEntityId != 0UL
                && hz.Kind is HazardKind.Circle or HazardKind.Capsule
                && (hz.SuppressSpatialPreemptionJitter
                    || hz.Certainty == HazardCertainty.AllyOwnedDynamic
                    || IsOwnerInAllies(hz.OwnerEntityId));
            if (!suppressMovingAllyJitter)
            {
                if (hz.OwnerEntityId != 0UL)
                    item = (item ^ hz.OwnerEntityId) * prime;
                item = (item ^ PackQuantized2(hz.Origin.X, hz.Origin.Y, 2f)) * prime;
                item = (item ^ PackQuantized2(hz.SecondaryPoint.X, hz.SecondaryPoint.Y, 2f)) * prime;
                item = (item ^ PackQuantized2(hz.Param1, hz.Param2, 2f)) * prime;
                item = (item ^ PackQuantized2(hz.FacingRadians, hz.Param3, 5f)) * prime;
                item = (item ^ PackQuantized2(hz.LinearVelocity.X, hz.LinearVelocity.Y, 4f)) * prime;
                item = (item ^ PackQuantized2(hz.AngularVelocityRadPerSec, hz.DangerWeight, 4f)) * prime;
            }
            else
            {
                item = (item ^ hz.OwnerEntityId) * prime;
                item = (item ^ PackQuantized2(hz.Param1, hz.Param2, 2f)) * prime;
                item = (item ^ PackQuantized2(hz.Param3, hz.DangerWeight, 4f)) * prime;
            }
            var sc = hz.StateCondition;
            item = (item ^ ((ulong)sc.ImmuneWhenAny | ((ulong)sc.VulnerableOnlyWhenAny << 8) | ((ulong)sc.IslandIdPlusOne << 16))) * prime;
            if (hz.Kind == HazardKind.Polygon && hz.VertexCount > 0)
            {
                var vc = Math.Min((int)hz.VertexCount, 8);
                item = (item ^ (ulong)vc) * prime;
                var pBuf = hz.PolygonVertices;
                for (var vi = 0; vi < vc; vi++)
                    item = (item ^ PackQuantized2(pBuf[vi].X, pBuf[vi].Y, 2f)) * prime;
            }
            var mixed = Mix64(item);
            hzSum = unchecked(hzSum + mixed);
            hzXor ^= Mix64(mixed ^ 0x9E3779B97F4A7C15UL);
        }
        h = (h ^ hzSum) * prime;
        h = (h ^ hzXor) * prime;

        // 5. 凝视禁止弧（顺序无关归约）。
        var fc = Math.Clamp(ForbiddenArcCount, 0, MaxForbiddenArcs);
        h = (h ^ (ulong)fc) * prime;
        var arcSum = 0UL;
        var arcXor = 0UL;
        for (var i = 0; i < fc; i++)
        {
            ref readonly var arc = ref ForbiddenArcs[i];
            var item = basis;
            item = (item ^ PackQuantized2(arc.CenterAngleRad, arc.HalfAngleRad, 5f)) * prime;
            item = (item ^ (arc.IsReturnStun ? 1UL : 0UL)) * prime;
            var mixed = Mix64(item);
            arcSum = unchecked(arcSum + mixed);
            arcXor ^= Mix64(mixed ^ 0x9E3779B97F4A7C15UL);
        }
        h = (h ^ arcSum) * prime;
        h = (h ^ arcXor) * prime;

        // 6. 队友存活掩码（按实体 ID 归约，避免顺序波动）。
        var aliveCount = 0UL;
        var aliveXor = 0UL;
        var ac = Math.Clamp(AllyCount, 0, MaxAllies);
        for (var i = 0; i < ac; i++)
        {
            if (!Allies[i].IsAlive) continue;
            aliveCount++;
            var key = Allies[i].EntityId != 0UL ? Allies[i].EntityId : (ulong)(i + 1);
            aliveXor ^= Mix64(key);
        }
        h = (h ^ ((aliveCount << 32) ^ aliveXor)) * prime;

        // 7. 随机分支状态。
        h = (h ^ ActiveBranchMask) * prime;
        h = (h ^ ((HasResolvedBranch ? 1UL : 0UL) | ((ulong)ResolvedBranchId << 1))) * prime;

        // 8. 多岛可通行性、当前遍历状态与非平面交互物（顺序无关归约）。
        var islandCount = Math.Clamp(PlatformIslandCount, 0, MaxPlatformIslands);
        var islandWalkableMask = 0UL;
        var islandSum = 0UL;
        var islandXor = 0UL;
        for (var i = 0; i < islandCount; i++)
        {
            ref readonly var isl = ref PlatformIslands[i];
            if (isl.IsWalkableNow)
                islandWalkableMask |= 1UL << (isl.IslandId & 63);
            var item = basis;
            item = (item ^ (isl.IslandId + 1UL)) * prime;
            item = (item ^ Quantize(isl.ElevationY, 2f)) * prime;
            item = (item ^ (ulong)isl.Bounds.Shape) * prime;
            item = (item ^ PackQuantized2(isl.Bounds.CenterXZ.X, isl.Bounds.CenterXZ.Y, 2f)) * prime;
            item = (item ^ PackQuantized2(isl.Bounds.HalfWidthOrRadius, isl.Bounds.HalfLength, 2f)) * prime;
            item = (item ^ Quantize(isl.Bounds.RotationRad, 5f)) * prime;
            var mixed = Mix64(item);
            islandSum = unchecked(islandSum + mixed);
            islandXor ^= Mix64(mixed ^ 0xA24BAED4963EE407UL);
        }
        h = (h ^ ((ulong)islandCount << 32 | islandWalkableMask)) * prime;
        h = (h ^ islandSum) * prime;
        h = (h ^ islandXor) * prime;
        h = (h ^ TraversalState.CurrentIslandIdPlusOne) * prime;
        h = (h ^ (ulong)TraversalState.ActiveMask) * prime;

        var affCount = Math.Clamp(AffordanceCount, 0, MaxAffordances);
        h = (h ^ (ulong)affCount) * prime;
        var affSum = 0UL;
        var affXor = 0UL;
        for (var i = 0; i < affCount; i++)
        {
            ref readonly var aff = ref Affordances[i];
            var item = basis;
            item = (item ^ aff.Id) * prime;
            item = (item ^ (((ulong)aff.TriggerKind << 24) | ((ulong)aff.StateOp << 16) | ((ulong)aff.FromIslandId << 8) | aff.ToIslandId)) * prime;
            item = (item ^ PackQuantized2(aff.TriggerXZ.X, aff.TriggerXZ.Y, 2f)) * prime;
            item = (item ^ PackQuantized2(aff.LandingXZ.X, aff.LandingXZ.Y, 2f)) * prime;
            item = (item ^ ((ulong)aff.LaunchMode | ((ulong)aff.StateDeltaMask << 8) | (aff.IsOneShotConsumable ? (1UL << 24) : 0UL) | (aff.HasLandingXZ ? (1UL << 25) : 0UL) | (aff.ForceExecute ? (1UL << 26) : 0UL))) * prime;
            var mixed = Mix64(item);
            affSum = unchecked(affSum + mixed);
            affXor ^= Mix64(mixed ^ 0x9E3779B97F4A7C15UL);
        }
        h = (h ^ affSum) * prime;
        h = (h ^ affXor) * prime;

        // 9. 可用离散位移能力（顺序无关归约；移动队友坐标省略以防 60Hz 抖动抢占）。
        var mobCount = Math.Clamp(MobilityOptions.Count, 0, MobilityOptionBuffer.MaxOptions);
        h = (h ^ (ulong)mobCount) * prime;
        if (mobCount > 0)
        {
            var mobSum = 0UL;
            var mobXor = 0UL;
            for (var i = 0; i < mobCount; i++)
            {
                var mob = MobilityOptions[i];
                var item = basis;
                item = (item ^ mob.ActionId) * prime;
                item = (item ^ mob.TargetEntityId) * prime;
                item = (item ^ mob.StackTargetId) * prime;
                var mobFlags = (ulong)mob.TargetMode
                    | ((ulong)mob.KinematicsKind << 8)
                    | ((ulong)mob.UsageFlags << 16)
                    | (mob.IsSurvivalOnly ? (1UL << 24) : 0UL)
                    | (mob.CanBreakCast ? (1UL << 25) : 0UL)
                    | (mob.PreferMeleeUptime ? (1UL << 26) : 0UL);
                item = (item ^ mobFlags) * prime;
                item = (item ^ PackQuantized2(mob.MinRangeYalms, mob.MaxRangeYalms, 2f)) * prime;
                item = (item ^ PackQuantized2(mob.FixedDistanceYalms, mob.UsageCostPenaltyYalms, 2f)) * prime;
                if (mob.TargetMode != MobilityEdgeTargetMode.TargetAlly)
                    item = (item ^ PackQuantized2(mob.FixedTargetPosXZ.X, mob.FixedTargetPosXZ.Y, 2f)) * prime;
                var mixed = Mix64(item);
                mobSum = unchecked(mobSum + mixed);
                mobXor ^= Mix64(mixed ^ 0x9E3779B97F4A7C15UL);
            }
            h = (h ^ mobSum) * prime;
            h = (h ^ mobXor) * prime;
        }

        return h == 0UL ? 1UL : h;
    }

    private bool IsOwnerInAllies(ulong entityId)
    {
        var ac = Math.Clamp(AllyCount, 0, MaxAllies);
        for (var i = 0; i < ac; i++)
        {
            if (Allies[i].EntityId == entityId)
                return true;
        }
        return false;
    }

    private static ulong Quantize(float value, float scale) =>
        float.IsFinite(value) ? unchecked((uint)(int)MathF.Floor(value * scale)) : 0x7FFF_FFFFu;

    private static ulong PackQuantized2(float a, float b, float scale) =>
        (Quantize(a, scale) << 32) | Quantize(b, scale);

    private static ulong Mix64(ulong z)
    {
        unchecked
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    /// <summary>清空本槽每帧字段与计数，但保留 <see cref="FloorGrid"/>、<see cref="CorridorPatch"/> 及其版本缓存供增量复用。</summary>
    public void ClearForReuse()
    {
        Epoch = 0; Generation = 0; CancelGeneration = 0; InputSampledAtMs = 0; NowSec = 0f;
        TriggerPriority = ComputeTriggerPriority.P2Periodic;
        SolveOriginTimeSec = 0f; ExtrapolatedSelfXZ = Vector2.Zero; HasExplicitSolveOrigin = false; EstimatedSolveLatencySec = 0f;
        SelfPositionXZ = Vector2.Zero; SelfVelocityXZ = Vector2.Zero; SelfFacingRad = 0f; MoveSpeedYalmsPerSec = 6.0f;
        IsCasting = false; RemainingCastSec = 0f; SlidecastWindowActive = false;
        HasObservedAntiKnockbackImmunity = false; AntiKnockbackImmunityRemainingSec = 0f;
        EffectiveGcdSec = 2.5f; ValueZones = SpatialValueZoneSet.Empty;
        CurrentCastTotalSec = 0f; NextCastDurationSec = null; NextCastSlidecastEligible = false; StopFlushMarginSec = 0f;
        Goal = GoalSpec.None(); HardConstraints = HardConstraintBuffer.Empty; CombatValue = CombatValueField.None; MobilityOptions = MobilityOptionBuffer.Empty; GoalDeadlineSec = float.PositiveInfinity; LatencyBudget = LatencyBudgetModel.Default; SolverConfig = SolverConfig.Default;
        ArenaSummary = new TacticalArenaSummary
        {
            Arena = ArenaBounds.CreateUnbounded(),
            LearnedDeathwall = ArenaBounds.CreateUnbounded()
        };
        HasPrecomputedEdgeHash = false;
        PrecomputedEdgeHash = 0UL;
        PrecomputedCoreEdgeHash = 0UL;
        StillnessWindow = default;
        AllyCount = 0; HazardCount = 0; FutureHazardCount = 0; NextStageSlotCount = 0; ForbiddenArcCount = 0;
        BranchRegions = default; ActiveBranchMask = 0; HasResolvedBranch = false; ResolvedBranchId = 0;
        HasCommittedTarget = false; CommittedTargetXZ = Vector2.Zero; CommittedTargetTimestampSec = 0f;
        CommittedTargetHasWait = false; CommittedTargetTier = SolveTier.None;
        HasCommittedEmergencyTarget = false; CommittedEmergencyTargetXZ = Vector2.Zero; CommittedEmergencyTimestampSec = 0f;
        PlatformIslandCount = 0; AffordanceCount = 0; TraversalState = default;
    }

    /// <summary>清空本槽全部字段、拓扑网格与版本缓存（不释放预分配数组）。</summary>
    public void Clear()
    {
        ClearForReuse();
        CorridorPatch.Reset();
        FloorGrid.Reset();
        CachedFloorTopologyVersion = ulong.MaxValue;
        CachedFloorTopologyHash = 0UL;
        CachedCorridorPatchVersion = int.MinValue;
    }

    /// <summary>转换为单帧 <see cref="SolverPlayerState"/>。</summary>
    public SolverPlayerState ToSolverPlayerState(bool useExtrapolatedPosition = false) => new()
    {
        Position = useExtrapolatedPosition ? ExtrapolatedSelfXZ : SelfPositionXZ,
        MoveSpeedYalmsPerSec = MoveSpeedYalmsPerSec > 0.1f ? MoveSpeedYalmsPerSec : 6.0f,
        IsCasting = IsCasting, RemainingCastSec = RemainingCastSec, SlidecastWindowActive = SlidecastWindowActive,
        HasObservedAntiKnockbackImmunity = HasObservedAntiKnockbackImmunity,
        AntiKnockbackImmunityRemainingSec = AntiKnockbackImmunityRemainingSec,
        EffectiveGcdSec = EffectiveGcdSec > 0.1f ? EffectiveGcdSec : 2.5f,
        ValueZones = ValueZones,
        CurrentCastTotalSec = CurrentCastTotalSec,
        NextCastDurationSec = NextCastDurationSec,
        NextCastSlidecastEligible = NextCastSlidecastEligible,
        StopFlushMarginSec = StopFlushMarginSec,
        TraversalState = TraversalState
    };
}
