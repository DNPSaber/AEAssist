using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace AEAssist4.Mechanics;

/// <summary>非平面遍历与机制免疫状态位掩码（最多 8 位独立状态）。</summary>
[Flags]
[JsonConverter(typeof(JsonStringEnumConverter<TraversalStateMask>))]
public enum TraversalStateMask : byte
{
    /// <summary>无特殊遍历状态。</summary>
    None = 0,
    /// <summary>浮空状态（常用于豁免地震/熔岩等地面 AoE，同时可能易伤对空技能）。</summary>
    Levitating = 1 << 0,
    /// <summary>潜伏/下沉状态（用于豁免水面或上层机制）。</summary>
    Submerged = 1 << 1,
    /// <summary>变身/形态切换状态（如宝箱变老等机制态）。</summary>
    Transformed = 1 << 2,
    /// <summary>极性 A 状态。</summary>
    PolarityA = 1 << 3,
    /// <summary>极性 B 状态。</summary>
    PolarityB = 1 << 4,
    /// <summary>副本自定义状态位 0。</summary>
    Custom0 = 1 << 5,
    /// <summary>副本自定义状态位 1。</summary>
    Custom1 = 1 << 6,
    /// <summary>副本自定义状态位 2。</summary>
    Custom2 = 1 << 7
}

/// <summary>8 位遍历状态各自对应的绝对过期时刻内联缓冲（秒；0 或非有限值表示无限/未知持续）。</summary>
[InlineArray(8)]
public struct StateExpiryBuffer8
{
    private float _element0;
}

/// <summary>
/// 危险原语的状态与岛屿作用域条件（3 字节纯值类型，零初始化安全）。
/// 内部以 <c>IslandIdPlusOne</c> 编码岛屿（0 = 任意岛屿，1..13 = 岛屿 0..12），确保 <c>default</c> 永不误过滤 0 号岛。
/// </summary>
public readonly struct HazardStateCondition
{
    /// <summary>表示作用于全部平台岛屿的哨兵值（0xFF）。</summary>
    public const byte AnyIsland = 0xFF;

    private readonly byte _islandIdPlusOne;

    /// <summary>任意一位激活时免疫该危险的状态位掩码（如地震填 <see cref="TraversalStateMask.Levitating"/>）。</summary>
    public TraversalStateMask ImmuneWhenAny { get; init; }

    /// <summary>仅当任意一位激活时才受该危险影响的状态位掩码（如对空风暴填 <see cref="TraversalStateMask.Levitating"/>）。</summary>
    public TraversalStateMask VulnerableOnlyWhenAny { get; init; }

    /// <summary>内部偏移编码的岛屿 ID（0 = 任意岛屿，1..255 = 岛屿 0..254）。</summary>
    public byte IslandIdPlusOne
    {
        get => _islandIdPlusOne;
        init => _islandIdPlusOne = value;
    }

    /// <summary>危险所属平台岛屿 ID（<see cref="AnyIsland"/> 表示全部岛屿）。</summary>
    public byte IslandId
    {
        get => _islandIdPlusOne == 0 ? AnyIsland : (byte)(_islandIdPlusOne - 1);
        init => _islandIdPlusOne = value == AnyIsland ? (byte)0 : (byte)(value + 1);
    }

    /// <summary>是否配置了任何免疫、易伤或岛屿作用域条件。</summary>
    public bool HasAnyCondition =>
        ImmuneWhenAny != TraversalStateMask.None
        || VulnerableOnlyWhenAny != TraversalStateMask.None
        || _islandIdPlusOne != 0;

    /// <summary>无条件默认实例（全岛、无免疫、无条件易伤）。</summary>
    public static HazardStateCondition None => default;

    /// <summary>判断给定岛屿是否命中本危险的作用域。</summary>
    public bool MatchesIsland(byte islandId) =>
        _islandIdPlusOne == 0 || islandId == AnyIsland || (byte)(_islandIdPlusOne - 1) == islandId;

    /// <summary>构造状态与岛屿条件值。</summary>
    public static HazardStateCondition Create(
        TraversalStateMask immuneWhenAny = TraversalStateMask.None,
        TraversalStateMask vulnerableOnlyWhenAny = TraversalStateMask.None,
        byte islandId = AnyIsland) =>
        new()
        {
            ImmuneWhenAny = immuneWhenAny,
            VulnerableOnlyWhenAny = vulnerableOnlyWhenAny,
            IslandId = islandId
        };
}

