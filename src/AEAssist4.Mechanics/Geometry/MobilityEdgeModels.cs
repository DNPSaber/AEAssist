using System.Numerics;
using System.Runtime.CompilerServices;

namespace AEAssist4.Mechanics;

/// <summary>离散位移能力的目标指向模式（独立于宿主/Contracts 的纯计算枚举）。</summary>
public enum MobilityEdgeTargetMode : byte
{
    /// <summary>沿自身朝向固定距离前冲（需预转向至移动方向）。</summary>
    SelfForward = 0,
    /// <summary>沿自身反朝向固定距离后跳（需预转向至移动反方向）。</summary>
    SelfBackward = 1,
    /// <summary>突进至指定敌方目标。</summary>
    TargetEnemy = 2,
    /// <summary>位移至指定友方队友。</summary>
    TargetAlly = 3,
    /// <summary>指定地面坐标落点位移。</summary>
    GroundTarget = 4,
    /// <summary>返回预设地面锚点（如黑魔纹/地狱之门）。</summary>
    AnchorReturn = 5
}

/// <summary>离散位移能力的运动学类别。</summary>
public enum MobilityEdgeKinematics : byte
{
    /// <summary>直线滑步/冲刺（须校验整条起止线段不穿越致命威胁、空洞与死亡墙）。</summary>
    SlideDash = 0,
    /// <summary>瞬移须安全落地，可以跨越普通地面危险和空洞，但不能穿过生效中的瞬移屏障。</summary>
    Blink = 1
}

/// <summary>离散位移能力允许参与的战术用途标志位。</summary>
[Flags]
public enum MobilityEdgeUsageFlags : byte
{
    /// <summary>未指定用途。</summary>
    None = 0,
    /// <summary>躲避危险/机制（Evade-Edge）。</summary>
    Evade = 1 << 0,
    /// <summary>返场或转火突进至近战攻击环（Re-engage-Edge）。</summary>
    ReEngage = 1 << 1,
    /// <summary>远离威胁后撤步。</summary>
    Backstep = 1 << 2,
    /// <summary>返回增益或安全锚点。</summary>
    AnchorReturn = 1 << 3,
    /// <summary>借队友坐标瞬移/滑步归位。</summary>
    AllySnap = 1 << 4
}

/// <summary>求解器规划出的离散位移边类别。</summary>
public enum PlannedMobilityEdgeKind : byte
{
    /// <summary>未使用离散位移边。</summary>
    None = 0,
    /// <summary>躲避边（救命或显著优于纯步行）。</summary>
    Evade = 1,
    /// <summary>返场/转火突进边（重返近战攻击环）。</summary>
    ReEngage = 2,
    /// <summary>返回地面锚点边。</summary>
    AnchorReturn = 3
}

