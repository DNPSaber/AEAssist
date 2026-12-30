using System.Numerics;

namespace AEAssist4.DutyFlow;

/// <summary>副本流程脚本单帧返回的控制指令类型。</summary>
public enum DutyFlowScriptCommandKind : byte
{
    /// <summary>原地等待下一帧继续轮询。</summary>
    Wait = 0,

    /// <summary>向目标坐标移动。</summary>
    MoveTo = 1,

    /// <summary>查找并交互指定场景物件。</summary>
    Interact = 2,

    /// <summary>当前脚本节点执行完成并按流程推进至下一节点。</summary>
    Complete = 3,

    /// <summary>跳过后续节点并直接跳转至指定节点 ID。</summary>
    SkipTo = 4,

    /// <summary>脚本明确报告失败。</summary>
    Fail = 5
}

/// <summary>副本流程脚本单帧输入上下文（零墙钟依赖）。</summary>
public readonly struct DutyFlowScriptContext
{
    /// <summary>当前帧的副本流程输入上下文。</summary>
    public DutyFlowContext Flow { get; init; }

    /// <summary>当前执行的脚本节点 ID。</summary>
    public string NodeId { get; init; }

    /// <summary>当前节点配置的脚本步骤键。</summary>
    public string StepKey { get; init; }

    /// <summary>当前脚本节点的三维锚点坐标。</summary>
    public Vector3 NodePosition { get; init; }

    /// <summary>当前脚本步骤已累计的有效执行秒数（不包含战斗保持或暂停时长）。</summary>
    public float ElapsedSec { get; init; }

    /// <summary>本节点内最近一次确认完成的交互目标 DataId（0 表示尚无）。</summary>
    public uint LastCompletedInteractDataId { get; init; }

    /// <summary>本节点内已确认完成的交互次数。</summary>
    public int CompletedInteractCount { get; init; }
}

