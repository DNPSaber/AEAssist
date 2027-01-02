using System.Collections.ObjectModel;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.DutyFlow;

/// <summary>副本流程职能大类（决定拉怪策略、治疗距离约束与仇恨移交行为）。</summary>
public enum DutyFlowRoleCategory : byte
{
    /// <summary>未知或通用职能。</summary>
    None = 0,

    /// <summary>防护职业（主导开怪与聚怪）。</summary>
    Tank = 1,

    /// <summary>治疗职业（紧跟坦克并保持治疗射程）。</summary>
    Healer = 2,

    /// <summary>近战输出。</summary>
    Melee = 3,

    /// <summary>远程物理输出。</summary>
    Ranged = 4,

    /// <summary>远程魔法输出。</summary>
    Caster = 5
}

/// <summary>小怪推进拉怪策略。</summary>
public enum DutyPullPolicy : byte
{
    /// <summary>单波稳健推进。</summary>
    SinglePack = 0,

    /// <summary>一波流拉到空气墙。</summary>
    WallToWall = 1,

    /// <summary>由 NPC 坦克领跑开怪。</summary>
    NpcTankLead = 2
}

/// <summary>节点移动导航模式。</summary>
public enum DutyFlowNavigationMode : byte
{
    /// <summary>默认自动模式：常规走 Navex 寻路，斜坡段自动切直走路径点（兼容 <c>BypassNavmesh=true</c>）。</summary>
    Auto = 0,

    /// <summary>强制使用 Navex 寻路（不因斜坡自动切直走）。</summary>
    Navex = 1,

    /// <summary>跳过 Navex 寻路，直接按路径点顺序平稳直走。</summary>
    DirectWalk = 2
}

/// <summary>转场与跨层节点显式语义类别。</summary>
public enum DutyTransitionKind : byte
{
    /// <summary>默认自动推断（兼容历史 flow.json）。</summary>
    Auto = 0,

    /// <summary>步行穿过传送门或过图触发区。</summary>
    WalkThroughPortal = 1,

    /// <summary>高台跳崖下落至下层区域（须显式指定落点）。</summary>
    CliffDrop = 2,

    /// <summary>垂直升降梯或机关平台。</summary>
    VerticalLift = 3,

    /// <summary>交互物件触发传送。</summary>
    InteractWarp = 4,

    /// <summary>施放返回技能触发转场。</summary>
    ReturnSpell = 5
}

/// <summary>纯 JSON 副本流程节点类别。</summary>
public enum DutyFlowNodeKind : byte
{
    /// <summary>拉怪与清怪推进锚点。</summary>
    PullAnchor = 0,

    /// <summary>机关、宝箱、门锁或 NPC 交互节点。</summary>
    Interactable = 1,

    /// <summary>Boss 战场地节点。</summary>
    BossArena = 2,

    /// <summary>捷径传送点节点。</summary>
    Shortcut = 3,

    /// <summary>转场等待与过图确认节点。</summary>
    Transition = 4,

    /// <summary>条件等待与集合节点。</summary>
    Wait = 5,

    /// <summary>自定义脚本驱动节点。</summary>
    Script = 6
}

/// <summary>可交互场景物件语义类别。</summary>
public enum DutyInteractableKind : byte
{
    /// <summary>通用交互物件。</summary>
    Generic = 0,

    /// <summary>拉杆/开关。</summary>
    Lever = 1,

    /// <summary>门锁/闸门。</summary>
    Door = 2,

    /// <summary>宝箱。</summary>
    Chest = 3,

    /// <summary>事件 NPC。</summary>
    Npc = 4,

    /// <summary>捷径传送点。</summary>
    Shortcut = 5,

    /// <summary>升降梯/机关平台。</summary>
    Lift = 6,

    /// <summary>区域传送门。</summary>
    Portal = 7
}

/// <summary>Boss 战场地边界形状类别。</summary>
public enum DutyArenaShape : byte
{
    /// <summary>无固定边界。</summary>
    Unbounded = 0,

    /// <summary>圆形场地。</summary>
    Circle = 1,

    /// <summary>旋转矩形场地。</summary>
    Rect = 2,

    /// <summary>凸多边形场地。</summary>
    ConvexPolygon = 3
}

/// <summary>等待节点判定条件。</summary>
public enum DutyFlowWaitCondition : byte
{
    /// <summary>仅等待超时时长到达。</summary>
    None = 0,

    /// <summary>等待小队全员进入阈值距离。</summary>
    PartyGathered = 1,

