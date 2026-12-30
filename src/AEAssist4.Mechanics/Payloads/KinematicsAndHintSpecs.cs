using System.Numerics;
using System.Runtime.CompilerServices;

namespace AEAssist4.Mechanics;

/// <summary>单条安全墙阻挡线段（击退碰墙停下，零堆分配）。</summary>
public readonly struct SafeWallSegment
{
    /// <summary>线段起点 XZ 坐标。</summary>
    public Vector2 A { get; init; }
    /// <summary>线段终点 XZ 坐标。</summary>
    public Vector2 B { get; init; }

    /// <summary>构造安全墙阻挡线段。</summary>
    public SafeWallSegment(Vector2 a, Vector2 b)
    {
        A = a;
        B = b;
    }
}

/// <summary>定长 8 条安全墙阻挡线段的内联缓冲（零堆分配）。</summary>
[InlineArray(8)]
public struct SafeWallSegmentBuffer8
{
    private SafeWallSegment _element0;
}

/// <summary>击退逆像可选扩展物理语义（安全墙、停墙、最小距离与作用范围，仅保存在原语冷池）。</summary>
public readonly struct KnockbackPreImageExtras
{
    /// <summary>安全墙阻挡线段缓冲（最多 8 条）。</summary>
    public SafeWallSegmentBuffer8 SafeWalls { get; init; }
    /// <summary>有效安全墙线段数量（0..8）。</summary>
    public byte SafeWallCount { get; init; }
    /// <summary>碰场地边缘是否停下。</summary>
    public bool StopAtWall { get; init; }
    /// <summary>穿过安全墙/边界后是否立即终止位移。</summary>
    public bool StopAfterWall { get; init; }
    /// <summary>最小击退距离（yalms）。</summary>
    public float MinDistanceYalms { get; init; }
    /// <summary>可选击退作用范围限制形状（仅在此形状内的玩家受击退影响）。</summary>
    public HazardSpec? ScopeShape { get; init; }

    /// <summary>是否携带任何扩展物理约束。</summary>
    public bool HasAny =>
        SafeWallCount > 0 || StopAtWall || StopAfterWall || MinDistanceYalms > 0f || ScopeShape.HasValue;
}

/// <summary>运动学与控场覆写类型。</summary>
public enum KinematicsKind : byte
{
    /// <summary>热病（禁止移动与动作）。</summary>
    Pyretic = 0,
    /// <summary>冻结/冰花（判定时必须持续移动）。</summary>
    Freezing = 1,
    /// <summary>加速度炸弹（判定时必须静止）。</summary>
    Acceleration = 2,
    /// <summary>凝视（背对原点）。</summary>
    Gaze = 3,
    /// <summary>击退/吸引（支持径向与定向）。</summary>
    Knockback = 4,
    /// <summary>强制移动。</summary>
    ForcedMarch = 5,
    /// <summary>冰面滑行。</summary>
    ThinIce = 6,
    /// <summary>错乱指路（旋转指针）。</summary>
    Misdirection = 7
}