/// <summary>单个副本特殊技能（Duty Action）槽位的瞬时可用性快照。</summary>
public readonly struct DutyActionSlotState
{
    /// <summary>原始技能 ActionId。</summary>
    public uint ActionId { get; init; }

    /// <summary>调整后实际执行的 ActionId。</summary>
    public uint AdjustedActionId { get; init; }

    /// <summary>该槽位当前是否处于激活可用状态。</summary>
    public bool IsActive { get; init; }

    /// <summary>当前剩余充能层数。</summary>
    public byte CurrentCharges { get; init; }

    /// <summary>最大充能层数（0 表示非充能类常规冷却技能）。</summary>
    public byte MaxCharges { get; init; }

    /// <summary>剩余冷却秒数。</summary>
    public float CooldownRemainingSec { get; init; }

    /// <summary>咏唱时长秒数（0 表示瞬发）。</summary>
    public float CastTimeSec { get; init; }

    /// <summary>是否占用公共冷却（GCD）。</summary>
    public bool IsGcd { get; init; }

    /// <summary>是否为地面指定目标区域技能。</summary>
    public bool IsTargetArea { get; init; }

    /// <summary>有效射程（yalms）。</summary>
    public float RangeYalms { get; init; }

    /// <summary>有效技能 ID（优先 <see cref="AdjustedActionId"/>）。</summary>
    public uint EffectiveActionId => AdjustedActionId != 0u ? AdjustedActionId : ActionId;

    /// <summary>距离下次可释放的剩余秒数（不可用时为正无穷）。</summary>
    public float ReadyInSec
    {
        get
        {
            if (!IsActive)
                return float.PositiveInfinity;
            if (CurrentCharges > 0)
                return 0f;
            if (MaxCharges == 0)
                return MathF.Max(0f, CooldownRemainingSec);
            return CooldownRemainingSec > 0f && float.IsFinite(CooldownRemainingSec)
                ? CooldownRemainingSec
                : float.PositiveInfinity;
        }
    }

    /// <summary>当前帧是否可立即释放。</summary>
    public bool IsReadyNow => ReadyInSec <= 0.05f;
}

/// <summary>
/// 玩家当前非平面遍历状态、所在岛屿、高度、滞空锁及副本特殊技能快照（零堆分配、零初始化安全）。
/// </summary>
public struct TraversalStateSnapshot
{
    /// <summary>表示未绑定显式岛屿的哨兵值（0xFF）。</summary>
    public const byte AnyIsland = HazardStateCondition.AnyIsland;

    private byte _currentIslandIdPlusOne;
    private StateExpiryBuffer8 _stateExpirySec;

    /// <summary>当前激活的遍历状态位掩码。</summary>
    public TraversalStateMask ActiveMask { get; set; }

    /// <summary>内部偏移编码的当前岛屿 ID（0 = 未显式指定，1..255 = 岛屿 0..254）。</summary>
    public byte CurrentIslandIdPlusOne
    {
        readonly get => _currentIslandIdPlusOne;
        set => _currentIslandIdPlusOne = value;
    }

    /// <summary>当前所在平台岛屿 ID（<see cref="AnyIsland"/> 表示未显式绑定）。</summary>
    public byte CurrentIslandId
    {
        readonly get => _currentIslandIdPlusOne == 0 ? AnyIsland : (byte)(_currentIslandIdPlusOne - 1);
        set => _currentIslandIdPlusOne = value == AnyIsland ? (byte)0 : (byte)(value + 1);
    }

