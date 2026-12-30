using System.Numerics;
using System.Runtime.InteropServices;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Samurai.SamuraiActions;
using static AEAssist4.Jobs.Samurai.SamuraiJobFacts;

namespace AEAssist.ACR.SamuraiAI;

/// <summary>
/// 武士微前瞻紧凑值快照（栈上值类型，总尺寸不超过 64 字节且零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct SamuraiMiniState
{
    private const byte FlagInOwnBurst = 1 << 0;
    private const byte FlagWithinMelee = 1 << 1;
    private const byte FlagMeleeReach = 1 << 2;
    private const byte FlagHasTendo = 1 << 3;
    private const byte FlagHasFugetsu = 1 << 4;
    private const byte FlagHasFuka = 1 << 5;
    private const byte FlagHasZanshinReady = 1 << 6;
    private const byte FlagBurstAllowed = 1 << 7;

    private const byte Flag2HasOgiReady = 1 << 0;
    private const byte Flag2HasMeikyo = 1 << 1;
    private const byte Flag2HasEnhancedEnpi = 1 << 2;
    private const byte Flag2IsMoving = 1 << 3;
    private const byte Flag2HasPartyBuffer = 1 << 4;
    private const byte Flag2HasTarget = 1 << 5;
    private const byte Flag2UseAoeRotation = 1 << 6;
    private const byte Flag2UseAoeIaijutsu = 1 << 7;

    public SamuraiMiniState(
        int gcdMs,
        int gcdRemainingMs,
        int ikishotenCdMs,
        int seneiCdMs,
        int meikyoNextChargeMs,
        int raidBurstExpectedInMs,
        int raidBurstRemainingMs,
        int fightRemainingMs,
        int downtimeInMs,
        int targetHiganbanaRemainingMs,
        int zanshinRemainingMs,
        int ogiRemainingMs,
        byte effectiveKenki,
        byte meditation,
        byte senMask,
        byte kaeshi,
        byte meikyoCharges,
        byte meikyoMaxCharges,
        byte nextGcdKenkiGain,
        byte comboStep,
        bool inOwnBurst,
        bool withinMelee,
        bool meleeReach,
        bool hasTendo,
        bool hasFugetsu,
        bool hasFuka,
        bool hasZanshinReady,
        bool burstAllowed,
        bool hasOgiReady,
        bool hasMeikyo,
        bool hasEnhancedEnpi,
        bool isMoving,
        bool hasPartyBuffer,
        bool hasTarget,
        bool useAoeRotation,
        bool useAoeIaijutsu)
    {
        GcdMs = Math.Max(1_000, gcdMs);
        GcdRemainingMs = Math.Max(0, gcdRemainingMs);
        IkishotenCdMs = Math.Max(0, ikishotenCdMs);
        SeneiCdMs = Math.Max(0, seneiCdMs);
        MeikyoNextChargeMs = Math.Max(0, meikyoNextChargeMs);
        RaidBurstExpectedInMs = Math.Max(0, raidBurstExpectedInMs);
        RaidBurstRemainingMs = Math.Max(0, raidBurstRemainingMs);
        FightRemainingMs = Math.Max(0, fightRemainingMs);
        DowntimeInMs = Math.Max(0, downtimeInMs);
        TargetHiganbanaRemainingMs = Math.Max(0, targetHiganbanaRemainingMs);
        ZanshinRemainingMs = Math.Max(0, zanshinRemainingMs);
        OgiRemainingMs = Math.Max(0, ogiRemainingMs);
        EffectiveKenki = effectiveKenki;
        Meditation = meditation;
        SenMask = senMask;
        Kaeshi = kaeshi;
        MeikyoCharges = meikyoCharges;
        MeikyoMaxCharges = meikyoMaxCharges;
        NextGcdKenkiGain = nextGcdKenkiGain;
        ComboStep = comboStep;
        Flags = (byte)((inOwnBurst ? FlagInOwnBurst : 0)
            | (withinMelee ? FlagWithinMelee : 0)
            | (meleeReach ? FlagMeleeReach : 0)
            | (hasTendo ? FlagHasTendo : 0)
            | (hasFugetsu ? FlagHasFugetsu : 0)
            | (hasFuka ? FlagHasFuka : 0)
            | (hasZanshinReady ? FlagHasZanshinReady : 0)
            | (burstAllowed ? FlagBurstAllowed : 0));
        Flags2 = (byte)((hasOgiReady ? Flag2HasOgiReady : 0)
            | (hasMeikyo ? Flag2HasMeikyo : 0)
            | (hasEnhancedEnpi ? Flag2HasEnhancedEnpi : 0)
            | (isMoving ? Flag2IsMoving : 0)
            | (hasPartyBuffer ? Flag2HasPartyBuffer : 0)
            | (hasTarget ? Flag2HasTarget : 0)
            | (useAoeRotation ? Flag2UseAoeRotation : 0)
            | (useAoeIaijutsu ? Flag2UseAoeIaijutsu : 0));
    }

    public int GcdMs { get; }
    public int GcdRemainingMs { get; }
    public int IkishotenCdMs { get; }
    public int SeneiCdMs { get; }
    public int MeikyoNextChargeMs { get; }
    public int RaidBurstExpectedInMs { get; }
    public int RaidBurstRemainingMs { get; }
    public int FightRemainingMs { get; }
    public int DowntimeInMs { get; }
    public int TargetHiganbanaRemainingMs { get; }
    public int ZanshinRemainingMs { get; }
    public int OgiRemainingMs { get; }
    public byte EffectiveKenki { get; }
    public byte Meditation { get; }
    public byte SenMask { get; }
    public byte Kaeshi { get; }
    public byte MeikyoCharges { get; }
    public byte MeikyoMaxCharges { get; }
    public byte NextGcdKenkiGain { get; }
    public byte ComboStep { get; }
    public byte Flags { get; }
    public byte Flags2 { get; }

    public int SenCount => BitOperations.PopCount(SenMask);
    public bool InOwnBurst => (Flags & FlagInOwnBurst) != 0;
    public bool WithinMelee => (Flags & FlagWithinMelee) != 0;
    public bool MeleeReach => (Flags & FlagMeleeReach) != 0;
    public bool HasTendo => (Flags & FlagHasTendo) != 0;
    public bool HasFugetsu => (Flags & FlagHasFugetsu) != 0;
    public bool HasFuka => (Flags & FlagHasFuka) != 0;
    public bool HasZanshinReady => (Flags & FlagHasZanshinReady) != 0;
    public bool BurstAllowed => (Flags & FlagBurstAllowed) != 0;

    public bool HasOgiReady => (Flags2 & Flag2HasOgiReady) != 0;
    public bool HasMeikyo => (Flags2 & Flag2HasMeikyo) != 0;
    public bool HasEnhancedEnpi => (Flags2 & Flag2HasEnhancedEnpi) != 0;
    public bool IsMoving => (Flags2 & Flag2IsMoving) != 0;
    public bool HasPartyBuffer => (Flags2 & Flag2HasPartyBuffer) != 0;
    public bool HasTarget => (Flags2 & Flag2HasTarget) != 0;
    public bool UseAoeRotation => (Flags2 & Flag2UseAoeRotation) != 0;
    public bool UseAoeIaijutsu => (Flags2 & Flag2UseAoeIaijutsu) != 0;
}