    /// <summary>等待脱离战斗。</summary>
    OutOfCombat = 2,

    /// <summary>等待区域 ID 发生变化。</summary>
    AreaChanged = 3,

    /// <summary>等待治疗职业 MP 比例达到阈值。</summary>
    HealerMp = 4,

    /// <summary>等待副本正式开始。</summary>
    DutyStarted = 5,

    /// <summary>等待宿主通过上下文注入手动放行信号。</summary>
    ManualSignal = 6,

    /// <summary>等待进入战斗。</summary>
    InCombat = 7
}

/// <summary>可 JSON 序列化的三维世界坐标。</summary>
public readonly struct DutyFlowVector3 : IEquatable<DutyFlowVector3>
{
    /// <summary>构造三维坐标。</summary>
    [JsonConstructor]
    public DutyFlowVector3(float x, float y, float z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    /// <summary>X 分量。</summary>
    public float X { get; init; }

    /// <summary>Y 分量（海拔高度）。</summary>
    public float Y { get; init; }

    /// <summary>Z 分量。</summary>
    public float Z { get; init; }

    /// <summary>是否三个分量均为有限浮点数。</summary>
    [JsonIgnore]
    public bool IsFinite => float.IsFinite(X) && float.IsFinite(Y) && float.IsFinite(Z);

    /// <summary>转换为 <see cref="Vector3"/>。</summary>
    public Vector3 ToVector3() => new(X, Y, Z);

    /// <summary>从 <see cref="Vector3"/> 构造。</summary>
    public static DutyFlowVector3 FromVector3(Vector3 v) => new(v.X, v.Y, v.Z);

    /// <summary>水平距离平方（XZ 平面）。</summary>
    public static float HorizontalDistanceSquared(DutyFlowVector3 a, DutyFlowVector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return (dx * dx) + (dz * dz);
    }

    /// <inheritdoc />
    public bool Equals(DutyFlowVector3 other) =>
        X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is DutyFlowVector3 other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(X, Y, Z);
}

/// <summary>按职能参数化的拉怪与等待配置。</summary>
public sealed class DutyFlowRoleProfile
{
    /// <summary>适用职能。</summary>
    public DutyFlowRoleCategory Role { get; set; } = DutyFlowRoleCategory.Melee;

    /// <summary>默认拉怪策略。</summary>
    public DutyPullPolicy PullPolicy { get; set; } = DutyPullPolicy.NpcTankLead;

    /// <summary>与 NPC 治疗保持的最大允许距离（yalms）。</summary>
    public float MaxHealerDistanceYalms { get; set; } = 25f;

    /// <summary>相对 NPC 坦克的前后跟进偏移（正值领跑，负值跟进）。</summary>
    public float FollowOffsetFromTankYalms { get; set; } = -2.5f;

    /// <summary>引到仇恨时是否向坦克靠拢交接仇恨。</summary>
    public bool DragAggroToTank { get; set; } = true;

    /// <summary>进入接敌或开怪的触发距离（yalms）。</summary>
    public float EngageDistanceYalms { get; set; } = 18f;

    /// <summary>开怪前等待治疗最低 MP 比例（0..1）。</summary>
    public float WaitForHealerMpRatio { get; set; } = 0.20f;

    /// <summary>波次间隙是否请求疾跑。</summary>
    public bool UseSprintBetweenPulls { get; set; } = true;

    /// <summary>返回指定职能的标准默认参数配置。</summary>
    public static DutyFlowRoleProfile CreateDefault(DutyFlowRoleCategory role) => role switch
    {
        DutyFlowRoleCategory.Tank => new DutyFlowRoleProfile
        {
            Role = DutyFlowRoleCategory.Tank,
            PullPolicy = DutyPullPolicy.WallToWall,
            MaxHealerDistanceYalms = 24f,
            FollowOffsetFromTankYalms = 4.0f,
            DragAggroToTank = false,
            EngageDistanceYalms = 18f,
            WaitForHealerMpRatio = 0.25f,
            UseSprintBetweenPulls = true
        },
        DutyFlowRoleCategory.Healer => new DutyFlowRoleProfile
        {
            Role = DutyFlowRoleCategory.Healer,
            PullPolicy = DutyPullPolicy.NpcTankLead,
            MaxHealerDistanceYalms = 30f,
            FollowOffsetFromTankYalms = -6.0f,
            DragAggroToTank = true,
            EngageDistanceYalms = 22f,
            WaitForHealerMpRatio = 0.20f,
            UseSprintBetweenPulls = true
        },
        DutyFlowRoleCategory.Ranged => new DutyFlowRoleProfile
        {
            Role = DutyFlowRoleCategory.Ranged,
            PullPolicy = DutyPullPolicy.NpcTankLead,
            MaxHealerDistanceYalms = 26f,
            FollowOffsetFromTankYalms = -7.0f,
            DragAggroToTank = true,
            EngageDistanceYalms = 24f,
            WaitForHealerMpRatio = 0.20f,
            UseSprintBetweenPulls = true
        },
        DutyFlowRoleCategory.Caster => new DutyFlowRoleProfile
        {
            Role = DutyFlowRoleCategory.Caster,
            PullPolicy = DutyPullPolicy.NpcTankLead,
            MaxHealerDistanceYalms = 25f,
            FollowOffsetFromTankYalms = -8.0f,
            DragAggroToTank = true,
            EngageDistanceYalms = 24f,
            WaitForHealerMpRatio = 0.20f,
            UseSprintBetweenPulls = true
        },
        _ => new DutyFlowRoleProfile
        {
            Role = DutyFlowRoleCategory.Melee,
            PullPolicy = DutyPullPolicy.NpcTankLead,
            MaxHealerDistanceYalms = 25f,
            FollowOffsetFromTankYalms = -2.5f,
            DragAggroToTank = true,
            EngageDistanceYalms = 15f,
            WaitForHealerMpRatio = 0.20f,
            UseSprintBetweenPulls = true
        }
    };
}

/// <summary>Boss 场地边界参数（不可变 DTO）。</summary>
public sealed class DutyFlowArenaBounds
{
    private readonly ReadOnlyCollection<DutyFlowVector3> _vertices = ReadOnlyCollection<DutyFlowVector3>.Empty;

    /// <summary>无边界默认值。</summary>
    public static DutyFlowArenaBounds Unbounded { get; } = new() { Shape = DutyArenaShape.Unbounded };

    /// <summary>边界形状。</summary>
    public DutyArenaShape Shape { get; init; } = DutyArenaShape.Unbounded;

    /// <summary>场地中心三维坐标。</summary>
    public DutyFlowVector3 Center { get; init; }

    /// <summary>圆形场地半径（yalms）。</summary>
    public float Radius { get; init; }

    /// <summary>矩形场地半宽（yalms）。</summary>
    public float HalfWidth { get; init; }

    /// <summary>矩形场地半深（yalms）。</summary>
    public float HalfDepth { get; init; }

    /// <summary>矩形场地旋转角（弧度）。</summary>
    public float RotationRad { get; init; }

    /// <summary>凸多边形顶点只读列表。</summary>
    public IReadOnlyList<DutyFlowVector3> Vertices
    {
        get => _vertices;
        init => _vertices = value is null || value.Count == 0
            ? ReadOnlyCollection<DutyFlowVector3>.Empty
            : value is ReadOnlyCollection<DutyFlowVector3> rc
                ? rc
                : Array.AsReadOnly([.. value]);
    }
}

/// <summary>纯 JSON 副本流程节点定义。</summary>
public sealed class DutyFlowNode
{
    /// <summary>节点稳定唯一标识。</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>节点语义类别。</summary>
    public DutyFlowNodeKind Kind { get; set; } = DutyFlowNodeKind.PullAnchor;

    /// <summary>可选显示名称。</summary>
    public string? Label { get; set; }

    /// <summary>精确三维目标坐标。</summary>
    public DutyFlowVector3 Position { get; set; }

    /// <summary>到达容差半径（yalms）。</summary>
    public float ToleranceYalms { get; set; } = 2.5f;

    /// <summary>显式后继节点 ID（留空则按数组顺序推进至下一节点）。</summary>
    public string? NextNodeId { get; set; }

    /// <summary>Resume after this node only once the step has completed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsCheckpoint { get; set; }

    /// <summary>拉怪锚点：沿途可选推进路点。</summary>
    public List<DutyFlowVector3> Waypoints { get; set => field = value ?? []; } = [];

    /// <summary>拉怪锚点：清怪判定半径（yalms）。</summary>
    public float ClearRadiusYalms { get; set; } = 18f;

    /// <summary>拉怪锚点：可选覆写拉怪策略。</summary>
    public DutyPullPolicy? PullPolicy { get; set; }

    /// <summary>交互/捷径/转场：目标物件静态 DataId（0 表示仅按位置或最近同类交互）。</summary>
    public uint DataId { get; set; }

    /// <summary>交互节点：物件语义类别。</summary>
    public DutyInteractableKind InteractableKind { get; set; } = DutyInteractableKind.Generic;

    /// <summary>交互节点：交互后是否必须确认 SelectYesno 弹窗。</summary>
    public bool RequiresYesNo { get; set; }

    /// <summary>交互节点：是否允许在战斗中直接交互。</summary>
    public bool AllowInCombat { get; set; }

    /// <summary>交互节点：最大允许交互距离（yalms）。</summary>
    public float MaxInteractDistanceYalms { get; set; } = 3.5f;

    /// <summary>交互节点：搜索目标物件的最大半径（yalms）。</summary>
    public float SearchRadiusYalms { get; set; } = 15f;

    /// <summary>交互节点：交互/确认弹窗总超时秒数。</summary>
    public float InteractTimeoutSec { get; set; } = 15f;

    /// <summary>交互节点：是否为可选交互（目标缺失或交互超时/失败时自动跳过而非中止流程）。</summary>
    public bool Optional { get; set; }

    /// <summary>交互节点：可选节点未找到目标时的最大等待秒数（超时自动跳过）。</summary>
    public float MissingSkipTimeoutSec { get; set; } = 3f;

    /// <summary>是否绕过导航网格直走（用于无网格通道或跨缝步行踩点转场）。</summary>
    public bool BypassNavmesh { get; set; }

    /// <summary>节点导航模式（Auto=常规寻路且斜坡自动直走，Navex=强制寻路，DirectWalk=显式跳过寻路按路径点直走）。</summary>
    public DutyFlowNavigationMode NavigationMode { get; set; } = DutyFlowNavigationMode.Auto;

    /// <summary>转场节点：启用绕过导航网格后沿接近方向持续直走的秒数（0 表示不启用定时直走）。</summary>
    public float DirectMoveDurationSec { get; set; }

    /// <summary>拉怪锚点：脱战后等待后续波次刷出或接敌的宽限秒数（0 表示不额外延长防抖）。</summary>
    public float PostCombatWaveGraceSec { get; set; }

    /// <summary>Boss 节点：可选机制轴键或标识。</summary>
    public string? BossKey { get; set; }

    /// <summary>Boss 节点：主 Boss DataId（0 表示任意Boss或按战斗结束判定）。</summary>
    public uint PrimaryBossDataId { get; set; }

    /// <summary>Boss 节点：场地边界参数。</summary>
    public DutyFlowArenaBounds? ArenaBounds { get; set; }

    /// <summary>Boss 节点：开战前是否等待小队成员入场。</summary>
    public bool WaitForParty { get; set; } = true;

    /// <summary>Boss/等待节点：小队集合阈值距离（yalms）。</summary>
    public float PartyGatherDistanceYalms { get; set; } = 18f;

    /// <summary>捷径/转场节点：预期落点三维坐标（可选，用于确认传送成功）。</summary>
    public DutyFlowVector3? ExpectedDestination { get; set; }

    /// <summary>捷径/转场节点：转场确认最小位移距离（yalms）。</summary>
    public float TransitionMinDisplacementYalms { get; set; } = 12f;

    /// <summary>捷径/转场节点：转场等待超时秒数。</summary>
    public float TransitionTimeoutSec { get; set; } = 20f;

    /// <summary>转场节点：是否通过施放 Return 返回技能触发转场。</summary>
    public bool UseReturnSpell { get; set; }

    /// <summary>转场/跨层节点显式语义类别（默认 Auto，兼容历史 flow.json）。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public DutyTransitionKind TransitionKind { get; set; } = DutyTransitionKind.Auto;

    /// <summary>等待节点：等待放行条件。</summary>
    public DutyFlowWaitCondition WaitCondition { get; set; } = DutyFlowWaitCondition.None;

    /// <summary>等待节点：条件阈值（例如 MP 比例 0..1 或集合距离）。</summary>
    public float WaitThreshold { get; set; }

    /// <summary>等待节点：等待超时秒数。</summary>
    public float WaitTimeoutSec { get; set; } = 12f;

    /// <summary>等待节点：超时后是否推进至下一节点而非失败中止。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ContinueOnTimeout { get; set; }

    /// <summary>拉怪锚点/等待节点：推进或等待期间是否忽略战斗状态（不进入战斗保持与自动选敌）。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IgnoreCombat { get; set; }

    /// <summary>等待节点：到达后等待期间是否持续保持目标坐标（供 SetPos 高空/离地等待防下落并按 3D 高度核验集合）。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HoldPositionDuringWait { get; set; }

    /// <summary>脚本节点：脚本唯一标识键。</summary>
    public string? ScriptKey { get; set; }

    /// <summary>脚本节点：脚本内部步骤键。</summary>
    public string? ScriptStep { get; set; }

    /// <summary>脚本节点：步骤执行超时秒数。</summary>
    public float ScriptTimeoutSec { get; set; } = 30f;

    /// <summary>脚本节点：是否在执行脚本前跳过先步行到达节点坐标。</summary>
    public bool SkipArrivalBeforeScript { get; set; }
}

/// <summary>纯 JSON 副本流程文档根模型（对应 <c>*.flow.json</c>）。</summary>
public sealed class DutyFlowDocument
{
    /// <summary>当前支持的 Schema 版本号。</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>Schema 版本号。</summary>
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>目标副本地图 TerritoryId。</summary>
    public uint TerritoryId { get; set; }

    /// <summary>任务搜索器 ContentFinderConditionId。</summary>
    public uint ContentFinderConditionId { get; set; }

    /// <summary>稳定副本标识键（如 <c>sastasha</c>）。</summary>
    public string DutyKey { get; set; } = string.Empty;

    /// <summary>副本显示名称。</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>最低进入等级。</summary>
    public int MinLevel { get; set; } = 1;

    /// <summary>小队人数（常规四人本为 4，八人本为 8）。</summary>
    public int PartySize { get; set; } = 4;

    /// <summary>是否支持亲信战友入口。</summary>
    public bool SupportsTrust { get; set; }

    /// <summary>是否支持剧情辅助器入口。</summary>
    public bool SupportsDutySupport { get; set; } = true;

    /// <summary>是否支持常规任务搜索器入口。</summary>
    public bool SupportsDutyFinder { get; set; } = true;

    /// <summary>是否显式声明本图全图平坦允许全部坐标海拔为 Y=0。</summary>
    public bool AllowZeroElevation { get; set; }

    /// <summary>是否要求使用副本内直接坐标传送模式（SetPos）执行本流程。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RequiresDirectTeleport { get; set; }

    /// <summary>按职能配置的拉怪与等待参数。</summary>
    public List<DutyFlowRoleProfile> RoleProfiles { get; set => field = value ?? []; } = [];

    /// <summary>沿途宝箱位置。只用于匹配可交互的现场宝箱，不作为必经路点。</summary>
    public List<DutyFlowVector3>? RouteChests { get; set; }

    /// <summary>副本流程节点序列。</summary>
    public List<DutyFlowNode> Nodes { get; set => field = value ?? []; } = [];

    /// <summary>解析指定职能的参数配置，未显式配置时返回该职能默认值。</summary>
    public DutyFlowRoleProfile ResolveRoleProfile(DutyFlowRoleCategory role)
    {
        for (var i = 0; i < RoleProfiles.Count; i++)
        {
            if (RoleProfiles[i].Role == role)
                return RoleProfiles[i];
        }

        return DutyFlowRoleProfile.CreateDefault(role);
    }
}

/// <summary><see cref="DutyFlowDocument"/> 源生成 JSON 序列化上下文。</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Converters = [typeof(JsonStringEnumConverter<DutyFlowRoleCategory>),
                  typeof(JsonStringEnumConverter<DutyPullPolicy>),
                  typeof(JsonStringEnumConverter<DutyFlowNodeKind>),
                  typeof(JsonStringEnumConverter<DutyFlowNavigationMode>),
                  typeof(JsonStringEnumConverter<DutyTransitionKind>),
                  typeof(JsonStringEnumConverter<DutyInteractableKind>),
                  typeof(JsonStringEnumConverter<DutyArenaShape>),
                  typeof(JsonStringEnumConverter<DutyFlowWaitCondition>),
                  typeof(JsonStringEnumConverter<DutyFlowValidationSeverity>)])]
[JsonSerializable(typeof(DutyFlowDocument))]
[JsonSerializable(typeof(DutyFlowRecordingDocument))]
[JsonSerializable(typeof(DutyFlowRecordingImportReport))]
[JsonSerializable(typeof(DutyFlowRecordingSample))]
[JsonSerializable(typeof(DutyFlowRecordingEvent))]
[JsonSerializable(typeof(DutyFlowRecordingEventKind))]
[JsonSerializable(typeof(DutyFlowValidationResult))]
[JsonSerializable(typeof(DutyFlowValidationIssue))]
public sealed partial class DutyFlowJsonContext : JsonSerializerContext
{
}