/// <summary>纯计算离散位移能力输入描述（纯值类型、零堆分配，供宿主按职业与充能策略 1:1 映射传入）。</summary>
public readonly struct MobilityEdgeOption
{
    /// <summary>技能动作 ID（非 0 表示有效能力）。</summary>
    public uint ActionId { get; init; }
    /// <summary>关联实体 ObjectId（用于突进敌人或跳队友）。</summary>
    public ulong TargetEntityId { get; init; }
    /// <summary>Stack carrier when this ally is an optional route into the stack.</summary>
    public ulong StackTargetId { get; init; }
    /// <summary>固定目标或锚点坐标 XZ（用于敌方目标、友方队友或魔纹/回归锚点）。</summary>
    public Vector2 FixedTargetPosXZ { get; init; }
    /// <summary>Target radius for a dash that stops at the near edge.</summary>
    public float TargetHitboxRadiusYalms { get; init; }
    /// <summary>目标指向模式。</summary>
    public MobilityEdgeTargetMode TargetMode { get; init; }
    /// <summary>运动学类别（直线滑步或瞬移）。</summary>
    public MobilityEdgeKinematics KinematicsKind { get; init; }
    /// <summary>技能最小施放距离（yalms）。</summary>
    public float MinRangeYalms { get; init; }
    /// <summary>技能最大施放距离（yalms）。</summary>
    public float MaxRangeYalms { get; init; }
    /// <summary>固定方向前冲/后跳位移距离（yalms）。</summary>
    public float FixedDistanceYalms { get; init; }
    /// <summary>动作僵直/后摇时长（秒；&lt;= 0 时取默认 0.60s）。</summary>
    public float AnimationLockSec { get; init; }
    /// <summary>触发位移前的前摇延迟（秒）。</summary>
    public float ActivationDelaySec { get; init; }
    /// <summary>宿主按 Tier 0/1/2 与充能余量换算的使用代价折算（yalms 等效，避免纯库硬编码职业）。</summary>
    public float UsageCostPenaltyYalms { get; init; }
    /// <summary>释放该位移技能是否允许/会导致打断当前读条。</summary>
    public bool CanBreakCast { get; init; }
    /// <summary>是否仅限生存救命危局使用（如未获租约的带威力突进）。</summary>
    public bool IsSurvivalOnly { get; init; }
    /// <summary>Use an optional ally dash only when the landing supports melee attacks.</summary>
    public bool PreferMeleeUptime { get; init; }
    /// <summary>允许参与规划的用途标志位。</summary>
    public MobilityEdgeUsageFlags UsageFlags { get; init; }

    internal bool IsEnemyBackstep => TargetMode == MobilityEdgeTargetMode.TargetEnemy
        && (UsageFlags & MobilityEdgeUsageFlags.Backstep) != 0;

    public static bool CanMaintainMelee(in CombatValueField combatValue, Vector2 landing) =>
        combatValue.IsActive && combatValue.IsMelee && combatValue.HasCombatTarget
        && combatValue.IsWithinAttackRange(landing) && !combatValue.IsInsideDirectionalParry(landing);

    /// <summary>按目标中心和碰撞半径检查射程，再按位移方向计算落点。</summary>
    public bool TryGetTargetLanding(Vector2 player, out Vector2 landing)
    {
        landing = default;
        if (TargetEntityId == 0UL || TargetMode is not (MobilityEdgeTargetMode.TargetEnemy or MobilityEdgeTargetMode.TargetAlly))
            return false;

        var away = player - FixedTargetPosXZ;
        var distance = away.Length();
        if (!float.IsFinite(distance) || !IsWithinRange(distance))
            return false;

        if (IsEnemyBackstep)
        {
            if (distance <= 0.001f || !(FixedDistanceYalms > 0f) || !(MaxRangeYalms > 0f))
                return false;
            landing = player + (away / distance) * FixedDistanceYalms;
        }
        else
        {
            landing = FixedTargetPosXZ;
            if (TargetHitboxRadiusYalms > 0f && distance > TargetHitboxRadiusYalms && distance > 0.001f)
                landing += (away / distance) * TargetHitboxRadiusYalms;
        }
        return float.IsFinite(landing.X) && float.IsFinite(landing.Y);
    }

    internal bool IsWithinRange(float distance)
    {
        if (TargetMode is MobilityEdgeTargetMode.SelfForward or MobilityEdgeTargetMode.SelfBackward)
        {
            var fixedDist = FixedDistanceYalms > 0f ? FixedDistanceYalms : MaxRangeYalms;
            return fixedDist > 0.25f && MathF.Abs(distance - fixedDist) <= 0.15f;
        }

        if (MinRangeYalms > 0f && distance < MinRangeYalms - 0.05f)
            return false;

        var maxRange = MaxRangeYalms > 0f ? MaxRangeYalms : 25.0f;
        if (TargetMode == MobilityEdgeTargetMode.TargetEnemy && TargetHitboxRadiusYalms > 0f)
            maxRange += TargetHitboxRadiusYalms;

        return distance <= maxRange + 0.05f;
    }

    /// <summary>是否为有效位移能力条目。</summary>
    public bool IsValid => ActionId != 0u;
}

