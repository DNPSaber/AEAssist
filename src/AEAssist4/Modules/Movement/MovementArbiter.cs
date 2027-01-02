using System.Numerics;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.Movement;

/// <summary>Human-readable reason why <see cref="MovementArbiter"/> currently holds ownership.</summary>
public enum MovementLockReason : byte
{
    /// <summary>No automated movement lock active.</summary>
    Idle = 0,
    /// <summary>User is actively providing manual movement input.</summary>
    ManualOverride = 1,
    /// <summary>Waiting for manual-override release hysteresis.</summary>
    ManualHysteresis = 2,
    /// <summary>Micro avoidance solver is actively driving movement.</summary>
    MicroHazard = 4,
    /// <summary>Micro avoidance solver is holding a facing lock.</summary>
    MicroFacing = 5,
    /// <summary>Brief hold window after hazard clearance.</summary>
    MicroHoldClear = 6,
    /// <summary>Macro navigation (DutyFlow / Navex) holds ownership.</summary>
    MacroNavex = 7,
    /// <summary>Pre-cast stop flush active to zero velocity before next hardcast GCD.</summary>
    MicroStopFlush = 8,
    /// <summary>In-combat positioning driving local direct movement.</summary>
    CombatPositioningDirect = 9,
    /// <summary>In-combat positioning following Navex waypoints.</summary>
    CombatPositioningNavex = 10,
    /// <summary>In-combat positioning paused to protect an active cast.</summary>
    CombatPositioningCastHold = 11,
    /// <summary>Macro navigation paused to protect an active cast.</summary>
    MacroCastHold = 12,
    /// <summary>玩家处于跳板滞空、传送跨区或落地稳定期，抑制自动移动与朝向写入。</summary>
    AirborneOrTransit = 13,
    /// <summary>战斗走位原地持锁并抑制穿透至下层宏观寻路（已到位/停稳锁/接敌环被 AoE 覆盖）。</summary>
    CombatPositioningHold = 14,
    /// <summary>外部朝向锁定（如时间轴背对租约）生效中。</summary>
    ExternalFacing = 15,
    /// <summary>宏观移动跳过寻路网格，直接执行本地直行或方向脱离。</summary>
    MacroDirect = 16,
    /// <summary>The game has suspended player movement.</summary>
    GameControl = 17,
    /// <summary>宏观移动采用副本内直接坐标传送（SetPos）方式推进。</summary>
    MacroSetPos = 18
}

/// <summary>
/// Manual input takes priority. Game control and transit suspend all automated requests.
/// Otherwise, mechanics take priority over combat positioning and macro navigation.
/// Wires native <see cref="IMemApiMovement.SetFacing"/> for gaze/forced-march/return facing locks,
/// uses <see cref="IMemApiMovement.IsManualMovementActive"/>, and explicitly notifies
/// <see cref="MacroNavexController"/> on arbitration preemption so canceled plans are never marked failed.
/// </summary>
public sealed class MovementArbiter
{
    /// <summary>Default hysteresis duration after user releases manual input (0.4s).</summary>
    public const float DefaultUserOverrideHysteresisSec = 0.4f;

    /// <summary>Minimum hold duration in micro ownership after clearing hazards (0.5s).</summary>
    public const float DefaultMicroHoldAfterClearSec = 0.5f;

    /// <summary>Shorter clear hold duration for caster turret mode (0.15s).</summary>
    public const float DefaultTurretMicroHoldAfterClearSec = 0.15f;

    /// <summary>Minimum allowed arrival deadband (0.25y).</summary>
    public const float MinArrivalDeadbandYalms = 0.25f;

    /// <summary>Maximum allowed arrival deadband (0.40y).</summary>
    public const float MaxArrivalDeadbandYalms = 0.40f;

    /// <summary>Default arrival deadband (0.30y).</summary>
    public const float DefaultArrivalDeadbandYalms = 0.30f;

    /// <summary>Default stop-flush lead margin before the next hardcast GCD (60ms).</summary>
    public const int DefaultStopFlushMarginMs = 60;

    /// <summary>Minimum allowed stop-flush lead margin (35ms).</summary>
    public const int MinStopFlushMarginMs = 35;

    /// <summary>Maximum allowed stop-flush lead margin (100ms).</summary>
    public const int MaxStopFlushMarginMs = 100;

    /// <summary>GCD 已就绪但迟迟未起读时，预读条刹停（StopFlush）的最长等待阈值（秒），超时自动放行移动破死锁。</summary>
    public const float MaxStopFlushHoldSec = 0.15f;

    /// <summary>StopFlush 超时破锁后的短暂冷却时长（秒），让读条职业有足够时间走进射程。</summary>
    public const float StopFlushTimeoutCooldownSec = 0.60f;

    /// <summary>判定移动被连续读条饥饿的连续 CastHold 次数阈值。</summary>
    public const int CastHoldStarvationThresholdCount = 2;

    /// <summary>判定移动被持续读条饥饿的累计阻塞时长阈值（秒）。</summary>
    public const float CastHoldStarvationDurationSec = 3.5f;

    /// <summary>SetPos 模式默认连续传送冷却秒数。</summary>
    public const float DefaultSetPosCooldownSec = 0.25f;

    /// <summary>SetPos 模式最小允许冷却秒数。</summary>
    public const float MinSetPosCooldownSec = 0.10f;

    /// <summary>SetPos 模式最大允许冷却秒数。</summary>
    public const float MaxSetPosCooldownSec = 2.0f;

    /// <summary>SetPos 高空持位（HoldPosition）时的垂直到达死区（yalms），严控在滞空断层阈（4y）以内以防自由落体与误锁。</summary>
    public const float HoldPositionVerticalDeadbandYalms = 0.5f;

    /// <summary>SetPos 高空持位抗重力重钉的最大冷却秒数，避免用户配置大冷却导致悬停下坠脱离判定区。</summary>
    public const float HoldPositionRepinMaxCooldownSec = 0.05f;

    /// <summary>Clamps stop-flush margin to [35, 100] milliseconds.</summary>
    public static int ClampStopFlushMarginMs(int marginMs) =>
        Math.Clamp(marginMs, MinStopFlushMarginMs, MaxStopFlushMarginMs);

    private readonly IMemApiMovement _movement;
    private readonly MacroNavexController _macroController;
    private readonly MacroNavexController _combatNavexController;

    private MovementOwner _owner = MovementOwner.None;
    private float _userOverrideUntilSec = float.NegativeInfinity;
    private float _lastManualOverrideEndedSec = float.NegativeInfinity;
    private float _microHoldUntilSec = float.NegativeInfinity;
    private float _stopFlushStartedSec = float.NegativeInfinity;
    private float _stopFlushTimedOutUntilSec = float.NegativeInfinity;
    private bool _inCastHoldLastFrame;
    private float _castHoldAccumulatedSec;
    private bool _channelFreezeActive;
    private long _channelFreezeAtMs = long.MinValue;
    private bool _pendingCastFreezeActive;
    private long _pendingCastFreezeAtMs = long.MinValue;
    private float _lastCastHoldTickSec = float.NegativeInfinity;
    private float _arrivalDeadbandYalms = DefaultArrivalDeadbandYalms;
    private float _userOverrideHysteresisSec = DefaultUserOverrideHysteresisSec;
    private float _microHoldAfterClearSec = DefaultMicroHoldAfterClearSec;
    private float _lastSetPosSec = float.NegativeInfinity;
    private bool _lastSetPosWasHoldPosition;
    private Vector3 _lastSetPosHoldDestination3D;

    /// <summary>Constructs the movement arbiter.</summary>
    public MovementArbiter(
        IMemApiMovement movement,
        IMemApiNavigation navigation,
        MacroNavexController? macroController = null,
        MacroNavexController? combatNavexController = null)
    {
        _movement = movement ?? throw new ArgumentNullException(nameof(movement));
        ArgumentNullException.ThrowIfNull(navigation);
        _macroController = macroController ?? new MacroNavexController(navigation);
        _combatNavexController = combatNavexController ?? new MacroNavexController(navigation);
    }

    /// <summary>宏观副本流程专用的 Navex 路径控制器。</summary>
    public MacroNavexController MacroNavexController => _macroController;

    /// <summary>战斗走位专用的独立 Navex 路径控制器。</summary>
    public MacroNavexController CombatNavexController => _combatNavexController;

    /// <summary>Current movement owner.</summary>
    public MovementOwner Owner => _owner;

    /// <summary>当前帧是否由 AE4 自动运动仲裁实际驱动位移（排除面向锁与读条暂停）。</summary>
    public bool IsAutoDriving =>
        _owner is MovementOwner.MicroSolver or MovementOwner.CombatPositioning or MovementOwner.MacroNavex
        && LastLockReason is MovementLockReason.MicroHazard
            or MovementLockReason.CombatPositioningDirect
            or MovementLockReason.CombatPositioningNavex
            or MovementLockReason.MacroNavex
            or MovementLockReason.MacroDirect
            or MovementLockReason.MacroSetPos;

