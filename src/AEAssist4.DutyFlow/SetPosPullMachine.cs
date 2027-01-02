using System.Numerics;

namespace AEAssist4.DutyFlow;

/// <summary>SetPos 模式高空拉取亲信 NPC 显式阶段枚举。</summary>
internal enum SetPosPullPhase : byte
{
    /// <summary>未激活。</summary>
    Inactive = 0,

    /// <summary>高空悬停拉取亲信 NPC。</summary>
    Hovering = 1,

    /// <summary>检测到夹层截胡后已降高重拉一次。</summary>
    Relowering = 2,

    /// <summary>悬停期间或结束尚未落回地面时进战，正在强制落回原地面目标点。</summary>
    PendingCombatLanding = 3,

    /// <summary>关键中间路点落地后的短暂位置同步观察窗。</summary>
    WaypointSettle = 4,

    /// <summary>PullAnchor 终锚点落地后的地面同步观察窗。</summary>
    PostLandingSettle = 5,

    /// <summary>本路点高空拉取或落地观察已完成。</summary>
    Done = 6
}

/// <summary>SetPos 模式高空拉取亲信 NPC 的内聚子状态机数据（零堆分配）。</summary>
internal struct SetPosPullState
{
    /// <summary>构造带默认哨兵值的初始状态。</summary>
    public SetPosPullState() { }

    /// <summary>当前所处阶段。</summary>
    public SetPosPullPhase Phase;

    /// <summary>正在高空拉取的路点下标（未悬停时为 -1）。</summary>
    public int WaypointIndex = -1;

    /// <summary>本节点已完成高空拉取的路点下标（未完成时为 -1）。</summary>
    public int CompletedWaypointIndex = -1;

    /// <summary>当前悬停或待落地对应的地面目标坐标。</summary>
    public Vector3 GroundTarget;

    /// <summary>当前高空悬停目标坐标。</summary>
    public Vector3 HoverPos;

    /// <summary>悬停或落地阶段内是否曾观测到切图读条。</summary>
    public bool SawBetweenAreas;

    /// <summary>高空悬停超时计时器。</summary>
    public PausableTimer HoverTimer = PausableTimer.Inactive;

    /// <summary>进战强制落地超时计时器。</summary>
    public PausableTimer LandingTimer = PausableTimer.Inactive;

    /// <summary>中间路点落地同步观察窗计时器。</summary>
    public PausableTimer WaypointSettleTimer = PausableTimer.Inactive;

    /// <summary>终锚点落地同步观察窗计时器。</summary>
    public PausableTimer PostLandingTimer = PausableTimer.Inactive;

    /// <summary>当前是否处于高空悬停阶段（含降高重拉）。</summary>
    public readonly bool IsHoverActive => Phase is SetPosPullPhase.Hovering or SetPosPullPhase.Relowering;

    /// <summary>当前是否已执行过夹层降高重拉。</summary>
    public readonly bool HasRelowered => Phase == SetPosPullPhase.Relowering;

    /// <summary>当前是否正等待进战强制落地回地面目标点。</summary>
    public readonly bool IsPendingCombatLanding => Phase == SetPosPullPhase.PendingCombatLanding;

    /// <summary>当前状态是否禁止前向跳过节点（避免悬停、强制落地或观察窗内被误跳至下一节点）。</summary>
    public readonly bool BlocksForwardNodeSkip =>
        IsHoverActive
        || IsPendingCombatLanding
        || Phase is SetPosPullPhase.WaypointSettle or SetPosPullPhase.PostLandingSettle;

    /// <summary>当前状态是否应抑制治疗等待。</summary>
    public readonly bool SuppressesHealerWait => IsHoverActive || IsPendingCombatLanding;

    /// <summary>当前状态是否正在接管移动输出（悬停或进战强制落地）。</summary>
    public readonly bool IsControllingMovement => IsHoverActive || IsPendingCombatLanding;

    /// <summary>进入高空悬停阶段。</summary>
    public void BeginHover(int waypointIndex, Vector3 groundTarget, Vector3 hoverPos, float nowSec)
    {
        Phase = SetPosPullPhase.Hovering;
        WaypointIndex = waypointIndex;
        GroundTarget = groundTarget;
        HoverPos = hoverPos;
        SawBetweenAreas = false;
        HoverTimer.Start(nowSec);
        LandingTimer.Reset();
    }

    /// <summary>因夹层截胡降高重拉一次并重启悬停计时。</summary>
    public void BeginRelower(Vector3 loweredHoverPos, float nowSec)
    {
        Phase = SetPosPullPhase.Relowering;
        HoverPos = loweredHoverPos;
        HoverTimer.Start(nowSec);
    }

    /// <summary>结束高空悬停阶段；若需进战强制落地则保留地面目标并切入 <see cref="SetPosPullPhase.PendingCombatLanding"/>。</summary>
    public void CompleteHover(int waypointIndex, bool armPendingLanding)
    {
        var groundTarget = GroundTarget;
        WaypointIndex = -1;
        HoverPos = Vector3.Zero;
        HoverTimer.Reset();
        SawBetweenAreas = false;
        CompletedWaypointIndex = waypointIndex;
        if (armPendingLanding)
        {
            Phase = SetPosPullPhase.PendingCombatLanding;
            GroundTarget = groundTarget;
            LandingTimer.Reset();
        }
        else
        {
            GroundTarget = Vector3.Zero;
            LandingTimer.Reset();
            Phase = SetPosPullPhase.Done;
        }
    }

    /// <summary>清除进战强制落地待处理状态，保留已完成路点标记。</summary>
    public void ClearLandingState()
    {
        LandingTimer.Reset();
        if (Phase == SetPosPullPhase.PendingCombatLanding)
        {
            GroundTarget = Vector3.Zero;
            Phase = SetPosPullPhase.Done;
        }
    }

    /// <summary>清除中间路点观察窗计时器。</summary>
    public void ClearWaypointSettleTimer()
    {
        WaypointSettleTimer.Reset();
        if (Phase == SetPosPullPhase.WaypointSettle)
            Phase = SetPosPullPhase.Done;
    }

    /// <summary>清除终锚点落地观察窗计时器。</summary>
    public void ClearPostLandingTimer()
    {
        PostLandingTimer.Reset();
        if (Phase == SetPosPullPhase.PostLandingSettle)
            Phase = SetPosPullPhase.Done;
    }

    /// <summary>整体平移内部全部计时器。</summary>
    public void ShiftTimers(float delta)
    {
        HoverTimer.Shift(delta);
        LandingTimer.Shift(delta);
        WaypointSettleTimer.Shift(delta);
        PostLandingTimer.Shift(delta);
    }

    /// <summary>彻底重置为初始未激活状态。</summary>
    public void Reset() => this = new();
}
