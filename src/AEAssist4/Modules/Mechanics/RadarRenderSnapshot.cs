using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ImGuiEx.Controls;

namespace AEAssist4.Mechanics;

/// <summary>Single hazard primitive snapshot copied for lock-free 2D radar and 3D scene rendering.</summary>
public readonly record struct RadarHazardItem(
    HazardPrimitive Primitive,
    float RemainingSec,
    uint ActionId = 0u,
    uint RuleId = 0u,
    HazardSourceKind Source = HazardSourceKind.Declarative,
    float AnchorY = 0f);

/// <summary>Single entity marker copied for 2D radar rendering.</summary>
public readonly record struct RadarEntityItem(
    Vector2 PositionXZ,
    float FacingRad,
    float HitboxRadius,
    bool IsBoss,
    bool IsSelf,
    bool IsParty)
{
    public PartyPosition PartyPosition { get; init; }
    public JobRole Role { get; init; }
    public bool IsOmnidirectional { get; init; }
}

/// <summary>Live tether endpoints, copied from the current actor positions.</summary>
internal readonly record struct RadarTether(Vector2 Source, Vector2 Target);

/// <summary>单个击退/吸引引导项快照（供 2D 战术雷达与 3D 场景引导共享，零堆分配）。</summary>
public readonly record struct KnockbackGuideItem(
    Vector2 OriginXZ,
    float DirectionRad,
    float DistanceYalms,
    bool IsRadial,
    float RemainingSec,
    bool ImmuneCanNegate,
    Vector2 PredictedLandingXZ = default,
    Vector2 ClampedLandingXZ = default,
    KnockbackLandingSafety LandingSafety = KnockbackLandingSafety.Safe,
    KnockbackImmunityState ImmunityState = KnockbackImmunityState.NotImmune,
    bool HasTargetLanding = false,
    Vector2 TargetLandingXZ = default);

/// <summary>Single slot anchor guide copied for debug overlays.</summary>
public readonly record struct SlotAnchorGuideItem(
    byte StageIndex,
    int SlotIndex,
    Vector2 AnchorXZ,
    bool IsSelf,
    bool IsLocked,
    RebindGatePhase GatePhase);

/// <summary>单个离散平台岛屿的 2D 雷达轮廓快照（零堆分配）。</summary>
public readonly record struct RadarIslandFootprint(
    byte IslandId,
    ArenaBounds Bounds,
    float ElevationY,
    bool IsWalkableNow);

/// <summary>Immutable double-buffered snapshot consumed by 2D radar and 3D scene guide renderers.</summary>
public sealed class RadarRenderSnapshot
{
    /// <summary>Maximum hazards stored per visual frame.</summary>
    public const int MaxHazards = 64;

    /// <summary>Maximum entities stored per visual frame.</summary>
    public const int MaxEntities = 32;

    /// <summary>Maximum knockback guides stored per visual frame.</summary>
    public const int MaxKnockbacks = 8;

    /// <summary>Maximum slot anchor guides stored per visual frame.</summary>
    public const int MaxSlotAnchors = 8;

    /// <summary>Maximum refined waypoints stored per visual frame.</summary>
    public const int MaxWaypoints = SolverWorkspace.MaxWaypoints;

    /// <summary>Maximum SIPP corridor cell centers stored per visual frame.</summary>
    public const int MaxCorridorCenters = 64;

    /// <summary>单帧最多保存的时间参数化轨迹段数（与 <see cref="CommittedTrajectoryPlan.MaxSegments"/> 一致）。</summary>
    public const int MaxTrajectorySegments = CommittedTrajectoryPlan.MaxSegments;

    /// <summary>单帧 2D 雷达最多绘制的离散平台岛屿数量。</summary>
    public const int MaxIslands = 8;

    /// <summary>单帧 2D 雷达最多绘制的动态物理阻断格数量。</summary>
    public const int MaxDynamicBlockedCells = 256;

    /// <summary>Hazard buffer.</summary>
    public readonly RadarHazardItem[] Hazards = new RadarHazardItem[MaxHazards];

    /// <summary>Entity buffer.</summary>
    public readonly RadarEntityItem[] Entities = new RadarEntityItem[MaxEntities];