    /// <summary>Latest arbitration decision recorded on the most recent frame update.</summary>
    public MovementArbiterDecision LastDecision { get; private set; }

    /// <summary>Reason corresponding to the current <see cref="Owner"/> lock.</summary>
    public MovementLockReason LastLockReason { get; private set; } = MovementLockReason.Idle;

    /// <summary>Whether pre-cast stop flush is actively halting movement this frame.</summary>
    public bool IsStopFlushActive { get; private set; }

    /// <summary>当前是否处于跳板滞空/跨区转场安全锁期间。</summary>
    public bool IsInTransitLockout { get; private set; }

    /// <summary>同步战斗调度器本帧观测到的移动打断类引导/定身态（如天地人/默想）冻结信号。</summary>
    internal void SetChannelFreeze(long nowMs, bool active)
    {
        _channelFreezeActive = active;
        _channelFreezeAtMs = active ? nowMs : long.MinValue;
    }

    /// <summary>判断当帧是否处于战斗调度器标记的引导/定身非危险移动冻结窗内（含 250ms 防粘滞超时）。</summary>
    internal bool IsChannelFreezeActive(long nowMs) =>
        _channelFreezeActive
        && _channelFreezeAtMs != long.MinValue
        && nowMs >= _channelFreezeAtMs
        && (nowMs - _channelFreezeAtMs) <= 250L;

    /// <summary>同步战斗调度器本帧刚提交的原生排队硬读条冻结信号。</summary>
    internal void SetPendingQueuedCastFreeze(long nowMs, bool active)
    {
        _pendingCastFreezeActive = active;
        _pendingCastFreezeAtMs = active ? nowMs : long.MinValue;
    }

    /// <summary>判断当帧是否处于战斗调度器标记的排队硬读条非紧急移动冻结窗内（含 250ms 防粘滞超时）。</summary>
    internal bool IsPendingQueuedCastFreezeActive(long nowMs) =>
        _pendingCastFreezeActive
        && _pendingCastFreezeAtMs != long.MinValue
        && nowMs >= _pendingCastFreezeAtMs
        && (nowMs - _pendingCastFreezeAtMs) <= 250L;

    /// <summary>最近一次滞空/转场落地稳定完成时的单调时间戳（毫秒；未发生过时为 0）。</summary>
    public long LastTransitLandedAtMs { get; private set; }

    /// <summary>滞空/转场安全锁剩余秒数（未锁定时为 0）。</summary>
    public float TransitLockoutRemainingSec { get; private set; }

    /// <summary>上一帧是否由宏观寻路实际驱动物理移动（供副本流程交互前强制停步静置）。</summary>
    public bool WasMacroDrivingMovement { get; private set; }

    /// <summary>上一帧是否由宏观 SetPos 实际执行了坐标传送（供副本流程抑制误判提前转场）。</summary>
    public bool WasMacroTeleportedLastFrame { get; private set; }

    /// <summary>本帧由宏观 SetPos 实际执行传送的目标坐标；本帧未触发传送时为 null。</summary>
    public Vector3? LastTeleportDestination3D { get; private set; }

    /// <summary>连续被读条保护阻塞移动的次数（供上游打破法系连续硬读条饥饿活锁）。</summary>
    public int ConsecutiveCastHoldCount { get; private set; }

    /// <summary>是否建议战斗调度器暂缓新硬读条以完成当前紧迫移位。</summary>
    public bool ShouldHoldCastsForMovement { get; private set; }

    /// <summary>会话/运动归属代次；Reset 或归属释放时递增，供起步锁存识别换代。</summary>
    public int SessionGeneration { get; private set; }

    /// <summary>本帧是否存在合法自动移动请求（micro/战斗走位/宏观寻路，不含仅原地持锁）。</summary>
    public bool HasActiveMovementRequest { get; private set; }

    /// <summary>本帧自动移动请求的身份键（目标点量化 + 类型/原因）；无请求时为 0，供起步锁存识别同一次请求。</summary>
    public int ActiveMovementRequestKey { get; private set; }

    /// <summary>当前是否由玩家手动移动接管（含手动释放迟滞）。</summary>
    public bool IsManualTakeoverActive => LastDecision.Owner == MovementOwner.UserManualOverride
        || LastLockReason is MovementLockReason.ManualOverride or MovementLockReason.ManualHysteresis;

    // Combat actions can run before this frame's movement arbitration.
    internal bool HasLiveManualInput() => _movement.IsManualMovementActive();

    /// <summary>最近一次玩家手动移动接管（含释放迟滞）结束时的单调时间戳（秒；未发生过时为负无穷）。</summary>
    public float LastManualOverrideEndedSec => _lastManualOverrideEndedSec;

    /// <summary>判断当前是否仍处于玩家手动接管期或释放后的稳定保护窗（<paramref name="settleSec"/> 秒）内。</summary>
    public bool IsInPostManualWindow(float nowSec, float settleSec)
    {
        if (IsManualTakeoverActive)
            return true;
        if (!float.IsFinite(_lastManualOverrideEndedSec) || !float.IsFinite(nowSec) || !float.IsFinite(settleSec) || settleSec <= 0f)
            return false;
        return nowSec >= _lastManualOverrideEndedSec && (nowSec - _lastManualOverrideEndedSec) < settleSec;
    }

    /// <summary>宏观寻路当前是否仅到达吸附/回拉短停点而未达原始目标。</summary>
    public bool IsMacroArrivedShort => _macroController.IsArrivedShort;

    /// <summary>宏观寻路当前连续失败次数。</summary>
    public int MacroConsecutiveFailures => _macroController.ConsecutiveFailures;

    /// <summary>当前宏观寻路阻塞分类（严格区分外部合法抢占与宏导航自身态）。</summary>
    public MovementMacroBlockKind MacroBlockKind => ComputeMacroBlockKind();

    /// <summary>生成当帧零分配宏观导航只读回执快照。</summary>
    public MovementMacroFeedback GetMacroFeedback() =>
        new(
            BlockKind: ComputeMacroBlockKind(),
            IsMacroArrivedShort: IsMacroArrivedShort,
            MacroConsecutiveFailures: MacroConsecutiveFailures,
            WasMacroDrivingMovement: WasMacroDrivingMovement,
            ShouldHoldCastsForMovement: ShouldHoldCastsForMovement,
            WasMacroTeleported: WasMacroTeleportedLastFrame);
    /// <summary>Arrival deadband radius clamped to [0.25, 0.40] yalms.</summary>
    public float ArrivalDeadbandYalms
    {
        get => _arrivalDeadbandYalms;
        set => _arrivalDeadbandYalms = float.IsFinite(value)
            ? Math.Clamp(value, MinArrivalDeadbandYalms, MaxArrivalDeadbandYalms)
            : DefaultArrivalDeadbandYalms;
    }

    /// <summary>Manual override release hysteresis in seconds.</summary>
    public float UserOverrideHysteresisSec
    {
        get => _userOverrideHysteresisSec;
        set => _userOverrideHysteresisSec = float.IsFinite(value) ? Math.Clamp(value, 0f, 3.0f) : DefaultUserOverrideHysteresisSec;
    }

    /// <summary>Micro hold duration after hazard clear in seconds.</summary>
    public float MicroHoldAfterClearSec
    {
        get => _microHoldAfterClearSec;
        set => _microHoldAfterClearSec = float.IsFinite(value) ? Math.Clamp(value, 0f, 3.0f) : DefaultMicroHoldAfterClearSec;
    }

    /// <summary>Resets arbitration state and immediately stops all automated movement.</summary>
    public void Reset()
    {
        _movement.Stop();
        ReleaseMacroTarget();
        ReleaseCombatNavexTarget();
        _owner = MovementOwner.None;
        _userOverrideUntilSec = float.NegativeInfinity;
        _lastManualOverrideEndedSec = float.NegativeInfinity;
        _microHoldUntilSec = float.NegativeInfinity;
        _lastSetPosSec = float.NegativeInfinity;
        _lastSetPosWasHoldPosition = false;
        _lastSetPosHoldDestination3D = Vector3.Zero;
        ResetStopFlushAndCastHoldState();
        WasMacroDrivingMovement = false;
        WasMacroTeleportedLastFrame = false;
        LastTeleportDestination3D = null;
        LastDecision = default;
        LastLockReason = MovementLockReason.Idle;
        IsStopFlushActive = false;
        IsInTransitLockout = false;
        LastTransitLandedAtMs = 0L;
        TransitLockoutRemainingSec = 0f;
        _channelFreezeActive = false;
        _channelFreezeAtMs = long.MinValue;
        _pendingCastFreezeActive = false;
        _pendingCastFreezeAtMs = long.MinValue;
        HasActiveMovementRequest = false;
        ActiveMovementRequestKey = 0;
        SessionGeneration++;
    }

