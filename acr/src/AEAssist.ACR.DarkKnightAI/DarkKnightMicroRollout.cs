using System.Runtime.InteropServices;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.DarkKnight;
using static AEAssist4.Jobs.DarkKnight.DarkKnightActions;
using static AEAssist4.Jobs.DarkKnight.DarkKnightJobFacts;

namespace AEAssist.ACR.DarkKnightAI;

/// <summary>
/// 暗黑骑士微前瞻紧凑值快照（栈上值类型，总尺寸 60 字节 ≤ 64 字节且零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct DarkKnightMiniState
{
    private const ushort FlagInOwnBurst = 1 << 0;
    private const ushort FlagWithinMelee = 1 << 1;
    private const ushort FlagWithinLineLength = 1 << 2;
    private const ushort FlagWithinRanged = 1 << 3;
    private const ushort FlagHasDarkArts = 1 << 4;
    private const ushort FlagDisesteemReady = 1 << 5;
    private const ushort FlagBurstAllowed = 1 << 6;
    private const ushort FlagHasPartyBuffer = 1 << 7;
    private const ushort FlagExpectedSoon = 1 << 8;
    private const ushort FlagDumpBeforeFightEnd = 1 << 9;
    private const ushort FlagDowntimeSoon = 1 << 10;
    private const ushort FlagMoving = 1 << 11;
    private const ushort FlagOutOfMeleeLong = 1 << 12;
    private const ushort FlagPreferAreaSpenders = 1 << 13;

    public DarkKnightMiniState(
        int gcdMs,
        int gcdRemainingMs,
        int darksideRemainingMs,
        int shadowRemainingMs,
        int bloodWeaponCdMs,
        int carveCdMs,
        int shadowbringerNextChargeMs,
        int raidBurstExpectedInMs,
        int raidBurstRemainingMs,
        int fightRemainingMs,
        int downtimeInMs,
        int scornRemainingMs,
        ushort mp,
        byte level,
        byte blood,
        byte hits,
        byte deliriumStacks,
        byte bloodWeaponStacks,
        byte shadowbringerCharges,
        byte shadowbringerMaxCharges,
        byte comboStep,
        bool inOwnBurst,
        bool withinMelee,
        bool withinLineLength,
        bool withinRanged,
        bool hasDarkArts,
        bool disesteemReady,
        bool burstAllowed,
        bool hasPartyBuffer,
        bool expectedSoon,
        bool dumpBeforeFightEnd,
        bool downtimeSoon,
        bool moving,
        bool outOfMeleeLong,
        bool preferAreaSpenders)
    {
        GcdMs = Math.Max(1_000, gcdMs);
        GcdRemainingMs = Math.Max(0, gcdRemainingMs);
        DarksideRemainingMs = Math.Max(0, darksideRemainingMs);
        ShadowRemainingMs = Math.Max(0, shadowRemainingMs);
        BloodWeaponCdMs = Math.Max(0, bloodWeaponCdMs);
        CarveCdMs = Math.Max(0, carveCdMs);
        ShadowbringerNextChargeMs = Math.Max(0, shadowbringerNextChargeMs);
        RaidBurstExpectedInMs = Math.Max(0, raidBurstExpectedInMs);
        RaidBurstRemainingMs = Math.Max(0, raidBurstRemainingMs);
        FightRemainingMs = Math.Max(0, fightRemainingMs);
        DowntimeInMs = Math.Max(0, downtimeInMs);
        ScornRemainingMs = Math.Max(0, scornRemainingMs);
        Mp = mp;
        Flags = (ushort)((inOwnBurst ? FlagInOwnBurst : 0)
            | (withinMelee ? FlagWithinMelee : 0)
            | (withinLineLength ? FlagWithinLineLength : 0)
            | (withinRanged ? FlagWithinRanged : 0)
            | (hasDarkArts ? FlagHasDarkArts : 0)
            | (disesteemReady ? FlagDisesteemReady : 0)
            | (burstAllowed ? FlagBurstAllowed : 0)
            | (hasPartyBuffer ? FlagHasPartyBuffer : 0)
            | (expectedSoon ? FlagExpectedSoon : 0)
            | (dumpBeforeFightEnd ? FlagDumpBeforeFightEnd : 0)
            | (downtimeSoon ? FlagDowntimeSoon : 0)
            | (moving ? FlagMoving : 0)
            | (outOfMeleeLong ? FlagOutOfMeleeLong : 0)
            | (preferAreaSpenders ? FlagPreferAreaSpenders : 0));
        Level = level;
        Blood = blood;
        Hits = hits;
        DeliriumStacks = deliriumStacks;
        BloodWeaponStacks = bloodWeaponStacks;
        ShadowbringerCharges = shadowbringerCharges;
        ShadowbringerMaxCharges = shadowbringerMaxCharges;
        ComboStep = comboStep;
    }

    public int GcdMs { get; }
    public int GcdRemainingMs { get; }
    public int DarksideRemainingMs { get; }
    public int ShadowRemainingMs { get; }
    public int BloodWeaponCdMs { get; }
    public int CarveCdMs { get; }
    public int ShadowbringerNextChargeMs { get; }
    public int RaidBurstExpectedInMs { get; }
    public int RaidBurstRemainingMs { get; }
    public int FightRemainingMs { get; }
    public int DowntimeInMs { get; }
    public int ScornRemainingMs { get; }
    public ushort Mp { get; }
    public ushort Flags { get; }
    public byte Level { get; }
    public byte Blood { get; }
    public byte Hits { get; }
    public byte DeliriumStacks { get; }
    public byte BloodWeaponStacks { get; }
    public byte ShadowbringerCharges { get; }
    public byte ShadowbringerMaxCharges { get; }
    public byte ComboStep { get; }

    public bool InOwnBurst => (Flags & FlagInOwnBurst) != 0;
    public bool WithinMelee => (Flags & FlagWithinMelee) != 0;
    public bool WithinLineLength => (Flags & FlagWithinLineLength) != 0;
    public bool WithinRanged => (Flags & FlagWithinRanged) != 0;
    public bool HasDarkArts => (Flags & FlagHasDarkArts) != 0;
    public bool DisesteemReady => (Flags & FlagDisesteemReady) != 0;
    public bool BurstAllowed => (Flags & FlagBurstAllowed) != 0;
    public bool HasPartyBuffer => (Flags & FlagHasPartyBuffer) != 0;
    public bool ExpectedSoon => (Flags & FlagExpectedSoon) != 0;
    public bool DumpBeforeFightEnd => (Flags & FlagDumpBeforeFightEnd) != 0;
    public bool DowntimeSoon => (Flags & FlagDowntimeSoon) != 0;
    public bool Moving => (Flags & FlagMoving) != 0;
    public bool OutOfMeleeLong => (Flags & FlagOutOfMeleeLong) != 0;
    public bool PreferAreaSpenders => (Flags & FlagPreferAreaSpenders) != 0;
}