/// <summary>副本流程脚本单帧返回指令。</summary>
public readonly struct DutyFlowScriptResult
{
    /// <summary>指令类型。</summary>
    public DutyFlowScriptCommandKind Command { get; init; }

    /// <summary>是否允许在执行本指令期间保持战斗输出与自动选敌。</summary>
    public bool AllowCombat { get; init; }

    /// <summary>移动目标三维坐标（用于 <see cref="DutyFlowScriptCommandKind.MoveTo"/>）。</summary>
    public Vector3 TargetPosition { get; init; }

    /// <summary>移动到达停止距离（yalms）。</summary>
    public float StopDistanceYalms { get; init; }

    /// <summary>是否声明绕过导航网格直走。</summary>
    public bool BypassNavmesh { get; init; }

    /// <summary>是否请求跳跃。</summary>
    public bool ShouldJump { get; init; }

    /// <summary>是否请求疾跑。</summary>
    public bool RequestSprint { get; init; }

    /// <summary>目标交互物件 DataId（用于 <see cref="DutyFlowScriptCommandKind.Interact"/>）。</summary>
    public uint TargetDataId { get; init; }

    /// <summary>可选指定目标交互物件的 64 位 GameObjectId（0 表示按 DataId 搜索）。</summary>
    public ulong TargetGameObjectId { get; init; }

    /// <summary>目标交互物件语义类别。</summary>
    public DutyInteractableKind InteractableKind { get; init; }

    /// <summary>交互后是否必须确认 SelectYesno 弹窗。</summary>
    public bool RequiresYesNo { get; init; }

    /// <summary>搜索交互物件的最大半径（yalms）。</summary>
    public float SearchRadiusYalms { get; init; }

    /// <summary>允许发起交互的最大距离（yalms）。</summary>
    public float MaxInteractDistanceYalms { get; init; }

    /// <summary>未找到物件或靠近前使用的回退坐标。</summary>
    public Vector3? FallbackPosition { get; init; }

    /// <summary>目标跳转节点 ID（用于 <see cref="DutyFlowScriptCommandKind.SkipTo"/>）。</summary>
    public string? SkipToNodeId { get; init; }

    /// <summary>失败原因说明（用于 <see cref="DutyFlowScriptCommandKind.Fail"/>）。</summary>
    public string? FailureReason { get; init; }

    /// <summary>构造原地等待指令。</summary>
    /// <param name="allowCombat">等待期间是否允许战斗输出与自动选敌。</param>
    public static DutyFlowScriptResult Wait(bool allowCombat = false) => new()
    {
        Command = DutyFlowScriptCommandKind.Wait,
        AllowCombat = allowCombat
    };

    /// <summary>构造移动指令。</summary>
    /// <param name="targetPosition">目标三维坐标。</param>
    /// <param name="stopDistanceYalms">停止距离（yalms）。</param>
    /// <param name="bypassNavmesh">是否声明绕过导航网格。</param>
    /// <param name="shouldJump">是否请求跳跃。</param>
    /// <param name="requestSprint">是否请求疾跑。</param>
    public static DutyFlowScriptResult MoveTo(
        Vector3 targetPosition,
        float stopDistanceYalms = 1.5f,
        bool bypassNavmesh = false,
        bool shouldJump = false,
        bool requestSprint = false) => new()
    {
        Command = DutyFlowScriptCommandKind.MoveTo,
        TargetPosition = targetPosition,
        StopDistanceYalms = stopDistanceYalms,
        BypassNavmesh = bypassNavmesh,
        ShouldJump = shouldJump,
        RequestSprint = requestSprint
    };

    /// <summary>构造交互指令。</summary>
    /// <param name="dataId">目标交互物件 DataId。</param>
    /// <param name="kind">目标物件语义类别。</param>
    /// <param name="requiresYesNo">是否需要确认 SelectYesno 弹窗。</param>
    /// <param name="searchRadiusYalms">搜索半径（yalms）。</param>
    /// <param name="maxInteractDistanceYalms">最大交互距离（yalms）。</param>
    /// <param name="fallbackPosition">可选回退坐标。</param>
    /// <param name="targetGameObjectId">可选指定目标交互物件的 64 位 GameObjectId（0 表示按 DataId 搜索）。</param>
    public static DutyFlowScriptResult Interact(
        uint dataId,
        DutyInteractableKind kind = DutyInteractableKind.Generic,
        bool requiresYesNo = false,
        float searchRadiusYalms = 25f,
        float maxInteractDistanceYalms = 3.5f,
        Vector3? fallbackPosition = null,
        ulong targetGameObjectId = 0UL) => new()
    {
        Command = DutyFlowScriptCommandKind.Interact,
        TargetDataId = dataId,
        TargetGameObjectId = targetGameObjectId,
        InteractableKind = kind,
        RequiresYesNo = requiresYesNo,
        SearchRadiusYalms = searchRadiusYalms,
        MaxInteractDistanceYalms = maxInteractDistanceYalms,
        FallbackPosition = fallbackPosition
    };

    /// <summary>构造节点完成指令。</summary>
    public static DutyFlowScriptResult Complete() => new()
    {
        Command = DutyFlowScriptCommandKind.Complete
    };

    /// <summary>构造跳转至指定节点的指令。</summary>
    /// <param name="targetNodeId">目标节点 ID。</param>
    public static DutyFlowScriptResult SkipTo(string targetNodeId) => new()
    {
        Command = DutyFlowScriptCommandKind.SkipTo,
        SkipToNodeId = targetNodeId
    };

    /// <summary>构造脚本失败指令。</summary>
    /// <param name="reason">失败原因说明。</param>
    public static DutyFlowScriptResult Fail(string reason) => new()
    {
        Command = DutyFlowScriptCommandKind.Fail,
        FailureReason = reason
    };
}

/// <summary>副本流程自定义脚本契约（由单线程引擎按帧被动驱动）。</summary>
public interface IDutyFlowScript
{
    /// <summary>脚本唯一标识键。</summary>
    string ScriptKey { get; }

    /// <summary>重置脚本内部状态（在运行开始、停止或重置时调用）。</summary>
    void Reset();