    /// <summary>
    /// Immediately releases micro-solver ownership without disturbing manual input or macro navigation.
    /// Safe to call on a mid-fight <c>ControlMovement</c> toggle off edge.
    /// </summary>
    public void ReleaseMicroOwnership()
    {
        if (_owner != MovementOwner.MicroSolver)
            return;

        _movement.Stop();
        _owner = MovementOwner.None;
        _microHoldUntilSec = float.NegativeInfinity;
        LastDecision = default;
        LastLockReason = MovementLockReason.Idle;
        IsStopFlushActive = false;
        IsInTransitLockout = false;
        LastTransitLandedAtMs = 0L;
        TransitLockoutRemainingSec = 0f;
    }

    /// <summary>微观避险当前是否正处于脱险后的短时保锁迟滞期内（只读查询，零分配）。</summary>
    public bool IsMicroHoldActive(float nowSec) =>
        _owner == MovementOwner.MicroSolver && (_microHoldUntilSec - nowSec) > 1e-4f;

    /// <summary>
    /// 立即撤销战斗走位导航计划并在当前归属为战斗走位时立刻停步，绝不干扰活跃的微观避险或手动覆写。
    /// </summary>
    public void ReleaseCombatPositioningOwnership()
    {
        ReleaseCombatNavexTarget();
        if (_owner != MovementOwner.CombatPositioning)
            return;

        _movement.Stop();
        ResetStopFlushAndCastHoldState();
        _owner = MovementOwner.None;
        LastDecision = default;
        LastLockReason = MovementLockReason.Idle;
    }

    /// <summary>
    /// 立即撤销宏观导航计划并在当前归属为宏观寻路时立刻停步，绝不干扰活跃的微观避险或手动覆写。
    /// </summary>
    public void ReleaseMacroOwnership()
    {
        ReleaseMacroTarget();
        if (_owner != MovementOwner.MacroNavex)
            return;

        _movement.Stop();
        _owner = MovementOwner.None;
        WasMacroDrivingMovement = false;
        WasMacroTeleportedLastFrame = false;
        LastTeleportDestination3D = null;
        _lastSetPosWasHoldPosition = false;
        _lastSetPosHoldDestination3D = Vector3.Zero;
        ResetStopFlushAndCastHoldState();
        LastDecision = default;
        LastLockReason = MovementLockReason.Idle;
    }

    /// <summary>Executes single-frame movement and facing arbitration.</summary>
    public MovementArbiterDecision Update(
        Vector3 playerPos3D,
        in MicroMovementRequest micro,
        in MacroMovementRequest macro,
        float nowSec,
        bool isCastingOutsideSlidecast = false,
        float gcdRemainingMs = float.PositiveInfinity) =>
        Update(
            playerPos3D,
            in micro,
            CombatPositioningRequest.None,
            in macro,
            nowSec,
            isCastingOutsideSlidecast,
            gcdRemainingMs);