/// <summary>运动学与控场覆写规约（完整保留定向/径向语义与 <see cref="TargetPartyMask"/>）。</summary>
public readonly struct KinematicsSpec
{
    /// <summary>运动学机制类型。</summary>
    public KinematicsKind Kind { get; init; }

    /// <summary>触发机制的技能 ID，未知时为 0。</summary>
    public uint ActionId { get; init; }
    /// <summary>施法者实体 ID，未知时为 0。</summary>
    public ulong SourceEntityId { get; init; }

    /// <summary>机制原点（凝视/径向击退源）。</summary>
    public Vector2 OriginXZ { get; init; }

    /// <summary>方向弧度（定向击退 / 强制移动偏移角，游戏约定 <c>(sin f, cos f)</c>）。</summary>
    public float DirectionRad { get; init; }

    /// <summary>位移距离（击退 / 强制移动 / 冰滑距离，yalms；负值表示吸引）。</summary>
    public float DistanceYalms { get; init; }

    /// <summary>生效起始时刻（秒）。</summary>
    public float StartSec { get; init; }

    /// <summary>生效结束/判定时刻（秒）。</summary>
    public float EndSec { get; init; }

    /// <summary>是否为径向（true = 从原点向外推开/拉近；false = 沿 <see cref="DirectionRad"/> 定向推送）。</summary>
    public bool IsRadial { get; init; }

    /// <summary>是否为左右分裂定向击退（相对于来源原点与 <see cref="DirectionRad"/> 分界线，右侧推向 +90°、左侧推向 -90°）。</summary>
    public bool IsSplitLeftRight { get; init; }

    /// <summary>防击退免疫状态是否可豁免本机制。</summary>
    public bool ImmuneCanNegate { get; init; }

    /// <summary>受影响小队成员位掩码（不再丢弃成 0UL）。</summary>
    public PartyBitMask TargetPartyMask { get; init; }

    /// <summary>附加参数（如状态 ExtraParam 或正负方向标志）。</summary>
    public int ExtraParam { get; init; }

    /// <summary>强制移动相对玩家朝向的行进偏移弧度（向前=0，向后=π，向左=+π/2，向右=-π/2）。</summary>
    public float MarchDirectionOffsetRad { get; init; }

    /// <summary>是否由宿主结合活跃 AoE 危险重解最优强制移动玩家朝向。</summary>
    public bool SolveOptimalFacing { get; init; }

    /// <summary>击退碰场地边缘是否停下（不掉崖出界）。</summary>
    public bool StopAtWall { get; init; }

    /// <summary>击退穿过安全墙/边界后是否立刻终止。</summary>
    public bool StopAfterWall { get; init; }

    /// <summary>最小击退距离（yalms）。</summary>
    public float MinDistanceYalms { get; init; }

    /// <summary>是否为反向/垂直拉扯（<c>DirBackward</c>）。</summary>
    public bool IsPerpendicularPull { get; init; }

    /// <summary>可选安全墙阻挡线段缓冲（最多 8 条）。</summary>
    public SafeWallSegmentBuffer8 SafeWalls { get; init; }

    /// <summary>有效安全墙线段数量（0..8）。</summary>
    public byte SafeWallCount { get; init; }

    /// <summary>可选击退作用范围限制形状（仅在此形状内的玩家受击退影响）。</summary>
    public HazardSpec? ScopeShape { get; init; }

    /// <summary>将击退规约转换为求解器 <see cref="KnockbackPreImage"/>（保留定向、径向、左右分裂与墙体物理语义）。</summary>
    public KnockbackPreImage ToKnockbackPreImage()
    {
        var dist = MathF.Abs(DistanceYalms);
        KnockbackPreImage preImage;
        if (IsSplitLeftRight)
        {
            preImage = KnockbackPreImage.CreateSplitLeftRight(OriginXZ, DirectionRad, dist, EndSec, canBePreventedByAntiKnockback: ImmuneCanNegate);
        }
        else if (!IsRadial)
        {
            var dir = MechanicsMath.DirectionFromFacing(DirectionRad);
            if (DistanceYalms < 0f || IsPerpendicularPull)
                dir = -dir;
            preImage = KnockbackPreImage.CreateDirectional(dir, dist, EndSec, canBePreventedByAntiKnockback: ImmuneCanNegate);
        }
        else
        {
            preImage = KnockbackPreImage.CreateRadial(OriginXZ, IsPerpendicularPull ? -dist : DistanceYalms, EndSec, canBePreventedByAntiKnockback: ImmuneCanNegate);
        }

        if (StopAtWall || StopAfterWall || MinDistanceYalms > 0f || SafeWallCount > 0 || ScopeShape.HasValue)
        {
            preImage = preImage with
            {
                StopAtWall = StopAtWall,
                StopAfterWall = StopAfterWall,
                MinDistanceYalms = MathF.Max(0f, MinDistanceYalms),
                SafeWalls = SafeWalls,
                SafeWallCount = Math.Min(SafeWallCount, (byte)8),
                ScopeShape = ScopeShape
            };
        }
        return preImage;
    }
}

/// <summary>疾跑调度窗口优先级。</summary>
public enum SprintPriority : byte
{
    /// <summary>必交硬需求（不交必死，允许 Hard PONR 断条抢交）。</summary>
    MandatoryHard = 0,
    /// <summary>应急安全保障窗口。</summary>
    ContingencySafety = 1,
    /// <summary>输出 Uptime 优化窗口。</summary>
    UptimeOptimization = 2
}

/// <summary>非阻塞疾跑窗口规约（纯值类型）。</summary>
public readonly struct SprintWindowSpec
{
    /// <summary>窗口稳定 ID。</summary>
    public uint WindowId { get; init; }

    /// <summary>疾跑窗口优先级。</summary>
    public SprintPriority Priority { get; init; }

    /// <summary>最早可开疾跑时刻（秒）。</summary>
    public float StartSec { get; init; }

    /// <summary>最晚须开启疾跑时刻（秒）。</summary>
    public float EndSec { get; init; }

    /// <summary>预计需覆盖的最小位移距离（yalms）。</summary>
    public float MinDistanceYalms { get; init; }

    /// <summary>ASCII 原因编码（零中文）。</summary>
    public string ReasonCode { get; init; }
}

/// <summary>优先目标类别。</summary>
public enum PriorityTargetKind : byte
{
    /// <summary>转火击杀小怪。</summary>
    FocusAdd = 0,
    /// <summary>打断敌人读条。</summary>
    Interrupt = 1,
    /// <summary>驱散敌方增益。</summary>
    Dispel = 2,
    /// <summary>特定引导目标。</summary>
    BaitTarget = 3,
    /// <summary>禁止攻击目标（如无敌或需停手目标）。</summary>
    Forbidden = 4
}

/// <summary>转火/打断/驱散优先目标规约（纯值类型）。</summary>
public readonly struct PriorityTargetSpec
{
    /// <summary>目标实体 ObjectId。</summary>
    public ulong EntityId { get; init; }

    /// <summary>目标 DataId。</summary>
    public uint DataId { get; init; }

    /// <summary>优先目标类别。</summary>
    public PriorityTargetKind Kind { get; init; }

    /// <summary>优先级（数值越大越优先）。</summary>
    public int Priority { get; init; }

    /// <summary>ASCII 原因编码（零中文）。</summary>
    public string ReasonCode { get; init; }
}