/// <summary>
/// 暗黑骑士第 2 层栈上确定性直线微前瞻器（K &lt;= 6 步推演，零堆分配纯静态方法）：
/// 推演魔力防溢出与离近战暗影波动保边、暗血与血乱预开窗对齐、
/// 远离期间吸血深渊/蔑视/伤残取舍，以及终战/停手 &lt;= 6 GCD 精确倾泻。
/// </summary>
internal static class DarkKnightMicroRollout
{
    private const long DefaultGcdMs = 2_500;
    private const long ProcMarginMs = 250;
    private const long OutOfMeleeDrainThresholdMs = 5_000;

    /// <summary>从当前暗黑骑士 GCD 上下文构造栈上紧凑推演状态（零堆分配）。</summary>
    public static DarkKnightMiniState FromGcdContext(in DarkKnightGcdContext ctx)
    {
        var bwState = FrameQuery.Action(ctx.Frame, BloodWeapon.Key);
        var carveState = FrameQuery.Action(ctx.Frame, CarveAndSpit.Key);
        var sbState = FrameQuery.Action(ctx.Frame, Shadowbringer.Key);
        var burst = ctx.BurstClock;
        var gauge = ctx.Gauge;
        var deliriumStacks = Math.Max(ctx.DeliriumNewStacks, ctx.DeliriumOldStacks);

        return new DarkKnightMiniState(
            gcdMs: ClampPositiveMs(ctx.GcdMs, (int)DefaultGcdMs),
            gcdRemainingMs: ClampMs(ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L),
            darksideRemainingMs: ClampMs(gauge?.DarksideRemainingMs ?? 0L),
            shadowRemainingMs: ClampMs(ctx.ShadowRemainingMs),
            bloodWeaponCdMs: ClampMs(bwState?.CooldownRemainingMs ?? long.MaxValue),
            carveCdMs: ClampMs(carveState?.CooldownRemainingMs ?? long.MaxValue),
            shadowbringerNextChargeMs: ClampMs(sbState?.NextChargeRemainingMs ?? 0L),
            raidBurstExpectedInMs: ClampMs(burst.ExpectedInMs ?? long.MaxValue),
            raidBurstRemainingMs: ClampMs(burst.RemainingMs),
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            downtimeInMs: ClampMs(ctx.DowntimeInMs),
            scornRemainingMs: ClampMs(ctx.ScornRemainingMs),
            mp: ClampMp(ctx.Frame.Player.CurrentMp ?? 0u),
            level: ctx.Level,
            blood: ctx.Blood,
            hits: (byte)Math.Min(byte.MaxValue, ctx.Hits),
            deliriumStacks: (byte)Math.Min(byte.MaxValue, deliriumStacks),
            bloodWeaponStacks: (byte)Math.Min(byte.MaxValue, ctx.BloodWeaponStacks),
            shadowbringerCharges: sbState?.CurrentCharges ?? 0,
            shadowbringerMaxCharges: sbState?.MaximumCharges ?? 1,
            comboStep: ReadComboStep(ctx.Frame),
            inOwnBurst: ctx.InOwnBurst,
            withinMelee: ctx.WithinMeleeRange,
            withinLineLength: ctx.Distance is <= LineLength,
            withinRanged: ctx.WithinRangedReach,
            hasDarkArts: gauge?.HasDarkArts == true,
            disesteemReady: ctx.DisesteemReady,
            burstAllowed: !ctx.Frame.BurstDisabled && !ctx.HoldBurstForDyingTrash,
            hasPartyBuffer: RaidBuffQuery.HasPartyBuffer(ctx.Frame),
            expectedSoon: ctx.ExpectedSoon,
            dumpBeforeFightEnd: ctx.DumpBeforeFightEnd,
            downtimeSoon: ctx.DowntimeSoon,
            moving: ctx.Frame.Player.IsMoving == true,
            outOfMeleeLong: ctx.Policy.OutOfMeleeDurationMs >= OutOfMeleeDrainThresholdMs,
            preferAreaSpenders: ctx.PreferAreaSpenders);
    }

