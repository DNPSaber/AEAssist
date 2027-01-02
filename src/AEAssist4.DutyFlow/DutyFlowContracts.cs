using System.Numerics;

namespace AEAssist4.DutyFlow;

/// <summary>单帧上下文中场内实体的语义类别。</summary>
public enum DutyFlowActorKind : byte
{
    /// <summary>未知类型。</summary>
    Unknown = 0,

    /// <summary>本地玩家。</summary>
    Player = 1,

    /// <summary>小队成员（含亲信 NPC）。</summary>
    PartyMember = 2,

    /// <summary>敌对目标。</summary>
    Enemy = 3,

    /// <summary>可交互机关/门锁/物体。</summary>
    Interactable = 4,

    /// <summary>事件 NPC（含修理 NPC）。</summary>
    Npc = 5,

    /// <summary>宝箱。</summary>
    Chest = 6,

    /// <summary>捷径传送点。</summary>
    Shortcut = 7
}

/// <summary>单帧实体快照（纯值类型，使用 64 位 <c>GameObjectId</c>）。</summary>
public readonly struct DutyFlowActor
{
    /// <summary>真实 64 位游戏对象 ID。</summary>
    public ulong GameObjectId { get; init; }

    /// <summary>表数据 DataId（BaseId）。</summary>
    public uint DataId { get; init; }

    /// <summary>实体类别。</summary>
    public DutyFlowActorKind Kind { get; init; }

    /// <summary>职能类别（仅玩家/队友有效）。</summary>
    public DutyFlowRoleCategory Role { get; init; }

    /// <summary>三维世界坐标。</summary>
    public Vector3 Position { get; init; }

    /// <summary>生命值比例（0..1）。</summary>
    public float HpRatio { get; init; }

    /// <summary>魔法值比例（0..1）。</summary>
    public float MpRatio { get; init; }

    /// <summary>是否已死亡。</summary>
    public bool IsDead { get; init; }

    /// <summary>是否为亲信/辅助 NPC 队友。</summary>
    public bool IsNpcBuddy { get; init; }

    /// <summary>是否为提供修理服务的 NPC。</summary>
    public bool IsRepairNpc { get; init; }

    /// <summary>是否敌对存活可攻击。</summary>
    public bool IsHostile { get; init; }

    /// <summary>当前是否可交互。</summary>
    public bool IsInteractable { get; init; }

    /// <summary>是否处于战斗状态。</summary>
    public bool InCombat { get; init; }

    /// <summary>碰撞箱半径（yalms）。</summary>
    public float HitboxRadiusYalms { get; init; }

    /// <summary>是否为首领单位。</summary>
    public bool IsBoss { get; init; }

    /// <summary>当前锁定的目标 64 位 GameObjectId（0 表示无目标）。</summary>
    public ulong CurrentTargetObjectId { get; init; }
}

/// <summary>端口操作三态状态码（禁止静默假成功）。</summary>
public enum DutyFlowPortStatus : byte
{
    /// <summary>操作已被宿主真实完成或明确确认。</summary>
    Succeeded = 0,

    /// <summary>操作尚未就绪或仍在等待异步确认，调用方须保持当前状态继续轮询。</summary>
    Waiting = 1,

    /// <summary>操作失败或宿主未提供该能力。</summary>
    Failed = 2
}

/// <summary>端口操作结果（三态 + 原因码）。</summary>
public readonly record struct DutyFlowPortResult(DutyFlowPortStatus Status, string Reason = "")
{
    /// <summary>操作成功结果。</summary>
    public static DutyFlowPortResult Succeeded { get; } = new(DutyFlowPortStatus.Succeeded);

    /// <summary>仍在等待确认结果。</summary>
    public static DutyFlowPortResult Waiting(string reason = "") => new(DutyFlowPortStatus.Waiting, reason);

    /// <summary>明确失败结果。</summary>
    public static DutyFlowPortResult Failed(string reason = "") => new(DutyFlowPortStatus.Failed, reason);

    /// <summary>是否真实成功。</summary>
    public bool IsSucceeded => Status == DutyFlowPortStatus.Succeeded;

    /// <summary>是否处于等待。</summary>
    public bool IsWaiting => Status == DutyFlowPortStatus.Waiting;

    /// <summary>是否失败。</summary>
    public bool IsFailed => Status == DutyFlowPortStatus.Failed;
}