    /// <summary>
    /// Executes single-frame movement and facing arbitration enforcing strict priority:
    /// <c>UserManualOverride</c> &gt; <c>TransitLockout</c> &gt; <c>MicroSolver</c> &gt; <c>ExternalFacing</c> &gt; <c>CombatPositioning</c> &gt; <c>MacroNavex</c> &gt; <c>Idle</c>.
    /// </summary>
    public MovementArbiterDecision Update(
        Vector3 playerPos3D,
        in MicroMovementRequest micro,
        in CombatPositioningRequest combatPositioning,
        in MacroMovementRequest macro,
        float nowSec,
        bool isCastingOutsideSlidecast = false,
        float gcdRemainingMs = float.PositiveInfinity,
        bool needStopBeforeNextCast = false,
        int stopFlushMarginMs = DefaultStopFlushMarginMs,
        int plannedNextCastMs = 0,
        bool isAirborneOrTransit = false,
        float transitLockRemainingSec = 0f,
        long lastTransitLandedAtMs = 0L,
        in ExternalFacingRequest externalFacing = default,
        bool isChannelFreezeActive = false,
        bool inCombat = false,
        bool combatStateKnown = true)
    {
        IsStopFlushActive = false;
        WasMacroDrivingMovement = false;
        WasMacroTeleportedLastFrame = false;
        LastTeleportDestination3D = null;
        HasActiveMovementRequest = micro.IsActive || combatPositioning.IsActive || macro.IsActive;
        ActiveMovementRequestKey = HasActiveMovementRequest
            ? ComputeMovementRequestKey(in micro, in combatPositioning, in macro)
            : 0;
        IsInTransitLockout = isAirborneOrTransit;
        TransitLockoutRemainingSec = isAirborneOrTransit && float.IsFinite(transitLockRemainingSec)
            ? MathF.Max(0f, transitLockRemainingSec)
            : 0f;
        if (lastTransitLandedAtMs > LastTransitLandedAtMs)
            LastTransitLandedAtMs = lastTransitLandedAtMs;

        // 1. Highest priority: user manual movement input + hysteresis lock.
        if (_movement.IsManualMovementActive())
        {
            _userOverrideUntilSec = nowSec + _userOverrideHysteresisSec;
            _lastManualOverrideEndedSec = nowSec;
            _movement.Stop();
            _macroController.NotifyArbitrationPreempted();
            _combatNavexController.NotifyArbitrationPreempted();
            ResetStopFlushAndCastHoldState();
            _owner = MovementOwner.UserManualOverride;
            return Record(new MovementArbiterDecision(
                _owner,
                LocalMovementActive: false,
                WithinArrivalDeadband: false,
                RemainingHysteresisSec: _userOverrideHysteresisSec), MovementLockReason.ManualOverride);
        }

        if (_owner == MovementOwner.UserManualOverride && nowSec < _userOverrideUntilSec)
        {
            _lastManualOverrideEndedSec = nowSec;
            _movement.Stop();
            ResetStopFlushAndCastHoldState();
            return Record(new MovementArbiterDecision(
                _owner,
                LocalMovementActive: false,
                WithinArrivalDeadband: false,
                RemainingHysteresisSec: MathF.Max(0f, _userOverrideUntilSec - nowSec)), MovementLockReason.ManualHysteresis);
        }

        if (_owner == MovementOwner.UserManualOverride)
        {
            _lastManualOverrideEndedSec = nowSec;
            _owner = MovementOwner.None;
        }

        // A lock preempts walking, facing and jumps, including direct and fallback requests.
        var hasRequest = micro.IsActive || micro.HoldPosition || micro.LockedFacingRad.HasValue
            || combatPositioning.IsActive || macro.IsActive || externalFacing.IsActive;
        if (isAirborneOrTransit || ((hasRequest || _movement.IsOverrideActive) && _movement.IsMovementLocked()))
        {
            _movement.Stop();
            _macroController.NotifyArbitrationPreempted();
            _combatNavexController.NotifyArbitrationPreempted();
            _microHoldUntilSec = float.NegativeInfinity;
            ResetStopFlushAndCastHoldState();
            _owner = MovementOwner.TransitLockout;
            return Record(new MovementArbiterDecision(
                MovementOwner.TransitLockout,
                LocalMovementActive: false,
                WithinArrivalDeadband: false,
                RemainingHysteresisSec: TransitLockoutRemainingSec),
                isAirborneOrTransit ? MovementLockReason.AirborneOrTransit : MovementLockReason.GameControl);
        }

        if (_owner == MovementOwner.TransitLockout)
            _owner = MovementOwner.None;

        var wantsFacing = micro.LockedFacingRad is { } faceRad && float.IsFinite(faceRad);
        var hasValidExternalFacing = externalFacing.IsActive && float.IsFinite(externalFacing.FacingRadians);
        var hasCombatPositioning = combatPositioning.IsActive || combatPositioning.SuppressMacroFallback;
        var floorDecision = EvaluateMicroFloorDecision(in macro, in micro, hasCombatPositioning, inCombat, combatStateKnown);
        var effectiveRequiresVerifiedPath = floorDecision.RequireVerifiedPath;
        var effectiveHoldPosition = !floorDecision.SuppressIdleFloorHold
            && (micro.HoldPosition || floorDecision.ForceHoldPosition);
        var effectiveHasActiveHazard = !floorDecision.ForceHoldPosition && micro.HasActiveHazard;
        var wantsHold = !floorDecision.SuppressIdleFloorHold
            && (effectiveHoldPosition || (micro.IsTurretMode && effectiveHasActiveHazard && !micro.IsActive));
        // 没有有效目的地时保守停步，不为一条地面约束续期避险锁。
        var noRoute = effectiveRequiresVerifiedPath && !hasCombatPositioning
            && (!macro.IsActive || !IsFiniteVector3(macro.Destination3D));
        var wantsMicro = micro.IsActive || wantsFacing || wantsHold || noRoute;
        var holdAfterClearSec = micro.IsTurretMode ? DefaultTurretMicroHoldAfterClearSec : _microHoldAfterClearSec;

        // 2. Micro solver movement, hold-position, or facing lock preempts combat positioning and macro navigation on the same frame
        //    (all movement is executed locally via IMemApiMovement, so no handover wait is needed).
        if (wantsMicro)
        {
            ResetStopFlushAndCastHoldState();
            if (!macro.IsActive)
                ReleaseMacroTarget();
            else if (_owner == MovementOwner.MacroNavex)
                _macroController.NotifyArbitrationPreempted();

            if (!combatPositioning.IsActive)
                ReleaseCombatNavexTarget();
            else if (_owner == MovementOwner.CombatPositioning)
                _combatNavexController.NotifyArbitrationPreempted();

            var armsMicroHold = effectiveHasActiveHazard
                || (micro.IsActive && HorizontalDistance(playerPos3D, micro.TargetPoint3D) > ResolveMicroDeadband(in micro));
            if (_owner != MovementOwner.MicroSolver)
            {
                _owner = MovementOwner.MicroSolver;
                _microHoldUntilSec = armsMicroHold ? nowSec + holdAfterClearSec : float.NegativeInfinity;
            }

            if (effectiveHasActiveHazard)
                _microHoldUntilSec = MathF.Max(_microHoldUntilSec, nowSec + holdAfterClearSec);

            return DriveMicroMovement(
                playerPos3D,
                in micro,
                effectiveHasActiveHazard,
                nowSec,
                holdAfterClearSec,
                isCastingOutsideSlidecast,
                isChannelFreezeActive,
                gcdRemainingMs,
                in externalFacing);
        }

        // 3. Active hazard while stationary keeps ownership briefly without issuing fake movement.
        if (_owner == MovementOwner.MicroSolver)
        {
            if (effectiveHasActiveHazard && !floorDecision.SuppressIdleFloorHold)
                _microHoldUntilSec = MathF.Max(_microHoldUntilSec, nowSec + holdAfterClearSec);

            var remainingHold = _microHoldUntilSec - nowSec;
            if (remainingHold > 1e-4f)
            {
                _movement.Stop();
                var extFaceApplied = false;
                if (hasValidExternalFacing)
                {
                    _movement.SetFacing(externalFacing.FacingRadians);
                    extFaceApplied = true;
                }
                return Record(new MovementArbiterDecision(
                    MovementOwner.MicroSolver,
                    LocalMovementActive: false,
                    WithinArrivalDeadband: true,
                    RemainingHysteresisSec: remainingHold,
                    FacingApplied: extFaceApplied), MovementLockReason.MicroHoldClear);
            }

            _movement.Stop();
            _owner = MovementOwner.None;
        }

        // 3.5. External facing lock (e.g. timeline FaceAway): strictly below UserManual & MicroSolver, above CombatPositioning & MacroNavex.
        if (hasValidExternalFacing && externalFacing.SuppressMovementWhileLocked)
        {
            if (!macro.IsActive)
                ReleaseMacroTarget();
            else if (_owner == MovementOwner.MacroNavex)
                _macroController.NotifyArbitrationPreempted();
            if (!combatPositioning.IsActive)
                ReleaseCombatNavexTarget();
            else if (_owner == MovementOwner.CombatPositioning)
                _combatNavexController.NotifyArbitrationPreempted();
            _movement.Stop();
            _movement.SetFacing(externalFacing.FacingRadians);
            ResetStopFlushAndCastHoldState();
            _owner = MovementOwner.None;
            return Record(new MovementArbiterDecision(
                MovementOwner.None,
                LocalMovementActive: false,
                WithinArrivalDeadband: true,
                RemainingHysteresisSec: 0f,
                FacingApplied: true), MovementLockReason.ExternalFacing);
        }

        // 4. In-combat positioning / engagement (strictly between MicroSolver and MacroNavex; uses isolated Navex controller).
        if (hasCombatPositioning)
        {
            if (_owner == MovementOwner.MacroNavex)
                _macroController.NotifyArbitrationPreempted();

            _owner = MovementOwner.CombatPositioning;

            if (!combatPositioning.IsActive)
            {
                ReleaseCombatNavexTarget();
                _movement.Stop();
                ResetStopFlushAndCastHoldState();
                var extFaceApplied = false;
                if (hasValidExternalFacing)
                {
                    _movement.SetFacing(externalFacing.FacingRadians);
                    extFaceApplied = true;
                }
                return Record(new MovementArbiterDecision(
                    MovementOwner.CombatPositioning,
                    LocalMovementActive: false,
                    WithinArrivalDeadband: true,
                    RemainingHysteresisSec: 0f,
                    FacingApplied: extFaceApplied), MovementLockReason.CombatPositioningHold);
            }

            return DriveCombatPositioning(
                playerPos3D,
                in combatPositioning,
                effectiveRequiresVerifiedPath,
                nowSec,
                isCastingOutsideSlidecast || isChannelFreezeActive,
                gcdRemainingMs,
                needStopBeforeNextCast,
                stopFlushMarginMs,
                plannedNextCastMs,
                in externalFacing);
        }

        // 5. Macro navigation (Navex waypoint planning or degraded straight line), executed 100% locally.
        if (macro.IsActive)
        {
            ReleaseCombatNavexTarget();
            _owner = MovementOwner.MacroNavex;

            if (isCastingOutsideSlidecast || isChannelFreezeActive)
            {
                _macroController.PollPendingPlanOnly(playerPos3D, nowSec);
                _movement.Stop();
                RecordCastHoldFrame(nowSec);
                return Record(new MovementArbiterDecision(
                    MovementOwner.MacroNavex,
                    LocalMovementActive: false,
                    WithinArrivalDeadband: false,
                    RemainingHysteresisSec: 0f), MovementLockReason.MacroCastHold);
            }

            ClearCastHoldFrame();
            var stopDistance = MacroNavexController.ClampTolerance(MathF.Max(_arrivalDeadbandYalms, macro.StopDistanceYalms));
            if (macro.UsesSetPos)
            {
                ReleaseMacroTarget();

                // 存在显式方向向量（如步行穿门 DirectMoveDurationSec / 轻推）时严禁 SetPos 到合成远点，回退原生方向直行。
                var hasSetPosDirectDir = IsFiniteVector3(macro.DirectMoveDirection3D)
                    && macro.DirectMoveDirection3D.LengthSquared() > 1e-6f;
                if (hasSetPosDirectDir)
                {
                    if (effectiveRequiresVerifiedPath)
                    {
                        _movement.Stop();
                        return Record(new MovementArbiterDecision(_owner, false, false, 0f), MovementLockReason.MacroDirect);
                    }

                    _movement.MoveInDirection(macro.DirectMoveDirection3D);
                    var fallbackMoving = _movement.IsOverrideActive;
                    WasMacroDrivingMovement = fallbackMoving;
                    if (fallbackMoving)
                        ResetStopFlushAndCastHoldState();

                    var fallbackFaceApplied = false;
                    if (!fallbackMoving && hasValidExternalFacing)
                    {
                        _movement.SetFacing(externalFacing.FacingRadians);
                        fallbackFaceApplied = true;
                    }

                    return Record(new MovementArbiterDecision(
                        MovementOwner.MacroNavex,
                        LocalMovementActive: fallbackMoving,
                        WithinArrivalDeadband: false,
                        RemainingHysteresisSec: 0f,
                        FacingApplied: fallbackFaceApplied), MovementLockReason.MacroDirect);
                }

                if (!IsFiniteVector3(playerPos3D) || !IsFiniteVector3(macro.Destination3D))
                {
                    _movement.Stop();
                    return Record(new MovementArbiterDecision(
                        MovementOwner.MacroNavex,
                        LocalMovementActive: false,
                        WithinArrivalDeadband: false,
                        RemainingHysteresisSec: 0f), MovementLockReason.MacroSetPos);
                }

                var isSetPosHover = macro.TravelMode == MacroTravelMode.SetPosHover;
                var maxArrivalHeightDelta = isSetPosHover
                    ? HoldPositionVerticalDeadbandYalms
                    : MacroNavexController.MaxArrivalHeightDeltaYalms;
                var withinSetPosArrival = HorizontalDistance(playerPos3D, macro.Destination3D) <= stopDistance
                    && MathF.Abs(playerPos3D.Y - macro.Destination3D.Y) <= maxArrivalHeightDelta;
                if (withinSetPosArrival)
                {
                    _movement.Stop();
                    ResetStopFlushAndCastHoldState();
                    var arrivedFaceApplied = false;
                    if (hasValidExternalFacing)
                    {
                        _movement.SetFacing(externalFacing.FacingRadians);
                        arrivedFaceApplied = true;
                    }

                    return Record(new MovementArbiterDecision(
                        MovementOwner.MacroNavex,
                        LocalMovementActive: false,
                        WithinArrivalDeadband: true,
                        RemainingHysteresisSec: 0f,
                        FacingApplied: arrivedFaceApplied), MovementLockReason.MacroSetPos);
                }

                var cooldownSec = float.IsFinite(macro.SetPosCooldownSec)
                    ? Math.Clamp(macro.SetPosCooldownSec, MinSetPosCooldownSec, MaxSetPosCooldownSec)
                    : DefaultSetPosCooldownSec;
                // 高空持位抗重力重钉同一锚点时收紧冷却上限防止自由落体；从高空持位切换回地面落点时立即放行落地，避免悬空带战斗态下坠。
                var isHoldRepin = isSetPosHover
                    && _lastSetPosWasHoldPosition
                    && HorizontalDistance(macro.Destination3D, _lastSetPosHoldDestination3D) <= stopDistance
                    && MathF.Abs(macro.Destination3D.Y - _lastSetPosHoldDestination3D.Y) <= HoldPositionVerticalDeadbandYalms;
                var isExitingHoldPosition = _lastSetPosWasHoldPosition && !isSetPosHover;
                var effectiveCooldownSec = isExitingHoldPosition
                    ? 0f
                    : isHoldRepin
                        ? MathF.Min(cooldownSec, HoldPositionRepinMaxCooldownSec)
                        : cooldownSec;
                if (effectiveCooldownSec > 0f
                    && float.IsFinite(nowSec)
                    && !float.IsNegativeInfinity(_lastSetPosSec)
                    && nowSec >= _lastSetPosSec
                    && (nowSec - _lastSetPosSec) < effectiveCooldownSec)
                {
                    _movement.Stop();
                    return Record(new MovementArbiterDecision(
                        MovementOwner.MacroNavex,
                        LocalMovementActive: false,
                        WithinArrivalDeadband: false,
                        RemainingHysteresisSec: 0f), MovementLockReason.MacroSetPos);
                }

                // SetPos 模式下忽略看门狗 DeflectDirection3D 与 ShouldJump，避免侧偏跳崖。
                if (_movement.TrySetPosition(macro.Destination3D))
                {
                    _lastSetPosSec = float.IsFinite(nowSec) ? nowSec : 0f;
                    _lastSetPosWasHoldPosition = isSetPosHover;
                    _lastSetPosHoldDestination3D = isSetPosHover ? macro.Destination3D : Vector3.Zero;
                    LastTeleportDestination3D = macro.Destination3D;
                    WasMacroDrivingMovement = true;
                    WasMacroTeleportedLastFrame = true;
                    ResetStopFlushAndCastHoldState();
                    var teleportFaceApplied = false;
                    if (hasValidExternalFacing)
                    {
                        _movement.SetFacing(externalFacing.FacingRadians);
                        teleportFaceApplied = true;
                    }

                    return Record(new MovementArbiterDecision(
                        MovementOwner.MacroNavex,
                        LocalMovementActive: false,
                        WithinArrivalDeadband: false,
                        RemainingHysteresisSec: 0f,
                        FacingApplied: teleportFaceApplied,
                        TeleportApplied: true), MovementLockReason.MacroSetPos);
                }

                _movement.Stop();
                return Record(new MovementArbiterDecision(
                    MovementOwner.MacroNavex,
                    LocalMovementActive: false,
                    WithinArrivalDeadband: false,
                    RemainingHysteresisSec: 0f), MovementLockReason.MacroSetPos);
            }
            var fallbackAutoSlopeToVerifiedNavex = macro.IsAutoSlopeDirect
                && effectiveRequiresVerifiedPath;
            if (macro.BypassesNavmesh && !fallbackAutoSlopeToVerifiedNavex)
            {
                ReleaseMacroTarget();
                if (effectiveRequiresVerifiedPath)
                {
                    // 显式 DirectWalk 节点在存疑地面禁止直走，由流程继续计时至超时退出。
                    _movement.Stop();
                    return Record(new MovementArbiterDecision(_owner, false, false, 0f), MovementLockReason.MacroDirect);
                }

                var withinDeadband = false;
                var hasDirectDir = IsFiniteVector3(macro.DirectMoveDirection3D)
                    && macro.DirectMoveDirection3D.LengthSquared() > 1e-6f;
                var hasDeflectDir = !hasDirectDir
                    && IsFiniteVector3(macro.DeflectDirection3D)
                    && macro.DeflectDirection3D.LengthSquared() > 1e-6f;
                if (hasDirectDir)
                {
                    _movement.MoveInDirection(macro.DirectMoveDirection3D);
                }
                else if (hasDeflectDir)
                {
                    _movement.MoveInDirection(macro.DeflectDirection3D);
                }
                else if (!IsFiniteVector3(playerPos3D) || !IsFiniteVector3(macro.Destination3D))
                {
                    _movement.Stop();
                    WasMacroDrivingMovement = false;
                    return Record(new MovementArbiterDecision(
                        MovementOwner.MacroNavex,
                        LocalMovementActive: false,
                        WithinArrivalDeadband: false,
                        RemainingHysteresisSec: 0f), MovementLockReason.MacroDirect);
                }
                else if (HorizontalDistance(playerPos3D, macro.Destination3D) <= stopDistance)
                {
                    _movement.Stop();
                    withinDeadband = true;
                }
                else
                {
                    _movement.MoveTowards(macro.Destination3D, stopDistance);
                }

                if (macro.ShouldJump)
                    _movement.TryJump();

                var directLocalMoving = _movement.IsOverrideActive;
                WasMacroDrivingMovement = directLocalMoving;
                if (directLocalMoving)
                    ResetStopFlushAndCastHoldState();

                var directExtFaceApplied = false;
                if (!directLocalMoving && hasValidExternalFacing)
                {
                    _movement.SetFacing(externalFacing.FacingRadians);
                    directExtFaceApplied = true;
                }

                return Record(new MovementArbiterDecision(
                    MovementOwner.MacroNavex,
                    LocalMovementActive: directLocalMoving,
                    WithinArrivalDeadband: withinDeadband,
                    RemainingHysteresisSec: 0f,
                    FacingApplied: directExtFaceApplied), MovementLockReason.MacroDirect);
            }
            var step = effectiveRequiresVerifiedPath
                ? _macroController.FollowVerifiedWaypoints(playerPos3D, macro.Destination3D, stopDistance, macro.ForceReplan, nowSec)
                : _macroController.Follow(playerPos3D, macro.Destination3D, stopDistance, macro.ForceReplan, nowSec);

            if (step.Status == MacroNavigationStatus.Arrived)
            {
                _movement.Stop();
                ResetStopFlushAndCastHoldState();
                return Record(new MovementArbiterDecision(
                    MovementOwner.MacroNavex,
                    LocalMovementActive: false,
                    WithinArrivalDeadband: true,
                    RemainingHysteresisSec: 0f), MovementLockReason.MacroNavex);
            }

            if (!effectiveRequiresVerifiedPath && macro.DeflectDirection3D.LengthSquared() > 1e-6f
                && step.Status is MacroNavigationStatus.Moving
                    or MacroNavigationStatus.Planning
                    or MacroNavigationStatus.DegradedStraightLine
                    or MacroNavigationStatus.Failed
                    or MacroNavigationStatus.PartialArrived)
            {
                var deflectDir = ResolveMacroDeflectDirection(playerPos3D, macro.DeflectDirection3D, in step);
                _movement.MoveInDirection(deflectDir);
            }
            else if (step.Status == MacroNavigationStatus.Moving && step.NextWaypoint is { } nextWaypoint)
            {
                DriveWaypoint(nextWaypoint, step.IsFinalWaypoint, macro.Destination3D, stopDistance);
            }
            else if ((step.IsDegraded || ShouldFallbackStraightLineOnRepeatedNavexFailure(in step, playerPos3D, macro.Destination3D, stopDistance))
                && !effectiveRequiresVerifiedPath)
            {
                _movement.MoveTowards(macro.Destination3D, stopDistance);
            }
            else
            {
                _movement.Stop();
            }

            if (macro.ShouldJump && !effectiveRequiresVerifiedPath)
                _movement.TryJump();

            var localMoving = _movement.IsOverrideActive;
            WasMacroDrivingMovement = localMoving;
            if (localMoving)
                ResetStopFlushAndCastHoldState();

            var extFaceApplied = false;
            if (!localMoving && hasValidExternalFacing)
            {
                _movement.SetFacing(externalFacing.FacingRadians);
                extFaceApplied = true;
            }

            return Record(new MovementArbiterDecision(
                MovementOwner.MacroNavex,
                LocalMovementActive: localMoving,
                WithinArrivalDeadband: false,
                RemainingHysteresisSec: 0f,
                FacingApplied: extFaceApplied), MovementLockReason.MacroNavex);
        }

        // 6. Idle: release all movement overrides and any pending plan started by this arbiter.
        ReleaseMacroTarget();
        ReleaseCombatNavexTarget();
        _movement.Stop();
        ResetStopFlushAndCastHoldState();
        _owner = MovementOwner.None;
        var idleFaceApplied = false;
        if (hasValidExternalFacing)
        {
            _movement.SetFacing(externalFacing.FacingRadians);
            idleFaceApplied = true;
        }
        return Record(new MovementArbiterDecision(
            MovementOwner.None,
            LocalMovementActive: false,
            WithinArrivalDeadband: true,
            RemainingHysteresisSec: 0f,
            FacingApplied: idleFaceApplied), idleFaceApplied ? MovementLockReason.ExternalFacing : MovementLockReason.Idle);
    }