    /// <summary>从当前暗黑骑士 oGCD 上下文构造栈上紧凑推演状态（零堆分配）。</summary>
    public static DarkKnightMiniState FromOgcdContext(in DarkKnightOgcdContext ctx)
    {
        var bwState = FrameQuery.Action(ctx.Frame, BloodWeapon.Key);
        var carveState = FrameQuery.Action(ctx.Frame, CarveAndSpit.Key);
        var sbState = FrameQuery.Action(ctx.Frame, Shadowbringer.Key);
        var burst = ctx.BurstClock;
        var gauge = ctx.Gauge;
        var deliriumNew = StatusQuery.TryGetActive(ctx.Frame, ctx.Frame.Player.ObjectId, Delirium3836Status, out var newStacks, out _)
            ? Math.Max(1, newStacks)
            : 0;
        var deliriumOld = StatusQuery.TryGetActive(ctx.Frame, ctx.Frame.Player.ObjectId, Delirium1972Status, out var oldStacks, out _)
            ? Math.Max(1, oldStacks)
            : 0;
        var bwStacks = StatusQuery.TryGetActive(ctx.Frame, ctx.Frame.Player.ObjectId, BloodWeaponStatus, out var activeBwStacks, out _)
            ? Math.Max(1, activeBwStacks)
            : 0;

        return new DarkKnightMiniState(
            gcdMs: ClampPositiveMs(ctx.GcdMs, (int)DefaultGcdMs),
            gcdRemainingMs: ClampMs(ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L),
            darksideRemainingMs: ClampMs(ctx.DarksideMs),
            shadowRemainingMs: ClampMs(ctx.ShadowRemainingMs),
            bloodWeaponCdMs: ClampMs(bwState?.CooldownRemainingMs ?? long.MaxValue),
            carveCdMs: ClampMs(carveState?.CooldownRemainingMs ?? long.MaxValue),
            shadowbringerNextChargeMs: ClampMs(sbState?.NextChargeRemainingMs ?? 0L),
            raidBurstExpectedInMs: ClampMs(burst.ExpectedInMs ?? long.MaxValue),
            raidBurstRemainingMs: ClampMs(burst.RemainingMs),
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            downtimeInMs: ClampMs(ctx.DowntimeInMs),
            scornRemainingMs: ClampMs(DarkKnightPolicy.Remaining(ctx.Frame, ScornStatus)),
            mp: ClampMp(ctx.Mp),
            level: ctx.Level,
            blood: ctx.Blood,
            hits: (byte)Math.Min(byte.MaxValue, ctx.Hits),
            deliriumStacks: (byte)Math.Min(byte.MaxValue, Math.Max(deliriumNew, deliriumOld)),
            bloodWeaponStacks: (byte)Math.Min(byte.MaxValue, bwStacks),
            shadowbringerCharges: sbState?.CurrentCharges ?? 0,
            shadowbringerMaxCharges: sbState?.MaximumCharges ?? 1,
            comboStep: ReadComboStep(ctx.Frame),
            inOwnBurst: ctx.InOwnBurst,
            withinMelee: ctx.WithinMeleeRange,
            withinLineLength: ctx.WithinLineLength,
            withinRanged: ctx.WithinRangedReach,
            hasDarkArts: ctx.HasDarkArts,
            disesteemReady: DarkKnightPolicy.HasStatus(ctx.Frame, ScornStatus),
            burstAllowed: !ctx.Frame.BurstDisabled && !ctx.HoldBurstForDyingTrash,
            hasPartyBuffer: RaidBuffQuery.HasPartyBuffer(ctx.Frame),
            expectedSoon: ctx.ExpectedSoon,
            dumpBeforeFightEnd: ctx.DumpBeforeFightEnd,
            downtimeSoon: ctx.DowntimeSoon,
            moving: ctx.Frame.Player.IsMoving == true,
            outOfMeleeLong: ctx.Policy.OutOfMeleeDurationMs >= OutOfMeleeDrainThresholdMs,
            preferAreaSpenders: ctx.PreferArea);
    }

