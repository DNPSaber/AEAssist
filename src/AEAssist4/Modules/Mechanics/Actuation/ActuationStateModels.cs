using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;

namespace AEAssist4.Mechanics;

/// <summary>急停门控系统单帧输出快照（纯值类型、零堆分配）。</summary>
internal readonly struct GuardGateOutput
{
    /// <summary>是否处于急停/静止保护窗。</summary>
    public bool StillnessEnforced { get; init; }
    /// <summary>合并静止窗后的有效特殊模式。</summary>
    public WorldSpecialMode EffectiveSpecialMode { get; init; }
    /// <summary>是否阻止冲刺调度。</summary>
    public bool SprintBlockedBySpecialMode { get; init; }
    /// <summary>是否禁止一切位移与传送推荐。</summary>
    public bool MovementProhibited { get; init; }
    /// <summary>是否处于用户手动覆盖或滞回锁定态。</summary>
    public bool ManualOverrideActive { get; init; }
}

/// <summary>冻结（Freezing）防冻连续微移的局部绕圈会话状态（纯值类型、零堆分配）。</summary>
internal struct FreezingOrbitState
{
    /// <summary>上一帧确认的单位移动方向。</summary>
    public Vector2 PreferredDir;
    /// <summary>局部绕圈圆心 XZ 坐标（仅在 <see cref="HasOrbitAnchor"/> 为真时有效）。</summary>
    public Vector2 OrbitCenterXZ;
    /// <summary>局部绕圈旋转符号（+1 为逆时针，-1 为顺时针）。</summary>
    public float OrbitTurnSign;
    /// <summary>是否已建立有效的局部绕圈圆心锚点。</summary>
    public bool HasOrbitAnchor;

    /// <summary>清空冻结防冻局部绕圈状态。</summary>
    public void Reset()
    {
        PreferredDir = Vector2.Zero;
        OrbitCenterXZ = Vector2.Zero;
        OrbitTurnSign = 0f;
        HasOrbitAnchor = false;
    }
}

/// <summary>离散位移状态机跨帧会话状态（显式外置，便于独立无头测试与重置）。</summary>
internal struct MobilitySessionState
{
    /// <summary>当前是否存在已提交的位移调度请求。</summary>
    public bool HasActiveMobilitySchedule;
    /// <summary>待执行的延迟离散位移计划。</summary>
    public PlannedMobilityAction PendingDelayedMobility;
    /// <summary>延迟返场绑定的目标实体 ID。</summary>
    public ulong PendingDelayedTargetId;
    /// <summary>延迟位移计划失效时刻（秒）。</summary>
    public float PendingDelayedExpiresAtSec;
    /// <summary>最近一次已确认施放的位移技能 ID。</summary>
    public uint LastObservedConfirmedActionId;
    /// <summary>最近一次已确认位移回执时间戳（毫秒）。</summary>
    public long LastObservedConfirmedAtMs;
    /// <summary>本地防重复施放去重截止时间戳（毫秒）。</summary>
    public long LocalDedupUntilMs;
    /// <summary>是否正在等待预转向对齐。</summary>
    public bool IsAwaitingPreFacing;
    /// <summary>预转向开始等待时间戳（毫秒；0 表示未处于等待）。</summary>
    public long PreFacingWaitStartedMs;
    /// <summary>当前是否处于延迟等待执行期。</summary>
    public bool IsDelayingExecution;
    /// <summary>最近一次下发的离散位移调度请求。</summary>
    public MobilityScheduleRequest? LastRequest;

    /// <summary>重置全部跨帧位移状态（保留已确认回执游标以防重入重复施放）。</summary>
    public void ResetTransient()
    {
        HasActiveMobilitySchedule = false;
        PendingDelayedMobility = PlannedMobilityAction.None;
        PendingDelayedTargetId = 0UL;
        PendingDelayedExpiresAtSec = 0f;
        IsAwaitingPreFacing = false;
        PreFacingWaitStartedMs = 0L;
        IsDelayingExecution = false;
        LastRequest = null;
    }

    /// <summary>构造带默认哨兵时间戳的初始状态。</summary>
    public static MobilitySessionState CreateDefault() => new()
    {
        LastObservedConfirmedAtMs = long.MinValue,
        LocalDedupUntilMs = long.MinValue
    };
}

/// <summary>冲刺预约系统跨帧会话状态。</summary>
internal struct SprintSessionState
{
    /// <summary>当前是否持有活跃的机制冲刺预约。</summary>
    public bool HasActiveSchedule;
    /// <summary>上一帧下发的冲刺优先级。</summary>
    public SprintSchedulePriority PrevPriority;
    /// <summary>上一帧是否表达了冲刺诉求（用于日志边沿去重）。</summary>
    public bool PrevWantSprint;
    /// <summary>最近一次下发的冲刺预约请求。</summary>
    public SprintScheduleRequest? LastRequest;
    /// <summary>输出优化冲刺候选连续持续起点时间戳（毫秒；0 表示未处于候选防抖期）。</summary>
    public long UptimeCandidateSinceMs;
    /// <summary>输出优化冲刺候选启动防抖时的目标落点（用于检测目标点跳变 >= 2y 时重置稳定计时）。</summary>
    public Vector2 UptimeCandidateAnchorXZ;