    private bool ShouldFallbackStraightLineOnRepeatedNavexFailure(
        in MacroNavigationStep step,
        Vector3 playerPos3D,
        Vector3 destination3D,
        float stopDistance) =>
        step.Status == MacroNavigationStatus.Failed
        && _macroController.ConsecutiveFailures >= 2
        && IsFiniteVector3(playerPos3D)
        && IsFiniteVector3(destination3D)
        && MathF.Abs(destination3D.Y - playerPos3D.Y) <= MacroNavexController.MaxConnectedSlopeHeightDeltaYalms
        && HorizontalDistance(playerPos3D, destination3D) > stopDistance;

    private static Vector3 ResolveMacroDeflectDirection(Vector3 playerPos3D, Vector3 rawDeflectDir, in MacroNavigationStep step)
    {
        if (step.Status != MacroNavigationStatus.Moving || step.NextWaypoint is not { } nextWaypoint)
            return rawDeflectDir;

        var toWp = new Vector2(nextWaypoint.X - playerPos3D.X, nextWaypoint.Z - playerPos3D.Z);
        var toWpLenSq = toWp.LengthSquared();
        if (!float.IsFinite(toWpLenSq) || toWpLenSq <= 1e-6f)
            return rawDeflectDir;

        var rawXZ = new Vector2(rawDeflectDir.X, rawDeflectDir.Z);
        var rawLenSq = rawXZ.LengthSquared();
        if (!float.IsFinite(rawLenSq) || rawLenSq <= 1e-6f)
            return rawDeflectDir;

        // 原始直线偏转若指向下一路点的反方向（点积 < 0，例如隔墙指向远端终点），改为相对下一路点偏转 ±35°。
        if (Vector2.Dot(rawXZ, toWp) >= 0f)
            return rawDeflectDir;

        const float WaypointDeflectAngleRad = 0.61f;
        var wpUnit = toWp / MathF.Sqrt(toWpLenSq);
        var cross = (wpUnit.X * rawXZ.Y) - (wpUnit.Y * rawXZ.X);
        var sideSign = cross < 0f ? -1f : 1f;
        var angle = sideSign * WaypointDeflectAngleRad;
        var cos = MathF.Cos(angle);
        var sin = MathF.Sin(angle);
        return new Vector3(
            (wpUnit.X * cos) - (wpUnit.Y * sin),
            0f,
            (wpUnit.X * sin) + (wpUnit.Y * cos));
    }