/// <summary>宏观寻路移动模式（替代旧的多布尔标志组合，消除非法状态）。</summary>
public enum DutyFlowTravelMode : byte
{
    /// <summary>常规 Navex 导航网格寻路。</summary>
    NavexPath = 0,

    /// <summary>Auto 启发式斜坡直走（可被看门狗升阶回退至 Navex）。</summary>
    AutoSlopeDirect = 1,

    /// <summary>显式直走或 SetPos 传送落地。</summary>
    DirectWalkExplicit = 2,

    /// <summary>允许离网转场穿越的 Navex 导航模式。</summary>
    OffMeshTransitionNavex = 3,

    /// <summary>允许离网转场穿越的直走模式。</summary>
    OffMeshTransitionDirect = 4,

    /// <summary>原地悬停或等待期间的坐标持位模式。</summary>
    HoldPosition = 5
}

/// <summary>宏观寻路移动请求。</summary>
public readonly record struct DutyFlowMoveRequest(
    bool IsActive,
    Vector3 TargetPosition,
    float StopDistanceYalms,
    bool RequestSprint,
    bool ShouldJump,
    Vector2 DeflectDirectionXZ,
    bool ShouldReplan,
    DutyFlowTravelMode TravelMode = DutyFlowTravelMode.NavexPath,
    Vector2 DirectMoveDirectionXZ = default)
{
    /// <summary>空请求（不请求宏观移动）。</summary>
    public static DutyFlowMoveRequest None { get; } = new(
        IsActive: false,
        TargetPosition: Vector3.Zero,
        StopDistanceYalms: 0f,
        RequestSprint: false,
        ShouldJump: false,
        DeflectDirectionXZ: Vector2.Zero,
        ShouldReplan: false,
        TravelMode: DutyFlowTravelMode.NavexPath,
        DirectMoveDirectionXZ: Vector2.Zero);
}

/// <summary>单局副本流程状态机唯一状态枚举。</summary>
public enum DutyFlowState : byte
{
    /// <summary>未装载或已停止（无任何活跃文档引用）。</summary>
    Idle = 0,

    /// <summary>正在沿地面推进或准备执行当前节点。</summary>
    RunningNode = 1,

    /// <summary>处于小怪/Boss 战斗保持阶段。</summary>
    CombatHold = 2,

    /// <summary>正在与场景物件交互或等待确认弹窗。</summary>
    Interacting = 3,

    /// <summary>正在等待捷径/转场/条件放行。</summary>
    WaitingTransition = 4,

    /// <summary>全部流程节点已通关完成。</summary>
    Completed = 5,

    /// <summary>因明确错误、缺回调、超时或卡死而失败。</summary>
    Failed = 6
}

/// <summary>副本流程失败原因。</summary>
public enum DutyFlowFailureReason : byte
{
    /// <summary>无失败。</summary>
    None = 0,

    /// <summary>无活跃流程文档。</summary>
    NoActiveDocument = 1,

    /// <summary>文档未通过严格校验。</summary>
    ValidationFailed = 2,

    /// <summary>未找到目标交互物件。</summary>
    InteractTargetMissing = 3,

    /// <summary>交互或弹窗等待超时。</summary>
    InteractTimeout = 4,

    /// <summary>宿主未提供 SelectYesno 确认能力。</summary>
    YesNoHandlerUnavailable = 5,

    /// <summary>SelectYesno 确认失败。</summary>
    YesNoConfirmFailed = 6,

    /// <summary>捷径/转场等待超时。</summary>
    TransitionTimeout = 7,

    /// <summary>条件等待节点超时。</summary>
    WaitTimeout = 8,

    /// <summary>卡死看门狗触发优雅中止。</summary>
    StuckAbort = 9,

    /// <summary>外部请求强制中止。</summary>
    ForcedAbort = 10,

    /// <summary>请求的跳转节点下标非法。</summary>
    InvalidNodeIndex = 11,

    /// <summary>脚本步骤执行失败、超时或抛出异常。</summary>
    ScriptFailed = 12,

    /// <summary>脚本解析器缺失或无法装载指定脚本。</summary>
    ScriptUnavailable = 13
}

/// <summary>宏观寻路当前阻塞或受限的语义来源。</summary>
public enum MacroNavigationBlockKind : byte
{
    /// <summary>无阻塞，宏观寻路正常驱动中。</summary>
    None = 0,

    /// <summary>被外部更高优先级控制权合法抢占（手动输入、机制避险、战斗走位、读条保护等）。</summary>
    ExternalPreemption = 1,