    internal const int MaxTethers = 16;
    internal readonly RadarTether[] Tethers = new RadarTether[MaxTethers];
    internal int TetherCount { get; set; }
    internal Vector2? StackPoint { get; set; }
    internal float StackRadius { get; set; }

    /// <summary>Knockback guide buffer.</summary>
    public readonly KnockbackGuideItem[] Knockbacks = new KnockbackGuideItem[MaxKnockbacks];

    /// <summary>Slot anchor guide buffer.</summary>
    public readonly SlotAnchorGuideItem[] SlotAnchors = new SlotAnchorGuideItem[MaxSlotAnchors];

    /// <summary>Refined waypoint buffer (XZ).</summary>
    public readonly Vector2[] Waypoints = new Vector2[MaxWaypoints];

    /// <summary>L1 SIPP corridor cell center buffer (XZ).</summary>
    public readonly Vector2[] SippCorridorCenters = new Vector2[MaxCorridorCenters];

    /// <summary>预分配时间参数化轨迹段缓冲（含 Stage 0 当前路径、等待点与 Stage +1/+2 虚线前瞻）。</summary>
    public readonly TrajectorySegment[] TrajectorySegments = new TrajectorySegment[MaxTrajectorySegments];

    /// <summary>预分配离散平台岛屿轮廓缓冲（供多岛 2D 雷达渲染使用）。</summary>
    public readonly RadarIslandFootprint[] Islands = new RadarIslandFootprint[MaxIslands];

    /// <summary>预分配动态物理阻断格中心缓冲（XZ，供 2D 雷达绘制破洞/悬崖阻断区）。</summary>
    public readonly Vector2[] DynamicBlockedCells = new Vector2[MaxDynamicBlockedCells];

    /// <summary>Valid hazard count.</summary>
    public int HazardCount { get; set; }

    /// <summary>Valid entity count.</summary>
    public int EntityCount { get; set; }

    /// <summary>Valid knockback guide count.</summary>
    public int KnockbackCount { get; set; }

    /// <summary>Valid slot anchor guide count.</summary>
    public int SlotAnchorCount { get; set; }

    /// <summary>Valid waypoint count.</summary>
    public int WaypointCount { get; set; }

    /// <summary>Valid SIPP corridor center count.</summary>
    public int SippCorridorCount { get; set; }

    /// <summary>有效轨迹段数量。</summary>
    public int TrajectorySegmentCount { get; set; }

    /// <summary>有效离散平台岛屿数量。</summary>
    public int IslandCount { get; set; }

    /// <summary>有效动态物理阻断格数量。</summary>
    public int DynamicBlockedCellCount { get; set; }

    /// <summary>动态物理阻断格边长（yalms）。</summary>
    public float DynamicFloorCellSizeYalms { get; set; } = DynamicFloorGrid.CellSizeYalms;

    /// <summary>与 <see cref="DynamicBlockedCells"/> 对应的缓存拓扑版本号（-1 表示未缓存或已失效）。</summary>
    public int CachedDynamicFloorTopologyVersion { get; set; } = -1;

    /// <summary>当前可执行阶段是否包含活跃非平面过渡动作（供 3D 场景与 2D 雷达在原地特殊技能/交互时仍保持渲染）。</summary>
    public bool HasActiveTransitionAction { get; set; }

    /// <summary>当前可执行阶段的首个非平面过渡动作段。</summary>
    public TrajectorySegment ActiveTransitionSegment { get; set; }

    /// <summary>Current monotonic time in seconds.</summary>
    public float NowSec { get; set; }

    /// <summary>与玩家位置同步采样的场地标点，未放置或读取失败时为空。</summary>
    public FieldWaymarkSnapshot FieldWaymarks { get; set; }

    /// <summary>Player world XZ position.</summary>
    public Vector2 SelfPosition { get; set; }

    /// <summary>Player world Y elevation for 3D ground projection.</summary>
    public float SelfY { get; set; }

    /// <summary>Player facing angle in radians.</summary>
    public float SelfFacingRad { get; set; }

    /// <summary>Camera horizontal azimuth radians (FFXIV convention: forward = (sin a, cos a)).</summary>
    public float CameraAzimuthRadians { get; set; }

    /// <summary>Active arena bounds (Unbounded in corridors).</summary>
    public ArenaBounds Arena { get; set; } = ArenaBounds.CreateUnbounded();