    /// <summary>是否已显式绑定具体平台岛屿。</summary>
    public readonly bool HasExplicitIsland => _currentIslandIdPlusOne != 0;

    /// <summary>当前世界高度 Y（yalms）。</summary>
    public float ElevationY { get; set; }

    /// <summary>是否处于弹跳滞空/传送/动作锁定不可控移动期。</summary>
    public bool IsAirborneOrLocked { get; set; }

    /// <summary>滞空/动作锁定剩余秒数。</summary>
    public float AirborneLockRemainingSec { get; set; }

    /// <summary>副本特殊技能槽位 0（游戏内特殊技能 1）。</summary>
    public DutyActionSlotState DutyAction0 { get; set; }

    /// <summary>副本特殊技能槽位 1（游戏内特殊技能 2）。</summary>
    public DutyActionSlotState DutyAction1 { get; set; }

    /// <summary>默认空快照（无状态、任意岛屿、无锁定）。</summary>
    public static TraversalStateSnapshot Default => default;

    /// <summary>读取第 <paramref name="bit"/> 位（0..7）遍历状态的绝对过期时刻（秒；0 或非有限值表示无有限过期）。</summary>
    public readonly float GetStateExpirySec(int bit) => (uint)bit < 8u ? _stateExpirySec[bit] : 0f;

    /// <summary>设置第 <paramref name="bit"/> 位（0..7）遍历状态的绝对过期时刻（秒）。</summary>
    public void SetStateExpirySec(int bit, float absSec)
    {
        if ((uint)bit < 8u)
            _stateExpirySec[bit] = absSec;
    }

    /// <summary>按 0-based 槽位号读取副本特殊技能状态（0 = 槽位 1，1 = 槽位 2）。</summary>
    public readonly DutyActionSlotState GetDutyAction(byte slot) => slot == 1 ? DutyAction1 : DutyAction0;

    /// <summary>获取内部过期缓冲只读副本。</summary>
    public readonly StateExpiryBuffer8 StateExpiryBuffer => _stateExpirySec;

    /// <summary>使用指定过期缓冲覆写全部 8 位过期时刻。</summary>
    public void SetStateExpiryBuffer(in StateExpiryBuffer8 buffer) => _stateExpirySec = buffer;
}

/// <summary>单个离散平台岛屿规约（支持多层垂直叠置与定时塌陷）。</summary>
public readonly struct PlatformIslandSpec
{
    /// <summary>默认高度匹配容差（yalms）。</summary>
    public const float DefaultElevationToleranceY = 2.5f;

    /// <summary>平台岛屿唯一编号（0..11）。</summary>
    public byte IslandId { get; init; }

    /// <summary>本岛屿独立可行走二维边界。</summary>
    public ArenaBoundsSpec Bounds { get; init; }

    /// <summary>平台基准高度 Y（yalms）。</summary>
    public float ElevationY { get; init; }

    /// <summary>高度归属判定容差（yalms；&lt;= 0 时采用默认 2.5y）。</summary>
    public float ElevationToleranceY { get; init; }

    /// <summary>当前时刻是否可行走。</summary>
    public bool IsWalkableNow { get; init; }

    /// <summary>预计塌陷/失效绝对时刻（秒；&lt;= 0 或非有限值表示不会塌陷）。</summary>
    public float CollapseAtSec { get; init; }

    /// <summary>有效高度匹配容差（yalms）。</summary>
    public float EffectiveElevationToleranceY => ElevationToleranceY > 0f ? ElevationToleranceY : DefaultElevationToleranceY;

    /// <summary>判断岛屿在给定绝对时刻是否仍可行走。</summary>
    public bool IsWalkableAt(float absSec) =>
        IsWalkableNow && (CollapseAtSec <= 0f || !float.IsFinite(CollapseAtSec) || absSec < CollapseAtSec);
}