/// <summary>
/// 武士第 2 层栈上确定性直线微前瞻器（K &lt;= 6 步推演，零堆分配纯静态方法）：
/// 推演明镜止水充能防溢出与 2 分钟爆发对齐、剑气防溢出与晓天远距留存、彼岸花 DoT 存活余量、
/// 8y 远离期间奥义波切/居合/强化燕飞处理，以及终战/停手 &lt;= 6 GCD 精确收尾。
/// </summary>
internal static class SamuraiMicroRollout
{
    private const long MeikyoRechargeMs = 55_000;
    private const long DefaultGcdMs = 2_180;
    private const long ProcMarginMs = 250;

    /// <summary>从当前武士求值上下文构造栈上紧凑推演状态（零堆分配）。</summary>
    public static SamuraiMiniState FromContext(in SamuraiContext ctx)
    {
        var meikyoState = FrameQuery.Action(ctx.Frame, MeikyoShisui.Key);
        var ikishotenState = FrameQuery.Action(ctx.Frame, Ikishoten.Key);
        var seneiKey = ctx.Level >= SeneiLevel ? Senei.Key : Guren.Key;
        var seneiState = FrameQuery.Action(ctx.Frame, seneiKey);
        var ogiRem = SamuraiPolicy.Remaining(ctx.Frame, OgiNamikiriReadyStatus);
        var zanshinRem = SamuraiPolicy.Remaining(ctx.Frame, ZanshinReadyStatus);
        var dotRem = ctx.Target is { } target
            ? (FrameQuery.OwnedStatusRemaining(ctx.Frame, target.ObjectId, HiganbanaStatus) ?? 0L)
            : 0L;
        var comboStep = ReadComboStep(ctx.Frame);
        var nextKenki = EstimateNextGcdKenkiGain(in ctx, comboStep, ogiRem > 0);
        var raid = ctx.BurstClock;

        return new SamuraiMiniState(
            gcdMs: ClampPositiveMs(ctx.GcdMs, (int)DefaultGcdMs),
            gcdRemainingMs: ClampMs(ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L),
            ikishotenCdMs: ClampMs(ikishotenState?.CooldownRemainingMs ?? long.MaxValue),
            seneiCdMs: ClampMs(seneiState?.CooldownRemainingMs ?? long.MaxValue),
            meikyoNextChargeMs: ClampMs(meikyoState?.NextChargeRemainingMs ?? 0L),
            raidBurstExpectedInMs: ClampMs(raid.ExpectedInMs ?? long.MaxValue),
            raidBurstRemainingMs: ClampMs(raid.RemainingMs),
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            downtimeInMs: ClampMs(ctx.GlobalDowntimeInMs),
            targetHiganbanaRemainingMs: ClampMs(dotRem),
            zanshinRemainingMs: ClampMs(zanshinRem),
            ogiRemainingMs: ClampMs(ogiRem),
            effectiveKenki: ctx.EffectiveKenki,
            meditation: ctx.Meditation,
            senMask: (byte)ctx.Sen,
            kaeshi: (byte)ctx.Kaeshi,
            meikyoCharges: meikyoState?.CurrentCharges ?? 0,
            meikyoMaxCharges: meikyoState?.MaximumCharges ?? 1,
            nextGcdKenkiGain: nextKenki,
            comboStep: comboStep,
            inOwnBurst: ctx.InOwnBurst,
            withinMelee: ctx.WithinMelee,
            meleeReach: ctx.MeleeReach,
            hasTendo: ctx.HasTendo,
            hasFugetsu: ctx.HasFugetsu,
            hasFuka: ctx.HasFuka,
            hasZanshinReady: ctx.HasZanshinReady,
            burstAllowed: !ctx.Frame.BurstDisabled && !ctx.PackDying,
            hasOgiReady: ogiRem > 0,
            hasMeikyo: ctx.HasMeikyo,
            hasEnhancedEnpi: SamuraiPolicy.HasStatus(ctx.Frame, EnhancedEnpiStatus),
            isMoving: ctx.Moving,
            hasPartyBuffer: RaidBuffQuery.HasPartyBuffer(ctx.Frame),
            hasTarget: ctx.HasTarget,
            useAoeRotation: ctx.UseAoeRotation,
            useAoeIaijutsu: ctx.UseAoeIaijutsu);
    }