    private MovementArbiterDecision DriveCombatPositioning(
        Vector3 playerPos3D,
        in CombatPositioningRequest request,
        bool requiresVerifiedPath,
        float nowSec,
        bool isCastingOutsideSlidecast,
        float gcdRemainingMs,
        bool needStopBeforeNextCast,
        int stopFlushMarginMs,
        int plannedNextCastMs,
        in ExternalFacingRequest externalFacing)
    {
        var hasValidExternalFacing = externalFacing.IsActive && float.IsFinite(externalFacing.FacingRadians);

        if (request.RequireCastProtection || requiresVerifiedPath)
        {
            // 超距与视线受阻明确无法施法，豁免 StopFlush；其余场景若 GCD 归零后连续停步超过 150ms 仍未起读，自动破锁放行移动。
            var exemptFromStopFlush = string.Equals(request.Reason, "out_of_range", StringComparison.Ordinal)
                || string.Equals(request.Reason, "los_blocked", StringComparison.Ordinal);

            if (!exemptFromStopFlush
                && !isCastingOutsideSlidecast
                && EvaluateCombatStopFlushWithTimeout(needStopBeforeNextCast, plannedNextCastMs, gcdRemainingMs, stopFlushMarginMs, nowSec))
            {
                _movement.Stop();
                IsStopFlushActive = true;
                return Record(new MovementArbiterDecision(
                    MovementOwner.CombatPositioning,
                    LocalMovementActive: false,
                    WithinArrivalDeadband: false,
                    RemainingHysteresisSec: 0f,
                    StopFlushActive: true), MovementLockReason.MicroStopFlush);
            }

            if (isCastingOutsideSlidecast)
            {
                _combatNavexController.PollPendingPlanOnly(playerPos3D, nowSec);
                _movement.Stop();
                _stopFlushStartedSec = float.NegativeInfinity;
                _stopFlushTimedOutUntilSec = float.NegativeInfinity;
                RecordCastHoldFrame(nowSec);
                return Record(new MovementArbiterDecision(
                    MovementOwner.CombatPositioning,
                    LocalMovementActive: false,
                    WithinArrivalDeadband: false,
                    RemainingHysteresisSec: 0f), MovementLockReason.CombatPositioningCastHold);
            }
        }

        ClearCastHoldFrame();
        var stopDistance = MacroNavexController.ClampTolerance(MathF.Max(_arrivalDeadbandYalms, request.ArrivalToleranceYalms));
        if (request.PreferNavex || requiresVerifiedPath)
        {
            var step = requiresVerifiedPath
                ? _combatNavexController.FollowVerifiedWaypoints(playerPos3D, request.Destination3D, stopDistance, forceReplan: false, nowSec)
                : _combatNavexController.Follow(playerPos3D, request.Destination3D, stopDistance, forceReplan: false, nowSec);
            if (step.Status == MacroNavigationStatus.Arrived)
            {
                _movement.Stop();
                ResetStopFlushAndCastHoldState();
                var arrivedFace = false;
                if (hasValidExternalFacing)
                {
                    _movement.SetFacing(externalFacing.FacingRadians);
                    arrivedFace = true;
                }
                return Record(new MovementArbiterDecision(
                    MovementOwner.CombatPositioning,
                    LocalMovementActive: false,
                    WithinArrivalDeadband: true,
                    RemainingHysteresisSec: 0f,
                    FacingApplied: arrivedFace), MovementLockReason.CombatPositioningNavex);
            }

            if (step.Status == MacroNavigationStatus.Moving && step.NextWaypoint is { } nextWaypoint)
            {
                DriveWaypoint(nextWaypoint, step.IsFinalWaypoint, request.Destination3D, stopDistance);
            }
            else if (step.IsDegraded && !requiresVerifiedPath)
            {
                _movement.MoveTowards(request.Destination3D, stopDistance);
            }
            else
            {
                _movement.Stop();
            }

            var navMoving = _movement.IsOverrideActive;
            if (navMoving)
                ResetStopFlushAndCastHoldState(clearTimeoutCooldown: false);

            return Record(new MovementArbiterDecision(
                MovementOwner.CombatPositioning,
                LocalMovementActive: navMoving,
                WithinArrivalDeadband: false,
                RemainingHysteresisSec: 0f), MovementLockReason.CombatPositioningNavex);
        }

        ReleaseCombatNavexTarget();
        var dist = HorizontalDistance(playerPos3D, request.Destination3D);
        if (dist <= stopDistance)
        {
            _movement.Stop();
            ResetStopFlushAndCastHoldState();
            var directArrivedFace = false;
            if (hasValidExternalFacing)
            {
                _movement.SetFacing(externalFacing.FacingRadians);
                directArrivedFace = true;
            }
            return Record(new MovementArbiterDecision(
                MovementOwner.CombatPositioning,
                LocalMovementActive: false,
                WithinArrivalDeadband: true,
                RemainingHysteresisSec: 0f,
                FacingApplied: directArrivedFace), MovementLockReason.CombatPositioningDirect);
        }

        _movement.MoveTowards(request.Destination3D, stopDistance);
        var directMoving = _movement.IsOverrideActive;
        if (directMoving)
            ResetStopFlushAndCastHoldState(clearTimeoutCooldown: false);
        return Record(new MovementArbiterDecision(
            MovementOwner.CombatPositioning,
            LocalMovementActive: directMoving,
            WithinArrivalDeadband: false,
            RemainingHysteresisSec: 0f), MovementLockReason.CombatPositioningDirect);
    }