    /// <summary>Navex 正在异步规划路径（属于宏观寻路自身工作，不得暂停或重置看门狗）。</summary>
    NavexPlanning = 2,

    /// <summary>Navex 路径规划失败或超时。</summary>
    NavexFailed = 3,

    /// <summary>Navex 到达吸附或回拉后的最近可达点，但尚未进入节点容差（短停）。</summary>
    NavexPartialArrived = 4
}

/// <summary>单帧副本流程被动推进输入上下文（零墙钟依赖）。</summary>
public readonly struct DutyFlowContext
{
    /// <summary>当前单调逻辑时刻（秒）。</summary>
    public float NowSec { get; init; }

    /// <summary>当前区域 TerritoryId。</summary>
    public uint TerritoryId { get; init; }

    /// <summary>当前是否位于副本内（开场前、团灭重置与通关后仍为 true，真正离开才为 false）。</summary>
    public bool InDuty { get; init; }

    /// <summary>玩家是否处于战斗状态。</summary>
    public bool InCombat { get; init; }

    /// <summary>玩家是否已死亡。</summary>
    public bool IsDead { get; init; }

    /// <summary>是否处于切图读条阶段。</summary>
    public bool IsBetweenAreas { get; init; }

    /// <summary>自上一有效帧以来是否曾观测到切图读条（防止切图期间帧采样暂停导致状态机漏检转场）。</summary>
    public bool SawBetweenAreas { get; init; }

    /// <summary>是否处于过场动画中。</summary>
    public bool IsCutscene { get; init; }

    /// <summary>副本是否正在进行（开场屏障解除后为 true；团灭重置期间与通关后为 false）。</summary>
    public bool IsDutyStarted { get; init; }

    /// <summary>副本是否已通关结束。</summary>
    public bool IsDutyOver { get; init; }

    /// <summary>玩家是否正在读条或被交互、剧情占用。</summary>
    public bool IsPlayerBusy { get; init; }

    /// <summary>当前是否打开了 SelectYesno 确认弹窗。</summary>
    public bool IsYesNoOpen { get; init; }

    /// <summary>当前是否打开了复活返回起始点确认弹窗。</summary>
    public bool IsRevivePromptOpen { get; init; }

    /// <summary>本地玩家职能类别。</summary>
    public DutyFlowRoleCategory PlayerRole { get; init; }

    /// <summary>本地玩家 64 位 GameObjectId。</summary>
    public ulong PlayerGameObjectId { get; init; }

    /// <summary>本地玩家当前三维坐标。</summary>
    public Vector3 PlayerPosition { get; init; }

    /// <summary>真实小队成员快照（含亲信 NPC）。</summary>
    public ReadOnlyMemory<DutyFlowActor> PartyActors { get; init; }

    /// <summary>真实附近实体快照（敌对、机关、NPC、宝箱、捷径）。</summary>
    public ReadOnlyMemory<DutyFlowActor> NearbyActors { get; init; }

    /// <summary>宿主注入的手动等待放行信号（供 WaitCondition.ManualSignal）。</summary>
    public bool ManualWaitSignal { get; init; }

    /// <summary>是否强制中止当前流程。</summary>
    public bool ForceAbort { get; init; }

    /// <summary>当前是否处于宿主判定的首领战中。</summary>
    public bool EncounterInBossBattle { get; init; }

    /// <summary>本地玩家当前选中的目标 64 位 GameObjectId（0 表示无目标）。</summary>
    public ulong CurrentTargetGameObjectId { get; init; }

    /// <summary>当前宏观移动是否被外部更高优先级控制权暂停（向后兼容旧宿主；优先使用 <see cref="MacroBlockKind"/>）。</summary>
    public bool IsMovementBlockedExternally { get; init; }

    /// <summary>宏观寻路阻塞或受限的语义分类（默认 <see cref="MacroNavigationBlockKind.None"/>）。</summary>
    public MacroNavigationBlockKind MacroBlockKind { get; init; }

    /// <summary>宏观寻路是否已到达吸附或回拉后的最近可达点但尚未进入节点容差。</summary>
    public bool IsMacroNavArrivedShort { get; init; }

    /// <summary>宏观寻路针对当前目标连续失败的次数。</summary>
    public int MacroNavConsecutiveFailures { get; init; }

    /// <summary>上一帧宏观寻路是否实际驱动了角色移动。</summary>
    public bool WasMacroMovingLastFrame { get; init; }

    /// <summary>上一帧是否由宏观 SetPos 实际执行了坐标传送（用于抑制提前转场单帧跳变误判）。</summary>
    public bool WasMacroTeleportedLastFrame { get; init; }

    /// <summary>当前是否处于 SetPos 传送模式且启用了自动高空拉取亲信 NPC。</summary>
    public bool EnableSetPosPullNpc { get; init; }

    /// <summary>宿主通过物理碰撞向上射线探测到的当前拉取目标正上方天花板世界 Y 坐标；无遮挡或未探测时为 null。</summary>
    public float? SetPosPullNpcCeilingY { get; init; }
}

