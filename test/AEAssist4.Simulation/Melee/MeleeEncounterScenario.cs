using AEAssist4.Jobs;

namespace AEAssist4.Simulation.Melee;

/// <summary>Boss 在指定时间区间内相对基准朝向发生旋转的机制事件。</summary>
public readonly record struct BossFacingEvent(long StartMs, long EndMs, float FacingDeltaRadians);

/// <summary>机制强制玩家停留在指定身位扇区（如正面分摊/侧面分散）的时间窗口。</summary>
public readonly record struct ForcedSectorWindow(long StartMs, long EndMs, byte Sector);

/// <summary>机制强制近战玩家远离目标碰撞箱外缘指定距离的时间窗口。</summary>
public readonly record struct DisengageWindow(long StartMs, long EndMs, float DistanceYalms);

/// <summary>机制迫使玩家在近战射程内持续绕圈移动（如引导地火/泥潭，期间保持 <c>IsMoving = true</c>）的时间窗口。</summary>
public readonly record struct ForcedOrbitWindow(long StartMs, long EndMs, float AngularSpeedRadiansPerSec = 0.8f);

/// <summary>近战副本模拟场景配置：描述玩家追击速度、背/侧交界贴边走位、Boss 转向、锁身位与远离窗口。</summary>
public sealed record MeleeEncounterScenario(string Name)
{
    /// <summary>是否自动追击移动或跳跃的目标。</summary>
    public bool ChaseBoss { get; init; } = true;

    /// <summary>玩家移动速度（yalms/s），默认 6.0 对齐游戏内常态战斗移速。</summary>
    public float MoveSpeedYalmsPerSec { get; init; } = 6.0f;

    /// <summary>贴近目标时保持的碰撞箱外缘距离（yalms），默认 2.0（近战射程 3.0 内留出裕量）。</summary>
    public float PreferredRangeOffsetYalms { get; init; } = 2.0f;

    /// <summary>统计近战贴身率所使用的近战有效射程阈值（yalms）。</summary>
    public float MeleeRangeYalms { get; init; } = 3.0f;

    /// <summary>无机制锁身位且未指定期望身位时，玩家默认站立的身位扇区。</summary>
    public byte DefaultSector { get; init; } = JobActionPositional.Rear;

    /// <summary>
    /// 为 <c>true</c>（默认）时，模拟真实高难近战玩家：未被机制锁身位或强制远离期间，会按真实移速向期望身位移动，
    /// 正常状态下可达到 95%–100% 身位命中率，仅在机制锁身位或突发 Boss 转向时依赖真北；
    /// 为 <c>false</c> 时玩家固定停留在 <see cref="DefaultSector"/>（极端不走位压力测试）。
    /// </summary>
    public bool FollowDesiredPositional { get; init; } = true;

    /// <summary>
    /// 为 <c>true</c>（默认）时，玩家在自由走位阶段紧贴背/侧 135° 交界线两侧（背面 145° / 侧面 125°）微调切换身位，
    /// 复现高难实战中“贴角一小步切背侧”的真实操作；为 <c>false</c> 时走向正背（180°）与正侧（90°）。
    /// </summary>
    public bool HugPositionalCorner { get; init; } = true;

    /// <summary>Boss 转向或新期望身位出现时的玩家反应延迟（毫秒），默认 0 表示立即响应；可设为 150–300ms 模拟真人反应窗。</summary>
    public long ReactionDelayMs { get; init; }

    /// <summary>
    /// 为 <c>true</c>（默认）时，常规身位微调会尊重 500ms 滑步窗，不在正在读条（如完人/团契/居合）的滑步窗外强行迈步打断咏唱；
    /// 机制强制远离（<see cref="DisengageWindows"/>）与强锁身位（<see cref="ForcedSectors"/>）仍立即执行移动。
    /// </summary>
    public bool RespectSlidecastWindow { get; init; } = true;

    /// <summary>走位噪声的确定性随机种子（配合 <see cref="Imperfection"/> 使用，同一种子保证逐帧可复现）。</summary>
    public ulong MovementSeed { get; init; } = 1;

    /// <summary>玩家不完美走位噪声配置（默认 <see cref="MovementImperfectionProfile.Ideal"/> 零噪声）。</summary>
    public MovementImperfectionProfile Imperfection { get; init; } = MovementImperfectionProfile.Ideal;

    /// <summary>Boss 转向事件列表（按相对基准朝向的弧度偏移生效，区间结束后恢复基准朝向）。</summary>
    public IReadOnlyList<BossFacingEvent> BossFacingEvents { get; init; } = [];