    private bool EvaluateCombatStopFlushWithTimeout(
        bool needStopBeforeNextCast,
        int plannedNextCastMs,
        float gcdRemainingMs,
        int stopFlushMarginMs,
        float nowSec)
    {
        if (nowSec < _stopFlushTimedOutUntilSec)
            return false;

        if (!ShouldStopFlushBeforeCast(needStopBeforeNextCast, plannedNextCastMs, gcdRemainingMs, stopFlushMarginMs))
        {
            _stopFlushStartedSec = float.NegativeInfinity;
            return false;
        }

        if (float.IsNegativeInfinity(_stopFlushStartedSec))
            _stopFlushStartedSec = nowSec;

        if (gcdRemainingMs <= 1e-3f && (nowSec - _stopFlushStartedSec) >= MaxStopFlushHoldSec)
        {
            _stopFlushStartedSec = float.NegativeInfinity;
            _stopFlushTimedOutUntilSec = nowSec + StopFlushTimeoutCooldownSec;
            return false;
        }

        return true;
    }

    private static bool ShouldStopFlushBeforeCast(
        bool needStopBeforeNextCast,
        int plannedNextCastMs,
        float gcdRemainingMs,
        int stopFlushMarginMs) =>
        needStopBeforeNextCast
        && plannedNextCastMs > 0
        && float.IsFinite(gcdRemainingMs)
        && gcdRemainingMs <= ClampStopFlushMarginMs(stopFlushMarginMs);

    private MovementArbiterDecision Record(MovementArbiterDecision decision, MovementLockReason reason)
    {
        LastDecision = decision;
        LastLockReason = reason;
        return decision;
    }

    private MovementArbiterDecision DriveMicroMovement(
        Vector3 playerPos3D,
        in MicroMovementRequest micro,
        bool effectiveHasActiveHazard,
        float nowSec,
        float holdAfterClearSec,
        bool isCastingOutsideSlidecast,
        bool isChannelFreezeActive,
        float gcdRemainingMs,
        in ExternalFacingRequest externalFacing)
    {
        if (effectiveHasActiveHazard)
            _microHoldUntilSec = MathF.Max(_microHoldUntilSec, nowSec + holdAfterClearSec);

        var hasMicroFacing = micro.LockedFacingRad is { } lockedFacing && float.IsFinite(lockedFacing);
        var hasExternalFacing = externalFacing.IsActive && float.IsFinite(externalFacing.FacingRadians);
        var remaining = MathF.Max(0f, _microHoldUntilSec - nowSec);

        // 刚性朝向优先模式（如凝视/强移即将结算）：本帧禁止发射 MoveTowards，避免 RMIWalk 覆盖 SetFacing。
        if (micro.PreferFacingOverMove && hasMicroFacing)
        {
            _movement.Stop();
            _movement.SetFacing(micro.LockedFacingRad!.Value);
            return Record(new MovementArbiterDecision(
                MovementOwner.MicroSolver,
                LocalMovementActive: false,
                WithinArrivalDeadband: true,
                RemainingHysteresisSec: remaining,
                FacingApplied: true), MovementLockReason.MicroFacing);
        }

        var facingApplied = false;
        if (hasMicroFacing)
        {
            _movement.SetFacing(micro.LockedFacingRad!.Value);
            facingApplied = true;
        }

        if (micro.NeedStopBeforeNextCast
            && micro.PlannedNextCastMs > 0
            && !micro.AllowEmergencyBreak
            && float.IsFinite(gcdRemainingMs)
            && gcdRemainingMs <= ClampStopFlushMarginMs(micro.StopFlushMarginMs))
        {
            _movement.Stop();
            if (!facingApplied && hasExternalFacing)
            {
                _movement.SetFacing(externalFacing.FacingRadians);
                facingApplied = true;
            }
            IsStopFlushActive = true;
            return Record(new MovementArbiterDecision(
                MovementOwner.MicroSolver,
                LocalMovementActive: false,
                WithinArrivalDeadband: false,
                RemainingHysteresisSec: remaining,
                FacingApplied: facingApplied,
                StopFlushActive: true), MovementLockReason.MicroStopFlush);
        }

        if (!micro.IsActive
            || !micro.AllowMoveWhileCasting
            || (isCastingOutsideSlidecast && !micro.AllowEmergencyBreak)
            || (isChannelFreezeActive && !effectiveHasActiveHazard && !micro.AllowEmergencyBreak))
        {
            _movement.Stop();
            if (!facingApplied && hasExternalFacing)
            {
                _movement.SetFacing(externalFacing.FacingRadians);
                facingApplied = true;
            }
            return Record(new MovementArbiterDecision(
                MovementOwner.MicroSolver,
                LocalMovementActive: false,
                WithinArrivalDeadband: true,
                RemainingHysteresisSec: remaining,
                FacingApplied: facingApplied), facingApplied ? MovementLockReason.MicroFacing : MovementLockReason.MicroHoldClear);
        }

        var effectiveDeadband = ResolveMicroDeadband(in micro);
        var dist = HorizontalDistance(playerPos3D, micro.TargetPoint3D);
        if (!float.IsFinite(dist))
        {
            _movement.Stop();
            return Record(new MovementArbiterDecision(
                MovementOwner.MicroSolver,
                LocalMovementActive: false,
                WithinArrivalDeadband: false,
                RemainingHysteresisSec: remaining,
                FacingApplied: facingApplied), facingApplied ? MovementLockReason.MicroFacing : MovementLockReason.MicroHoldClear);
        }
        if (dist <= effectiveDeadband)
        {
            if (IsFiniteVector3(micro.FallbackDirection3D) && micro.FallbackDirection3D.LengthSquared() > 1e-6f)
            {
                _movement.MoveInDirection(micro.FallbackDirection3D);
                return Record(new MovementArbiterDecision(
                    MovementOwner.MicroSolver,
                    LocalMovementActive: _movement.IsOverrideActive,
                    WithinArrivalDeadband: false,
                    RemainingHysteresisSec: remaining,
                    FacingApplied: facingApplied), MovementLockReason.MicroHazard);
            }

            _movement.Stop();
            if (!facingApplied && hasExternalFacing)
            {
                _movement.SetFacing(externalFacing.FacingRadians);
                facingApplied = true;
            }
            return Record(new MovementArbiterDecision(
                MovementOwner.MicroSolver,
                LocalMovementActive: false,
                WithinArrivalDeadband: true,
                RemainingHysteresisSec: remaining,
                FacingApplied: facingApplied), facingApplied ? MovementLockReason.MicroFacing : MovementLockReason.MicroHoldClear);
        }

        _movement.MoveTowards(micro.TargetPoint3D, effectiveDeadband);
        return Record(new MovementArbiterDecision(
            MovementOwner.MicroSolver,
            LocalMovementActive: _movement.IsOverrideActive,
            WithinArrivalDeadband: false,
            RemainingHysteresisSec: remaining,
            FacingApplied: facingApplied), MovementLockReason.MicroHazard);
    }