/// <summary>交互物/机关触发方式。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AffordanceTriggerKind>))]
public enum AffordanceTriggerKind : byte
{
    /// <summary>走入区域自动触发（弹跳垫、传送门、浮空/落地风圈等）。</summary>
    WalkInZone = 0,
    /// <summary>靠近并交互场景物体/NPC（宝箱、装置、龙枪等）。</summary>
    InteractActor = 1,
    /// <summary>释放副本特殊技能（原地或目标触发）。</summary>
    DutyAction = 2
}

/// <summary>交互物对遍历状态掩码的操作类型。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AffordanceStateOp>))]
public enum AffordanceStateOp : byte
{
    /// <summary>不修改遍历状态。</summary>
    None = 0,
    /// <summary>置位目标状态位（或刷新其过期时间）。</summary>
    Set = 1,
    /// <summary>清除目标状态位。</summary>
    Clear = 2,
    /// <summary>翻转目标状态位（如浮空开关型特殊技能）。</summary>
    Toggle = 3
}

/// <summary>交互物位移弹射模式。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AffordanceLaunchMode>))]
public enum AffordanceLaunchMode : byte
{
    /// <summary>无位移弹射（仅原地状态切换或非位移交互）。</summary>
    None = 0,
    /// <summary>固定落点弹射或传送。</summary>
    FixedLanding = 1,
    /// <summary>按玩家朝向定向弹射（触发前需锁定朝向）。</summary>
    FacingDirectional = 2,
    /// <summary>从触发中心沿径向向外弹射（触发前需对准方向）。</summary>
    RadialFromCenter = 3
}