    /// <summary>强制机制站位窗口列表（生效时优先于主动走位与默认扇区）。</summary>
    public IReadOnlyList<ForcedSectorWindow> ForcedSectors { get; init; } = [];

    /// <summary>强制远离目标窗口列表（生效时玩家移出近战射程，结束后再以正常移速跑回）。</summary>
    public IReadOnlyList<DisengageWindow> DisengageWindows { get; init; } = [];

    /// <summary>近战圈内持续绕目标移动窗口列表（模拟引导地火/泥潭等不远离但必须连续走位的机制）。</summary>
    public IReadOnlyList<ForcedOrbitWindow> ForcedOrbits { get; init; } = [];
}

/// <summary>常用的近战副本测试预设场景（职业无关，适用于全六近战基准与回归测试）。</summary>
public static class MeleeEncounterPresets
{
    /// <summary>真实高难近战追击场景：贴背/侧角主动打身位并追击跳跃/移动目标（适用于 M2S 等多位移时间轴）。</summary>
    public static MeleeEncounterScenario BossChase { get; } = new("melee-boss-chase")
    {
        ChaseBoss = true,
        FollowDesiredPositional = true,
        HugPositionalCorner = true,
        DefaultSector = JobActionPositional.Rear
    };

    /// <summary>高难机制锁身位 + 突发 Boss 转向场景：自由时贴角主动走位（含 200ms 真人反应），锁正面/侧/背期间检验真北覆盖与不乱交真北。</summary>
    public static MeleeEncounterScenario PositionalGauntlet { get; } = new("melee-positional-gauntlet")
    {
        ChaseBoss = true,
        FollowDesiredPositional = true,
        HugPositionalCorner = true,
        ReactionDelayMs = 200,
        DefaultSector = JobActionPositional.Rear,
        BossFacingEvents =
        [
            new(25_000, 40_000, MathF.PI * 0.5f),
            new(85_000, 100_000, MathF.PI),
            new(145_000, 160_000, -MathF.PI * 0.5f),
            new(205_000, 220_000, MathF.PI),
            new(265_000, 280_000, MathF.PI * 0.5f),
            new(325_000, 340_000, MathF.PI)
        ],
        ForcedSectors =
        [
            new(45_000, 62_000, JobActionPositional.Front),
            new(105_000, 122_000, JobActionPositional.Flank),
            new(165_000, 182_000, JobActionPositional.Front),
            new(225_000, 242_000, JobActionPositional.Flank),
            new(285_000, 302_000, JobActionPositional.Front),
            new(345_000, 362_000, JobActionPositional.Flank)
        ]
    };

    /// <summary>周期短时远离目标（钢铁/分散）+ Boss 转向场景：用于检验远程填充、爆发保留与移动断读条。</summary>
    public static MeleeEncounterScenario DisengageMovement { get; } = new("melee-disengage-movement")
    {
        ChaseBoss = true,
        FollowDesiredPositional = true,
        HugPositionalCorner = true,
        ReactionDelayMs = 200,
        DefaultSector = JobActionPositional.Rear,
        BossFacingEvents =
        [
            new(55_000, 75_000, MathF.PI * 0.5f),
            new(175_000, 195_000, MathF.PI),
            new(295_000, 315_000, -MathF.PI * 0.5f)
        ],
        DisengageWindows =
        [
            new(32_000, 35_500, 10f),
            new(92_000, 96_000, 10f),
            new(152_000, 155_500, 10f),
            new(212_000, 216_000, 10f),
            new(272_000, 275_500, 10f),
            new(332_000, 336_000, 10f)
        ]
    };

    /// <summary>不走位极端压力场景：玩家全程不主动切背/侧，仅用于极端检验真北逻辑与无增益身位择优。</summary>
    public static MeleeEncounterScenario StationaryPlayerStress { get; } = PositionalGauntlet with
    {
        Name = "melee-stationary-player-stress",
        FollowDesiredPositional = false,
        HugPositionalCorner = false,
        ReactionDelayMs = 0
    };

    /// <summary>带确定性随机种子的高难不完美走位场景（支持多种子评估 ACR 在真人抖动/停顿下的稳定性）。</summary>
    public static MeleeEncounterScenario ImperfectRaider(ulong seed, MovementImperfectionProfile? imperfection = null) =>
        PositionalGauntlet with
        {
            Name = $"melee-imperfect-raider-s{seed}",
            MovementSeed = seed,
            Imperfection = imperfection ?? MovementImperfectionProfile.SavageRaider
        };
}