    /// <summary>按帧推进当前脚本步骤并返回控制指令。</summary>
    /// <param name="ctx">当前帧的脚本执行上下文。</param>
    DutyFlowScriptResult TickStep(in DutyFlowScriptContext ctx);
}

/// <summary>非阻塞解析副本流程自定义脚本的状态。</summary>
public enum DutyFlowScriptResolveStatus : byte
{
    /// <summary>脚本已编译就绪并可立即执行。</summary>
    Ready = 0,

    /// <summary>脚本正在后台线程异步编译，调用方应非阻塞等待。</summary>
    Pending = 1,

    /// <summary>脚本编译、安全扫描或实例化失败（含负缓存命中）。</summary>
    Failed = 2,

    /// <summary>未找到对应脚本文件或解析器。</summary>
    NotFound = 3
}

/// <summary>副本流程脚本解析器（按 <c>ScriptKey</c> 查找或提供脚本实例）。</summary>
public interface IDutyFlowScriptResolver
{
    /// <summary>尝试按 <paramref name="scriptKey"/> 解析对应的副本流程脚本实例。</summary>
    /// <param name="scriptKey">脚本唯一标识键。</param>
    /// <param name="script">成功时返回解析到的脚本实例。</param>
    /// <param name="error">失败时返回可读错误原因。</param>
    bool TryResolve(string scriptKey, out IDutyFlowScript? script, out string error);

    /// <summary>
    /// 尝试按 <paramref name="scriptKey"/> 与可选的 <paramref name="dutyKey"/>/<paramref name="territoryId"/> 定位提示解析脚本实例，
    /// 便于宿主在 Pack v2 下按单副本索引/桶 O(1) 定位 <c>duties/&lt;dutyKey&gt;/flow-script.cs</c>。
    /// </summary>
    /// <param name="scriptKey">脚本唯一标识键。</param>
    /// <param name="dutyKey">当前流程所属规范副本键（可为空）。</param>
    /// <param name="territoryId">当前流程所属地图 TerritoryId（0 表示未提供）。</param>
    /// <param name="script">成功时返回解析到的脚本实例。</param>
    /// <param name="error">失败时返回可读错误原因。</param>
    bool TryResolve(string scriptKey, string? dutyKey, uint territoryId, out IDutyFlowScript? script, out string error)
        => TryResolve(scriptKey, out script, out error);

    /// <summary>触发指定脚本键集合的非阻塞后台预编译；纯同步解析器可保持空操作。</summary>
    /// <param name="scriptKeys">待预编译的脚本键集合。</param>
    /// <param name="dutyKey">当前流程所属规范副本键（可为空）。</param>
    /// <param name="territoryId">当前流程所属地图 TerritoryId（0 表示未提供）。</param>
    void Prewarm(IReadOnlyList<string> scriptKeys, string? dutyKey = null, uint territoryId = 0u) { }

    /// <summary>按地图 <paramref name="territoryId"/> 预热关联副本流程脚本（若存在）；默认空操作。</summary>
    /// <param name="territoryId">进入的副本场景 TerritoryId。</param>
    void PrewarmForTerritory(uint territoryId) { }

    /// <summary>
    /// 非阻塞尝试获取脚本实例：后台编译进行中时返回 <see cref="DutyFlowScriptResolveStatus.Pending"/> 而绝不阻塞调用线程；
    /// 默认回退同步 <see cref="TryResolve(string, string?, uint, out IDutyFlowScript?, out string)"/> 以兼容纯同步实现与测试桩。
    /// </summary>
    DutyFlowScriptResolveStatus TryResolveNonBlocking(
        string scriptKey,
        string? dutyKey,
        uint territoryId,
        out IDutyFlowScript? script,
        out string error)
    {
        if (TryResolve(scriptKey, dutyKey, territoryId, out script, out error) && script is not null)
            return DutyFlowScriptResolveStatus.Ready;

        script = null;
        return string.IsNullOrWhiteSpace(error)
            ? DutyFlowScriptResolveStatus.NotFound
            : DutyFlowScriptResolveStatus.Failed;
    }
}
