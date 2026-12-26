using System.Numerics;

namespace AEAssist4.Mechanics;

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

    /// <summary>位移距离（击退 / 强制移动 / 冰滑距离，雅尔姆；负值表示吸引）。</summary>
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

    /// <summary>将击退规约转换为求解器 <see cref="KnockbackPreImage"/>（保留定向、径向与左右分裂语义）。</summary>
    public KnockbackPreImage ToKnockbackPreImage()
    {
        var dist = MathF.Abs(DistanceYalms);
        if (IsSplitLeftRight)
            return KnockbackPreImage.CreateSplitLeftRight(OriginXZ, DirectionRad, dist, EndSec, canBePreventedByAntiKnockback: ImmuneCanNegate);

        if (!IsRadial)
        {
            var dir = MechanicsMath.DirectionFromFacing(DirectionRad);
            if (DistanceYalms < 0f)
                dir = -dir;
            return KnockbackPreImage.CreateDirectional(dir, dist, EndSec, canBePreventedByAntiKnockback: ImmuneCanNegate);
        }

        return KnockbackPreImage.CreateRadial(OriginXZ, DistanceYalms, EndSec, canBePreventedByAntiKnockback: ImmuneCanNegate);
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

    /// <summary>预计需覆盖的最小位移距离（雅尔姆）。</summary>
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

    /// <summary>半径（雅尔姆）。</summary>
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
    PersonalDamage = 9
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
}