    /// <summary>Runtime-learned logical deathwall boundary (Unbounded when none learned).</summary>
    public ArenaBounds LearnedDeathwall { get; set; } = ArenaBounds.CreateUnbounded();

    /// <summary>涵盖场地边界与已学致死墙的确定性 64 位指纹（驱动雷达几何裁切缓存）。</summary>
    public ulong ArenaFingerprint { get; set; }

    /// <summary>Whether the solver wants to move this frame.</summary>
    public bool NeedsMove { get; set; }

    /// <summary>几何规划层是否需要位移（不受读条门控抑制，用于读条职业稳定预告路径）。</summary>
    public bool PlanNeedsMove { get; set; }

    /// <summary>当前帧是否允许立即开始物理移动。</summary>
    public bool MovePermittedNow { get; set; }

    /// <summary>读条职业机动控制档位。</summary>
    public CasterMovementRegime Regime { get; set; }

    /// <summary>距快照死线的宽裕秒数（无威胁为正无穷）。</summary>
    public float SlackToDeadlineSec { get; set; } = float.PositiveInfinity;

    /// <summary>距必须开始移动的宽裕秒数（无威胁为正无穷）。</summary>
    public float TimeUntilMandatoryMoveSec { get; set; } = float.PositiveInfinity;

    /// <summary>最早威胁或强制目标的绝对死线时刻（秒；无威胁为正无穷）。</summary>
    public float EarliestThreatSec { get; set; } = float.PositiveInfinity;

    /// <summary>规划折线总路径长度（yalms）。</summary>
    public float PathLengthYalms { get; set; }

    /// <summary>预计按当前移速完成路径的耗时（秒）。</summary>
    public float EstimatedTravelSec { get; set; }

    /// <summary>3D 场景引导路径紧迫度分级。</summary>
    public GuideUrgencyTier UrgencyTier { get; set; }

    /// <summary>归一化紧迫度 [0..1]。</summary>
    public float Urgency01 { get; set; }

    /// <summary>是否建议开启冲刺。</summary>
    public bool WantSprint { get; set; }

    /// <summary>是否建议开启防击退。</summary>
    public bool WantAntiKnockback { get; set; }

    /// <summary>是否必须打断当前读条。</summary>
    public bool MustInterruptCast { get; set; }

    /// <summary>玩家当前是否已持有防击退免疫状态。</summary>
    public bool HasAntiKnockbackImmunity { get; set; }

    /// <summary>防击退免疫状态剩余秒数（无时长上限时为正无穷）。</summary>
    public float AntiKnockbackImmunityRemainingSec { get; set; }

    /// <summary>玩家当前估算移速（yalms/s）。</summary>
    public float MoveSpeedYalmsPerSec { get; set; } = 6.0f;

    /// <summary>Latest solver tier.</summary>
    public SolveTier LastTier { get; set; }

    /// <summary>Whether the solver reported no walkable escape path.</summary>
    public bool IsUnavoidable { get; set; }

    /// <summary>Solver final target point XZ.</summary>
    public Vector2 TargetPointXZ { get; set; }

    /// <summary>Solver immediate next waypoint XZ.</summary>
    public Vector2 NextWaypointXZ { get; set; }

    /// <summary>Whether the trajectory contains a SIPP wait segment.</summary>
    public bool HasSippWait { get; set; }

    /// <summary>SIPP wait position XZ.</summary>
    public Vector2 WaitPointXZ { get; set; }

    /// <summary>SIPP wait duration in seconds.</summary>
    public float WaitDurationSec { get; set; }

    /// <summary>Whether the module is actively controlling movement (false in pure visual-assist mode).</summary>
    public bool IsControlMovementActive { get; set; }

    /// <summary>Whether the encounter engine/script is active.</summary>
    public bool HasEncounterEngine { get; set; }

    /// <summary>玩家当前是否处于战斗中（供脱战自动隐藏雷达使用）。</summary>
    public bool InCombat { get; set; }

    /// <summary>当前帧阶段编排状态（用于 2D 雷达显示 PRE/COMMIT 站位标记）。</summary>
    public ChoreographyStage ChoreographyStage { get; set; }

    /// <summary>当前帧阶段编排目标坐标 XZ。</summary>
    public Vector2 ChoreographyAnchorXZ { get; set; }