    /// <summary>计算明镜止水充能达到上限的剩余毫秒数。</summary>
    public static long ComputeMeikyoTimeToCapMs(in SamuraiMiniState state)
    {
        if (state.MeikyoMaxCharges <= 1)
            return state.MeikyoCharges >= 1 ? 0L : state.MeikyoNextChargeMs;

        if (state.MeikyoCharges >= state.MeikyoMaxCharges)
            return 0L;

        var missingBeforeCap = state.MeikyoMaxCharges - 1 - state.MeikyoCharges;
        return state.MeikyoNextChargeMs + missingBeforeCap * MeikyoRechargeMs;
    }

    /// <summary>判断单发居合术/奥义斩浪读条是否来得及在终战与下次停手前落地。</summary>
    public static bool CanFitCastIaijutsu(in SamuraiMiniState state, byte level)
    {
        var castMs = level >= EnhancedIaijutsuLevel ? 1_300L : 1_800L;
        var windowMs = Math.Min(state.FightRemainingMs, state.DowntimeInMs);
        return (long)state.GcdRemainingMs + castMs <= windowMs;
    }

    /// <summary>判断当前是否应开启明镜止水：兼顾防充能溢出、2 分钟爆发对齐以及终战 &lt;= 6 GCD 升级天道雪月花。</summary>
    public static bool ShouldOpenMeikyoWindow(
        in SamuraiMiniState state,
        byte level,
        bool saveTrashBurst,
        bool expectedSoon,
        bool hasTimelineBurst = false)
    {
        if (!state.BurstAllowed)
            return false;

        if (saveTrashBurst)
        {
            return state.MeikyoMaxCharges <= 1
                || state.MeikyoCharges >= state.MeikyoMaxCharges
                || ComputeMeikyoTimeToCapMs(in state) <= 3L * state.GcdMs;
        }

        // 死亡复活或长转场后双自增益（风月+风花）均缺失：即使队伍存在团辅队友，仍优先交一层明镜止水在 2 GCD 内恢复双增益，
        // 避免用无加速的 6 GCD 常规连击硬打花与月。
        if (level >= MeikyoShisuiLevel
            && !state.HasFugetsu
            && !state.HasFuka
            && state.MeikyoCharges >= 1
            && state.FightRemainingMs > 3L * state.GcdMs)
        {
            return true;
        }

        // 终战 <= 6 GCD 内若 3 闪已齐但无天道，提前开明镜把雪月花+回返升格为天道雪月花+天道回返（+840 基础威力）。
        if (ShouldPopMeikyoForEndgameTendo(in state, level))
            return true;

        if (state.MeikyoMaxCharges <= 1 && state.MeikyoCharges >= 1)
            return true;

        var timeToCap = ComputeMeikyoTimeToCapMs(in state);
        if (timeToCap <= 3L * state.GcdMs)
            return true;

        if (state.RaidBurstRemainingMs > ProcMarginMs)
            return true;

        // 若本场战斗剩余时间内已无下次意气冲天或团辅窗口，且足够打出天道雪月花，立即交出明镜止水。
        var noMoreBurstInFight = state.FightRemainingMs < int.MaxValue
            && state.IkishotenCdMs >= state.FightRemainingMs
            && state.RaidBurstExpectedInMs >= state.FightRemainingMs;
        if (noMoreBurstInFight && state.FightRemainingMs >= 2L * state.GcdMs + 1_300L)
            return true;

        // 仅在无团辅队友且无时间轴爆发窗的纯单人木桩/小怪下允许奇数分钟提前释放明镜；
        // 有团辅或时间轴时保留至防满层溢出的 2 分钟前夕（timeToCap <= 3*GcdMs）与 2 分钟窗内双天道。
        return !state.HasPartyBuffer && !hasTimelineBurst && !expectedSoon && state.IkishotenCdMs > 55_000;
    }