/// <summary>战斗保持或首领场地阶段的战斗站位锚点快照（纯值类型）。</summary>
public readonly record struct DutyFlowCombatAnchor(
    bool IsActive,
    bool IsNonBossCombatHold,
    bool IsBossArena,
    bool IsInsideBossArena,
    Vector3 AnchorPosition,
    float LeashRadiusYalms,
    DutyPullPolicy PullPolicy)
{
    /// <summary>空战斗锚点（当前不处于战斗站位阶段）。</summary>
    public static DutyFlowCombatAnchor None { get; } = new(
        IsActive: false,
        IsNonBossCombatHold: false,
        IsBossArena: false,
        IsInsideBossArena: false,
        AnchorPosition: Vector3.Zero,
        LeashRadiusYalms: 0f,
        PullPolicy: DutyPullPolicy.NpcTankLead);
}

/// <summary>单局副本流程单帧输出快照。</summary>
public readonly record struct DutyFlowStepResult(
    DutyFlowState State,
    int NodeIndex,
    int TotalNodes,
    string NodeId,
    DutyFlowNodeKind NodeKind,
    DutyFlowFailureReason FailureReason,
    string FailureDetail,
    DutyFlowMoveRequest MoveRequest,
    DutyFlowArenaBounds ActiveArenaBounds,
    StuckRecoveryDecision StuckDecision,
    bool ShouldAbortDuty,
    bool AwaitingYesNoConfirm,
    ulong ActiveInteractGameObjectId,
    DutyFlowCombatAnchor CombatAnchor = default);

/// <summary>宿主可选能力；未声明的能力视为不可用。</summary>
[Flags]
public enum DutyFlowCapabilities : byte
{
    /// <summary>不提供任何可选能力。</summary>
    None = 0,

    /// <summary>可以确认 SelectYesno 弹窗。</summary>
    ConfirmYesNo = 1,

    /// <summary>可以使用返回。</summary>
    UseReturn = 2,

    /// <summary>可以执行自定义流程脚本节点。</summary>
    RunScripts = 4,

    /// <summary>可以使用副本内直接坐标传送（SetPos）。</summary>
    DirectTeleport = 8
}

/// <summary>宿主解耦端口接口：除移动外的游戏动作均经此端口执行并显式回报三态结果；移动只通过 <see cref="DutyFlowStepResult.MoveRequest"/> 声明。</summary>
public interface IDutyFlowPort
{
    /// <summary>宿主已实现的可选能力；启动流程前据此拒绝无法跑完的文档。</summary>
    DutyFlowCapabilities Capabilities { get; }

    /// <summary>按真实 64 位 <paramref name="gameObjectId"/> 交互目标物件。</summary>
    DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind);

    /// <summary>
    /// 确认 SelectYesno 弹窗。若宿主未挂载确认能力，须返回 <see cref="DutyFlowPortResult.Failed"/>（严禁假成功）。
    /// </summary>
    DutyFlowPortResult TryConfirmSelectYesNo(bool accept);

    /// <summary>施放返回技能（Return）。</summary>
    DutyFlowPortResult TryUseReturn();

    /// <summary>确认死亡返回起始点弹窗。</summary>
    DutyFlowPortResult TryConfirmRevive();

    /// <summary>通知宿主切换战斗输出与自动选敌挂起状态。</summary>
    void SetCombatActive(bool active, bool suspendAutoTarget);

    /// <summary>请求离开当前副本。</summary>
    DutyFlowPortResult TryLeaveDuty(bool forced);

    /// <summary>节点或状态发生变更时的只读观测钩子。</summary>
    void OnNodeChanged(int nodeIndex, string nodeId, DutyFlowNodeKind kind, DutyFlowState state)
    {
    }

    /// <summary>可选节点（例如已开启或未刷出的宝箱）被跳过时的只读观测钩子。</summary>
    void OnNodeSkipped(int nodeIndex, string nodeId, DutyFlowNodeKind kind, string reason)
    {
    }
}