    /// <summary>估算下一发 GCD 的基础魔力回复量（含嗜血/血乱附加）。</summary>
    public static int EstimateNextGcdMpGain(in DarkKnightMiniState state)
    {
        var comboGain = state.DeliriumStacks > 0
            ? (state.Hits >= 3 ? DeliriumAoeMpGain : DeliriumSingleMpGain)
            : state.ComboStep switch
            {
                1 when state.WithinMelee => ComboMpGain,
                3 when state.Hits > 0 => ComboMpGain,
                _ => 0,
            };
        var bwGain = state.BloodWeaponStacks > 0 ? BloodWeaponMpGain : 0;
        return comboGain + bwGain;
    }

    /// <summary>判断当前是否处于魔力临近溢出状态（纳入下一发 GCD 回复量与 200 MP 自然跳蓝裕度）。</summary>
    public static bool WillMpOvercap(in DarkKnightMiniState state)
    {
        if (state.HasDarkArts)
            return true;

        var nextMp = EstimateNextGcdMpGain(in state);
        const int passiveTickMargin = 200;

        if (state.BloodWeaponStacks > 0 || state.DeliriumStacks > 0)
        {
            var carveMargin = state.CarveCdMs <= state.GcdMs ? ComboMpGain : 0;
            return state.Mp + nextMp + passiveTickMargin + carveMargin > MpCap || state.Mp >= 8_800;
        }

        // 团辅即将到来时，为避免提早 1 GCD 把 460p 暗影锋打出团辅（损失 70–90p > 少量溢蓝 15–30p），仅在必然大幅溢蓝时提前泄蓝。
        if (state.ExpectedSoon && state.Level >= MaxLevel && state.Hits < 3)
            return state.Mp >= (nextMp > 0 ? 9_400 : 9_600);

        if (state.Mp + nextMp + passiveTickMargin > MpCap)
            return true;

        var capThreshold = state.Level >= MaxLevel && state.Hits < 3 ? 9_400 : 8_800;
        return state.Mp >= capThreshold;
    }