    /// <summary>清空冲刺会话状态。</summary>
    public void Reset()
    {
        HasActiveSchedule = false;
        PrevPriority = default;
        PrevWantSprint = false;
        LastRequest = null;
        UptimeCandidateSinceMs = 0L;
        UptimeCandidateAnchorXZ = Vector2.Zero;
    }
}

/// <summary>通用驻留锚点离区计时状态（替代黑魔纹专属计时字段）。</summary>
internal struct StationDwellState
{
    /// <summary>当前是否处于离开锚点状态。</summary>
    public bool IsDisplaced;
    /// <summary>开始离开锚点的单调时间戳（毫秒）。</summary>
    public long DisplacedSinceMs;

    /// <summary>清空离区计时状态。</summary>
    public void Reset()
    {
        IsDisplaced = false;
        DisplacedSinceMs = 0L;
    }

    /// <summary>更新并返回连续离区持续毫秒数。</summary>
    public int Update(bool hasActiveAnchor, Vector2 playerXZ, Vector2 anchorCenterXZ, float resetRadiusYalms, long nowMs)
    {
        var tol = MathF.Max(0.25f, resetRadiusYalms);
        if (!hasActiveAnchor || Vector2.DistanceSquared(playerXZ, anchorCenterXZ) <= tol * tol)
        {
            Reset();
            return 0;
        }

        if (!IsDisplaced)
        {
            IsDisplaced = true;
            DisplacedSinceMs = nowMs;
        }

        return (int)Math.Clamp(nowMs - DisplacedSinceMs, 0L, int.MaxValue);
    }
}

/// <summary>战斗结构化日志上下文边沿去重状态（从执行桥剥离的 16 个日志字段）。</summary>
internal struct TrustLogEdgeState
{
    /// <summary>上一帧是否已记录过上下文日志。</summary>
    public bool HasLoggedContext;
    /// <summary>上一帧日志会话引用。</summary>
    public CombatLogSession? LastSession;
    /// <summary>上一帧日志文件路径。</summary>
    public string? LastFile;
    /// <summary>上一帧副本键。</summary>
    public string LastDutyKey;
    /// <summary>上一帧脚本状态。</summary>
    public EncounterScriptState LastScriptState;
    /// <summary>上一帧活跃模块名。</summary>
    public string LastActiveModule;
    /// <summary>上一帧阶段 ID。</summary>
    public string LastStageId;
    /// <summary>上一帧控制移动开关。</summary>
    public bool LastControlMove;
    /// <summary>上一帧首领交战状态。</summary>
    public bool LastBossEngaged;
    /// <summary>上一帧场地门控结果。</summary>
    public bool LastArenaGateAllows;
    /// <summary>上一帧场地形状。</summary>
    public ArenaBoundsKind LastArenaKind;
    /// <summary>上一帧场地中心。</summary>
    public Vector2 LastArenaCenter;
    /// <summary>上一帧场地主参数。</summary>
    public float LastArenaP1;
    /// <summary>上一帧场地次参数。</summary>
    public float LastArenaP2;
    /// <summary>上一帧场地旋转角。</summary>
    public float LastArenaRot;
    /// <summary>上一帧场地洞数量。</summary>
    public int LastArenaHoleCount;
    /// <summary>上一帧是否需要移动。</summary>
    public bool PrevNeedsMove;
    /// <summary>上一帧移动目标点。</summary>
    public Vector2 PrevTargetXZ;
    /// <summary>是否已记录过近战身位与真北规划边沿日志。</summary>
    public bool HasLoggedPositional;
    /// <summary>上一帧生效目标身位。</summary>
    public byte PrevPosSide;
    /// <summary>上一帧推荐身位分支。</summary>
    public byte PrevPosRecSide;
    /// <summary>上一帧前瞻视界推荐身位分支。</summary>
    public byte PrevPosHorizonSide;
    /// <summary>上一帧真北指令模式。</summary>
    public TrueNorthDirectiveMode PrevPosDirective;
    /// <summary>上一帧身位受限原因。</summary>
    public PositionalLockReason PrevPosLockReason;
    /// <summary>上一帧是否允许无损重排。</summary>
    public bool PrevPosCanReorder;
    /// <summary>上一帧真北是否已激活或承诺。</summary>
    public bool PrevPosTnCommitted;
    /// <summary>上一帧是否处于平静帧身位微调。</summary>
    public bool PrevPosCalmSteer;

    /// <summary>复位上下文边沿缓存。</summary>
    public void ResetContextEdge()
    {
        HasLoggedContext = false;
        HasLoggedPositional = false;
        LastSession = null;
        LastFile = null;
    }

    /// <summary>重置全部日志边沿缓存。</summary>
    public void ResetAll()
    {
        this = default;
        LastDutyKey = string.Empty;
        LastActiveModule = string.Empty;
        LastStageId = string.Empty;
    }
}
