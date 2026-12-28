using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>单个位移技能的实时冷却与充能观测快照（用于零堆分配查询）。</summary>
public readonly record struct JobMobilityActionRuntime(
    uint ActionId,
    byte CurrentCharges,
    long CooldownRemainingMs = 0,
    bool IsUnlocked = true,
    bool IsUsable = true,
    bool HasSufficientResource = true);

/// <summary>查询位移技能可用性所需的外部环境前置条件快照（纯值类型、零堆分配）。</summary>
public readonly record struct JobMobilityEnvironmentState(
    bool HasValidEnemyTarget = false,
    bool HasSafeAllyTarget = false,
    bool HasSelfStationAnchor = false,
    bool HasHellsGateAnchor = false,
    bool IsNoMovementActive = false,
    bool HasLifeOfTheDragon = false,
    byte SamuraiKenki = 0,
    uint CurrentMp = 10_000u,
    bool PlayerIsMoving = false)
{
    /// <summary>本帧驯兽师的可用技力。</summary>
    public byte BeastmasterTp { get; init; }
}

/// <summary>查询返回的单条可用位移能力候选（含静态画像、当前充能与授权仲裁结果）。</summary>
public readonly record struct JobMobilityAbilityCandidate(
    JobMobilityAbilitySpec Spec,
    byte AvailableCharges,
    byte MaxCharges,
    long CooldownRemainingMs,
    MobilityAuthorizationResult Authorization);

/// <summary>固定容量为 8 的栈上候选位移能力内联缓冲区（零堆分配，可直接隐式转为 Span 传入查询接口）。</summary>
[InlineArray(MaxCapacity)]
public struct JobMobilityCandidateBuffer8
{
    /// <summary>单职业位移能力候选缓冲区容量上限（当前全职业单职最多 4 个技能，8 槽充足）。</summary>
    public const int MaxCapacity = 8;

    private JobMobilityAbilityCandidate _element0;
}