/// <summary>2D 战术雷达标注类别。</summary>
public enum RadarMarkerKind : byte
{
    /// <summary>持久地标点（如 NL-1/NL-2/NL-3）。</summary>
    Landmark = 0,
    /// <summary>走位路点。</summary>
    Waypoint = 1,
    /// <summary>文本提示标注。</summary>
    TextHint = 2,
    /// <summary>两点连线。</summary>
    LineLink = 3,
    /// <summary>圆环范围标注。</summary>
    CircleRing = 4
}

/// <summary>2D 战术雷达标注规约（纯值类型）。</summary>
public readonly struct RadarMarkerSpec
{
    /// <summary>标注稳定 ID。</summary>
    public uint Id { get; init; }

    /// <summary>标注类别。</summary>
    public RadarMarkerKind Kind { get; init; }

    /// <summary>主坐标（X, Z）。</summary>
    public Vector2 PosXZ { get; init; }

    /// <summary>终点坐标（仅 <see cref="RadarMarkerKind.LineLink"/> 使用）。</summary>
    public Vector2 SecondaryXZ { get; init; }

    /// <summary>半径（yalms）。</summary>
    public float RadiusYalms { get; init; }

    /// <summary>RGBA 打包颜色（默认 0 由宿主配色）。</summary>
    public uint ColorRgba { get; init; }

    /// <summary>ASCII 短标签。</summary>
    public string Label { get; init; }

    /// <summary>过期时刻（秒，0 表示长期显示直至撤下）。</summary>
    public float ExpiresAtSec { get; init; }
}

/// <summary>战斗协同提示类别。</summary>
public enum CombatHintKind : byte
{
    /// <summary>坦克换仇。</summary>
    TankSwap = 0,
    /// <summary>减伤窗口。</summary>
    Mitigation = 1,
    /// <summary>驱散敌方增益。</summary>
    Dispel = 2,
    /// <summary>康复驱散友方负面状态。</summary>
    Cleanse = 3,
    /// <summary>定向格挡/反击方向避让。</summary>
    DirectionalParry = 4,
    /// <summary>全屏 AOE 伤害预警。</summary>
    Raidwide = 5,
    /// <summary>打断提示。</summary>
    Interrupt = 6,
    /// <summary>死刑单体/分摊预警。</summary>
    TankBuster = 7,
    /// <summary>治疗检测预警（如满血/死宣奶满）。</summary>
    HealCheck = 8,
    /// <summary>自身必吃伤害预警（如自身点名分散或必承伤分摊，仅驱动个人防御/资源增益技能，不触发团队减伤）。</summary>
    PersonalDamage = 9,
    /// <summary>敌方反伤刺（仅暂停自动攻击，不阻断移动/避险）。</summary>
    EnemySpikes = 10,
    /// <summary>主动取消自身增益/状态（配合 <see cref="CombatHintSpec.StatusesToCancel"/> 使用）。</summary>
    CancelOwnStatus = 11
}

/// <summary>定长 4 个待取消自身状态 ID 的内联缓冲（零堆分配）。</summary>
[InlineArray(4)]
public struct StatusIdBuffer4
{
    private uint _element0;
}

/// <summary>战斗协同提示规约（纯值类型）。</summary>
public readonly struct CombatHintSpec
{
    /// <summary>提示类别。</summary>
    public CombatHintKind Kind { get; init; }

    /// <summary>来源实体 ObjectId。</summary>
    public ulong SourceEntityId { get; init; }

    /// <summary>作用目标 ObjectId。</summary>
    public ulong TargetEntityId { get; init; }

    /// <summary>受影响小队成员位掩码。</summary>
    public PartyBitMask TargetPartyMask { get; init; }

    /// <summary>关联动作或状态 ID。</summary>
    public uint ActionOrStatusId { get; init; }

    /// <summary>触发/生效时刻（秒）。</summary>
    public float TriggerAtSec { get; init; }

    /// <summary>参考方向弧度。</summary>
    public float DirectionRad { get; init; }

    /// <summary>方向半角（弧度）。</summary>
    public float ArcHalfAngleRad { get; init; }

    /// <summary>严重度等级（1..5）。</summary>
    public byte Severity { get; init; }

    /// <summary>ASCII 提示编码（零中文）。</summary>
    public string HintCode { get; init; }

    /// <summary>待取消自身状态 ID 内联缓冲（仅 <see cref="CombatHintKind.CancelOwnStatus"/> 使用，最多 4 个）。</summary>
    public StatusIdBuffer4 StatusesToCancel { get; init; }

    /// <summary>待取消自身状态 ID 有效数量（0..4）。</summary>
    public byte StatusesToCancelCount { get; init; }

    /// <summary>可选场地投影高程/层级标签（0 表示默认层）。</summary>
    public byte ArenaProjectionLayer { get; init; }
}