    /// <summary>判断脱离近战且非 3+ 目标时是否应保留暗影波动的魔力给近战暗影锋。</summary>
    public static bool ShouldHoldFloodForEdge(in DarkKnightMiniState state) =>
        state.Level >= EdgeOfDarknessLevel
        && !state.WithinMelee
        && state.Hits < 3
        && !state.HasDarkArts
        && !state.DumpBeforeFightEnd
        && !IsEndOrDowntimeDumpWindow(in state)
        && state.DarksideRemainingMs > DarkKnightPolicy.DarksideRefreshThresholdMs
        && !WillMpOvercap(in state);

    /// <summary>判断是否处于终战 &lt;= 6 GCD 且无后续团辅可等，或即将停手的倾泻窗口。</summary>
    public static bool IsEndOrDowntimeDumpWindow(in DarkKnightMiniState state)
    {
        if (state.DumpBeforeFightEnd)
            return true;

        if (state.FightRemainingMs <= 6L * state.GcdMs
            && (state.RaidBurstExpectedInMs == int.MaxValue || state.FightRemainingMs <= state.RaidBurstExpectedInMs + state.GcdMs))
        {
            return true;
        }

        return state.DowntimeInMs <= 3L * state.GcdMs && state.DowntimeInMs > 0;
    }

    /// <summary>判断终战最后 &lt;= 6 GCD 窗口内是否应倾泻暗血（避免 Boss 死亡时残留 >= 50 暗血）。</summary>
    public static bool ShouldUseBloodSpenderInEndWindow(in DarkKnightMiniState state)
    {
        if (state.Blood < BloodCost || state.DeliriumStacks > 0)
            return false;

        if (state.DumpBeforeFightEnd)
            return true;

        if (state.FightRemainingMs > 6L * state.GcdMs)
            return false;

        var noBurstBeforeEnd = state.RaidBurstExpectedInMs == int.MaxValue
            || state.FightRemainingMs <= state.RaidBurstExpectedInMs + state.GcdMs;
        if (!noBurstBeforeEnd)
            return false;

        // 仅剩 1–2 个 GCD 时 600 威力血溅稳定胜过无法打完的 1-2-3 连击；
        // 剩 3–6 GCD 且当前正握吸收斩连击并差 20 暗血凑够下一次血溅时，先打噬魂斩凑双血溅，其余直接倾泻。
        var remainingGcds = (int)Math.Max(1L, (state.FightRemainingMs - state.GcdRemainingMs) / state.GcdMs + 1);
        if (remainingGcds <= 2)
            return true;

        if (state.ComboStep == 2
            && state.Blood < BloodCap
            && state.Blood % BloodCost >= BloodCost - BloodComboGain
            && remainingGcds >= 3)
        {
            return false;
        }

        return true;
    }

    /// <summary>判断当前是否应开启血乱/嗜血：支持在下一个 GCD 落地即进团辅窗时提前 1 GCD 织入。</summary>
    public static bool ShouldOpenDeliriumWindow(in DarkKnightMiniState state)
    {
        if (!state.BurstAllowed)
            return false;

        if (state.Level >= DeliriumLevel && !state.WithinMelee && state.Hits == 0)
            return false;

        if (state.DumpBeforeFightEnd || state.RaidBurstRemainingMs > 0 || !state.ExpectedSoon)
            return true;

        return false;
    }

    /// <summary>判断是否应在脱离近战时使用 20y 吸血深渊避免 60s 共享复唱空转。</summary>
    public static bool ShouldUseAbyssalDrainOutOfMelee(in DarkKnightMiniState state) =>
        !state.WithinMelee
        && state.WithinRanged
        && (state.Hits > 0 || state.OutOfMeleeLong || state.DumpBeforeFightEnd);

    /// <summary>读取当前基础连击步序编码：0=无连击，1=重斩后，2=吸收斩后，3=释放后。</summary>
    internal static byte ReadComboStep(ICombatFrame frame)
    {
        if (frame.Player.Combo is not { RemainingMs: > 0 } active)
            return 0;

        if (active.LastActionId == HardSlash.CanonicalId)
            return 1;
        if (active.LastActionId == SyphonStrike.CanonicalId)
            return 2;
        if (active.LastActionId == Unleash.CanonicalId)
            return 3;
        return 0;
    }

    private static int ClampPositiveMs(long value, int fallback) =>
        value <= 0 ? fallback : value >= int.MaxValue ? int.MaxValue : (int)value;

    private static int ClampMs(long value) =>
        value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;

    private static ushort ClampMp(uint mp) =>
        mp >= ushort.MaxValue ? ushort.MaxValue : (ushort)mp;
}