    private static bool IsFiniteVector3(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static int ComputeMovementRequestKey(
        in MicroMovementRequest micro,
        in CombatPositioningRequest combatPositioning,
        in MacroMovementRequest macro)
    {
        unchecked
        {
            var hash = 17;
            if (micro.IsActive)
            {
                hash = (hash * 31) + 1;
                hash = (hash * 31) + QuantizeYalms(micro.TargetPoint3D.X);
                hash = (hash * 31) + QuantizeYalms(micro.TargetPoint3D.Z);
                hash = (hash * 31) + (micro.IsTurretMode ? 2 : 0);
                hash = (hash * 31) + (micro.AllowEmergencyBreak ? 4 : 0);
                return hash;
            }

            if (combatPositioning.IsActive)
            {
                hash = (hash * 31) + 2;
                hash = (hash * 31) + QuantizeYalms(combatPositioning.Destination3D.X);
                hash = (hash * 31) + QuantizeYalms(combatPositioning.Destination3D.Z);
                hash = (hash * 31) + StringComparer.Ordinal.GetHashCode(combatPositioning.Reason ?? string.Empty);
                hash = (hash * 31) + (combatPositioning.RequireCastProtection ? 8 : 0);
                hash = (hash * 31) + (combatPositioning.PreferNavex ? 16 : 0);
                return hash;
            }

            hash = (hash * 31) + 3;
            hash = (hash * 31) + QuantizeYalms(macro.Destination3D.X);
            hash = (hash * 31) + QuantizeYalms(macro.Destination3D.Z);
            hash = (hash * 31) + QuantizeYalms(macro.DirectMoveDirection3D.X);
            hash = (hash * 31) + QuantizeYalms(macro.DirectMoveDirection3D.Z);
            hash = (hash * 31) + ((int)macro.TravelMode << 5);
            return hash;
        }
    }

    /// <summary>宏观与微观地面约束仲裁的纯函数决策结果（零堆分配）。</summary>
    internal readonly record struct MicroFloorDecision(
        bool RequireVerifiedPath,
        bool ForceHoldPosition,
        bool SuppressIdleFloorHold);

    /// <summary>
    /// 集中判定宏观通行模式与微观地面约束之间的豁免与回退关系（零堆分配，唯一真源）：
    /// <list type="bullet">
    /// <item><c>SetPosTeleport</c> / <c>SetPosHover</c>（无显式方向向量）豁免 <c>IdleFloorOnlyHold</c> 与非战斗/无战斗走位接管的网格核验锁，避免把玩家悬锁在半空。</item>
    /// <item><c>OffMeshTransitionDirect</c>（或携带 <c>DirectMoveDirection3D</c> 的 <c>OffMeshTransitionNavex</c>）在脱战、无战斗走位且无危险时豁免 <c>IdleFloorOnlyHold</c> 与 <c>RequireVerifiedPath</c>。</item>
    /// <item><c>AutoSlopeDirect</c> 在 <c>RequireVerifiedPath</c> 仍生效时由仲裁主路径自动回退至 Navex 核验路点。</item>
    /// <item><c>CombatNavexOnly</c> 仅要求 <c>CombatPositioning</c> 走已核验 Navex 路径；无战斗走位接管时就地持锁停步而不放行给脱战宏导航。</item>
    /// </list>
    /// </summary>
    internal static MicroFloorDecision EvaluateMicroFloorDecision(
        in MacroMovementRequest macro,
        in MicroMovementRequest micro,
        bool hasCombatPositioning,
        bool inCombat = false,
        bool combatStateKnown = true)
    {
        var hasDirectDir = IsFiniteVector3(macro.DirectMoveDirection3D)
            && macro.DirectMoveDirection3D.LengthSquared() > 1e-6f;
        var isSetPosMode = macro.IsActive && macro.UsesSetPos && !hasDirectDir;
        var wantsFacing = micro.LockedFacingRad is { } faceRad && float.IsFinite(faceRad);
        var isOffMeshBypass = macro.IsActive
            && combatStateKnown
            && !inCombat
            && !hasCombatPositioning
            && micro.FloorConstraint != MicroFloorConstraint.CombatNavexOnly
            && (macro.TravelMode == MacroTravelMode.OffMeshTransitionDirect
                || (macro.TravelMode == MacroTravelMode.OffMeshTransitionNavex && hasDirectDir));

        return micro.FloorConstraint switch
        {
            MicroFloorConstraint.IdleFloorOnlyHold =>
                !micro.HasActiveHazard && !micro.IsActive && !wantsFacing && !hasCombatPositioning && (isSetPosMode || isOffMeshBypass)
                    ? new MicroFloorDecision(RequireVerifiedPath: false, ForceHoldPosition: false, SuppressIdleFloorHold: true)
                    : default,
            MicroFloorConstraint.CombatNavexOnly =>
                hasCombatPositioning
                    ? new MicroFloorDecision(RequireVerifiedPath: true, ForceHoldPosition: false, SuppressIdleFloorHold: false)
                    : isSetPosMode
                        ? default
                        : new MicroFloorDecision(RequireVerifiedPath: false, ForceHoldPosition: true, SuppressIdleFloorHold: false),
            MicroFloorConstraint.RequireVerifiedPath =>
                hasCombatPositioning
                    ? new MicroFloorDecision(RequireVerifiedPath: true, ForceHoldPosition: false, SuppressIdleFloorHold: false)
                    : (isSetPosMode || isOffMeshBypass)
                        ? default
                        : (inCombat || !combatStateKnown)
                            ? new MicroFloorDecision(RequireVerifiedPath: false, ForceHoldPosition: true, SuppressIdleFloorHold: false)
                            : new MicroFloorDecision(RequireVerifiedPath: true, ForceHoldPosition: false, SuppressIdleFloorHold: false),
            _ => default
        };
    }

    private static int QuantizeYalms(float value) =>
        float.IsFinite(value) ? (int)MathF.Round(value * 4f) : int.MinValue;

    private void DriveWaypoint(Vector3 waypoint, bool isFinalWaypoint, Vector3 destination, float stopDistance)
    {
        var tolerance = !isFinalWaypoint
            ? MacroNavexController.IntermediateWaypointMoveTowardsToleranceYalms
            : MacroNavexController.HorizontalDistance(waypoint, destination) > 0.1f
                ? MathF.Min(stopDistance, MacroNavexController.FinalWaypointTightToleranceYalms)
                : stopDistance;
        _movement.MoveTowards(waypoint, tolerance);
    }
    private float ResolveMicroDeadband(in MicroMovementRequest micro) =>
        micro.ArrivalToleranceYalms is { } customTol && float.IsFinite(customTol)
            ? Math.Clamp(customTol, 0.05f, MaxArrivalDeadbandYalms)
            : _arrivalDeadbandYalms;

    private void RecordCastHoldFrame(float nowSec)
    {
        if (!_inCastHoldLastFrame)
        {
            _inCastHoldLastFrame = true;
            ConsecutiveCastHoldCount++;
            _lastCastHoldTickSec = nowSec;
        }
        else if (!float.IsNegativeInfinity(_lastCastHoldTickSec))
        {
            var dt = nowSec - _lastCastHoldTickSec;
            if (dt > 0f && dt <= 1.0f)
                _castHoldAccumulatedSec += dt;
            _lastCastHoldTickSec = nowSec;
        }

        ShouldHoldCastsForMovement = ConsecutiveCastHoldCount >= CastHoldStarvationThresholdCount
            || _castHoldAccumulatedSec >= CastHoldStarvationDurationSec;
    }

    private void ClearCastHoldFrame()
    {
        _inCastHoldLastFrame = false;
        _lastCastHoldTickSec = float.NegativeInfinity;
    }

    private void ResetStopFlushAndCastHoldState(bool clearTimeoutCooldown = true)
    {
        _stopFlushStartedSec = float.NegativeInfinity;
        if (clearTimeoutCooldown)
            _stopFlushTimedOutUntilSec = float.NegativeInfinity;
        _inCastHoldLastFrame = false;
        _lastCastHoldTickSec = float.NegativeInfinity;
        _castHoldAccumulatedSec = 0f;
        ConsecutiveCastHoldCount = 0;
        ShouldHoldCastsForMovement = false;
    }

    private MovementMacroBlockKind ComputeMacroBlockKind()
    {
        if (IsStopFlushActive
            || _owner is MovementOwner.UserManualOverride
                or MovementOwner.TransitLockout
                or MovementOwner.MicroSolver
                or MovementOwner.CombatPositioning
            || LastLockReason is MovementLockReason.ManualOverride
                or MovementLockReason.ManualHysteresis
                or MovementLockReason.AirborneOrTransit
                or MovementLockReason.MicroHazard
                or MovementLockReason.MicroFacing
                or MovementLockReason.MicroHoldClear
                or MovementLockReason.MicroStopFlush
                or MovementLockReason.MacroCastHold
                or MovementLockReason.CombatPositioningDirect
                or MovementLockReason.CombatPositioningNavex
                or MovementLockReason.CombatPositioningCastHold
                or MovementLockReason.CombatPositioningHold
                or MovementLockReason.ExternalFacing)
        {
            return MovementMacroBlockKind.ExternalPreemption;
        }

        return _macroController.Status switch
        {
            MacroNavigationStatus.Planning => MovementMacroBlockKind.NavexPlanning,
            MacroNavigationStatus.Failed or MacroNavigationStatus.StuckAborted => MovementMacroBlockKind.NavexFailed,
            MacroNavigationStatus.PartialArrived => MovementMacroBlockKind.NavexPartialArrived,
            _ => MovementMacroBlockKind.None
        };
    }

    private void ReleaseMacroTarget()
    {
        if (_macroController.CurrentDestination is not null)
            _macroController.Stop();
    }

    private void ReleaseCombatNavexTarget()
    {
        if (_combatNavexController.CurrentDestination is not null)
            _combatNavexController.Stop();
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return MathF.Sqrt((dx * dx) + (dz * dz));
    }
}
