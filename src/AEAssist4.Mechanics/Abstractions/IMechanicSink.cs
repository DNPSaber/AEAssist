namespace AEAssist4.Mechanics;

/// <summary>
/// 机制引擎（声明式 JSON 规则或绝本 C# 脚本）向宿主求解器、战斗提示与 2D 雷达提交信号的统一零分配输出契约。
/// </summary>
public interface IMechanicSink
{
    /// <summary>提交单个危险区域原语（支持真实凸/凹多边形顶点）。</summary>
    void SubmitHazard(in HazardSpec hazard);

    /// <summary>设置当前活跃场地边界。</summary>
    void SetArenaBounds(in ArenaBoundsSpec bounds);

    /// <summary>提交走位目标规约。</summary>
    void SubmitGoal(in GoalHintSpec goal);

    /// <summary>提交 8 人槽位组合分配规约（保留真实 <c>StageIndex</c> 与 <c>AllowedPartyMask</c>）。</summary>
    void SubmitSlotAssignment(in SlotAssignmentSpec assignment);

    /// <summary>提交双边距离带 / 极值引导 / 友方水晶 Minkowski 禁区规约。</summary>
    void SubmitCoupledBand(in CoupledBandSpec band);

    /// <summary>提交时间回返锚点与定身前锁向规约。</summary>
    void SubmitTemporalAnchor(in TemporalAnchorSpec anchor);

    /// <summary>提交分身/幻影投影危险规约。</summary>
    void SubmitCloneProjection(in CloneProjectionSpec clone);

    /// <summary>提交 Debuff 多波次规约。</summary>
    void SubmitDebuffWave(in DebuffWaveSpec wave);

    /// <summary>提交穿尾行进波规约。</summary>
    void SubmitTrailingWave(in TrailingWaveSpec wave);

    /// <summary>提交运动学与控场覆写规约（保留定向/径向语义与 <c>TargetPartyMask</c>）。</summary>
    void SubmitKinematicsOverride(in KinematicsSpec kinematics);

    /// <summary>提交非阻塞疾跑窗口规约。</summary>
    void SubmitSprintWindow(in SprintWindowSpec sprintWindow);

    /// <summary>提交转火/打断/驱散优先目标规约。</summary>
    void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget);

    /// <summary>提交 2D 战术雷达标注。</summary>
    void SubmitRadarMarker(in RadarMarkerSpec marker);

    /// <summary>提交全屏/死刑/换仇/减伤/驱散/定向格挡等战斗协同提示。</summary>
    void SubmitCombatHint(in CombatHintSpec hint);

    /// <summary>更新当前随机分支可见性位掩码与显式锁定的分支 ID（<paramref name="hasResolvedBranch"/> 为 true 时锁定分支 <paramref name="resolvedBranchId"/>，支持锁定分支 0）。</summary>
    void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId);

    /// <summary>提交单个随机分支（0..7）的安全区描述。</summary>
    void SubmitBranchSafeRegion(in BranchSafeRegion region) { }

    /// <summary>提交独立平台岛屿规约（多岛/多层拓扑）。</summary>
    void SubmitPlatformIsland(in PlatformIslandSpec spec) { }

    /// <summary>提交非平面遍历或状态切换交互物规约。</summary>
    void SubmitAffordance(in AffordanceSpec spec) { }

    /// <summary>注册遍历状态位与游戏内 StatusId 的绑定映射。</summary>
    void RegisterStateBinding(TraversalStateMask state, uint statusId) { }
}