    /// <summary>终战 &lt;= 6 GCD 内、尚余 3 闪且无天道状态时，判定是否应提前开明镜升格天道雪月花。</summary>
    public static bool ShouldPopMeikyoForEndgameTendo(in SamuraiMiniState state, byte level) =>
        level >= TendoLevel
        && state.BurstAllowed
        && !state.HasTendo
        && !state.HasMeikyo
        && state.SenCount == 3
        && state.MeikyoCharges >= 1
        && state.FightRemainingMs <= 6L * state.GcdMs
        && CanFitCastIaijutsu(in state, level);

    /// <summary>推演在终战 &lt;= 6 GCD 内、3 闪与奥义同时就绪时，若仅够打 1 发读条 GCD 则优先 1100p 天道雪月花而非 1000p 奥义。</summary>
    public static bool ShouldPreferTendoOverOgiAtFightEnd(in SamuraiMiniState state) =>
        state.HasTendo
        && state.SenCount == 3
        && state.FightRemainingMs <= 2L * state.GcdMs
        && (long)state.GcdRemainingMs + 2L * state.GcdMs > state.FightRemainingMs;

    /// <summary>推演终战 &lt;= 3 GCD 且 2 闪无法凑齐 3 闪+雪月花读条时，是否改用天道五剑/天下五剑收尾。</summary>
    public static bool ShouldUseEndgameTenkaGoken(
        in SamuraiMiniState state,
        byte level,
        bool aoeDisabled,
        int gokenHits)
    {
        if (aoeDisabled || gokenHits <= 0 || state.IsMoving || state.SenCount != 2 || level < TenkaGokenLevel)
            return false;

        if (state.FightRemainingMs > 3L * state.GcdMs)
            return false;

        var castMs = level >= EnhancedIaijutsuLevel ? 1_300L : 1_800L;
        if ((long)state.GcdRemainingMs + castMs > state.FightRemainingMs)
            return false;

        var missingSetsu = (state.SenMask & (byte)SamuraiSen.Setsu) == 0;
        var gcdsNeededForThirdSen = state.HasMeikyo || state.ComboStep is 2 or 3
            ? 1
            : state.ComboStep == 1
                ? (missingSetsu ? 1 : 2)
                : (missingSetsu ? 2 : 3);
        var timeNeededForMidare = (long)state.GcdRemainingMs + (long)gcdsNeededForThirdSen * state.GcdMs + castMs;
        if (state.FightRemainingMs >= timeNeededForMidare)
            return false;

        if (state.HasTendo)
            return true;

        // 无天道时仅在处于起手裸段（非阵风/士风 2 段）且来不及打 3 闪时以 300p 五剑替代 240p 刃风/晓风。
        return state.ComboStep is not (2 or 3);
    }