/// <summary>
/// 非平面遍历与状态切换交互物规约（纯值类型，零堆分配）。
/// 统一建模弹跳垫、传送门、状态区域、可交互物件与副本特殊技能。
/// </summary>
public readonly struct AffordanceSpec
{
    /// <summary>交互物稳定标识 ID。</summary>
    public uint Id { get; init; }

    /// <summary>触发方式。</summary>
    public AffordanceTriggerKind TriggerKind { get; init; }

    /// <summary>状态掩码操作类型。</summary>
    public AffordanceStateOp StateOp { get; init; }

    /// <summary>位移弹射模式。</summary>
    public AffordanceLaunchMode LaunchMode { get; init; }

    /// <summary>起点所属平台岛屿 ID（<see cref="HazardStateCondition.AnyIsland"/> 表示任意岛屿可用）。</summary>
    public byte FromIslandId { get; init; }

    /// <summary>触发点世界 XZ 坐标。</summary>
    public Vector2 TriggerXZ { get; init; }

    /// <summary>触发有效半径（yalms）。</summary>
    public float TriggerRadiusYalms { get; init; }

    /// <summary>关联交互实体 ObjectId（0 表示静态或未绑定）。</summary>
    public ulong TargetEntityId { get; init; }

    /// <summary>关联交互实体 DataId（用于按 DataId 查找可交互物体）。</summary>
    public uint TargetDataId { get; init; }

    /// <summary>副本特殊技能 0-based 槽位（0 = 特殊技能 1，1 = 特殊技能 2）。</summary>
    public byte DutyActionSlot { get; init; }

    /// <summary>副本特殊技能 ActionId（0 表示按槽位匹配）。</summary>
    public uint DutyActionId { get; init; }

    /// <summary>触发本交互物前必须具备的遍历状态位掩码。</summary>
    public TraversalStateMask RequiredEntryStateMask { get; init; }

    /// <summary>触发瞬间是否要求停步静止（如读条交互或防漂移特殊技能）。</summary>
    public bool RequiresStillnessToTrigger { get; init; }

    /// <summary>目标落点所属平台岛屿 ID。</summary>
    public byte ToIslandId { get; init; }

    private readonly Vector2 _landingXZ;
    private readonly bool _hasLandingXZ;

    /// <summary>目标落点 XZ 坐标（赋值时自动将 <see cref="HasLandingXZ"/> 置为 true，支持真实原点 <c>(0, 0)</c>）。</summary>
    public Vector2 LandingXZ
    {
        get => _landingXZ;
        init
        {
            _landingXZ = value;
            _hasLandingXZ = true;
        }
    }

    /// <summary>是否显式指定了 <see cref="LandingXZ"/>（允许真实原点 <c>(0, 0)</c>；可在赋值 <see cref="LandingXZ"/> 后显式覆写）。</summary>
    public bool HasLandingXZ
    {
        get => _hasLandingXZ;
        init => _hasLandingXZ = value;
    }

    /// <summary>定向/径向弹射水平距离（yalms）。</summary>
    public float LaunchDistanceYalms { get; init; }

    /// <summary>起跳/触发点高度 Y（yalms；<see cref="HasStartY"/> 为 false 时回退至起点岛屿高度）。</summary>
    public float StartY { get; init; }

    /// <summary>是否显式指定了 <see cref="StartY"/>（允许真实高度 <c>Y = 0</c>）。</summary>
    public bool HasStartY { get; init; }

    /// <summary>落点高度 Y（yalms；<see cref="HasEndY"/> 为 false 时回退至目标岛屿高度）。</summary>
    public float EndY { get; init; }

    /// <summary>是否显式指定了 <see cref="EndY"/>（允许真实高度 <c>Y = 0</c>）。</summary>
    public bool HasEndY { get; init; }

    /// <summary>弹跳抛物线额外弧顶抬升高度（yalms；0 表示由渲染层自动估算）。</summary>
    public float ArcApexLiftY { get; init; }

    /// <summary>受本次状态操作影响的遍历状态位掩码。</summary>
    public TraversalStateMask StateDeltaMask { get; init; }

    /// <summary>赋予状态的持续秒数（&lt;= 0 表示永久/直至显式解除）。</summary>
    public float GrantedStateDurationSec { get; init; }

    /// <summary>动作僵直/锁定秒数（不可移动或不可重复触发窗口）。</summary>
    public float ActionLockoutSec { get; init; }

    /// <summary>空中飞行/传送耗时秒数。</summary>
    public float FlightDurationSec { get; init; }

    /// <summary>交互物生效起始绝对时刻（秒）。</summary>
    public float ValidFromSec { get; init; }

    /// <summary>交互物失效绝对时刻（秒；&lt;= 0 或非有限值表示不限时）。</summary>
    public float ValidUntilSec { get; init; }

    /// <summary>是否为一次性消耗品（单次触发后在后续规划跳中不可复用）。</summary>
    public bool IsOneShotConsumable { get; init; }

    /// <summary>是否强制执行该交互物或副本特殊技能（无需等待 <see cref="SolveTier.Unavoidable"/> 或状态/岛屿目标触发）。</summary>
    public bool ForceExecute { get; init; }

    /// <summary>是否为传送门类型（区分于抛物线弹跳垫）。</summary>
    public bool IsPortal { get; init; }

    /// <summary>是否会引发跨岛/位移跃迁。</summary>
    public bool IsIslandTransition => IsPortal || LaunchMode != AffordanceLaunchMode.None;

    /// <summary>计算将本交互物的状态操作应用于 <paramref name="current"/> 后的新状态掩码。</summary>
    public TraversalStateMask ApplyStateOp(TraversalStateMask current) => StateOp switch
    {
        AffordanceStateOp.Set => current | StateDeltaMask,
        AffordanceStateOp.Clear => current & ~StateDeltaMask,
        AffordanceStateOp.Toggle => current ^ StateDeltaMask,
        _ => current
    };

    /// <summary>判断交互物在给定绝对时刻是否处于有效期内。</summary>
    public bool IsValidAt(float absSec) =>
        absSec >= ValidFromSec && (ValidUntilSec <= 0f || !float.IsFinite(ValidUntilSec) || absSec <= ValidUntilSec);
}