    /// <summary>当前帧阶段编排到达容差（yalms）。</summary>
    public float ChoreographyToleranceYalms { get; set; }

    /// <summary>Active duty key (empty if none).</summary>
    public string ActiveDutyKey { get; set; } = string.Empty;

    /// <summary>Resets transient counts before filling.</summary>
    public void Clear() => ClearCore(preserveDynamicFloorCache: false);

    /// <summary>清空本帧瞬态字段但保留动态地面阻断格缓存（供双缓冲按拓扑版本增量复用）。</summary>
    public void ClearForReuse() => ClearCore(preserveDynamicFloorCache: true);

    private void ClearCore(bool preserveDynamicFloorCache)
    {
        FieldWaymarks = default;
        HazardCount = 0;
        EntityCount = 0;
        TetherCount = 0;
        StackPoint = null;
        StackRadius = 0f;
        KnockbackCount = 0;
        SlotAnchorCount = 0;
        WaypointCount = 0;
        SippCorridorCount = 0;
        TrajectorySegmentCount = 0;
        IslandCount = 0;
        if (!preserveDynamicFloorCache)
        {
            DynamicBlockedCellCount = 0;
            DynamicFloorCellSizeYalms = DynamicFloorGrid.CellSizeYalms;
            CachedDynamicFloorTopologyVersion = -1;
        }
        HasActiveTransitionAction = false;
        ActiveTransitionSegment = default;
        NeedsMove = false;
        PlanNeedsMove = false;
        MovePermittedNow = false;
        Regime = CasterMovementRegime.TurretHold;
        SlackToDeadlineSec = float.PositiveInfinity;
        TimeUntilMandatoryMoveSec = float.PositiveInfinity;
        EarliestThreatSec = float.PositiveInfinity;
        PathLengthYalms = 0f;
        EstimatedTravelSec = 0f;
        UrgencyTier = GuideUrgencyTier.None;
        Urgency01 = 0f;
        WantSprint = false;
        WantAntiKnockback = false;
        MustInterruptCast = false;
        HasAntiKnockbackImmunity = false;
        AntiKnockbackImmunityRemainingSec = 0f;
        MoveSpeedYalmsPerSec = 6.0f;
        LastTier = SolveTier.None;
        IsUnavoidable = false;
        HasSippWait = false;
        WaitPointXZ = Vector2.Zero;
        WaitDurationSec = 0f;
        NextWaypointXZ = Vector2.Zero;
        IsControlMovementActive = false;
        HasEncounterEngine = false;
        InCombat = false;
        ChoreographyStage = ChoreographyStage.None;
        ChoreographyAnchorXZ = Vector2.Zero;
        ChoreographyToleranceYalms = 0f;
        ActiveDutyKey = string.Empty;
        Arena = ArenaBounds.CreateUnbounded();
        LearnedDeathwall = ArenaBounds.CreateUnbounded();
        ArenaFingerprint = 0UL;
    }
}

/// <summary>Read-only state source powering 2D radar and 3D scene guide overlay renderers.</summary>
public interface IMechanicsRadarStateSource
{
    /// <summary>Whether the 2D radar window should render.</summary>
    bool IsRadarVisible { get; }

    /// <summary>Whether 3D ground scene guides should render.</summary>
    bool Is3DProjectionEnabled { get; }

    /// <summary>Current radar orientation mode.</summary>
    RadarOrientationMode OrientationMode { get; }

    /// <summary>Current manual zoom factor.</summary>
    float ZoomScale { get; }

    /// <summary>Attempts to obtain the latest published visual snapshot.</summary>
    bool TryGetSnapshot(out RadarRenderSnapshot snapshot);
}

/// <summary>Fallback no-op radar state source.</summary>
internal sealed class NullMechanicsRadarStateSource : IMechanicsRadarStateSource
{
    public static NullMechanicsRadarStateSource Instance { get; } = new();
    public bool IsRadarVisible => false;
    public bool Is3DProjectionEnabled => false;
    public RadarOrientationMode OrientationMode => RadarOrientationMode.NorthUp;
    public float ZoomScale => 1.0f;
    public bool TryGetSnapshot(out RadarRenderSnapshot snapshot)
    {
        snapshot = null!;
        return false;
    }
}