    /// <summary>推演下一发 GCD 或即将到来的意气冲天是否会令剑气溢出 100 上限。</summary>
    public static bool WillKenkiOvercap(
        in SamuraiMiniState state,
        byte level,
        bool expectedSoon,
        byte overcapThreshold)
    {
        if (state.EffectiveKenki >= overcapThreshold)
            return true;

        if (state.EffectiveKenki + state.NextGcdKenkiGain > KenkiCap)
            return true;

        if (!state.BurstAllowed || level < IkishotenLevel)
            return false;

        var ikishotenSoon = state.IkishotenCdMs <= 2L * state.GcdMs;
        if (ikishotenSoon && state.EffectiveKenki > KenkiCap - IkishotenKenkiGain)
            return true;

        var ikishotenImminent = state.IkishotenCdMs <= state.GcdMs;
        return ikishotenImminent
            && state.EffectiveKenki > KenkiCap - IkishotenKenkiGain - state.NextGcdKenkiGain
            && (state.RaidBurstRemainingMs > ProcMarginMs || !expectedSoon);
    }

    /// <summary>推演离开近战位时是否允许释放必杀剑·晓天（即将走回近战圈且非防溢出/尾窗倾泻时暂缓突进，避免空耗剑气）。</summary>
    public static bool ShouldAllowGyotenOutOfMelee(
        in SamuraiMiniState state,
        bool hasTimelineBurst,
        bool mustDumpForCap,
        bool burstTailDump,
        bool approachingMeleeSoon = false)
    {
        if (mustDumpForCap || burstTailDump)
            return true;

        if (approachingMeleeSoon)
            return false;

        _ = hasTimelineBurst;
        return true;
    }