/// <summary>定长 8 槽离散位移能力内联缓冲（零堆分配）。</summary>
[InlineArray(8)]
public struct MobilityEdgeOptionBuffer8
{
    private MobilityEdgeOption _element0;
}

/// <summary>固定 8 槽零分配离散位移能力输入缓冲（空时与现有纯步行求解 100% 等价）。</summary>
public struct MobilityOptionBuffer
{
    /// <summary>最大并发位移能力条目数。</summary>
    public const int MaxOptions = 8;

    private MobilityEdgeOptionBuffer8 _options;
    private byte _count;

    /// <summary>空位移能力缓冲。</summary>
    public static MobilityOptionBuffer Empty => default;

    /// <summary>当前有效位移能力数量（0..8）。</summary>
    public readonly int Count => _count;

    /// <summary>是否不含任何可用位移能力。</summary>
    public readonly bool IsEmpty => _count == 0;

    /// <summary>按索引读取第 <paramref name="index"/> 条位移能力。</summary>
    public readonly MobilityEdgeOption this[int index]
    {
        get
        {
            if ((uint)index >= _count)
                throw new ArgumentOutOfRangeException(nameof(index));
            return _options[index];
        }
    }

    /// <summary>追加一条可用位移能力（按 ActionId + TargetEntityId 去重，最多 8 条）。</summary>
    public bool TryAdd(in MobilityEdgeOption option)
    {
        if (!option.IsValid)
            return false;

        for (var i = 0; i < _count; i++)
        {
            if (_options[i].ActionId == option.ActionId && _options[i].TargetEntityId == option.TargetEntityId)
            {
                _options[i] = option;
                return true;
            }
        }

        if (_count >= MaxOptions)
            return false;

        _options[_count++] = option;
        return true;
    }

    /// <summary>清空位移能力缓冲。</summary>
    public void Clear()
    {
        _count = 0;
    }
}

/// <summary>求解器输出的离散位移边执行方案（纯值类型、零堆分配）。</summary>
public readonly struct PlannedMobilityAction
{
    /// <summary>空位移方案。</summary>
    public static PlannedMobilityAction None => default;

    /// <summary>是否建议执行离散位移技能。</summary>
    public bool HasAction { get; init; }
    /// <summary>建议执行的技能动作 ID。</summary>
    public uint ActionId { get; init; }
    /// <summary>位移边战术类别（躲避 / 返场突进 / 锚点回归）。</summary>
    public PlannedMobilityEdgeKind EdgeKind { get; init; }
    /// <summary>预测安全落点坐标 XZ。</summary>
    public Vector2 LandingPosXZ { get; init; }
    /// <summary>释放前要求的角色朝向弧度（FFXIV 约定 <c>atan2(dx, dz)</c>；后跳为移动方向 + π）。</summary>
    public float RequiredPreFacingRad { get; init; }
    /// <summary>是否必须先预转向至 <see cref="RequiredPreFacingRad"/> 再施放。</summary>
    public bool RequiresPreFacing { get; init; }
    /// <summary>位移目标实体 ObjectId（仅指向敌人/队友时非 0）。</summary>
    public ulong TargetEntityId { get; init; }
    /// <summary>Stack carrier to revalidate before the optional dash.</summary>
    public ulong StackTargetId { get; init; }
    /// <summary>建议执行位移的绝对逻辑时刻（秒；支持等待余波结算后立刻返场突进）。</summary>
    public float ExecuteAtSec { get; init; }
    /// <summary>相对纯步行方案净节省的移动距离（yalms）。</summary>
    public float NetSavedWalkYalms { get; init; }
    /// <summary>相对纯步行方案净挽回的 GCD 当量。</summary>
    public float NetSavedGcds { get; init; }
    /// <summary>是否属于纯步行无法按时逃生的生存必选救命位移。</summary>
    public bool IsSurvivalMandatory { get; init; }
}