    /// <summary>推演 8y 内脱离近战但可命中奥义斩浪时，是否立即打出高威力奥义波切替代低威力燕飞。</summary>
    public static bool ShouldUseOgiDuringDisengage(in SamuraiMiniState state) =>
        !state.MeleeReach
        && state.HasFugetsu
        && state.HasFuka
        && !state.IsMoving
        && state.RaidBurstExpectedInMs > state.GcdMs;

    /// <summary>推演终战/停手前是否无法完成居合读条而应以叶隐折算余闪为剑气。</summary>
    public static bool ShouldUseHagakure(in SamuraiMiniState state, byte level)
    {
        if (level < HagakureLevel || state.SenCount <= 0)
            return false;

        if (state.FightRemainingMs <= state.GcdMs || state.DowntimeInMs <= 1_400)
            return true;

        var castMs = level >= EnhancedIaijutsuLevel ? 1_300L : 1_800L;
        return state.FightRemainingMs <= 2L * state.GcdMs
            && (long)state.GcdRemainingMs + castMs > state.FightRemainingMs;
    }

    /// <summary>推演远离期间（8y–15y）是否处于可利用强化燕飞取代普通群攻的收益边界。</summary>
    public static bool ShouldPreferEnhancedEnpiOverShortAoe(in SamuraiMiniState state, int circleHits) =>
        !state.MeleeReach && state.HasEnhancedEnpi && circleHits < 3;

    /// <summary>估算当前帧下一发预期 GCD 战技带来的剑气增量。</summary>
    public static byte EstimateNextGcdKenkiGain(in SamuraiContext ctx, byte comboStep, bool hasOgiReady)
    {
        if (ctx.Level < KenkiMasteryLevel)
            return 0;

        if (ctx.HasAnyKaeshiReady || ctx.SenCount == 3 || (ctx.SenCount == 2 && ctx.UseAoeIaijutsu) || hasOgiReady)
            return 0;

        if (ctx.HasMeikyo)
            return 10;

        if (comboStep is 2 or 3)
            return 10;

        if (comboStep == 1)
            return ctx.Level >= YukikazeLevel && (ctx.Sen & SamuraiSen.Setsu) == 0 ? (byte)15 : (byte)5;

        if (comboStep == 4)
            return 10;

        if (!ctx.MeleeReach)
            return 10; // Enpi or Fuko

        return ctx.UseAoeRotation && ctx.Level >= FukoLevel ? (byte)10 : (byte)5;
    }

    private static byte ReadComboStep(ICombatFrame frame)
    {
        var lastCombo = frame.Player.Combo is { RemainingMs: > 0 } active ? active.LastActionId : 0;
        if (lastCombo == Hakaze.CanonicalId || lastCombo == GyofuId)
            return 1;
        if (lastCombo == Jinpu.CanonicalId)
            return 2;
        if (lastCombo == Shifu.CanonicalId)
            return 3;
        if (lastCombo == Fuga.CanonicalId || lastCombo == Fuko.CanonicalId)
            return 4;
        return 0;
    }

    private static int ClampMs(long value) =>
        value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;

    private static int ClampPositiveMs(long value, int fallback) =>
        value <= 0 ? fallback : value >= int.MaxValue ? int.MaxValue : (int)value;
}
