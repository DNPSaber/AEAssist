using System.Diagnostics.CodeAnalysis;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Reaper.ReaperActions;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist.ACR.ReaperAI;

/// <summary>
/// 钐镰客残差候选规则热加载与零分配求值器：
/// 供离线 <c>eval-worker</c> / <c>optimize-acr</c> 通过纯基元数组注入候选残差规则，并在未激活时零开销直通。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Offline eval-worker candidate rule override seam; initialized once before combat enable on the framework thread.")]
internal static class ReaperResidualOverride
{
    private static int _ruleCount;
    private static bool _hasSuppressRules;
    private static int[] _laneAndActionCodes = [];
    private static int[] _rulePredCounts = [];
    private static int[] _featIdx = [];
    private static int[] _ops = [];
    private static float[] _thresholds = [];

    /// <summary>钐镰客 GCD 残差特征名表（与 <see cref="EvaluateGcdFeature"/> 索引 0..33 一一对应）。</summary>
    public static readonly string[] GcdFeatureNames =
    [
        "level",                    // 0
        "circle_hits",              // 1
        "cone_hits",                // 2
        "within_melee",             // 3
        "within_ranged",            // 4
        "distance_yalms",           // 5
        "soul",                     // 6
        "shroud",                   // 7
        "lemure_shroud",            // 8
        "void_shroud",              // 9
        "enshrouded_rem_gcds",      // 10
        "dd_rem_gcds",              // 11
        "perfectio_rem_gcds",       // 12
        "arcane_circle_cd_gcds",    // 13
        "gluttony_cd_gcds",         // 14
        "soul_slice_charges",       // 15
        "soul_slice_next_gcds",     // 16
        "soul_slice_cap_gcds",      // 17
        "in_burst",                 // 18
        "moving",                   // 19
        "moving_duration_gcds",     // 20
        "enshrouded",               // 21
        "has_executioner",          // 22
        "has_soul_reaver",          // 23
        "has_ideal_host",           // 24
        "has_perfectio_occulta",    // 25
        "has_soulsow",              // 26
        "has_enhanced_harpe",       // 27
        "has_immortal_sacrifice",   // 28
        "combo_step",               // 29
        "fight_rem_gcds",           // 30
        "downtime_in_gcds",         // 31
        "dump_before_end",          // 32
        "end_window_action",        // 33
    ];

    /// <summary>钐镰客 oGCD 残差特征名表（与 <see cref="EvaluateOgcdFeature"/> 索引 0..33 一一对应）。</summary>
    public static readonly string[] OgcdFeatureNames =
    [
        "level",                    // 0
        "within_melee",             // 1
        "within_ranged",            // 2
        "distance_yalms",           // 3
        "circle_hits",              // 4
        "cone_hits",                // 5
        "soul",                     // 6
        "shroud",                   // 7
        "lemure_shroud",            // 8
        "void_shroud",              // 9
        "enshrouded_rem_gcds",      // 10
        "dd_rem_gcds",              // 11
        "arcane_circle_cd_gcds",    // 12
        "gluttony_cd_gcds",         // 13
        "soul_slice_charges",       // 14
        "soul_slice_cap_gcds",      // 15
        "in_burst",                 // 16
        "enshrouded",               // 17
        "has_reaver_or_exec",       // 18
        "has_ideal_host",           // 19
        "has_perfectio",            // 20
        "has_immortal_sacrifice",   // 21
        "bloodsown_rem_gcds",       // 22
        "has_oblatio",              // 23
        "burst_observed",           // 24
        "burst_active",             // 25
        "until_next_burst_gcds",    // 26
        "gcd_rem_gcds",             // 27
        "fight_rem_gcds",           // 28
        "downtime_in_gcds",         // 29
        "moving",                   // 30
        "moving_duration_gcds",     // 31
        "potion_ready",             // 32
        "timeline_burst_hold",      // 33
    ];

    /// <summary>当前是否已注入有效的候选残差规则。</summary>
    public static bool IsActive => _ruleCount > 0;

    /// <summary>当前注入的残差规则中是否包含 oGCD 抑制规则。</summary>
    public static bool HasSuppressRules => _hasSuppressRules;

    /// <summary>将标准 <c>lane + actionKey</c> 映射为钐镰客残差动作编码。</summary>
    public static int ResolveLaneAndActionCode(string lane, string actionKey)
    {
        var normLane = lane.Trim().ToLowerInvariant();
        var normKey = actionKey.Trim().ToLowerInvariant();

        if (normLane is "suppress-ogcd" or "suppress")
        {
            return normKey switch
            {
                "arcane-circle" => -1,
                "potion" => -2,
                "enshroud" => -3,
                "gluttony" => -4,
                "blood-stalk" or "unveiled-gibbet" or "unveiled-gallows" or "grim-swathe" => -5,
                "sacrificium" => -6,
                "lemures" or "lemures-slice" or "lemures-scythe" => -7,
                _ => throw new ArgumentException($"Unsupported RPR suppress-ogcd action key '{actionKey}'."),
            };
        }

        if (normLane == "ogcd")
        {
            return normKey switch
            {
                "arcane-circle" => 101,
                "potion" => 102,
                "enshroud" => 103,
                "gluttony" => 104,
                "blood-stalk" => 105,
                "unveiled-gibbet" => 106,
                "unveiled-gallows" => 107,
                "grim-swathe" => 108,
                "sacrificium" => 109,
                "lemures-slice" => 110,
                "lemures-scythe" => 111,
                _ => throw new ArgumentException($"Unsupported RPR oGCD residual action key '{actionKey}'."),
            };
        }

        return normKey switch
        {
            "slice" => 1,
            "waxing-slice" => 2,
            "infernal-slice" => 3,
            "spinning-scythe" => 4,
            "nightmare-scythe" => 5,
            "shadow-of-death" => 6,
            "whorl-of-death" => 7,
            "soul-slice" => 8,
            "soul-scythe" => 9,
            "gibbet" => 10,
            "gallows" => 11,
            "guillotine" => 12,
            "executioners-gibbet" => 13,
            "executioners-gallows" => 14,
            "executioners-guillotine" => 15,
            "void-reaping" => 16,
            "cross-reaping" => 17,
            "grim-reaping" => 18,
            "communio" => 19,
            "perfectio" => 20,
            "plentiful-harvest" => 21,
            "harpe" => 22,
            "harvest-moon" => 23,
            _ => throw new ArgumentException($"Unsupported RPR GCD residual action key '{actionKey}'."),
        };
    }

    /// <summary>通过纯基元数组设置候选残差规则（正值 1..99 为 GCD，101..199 为 oGCD，-1..-7 为 oGCD 抑制位）。</summary>
    internal static void SetCandidateRules(
        int[] laneAndActionCodes,
        int[] rulePredicateCounts,
        int[] featureIndices,
        int[] ops,
        float[] thresholds)
    {
        _laneAndActionCodes = laneAndActionCodes;
        _rulePredCounts = rulePredicateCounts;
        _featIdx = featureIndices;
        _ops = ops;
        _thresholds = thresholds;
        var count = Math.Min(laneAndActionCodes.Length, rulePredicateCounts.Length);
        var hasSuppress = false;
        for (var i = 0; i < count; i++)
        {
            if (laneAndActionCodes[i] < 0)
            {
                hasSuppress = true;
                break;
            }
        }
        _hasSuppressRules = hasSuppress;
        _ruleCount = count;
    }

    /// <summary>清空当前注入的所有残差候选规则。</summary>
    internal static void Clear()
    {
        _ruleCount = 0;
        _hasSuppressRules = false;
        _laneAndActionCodes = [];
        _rulePredCounts = [];
        _featIdx = [];
        _ops = [];
        _thresholds = [];
    }

    /// <summary>求值注入的残差 GCD 规则表。</summary>
    public static ResolverResult EvaluateGcd(in ReaperGcdContext ctx)
    {
        var count = _ruleCount;
        if (count == 0)
            return ResolverResult.NoDecision;

        var predOffset = 0;
        for (var r = 0; r < count; r++)
        {
            var code = _laneAndActionCodes[r];
            var predCount = _rulePredCounts[r];
            if (code is > 0 and < 100 && MatchesGcdPredicates(in ctx, predOffset, predCount))
            {
                if (TryDispatchGcdByCode(in ctx, code, out var result))
                    return result;
            }
            predOffset += predCount;
        }

        return ResolverResult.NoDecision;
    }

    /// <summary>求值注入的残差 oGCD 分发规则表。</summary>
    public static ResolverResult EvaluateOgcd(in ReaperOgcdContext ctx)
    {
        var count = _ruleCount;
        if (count == 0)
            return ResolverResult.NoDecision;

        var predOffset = 0;
        for (var r = 0; r < count; r++)
        {
            var code = _laneAndActionCodes[r];
            var predCount = _rulePredCounts[r];
            if (code >= 100 && MatchesOgcdPredicates(in ctx, predOffset, predCount))
            {
                if (TryDispatchOgcdByCode(in ctx, code, out var result))
                    return result;
            }
            predOffset += predCount;
        }

        return ResolverResult.NoDecision;
    }

    /// <summary>求值注入的残差 oGCD 抑制掩码（bits 0..6）。</summary>
    public static ulong GetSuppressedOgcdMask(in ReaperOgcdContext ctx)
    {
        var count = _ruleCount;
        if (!_hasSuppressRules || count == 0)
            return 0UL;

        ulong mask = 0UL;
        var predOffset = 0;
        for (var r = 0; r < count; r++)
        {
            var code = _laneAndActionCodes[r];
            var predCount = _rulePredCounts[r];
            if (code is >= -7 and <= -1 && MatchesOgcdPredicates(in ctx, predOffset, predCount))
                mask |= 1UL << (-code - 1);
            predOffset += predCount;
        }

        return mask;
    }

    private static bool MatchesGcdPredicates(in ReaperGcdContext ctx, int offset, int predCount)
    {
        for (var i = 0; i < predCount; i++)
        {
            var idx = offset + i;
            var val = EvaluateGcdFeature(in ctx, _featIdx[idx]);
            var thr = _thresholds[idx];
            if (_ops[idx] == 0)
            {
                if (val > thr)
                    return false;
            }
            else
            {
                if (val <= thr)
                    return false;
            }
        }
        return true;
    }

    private static bool MatchesOgcdPredicates(in ReaperOgcdContext ctx, int offset, int predCount)
    {
        for (var i = 0; i < predCount; i++)
        {
            var idx = offset + i;
            var val = EvaluateOgcdFeature(in ctx, _featIdx[idx]);
            var thr = _thresholds[idx];
            if (_ops[idx] == 0)
            {
                if (val > thr)
                    return false;
            }
            else
            {
                if (val <= thr)
                    return false;
            }
        }
        return true;
    }

    /// <summary>按索引读取与 <see cref="GcdFeatureNames"/> 1:1 对齐的钐镰客 GCD 特征值（零堆分配）。</summary>
    internal static float EvaluateGcdFeature(in ReaperGcdContext ctx, int featureIndex)
    {
        var gcdMs = Math.Max(1L, ctx.GcdMs);
        var soulState = FrameQuery.Action(ctx.Frame, SoulSlice.Key);
        var mini = ctx.BuildMiniState(soulState);
        return featureIndex switch
        {
            0 => ctx.Level,
            1 => ctx.CircleHits,
            2 => ctx.ConeHits,
            3 => ctx.WithinMelee ? 1f : 0f,
            4 => ctx.WithinRanged ? 1f : 0f,
            5 => ctx.Distance ?? 99f,
            6 => ctx.Gauge.Soul,
            7 => ctx.Gauge.Shroud,
            8 => ctx.Gauge.LemureShroud,
            9 => ctx.Gauge.VoidShroud,
            10 => ctx.Gauge.EnshroudedRemainingMs / (float)gcdMs,
            11 => ctx.DdRemaining / (float)gcdMs,
            12 => ctx.PerfectioLeft / (float)gcdMs,
            13 => Math.Min(60f, ctx.ArcaneCircleCd / (float)gcdMs),
            14 => Math.Min(60f, ctx.GluttonyCd / (float)gcdMs),
            15 => mini.SoulSliceCharges,
            16 => mini.SoulSliceNextChargeMs / (float)gcdMs,
            17 => ReaperMicroRollout.ComputeSoulSliceTimeToCapMs(in mini) / (float)gcdMs,
            18 => ctx.InBurst ? 1f : 0f,
            19 => ctx.Moving ? 1f : 0f,
            20 => ctx.MovingDurationMs / (float)gcdMs,
            21 => ctx.Enshrouded ? 1f : 0f,
            22 => ctx.HasExecutioner ? 1f : 0f,
            23 => ctx.HasSoulReaver ? 1f : 0f,
            24 => ctx.HasIdealHost ? 1f : 0f,
            25 => ctx.HasPerfectioOcculta ? 1f : 0f,
            26 => ctx.HasSoulsow ? 1f : 0f,
            27 => ctx.HasEnhancedHarpe ? 1f : 0f,
            28 => ctx.HasImmortalSacrifice ? 1f : 0f,
            29 => mini.ComboStep,
            30 => ClampGcds(ctx.FightRemainingMs, gcdMs),
            31 => ClampGcds(ctx.DowntimeInMs, gcdMs),
            32 => ReaperMicroRollout.IsEndOrDowntimeDumpWindow(in mini) ? 1f : 0f,
            33 => (float)ReaperMicroRollout.EvaluateEndWindowPriority(in mini),
            _ => 0f,
        };
    }

    /// <summary>按索引读取与 <see cref="OgcdFeatureNames"/> 1:1 对齐的钐镰客 oGCD 特征值（零堆分配）。</summary>
    internal static float EvaluateOgcdFeature(in ReaperOgcdContext ctx, int featureIndex)
    {
        var gcdMs = Math.Max(1L, ctx.GcdMs);
        var soulState = FrameQuery.Action(ctx.Frame, SoulSlice.Key);
        var mini = ctx.BuildMiniState(soulState);
        var clock = ctx.BurstClock;
        return featureIndex switch
        {
            0 => ctx.Level,
            1 => ctx.WithinMelee ? 1f : 0f,
            2 => ctx.WithinRanged ? 1f : 0f,
            3 => ctx.Distance ?? 99f,
            4 => ctx.CircleHits,
            5 => ctx.ConeHits,
            6 => ctx.Gauge.Soul,
            7 => ctx.Gauge.Shroud,
            8 => ctx.Gauge.LemureShroud,
            9 => ctx.Gauge.VoidShroud,
            10 => ctx.Gauge.EnshroudedRemainingMs / (float)gcdMs,
            11 => ctx.DdRemaining / (float)gcdMs,
            12 => Math.Min(60f, ctx.ArcaneCircleCd / (float)gcdMs),
            13 => Math.Min(60f, ctx.GluttonyCd / (float)gcdMs),
            14 => mini.SoulSliceCharges,
            15 => ReaperMicroRollout.ComputeSoulSliceTimeToCapMs(in mini) / (float)gcdMs,
            16 => ctx.InBurst ? 1f : 0f,
            17 => ctx.Enshrouded ? 1f : 0f,
            18 => ctx.HasReaverOrExecutioner ? 1f : 0f,
            19 => mini.HasIdealHost ? 1f : 0f,
            20 => ctx.HasPerfectio ? 1f : 0f,
            21 => mini.HasImmortalSacrifice ? 1f : 0f,
            22 => ctx.BloodsownRemaining / (float)gcdMs,
            23 => ReaperPolicy.HasStatus(ctx.Frame, OblatioStatus) ? 1f : 0f,
            24 => clock.HasObservedBurst ? 1f : 0f,
            25 => clock.InActiveBurst ? 1f : 0f,
            26 => clock.UntilNextBurstStartMs >= 999_000L ? 999f : clock.UntilNextBurstStartMs / (float)gcdMs,
            27 => (ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L) / (float)gcdMs,
            28 => ClampGcds(ctx.FightRemainingMs, gcdMs),
            29 => ClampGcds(ctx.DowntimeInMs, gcdMs),
            30 => ctx.Frame.Player.IsMoving == true ? 1f : 0f,
            31 => ctx.MovingDurationMs / (float)gcdMs,
            32 => ReaperOgcdRules.ShouldDrinkPotion(in ctx) ? 1f : 0f,
            33 => ctx.TimelineBurstHold ? 1f : 0f,
            _ => 0f,
        };
    }

    /// <summary>按动作编码零分配分发钐镰客 GCD 技能。</summary>
    internal static bool TryDispatchGcdByCode(in ReaperGcdContext ctx, int actionCode, out ResolverResult result)
    {
        result = ResolverResult.NoDecision;
        switch (actionCode)
        {
            case 1:
                if (!ctx.IsPostComboLocked
                    && ReaperPolicy.ReadyOnTarget(ctx.Frame, Slice, ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = ReaperPolicy.GcdIntent(Slice, ctx.Hostile);
                    return true;
                }
                return false;
            case 2:
                if (!ctx.IsPostComboLocked
                    && ctx.Level >= WaxingSliceLevel
                    && ctx.Frame.Player.Combo is { RemainingMs: > 0, LastActionId: SliceId }
                    && ReaperPolicy.ReadyOnTarget(ctx.Frame, WaxingSlice, ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = ReaperPolicy.GcdIntent(WaxingSlice, ctx.Hostile);
                    return true;
                }
                return false;
            case 3:
                if (!ctx.IsPostComboLocked
                    && ctx.Level >= InfernalSliceLevel
                    && ctx.Frame.Player.Combo is { RemainingMs: > 0, LastActionId: WaxingSliceId }
                    && ReaperPolicy.ReadyOnTarget(ctx.Frame, InfernalSlice, ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = ReaperPolicy.GcdIntent(InfernalSlice, ctx.Hostile);
                    return true;
                }
                return false;
            case 4:
                if (!ctx.IsPostComboLocked
                    && !ctx.Frame.AoeDisabled
                    && ctx.Level >= SpinningScytheLevel
                    && ctx.CircleHits > 0
                    && ReaperPolicy.Ready(ctx.Frame, SpinningScythe, ctx.Native, ctx.Forecast))
                {
                    result = ReaperPolicy.SelfGcd(SpinningScythe);
                    return true;
                }
                return false;
            case 5:
                if (!ctx.IsPostComboLocked
                    && !ctx.Frame.AoeDisabled
                    && ctx.Level >= NightmareScytheLevel
                    && ctx.CircleHits > 0
                    && ctx.Frame.Player.Combo is { RemainingMs: > 0, LastActionId: SpinningScytheId }
                    && ReaperPolicy.Ready(ctx.Frame, NightmareScythe, ctx.Native, ctx.Forecast))
                {
                    result = ReaperPolicy.SelfGcd(NightmareScythe);
                    return true;
                }
                return false;
            case 6:
                if (!ctx.HasExecutioner
                    && !ctx.HasSoulReaver
                    && ctx.Level >= ShadowOfDeathLevel
                    && ReaperPolicy.ReadyOnTarget(ctx.Frame, ShadowOfDeath, ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = ReaperPolicy.GcdIntent(ShadowOfDeath, ctx.Hostile);
                    return true;
                }
                return false;
            case 7:
                if (!ctx.HasExecutioner
                    && !ctx.HasSoulReaver
                    && !ctx.Frame.AoeDisabled
                    && ctx.Level >= WhorlOfDeathLevel
                    && ctx.CircleHits > 0
                    && ReaperPolicy.Ready(ctx.Frame, WhorlOfDeath, ctx.Native, ctx.Forecast))
                {
                    result = ReaperPolicy.SelfGcd(WhorlOfDeath);
                    return true;
                }
                return false;
            case 8:
                if (!ctx.IsPostComboLocked
                    && ctx.Level >= SoulSliceLevel
                    && ctx.Gauge.Soul <= SoulCap - SoulActionGain
                    && ReaperPolicy.ReadyOnTarget(ctx.Frame, SoulSlice, ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                {
                    result = ReaperPolicy.GcdIntent(SoulSlice, ctx.Hostile);
                    return true;
                }
                return false;
            case 9:
                if (!ctx.IsPostComboLocked
                    && !ctx.Frame.AoeDisabled
                    && ctx.Level >= SoulScytheLevel
                    && ctx.CircleHits > 0
                    && ctx.Gauge.Soul <= SoulCap - SoulActionGain
                    && ReaperPolicy.Ready(ctx.Frame, SoulScythe, ctx.Native, ctx.Forecast))
                {
                    result = ReaperPolicy.SelfGcd(SoulScythe);
                    return true;
                }
                return false;
            case 10:
                if (!ctx.Enshrouded
                    && !ctx.HasExecutioner
                    && ctx.HasSoulReaver
                    && ReaperPolicy.PickReplacement(ctx.Frame, Gibbet, Gibbet, ctx.Native, ctx.Forecast) is { } gibbet
                    && ReaperPolicy.CanReach(ctx.Frame, gibbet, ctx.Target, ctx.WithinMelee))
                {
                    result = ReaperPolicy.GcdIntent(gibbet, ctx.Hostile);
                    return true;
                }
                return false;
            case 11:
                if (!ctx.Enshrouded
                    && !ctx.HasExecutioner
                    && ctx.HasSoulReaver
                    && ReaperPolicy.PickReplacement(ctx.Frame, Gallows, Gallows, ctx.Native, ctx.Forecast) is { } gallows
                    && ReaperPolicy.CanReach(ctx.Frame, gallows, ctx.Target, ctx.WithinMelee))
                {
                    result = ReaperPolicy.GcdIntent(gallows, ctx.Hostile);
                    return true;
                }
                return false;
            case 12:
                if (!ctx.Enshrouded
                    && !ctx.HasExecutioner
                    && ctx.HasSoulReaver
                    && !ctx.Frame.AoeDisabled
                    && ReaperPolicy.PickReplacement(ctx.Frame, Guillotine, Guillotine, ctx.Native, ctx.Forecast) is { } guillotine
                    && ReaperPolicy.CanReach(ctx.Frame, guillotine, ctx.Target, ctx.Distance is <= ConeRange))
                {
                    result = ReaperPolicy.GcdIntent(guillotine, ctx.Hostile);
                    return true;
                }
                return false;
            case 13:
                if (!ctx.Enshrouded
                    && ctx.HasExecutioner
                    && ReaperPolicy.PickReplacement(ctx.Frame, ExecutionersGibbet, Gibbet, ctx.Native, ctx.Forecast) is { } execGibbet
                    && ReaperPolicy.CanReach(ctx.Frame, execGibbet, ctx.Target, ctx.WithinMelee))
                {
                    result = ReaperPolicy.GcdIntent(execGibbet, ctx.Hostile);
                    return true;
                }
                return false;
            case 14:
                if (!ctx.Enshrouded
                    && ctx.HasExecutioner
                    && ReaperPolicy.PickReplacement(ctx.Frame, ExecutionersGallows, Gallows, ctx.Native, ctx.Forecast) is { } execGallows
                    && ReaperPolicy.CanReach(ctx.Frame, execGallows, ctx.Target, ctx.WithinMelee))
                {
                    result = ReaperPolicy.GcdIntent(execGallows, ctx.Hostile);
                    return true;
                }
                return false;
            case 15:
                if (!ctx.Enshrouded
                    && ctx.HasExecutioner
                    && !ctx.Frame.AoeDisabled
                    && ReaperPolicy.PickReplacement(ctx.Frame, ExecutionersGuillotine, Guillotine, ctx.Native, ctx.Forecast) is { } execGuillotine
                    && ReaperPolicy.CanReach(ctx.Frame, execGuillotine, ctx.Target, ctx.Distance is <= ConeRange))
                {
                    result = ReaperPolicy.GcdIntent(execGuillotine, ctx.Hostile);
                    return true;
                }
                return false;
            case 16:
                if (ctx.Enshrouded
                    && ReaperPolicy.PickReplacement(ctx.Frame, VoidReaping, Gibbet, ctx.Native, ctx.Forecast) is { } voidReap
                    && ReaperPolicy.CanReach(ctx.Frame, voidReap, ctx.Target, ctx.WithinMelee))
                {
                    result = ReaperPolicy.GcdIntent(voidReap, ctx.Hostile);
                    return true;
                }
                return false;
            case 17:
                if (ctx.Enshrouded
                    && ReaperPolicy.PickReplacement(ctx.Frame, CrossReaping, Gallows, ctx.Native, ctx.Forecast) is { } crossReap
                    && ReaperPolicy.CanReach(ctx.Frame, crossReap, ctx.Target, ctx.WithinMelee))
                {
                    result = ReaperPolicy.GcdIntent(crossReap, ctx.Hostile);
                    return true;
                }
                return false;
            case 18:
                if (ctx.Enshrouded
                    && !ctx.Frame.AoeDisabled
                    && ReaperPolicy.PickReplacement(ctx.Frame, GrimReaping, Guillotine, ctx.Native, ctx.Forecast) is { } grimReap
                    && ReaperPolicy.CanReach(ctx.Frame, grimReap, ctx.Target, ctx.Distance is <= ConeRange))
                {
                    result = ReaperPolicy.GcdIntent(grimReap, ctx.Hostile);
                    return true;
                }
                return false;
            case 19:
                if (ctx.Enshrouded
                    && ctx.Level >= CommunioLevel
                    && !ctx.Frame.AoeDisabled
                    && !ctx.Moving
                    && ReaperPolicy.PickReplacement(ctx.Frame, Communio, Communio, ctx.Native, ctx.Forecast) is { } communio
                    && ReaperPolicy.CanReach(ctx.Frame, communio, ctx.Target, ctx.WithinRanged))
                {
                    result = ReaperPolicy.GcdIntent(communio, ctx.Hostile);
                    return true;
                }
                return false;
            case 20:
                if (!ctx.IsPostComboLocked
                    && ctx.Level >= PerfectioLevel
                    && !ctx.Frame.AoeDisabled
                    && ctx.PerfectioLeft > ctx.NextGcdMs
                    && ReaperPolicy.PickReplacement(ctx.Frame, Perfectio, Communio, ctx.Native, ctx.Forecast) is { } perfectio
                    && ReaperPolicy.CanReach(ctx.Frame, perfectio, ctx.Target, ctx.WithinRanged))
                {
                    result = ReaperPolicy.GcdIntent(perfectio, ctx.Hostile);
                    return true;
                }
                return false;
            case 21:
                if (!ctx.IsPostComboLocked
                    && ctx.HasImmortalSacrifice
                    && ctx.BloodsownRemaining <= 0
                    && !ctx.Frame.AoeDisabled
                    && ReaperPolicy.ReadyOnTarget(ctx.Frame, PlentifulHarvest, ctx.Target, ctx.Distance is <= PlentifulLineRange, ctx.Native, ctx.Forecast))
                {
                    result = ReaperPolicy.GcdIntent(PlentifulHarvest, ctx.Hostile);
                    return true;
                }
                return false;
            case 22:
                if (!ctx.HasExecutioner
                    && !ctx.HasSoulReaver
                    && (!ctx.Moving || ctx.HasEnhancedHarpe)
                    && ReaperPolicy.ReadyOnTarget(ctx.Frame, Harpe, ctx.Target, ctx.WithinRanged, ctx.Native, ctx.Forecast))
                {
                    result = ReaperPolicy.GcdIntent(Harpe, ctx.Hostile);
                    return true;
                }
                return false;
            case 23:
                if (!ctx.IsPostComboLocked
                    && ctx.HasSoulsow
                    && !ctx.Frame.AoeDisabled
                    && ReaperPolicy.IsHarvestMoonReady(ctx.Frame, ctx.Native, ctx.Forecast)
                    && ReaperPolicy.CanReach(ctx.Frame, HarvestMoon, ctx.Target, ctx.WithinRanged))
                {
                    result = IntentBuild.Gcd(HarvestMoon.Key, ctx.Hostile);
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    /// <summary>按动作编码零分配分发钐镰客 oGCD 技能。</summary>
    internal static bool TryDispatchOgcdByCode(in ReaperOgcdContext ctx, int actionCode, out ResolverResult result)
    {
        result = ResolverResult.NoDecision;
        switch (actionCode)
        {
            case 101:
                if (!ctx.Frame.BurstDisabled
                    && !ctx.PackDying
                    && !ctx.TimelineBurstHold
                    && !ctx.DowntimeBurstHold
                    && ctx.Level >= ArcaneCircleLevel
                    && !PartyBuffOverlapQuery.HasOtherPartyMemberBuff(ctx.Frame, ArcaneCircleStatus)
                    && ReaperPolicy.Ready(ctx.Frame, ArcaneCircle))
                {
                    result = ReaperPolicy.SelfOgcd(ArcaneCircle);
                    return true;
                }
                return false;
            case 102:
                if (ReaperOgcdRules.ShouldDrinkPotion(in ctx))
                {
                    result = IntentBuild.Potion(Potion.Key);
                    return true;
                }
                return false;
            case 103:
                if (!ctx.Enshrouded
                    && !ctx.HasReaverOrExecutioner
                    && !ctx.HasPerfectio
                    && ctx.Level >= EnshroudLevel
                    && (ctx.WithinMelee || ctx.ConeHits >= 3)
                    && (ctx.Gauge.Shroud >= ShroudCost || ReaperPolicy.HasStatus(ctx.Frame, IdealHostStatus))
                    && ReaperPolicy.Ready(ctx.Frame, Enshroud))
                {
                    result = ReaperPolicy.SelfOgcd(Enshroud);
                    return true;
                }
                return false;
            case 104:
                if (!ctx.Enshrouded
                    && !ctx.HasReaverOrExecutioner
                    && !ctx.HasPerfectio
                    && ctx.Level >= GluttonyLevel
                    && !ctx.Frame.AoeDisabled
                    && !ReaperPolicy.HasStatus(ctx.Frame, OblatioStatus)
                    && (ctx.WithinMelee || ctx.ConeHits >= 3)
                    && ctx.Gauge.Soul >= SoulCost
                    && ReaperPolicy.ReadyOnTarget(ctx.Frame, Gluttony, ctx.Target, ctx.WithinRanged, ctx.Native))
                {
                    result = ReaperPolicy.OgcdIntent(Gluttony, ctx.Hostile);
                    return true;
                }
                return false;
            case 105:
                if (!ctx.Enshrouded
                    && !ctx.HasReaverOrExecutioner
                    && !ctx.HasPerfectio
                    && ctx.Level >= BloodStalkLevel
                    && ctx.Gauge.Soul >= SoulCost
                    && !ReaperPolicy.HasStatus(ctx.Frame, EnhancedGibbetStatus)
                    && !ReaperPolicy.HasStatus(ctx.Frame, EnhancedGallowsStatus)
                    && ReaperPolicy.ReadyOnTarget(ctx.Frame, BloodStalk, ctx.Target, ctx.WithinMelee, ctx.Native))
                {
                    result = ReaperPolicy.OgcdIntent(BloodStalk, ctx.Hostile);
                    return true;
                }
                return false;
            case 106:
                if (!ctx.Enshrouded
                    && !ctx.HasReaverOrExecutioner
                    && !ctx.HasPerfectio
                    && ctx.Level >= SoulReaverLevel
                    && ctx.Gauge.Soul >= SoulCost
                    && ReaperPolicy.HasStatus(ctx.Frame, EnhancedGibbetStatus)
                    && ReaperPolicy.PickReplacement(ctx.Frame, UnveiledGibbet, BloodStalk, ctx.Native) is { } unveiledGibbet
                    && ReaperPolicy.CanReach(ctx.Frame, unveiledGibbet, ctx.Target, ctx.WithinMelee))
                {
                    result = ReaperPolicy.OgcdIntent(unveiledGibbet, ctx.Hostile);
                    return true;
                }
                return false;
            case 107:
                if (!ctx.Enshrouded
                    && !ctx.HasReaverOrExecutioner
                    && !ctx.HasPerfectio
                    && ctx.Level >= SoulReaverLevel
                    && ctx.Gauge.Soul >= SoulCost
                    && ReaperPolicy.HasStatus(ctx.Frame, EnhancedGallowsStatus)
                    && ReaperPolicy.PickReplacement(ctx.Frame, UnveiledGallows, BloodStalk, ctx.Native) is { } unveiledGallows
                    && ReaperPolicy.CanReach(ctx.Frame, unveiledGallows, ctx.Target, ctx.WithinMelee))
                {
                    result = ReaperPolicy.OgcdIntent(unveiledGallows, ctx.Hostile);
                    return true;
                }
                return false;
            case 108:
                if (!ctx.Enshrouded
                    && !ctx.HasReaverOrExecutioner
                    && !ctx.HasPerfectio
                    && !ctx.Frame.AoeDisabled
                    && ctx.Level >= GrimSwatheLevel
                    && ctx.Gauge.Soul >= SoulCost
                    && ReaperPolicy.ReadyOnTarget(ctx.Frame, GrimSwathe, ctx.Target, ctx.Distance is <= ConeRange, ctx.Native))
                {
                    result = ReaperPolicy.OgcdIntent(GrimSwathe, ctx.Hostile);
                    return true;
                }
                return false;
            case 109:
                if (ctx.Enshrouded
                    && !ctx.Frame.AoeDisabled
                    && ReaperPolicy.HasStatus(ctx.Frame, OblatioStatus)
                    && ReaperPolicy.PickReplacement(ctx.Frame, Sacrificium, Gluttony, ctx.Native) is { } sacrificium
                    && ReaperPolicy.CanReach(ctx.Frame, sacrificium, ctx.Target, ctx.WithinRanged))
                {
                    result = ReaperPolicy.OgcdIntent(sacrificium, ctx.Hostile);
                    return true;
                }
                return false;
            case 110:
                if (ctx.Enshrouded
                    && ctx.Gauge.VoidShroud >= VoidShroudCost
                    && ReaperPolicy.PickReplacement(ctx.Frame, LemuresSlice, BloodStalk, ctx.Native) is { } lemureSlice
                    && ReaperPolicy.CanReach(ctx.Frame, lemureSlice, ctx.Target, ctx.WithinMelee))
                {
                    result = ReaperPolicy.OgcdIntent(lemureSlice, ctx.Hostile);
                    return true;
                }
                return false;
            case 111:
                if (ctx.Enshrouded
                    && !ctx.Frame.AoeDisabled
                    && ctx.Gauge.VoidShroud >= VoidShroudCost
                    && ReaperPolicy.PickReplacement(ctx.Frame, LemuresScythe, GrimSwathe, ctx.Native) is { } lemureScythe
                    && ReaperPolicy.CanReach(ctx.Frame, lemureScythe, ctx.Target, ctx.Distance is <= ConeRange))
                {
                    result = ReaperPolicy.OgcdIntent(lemureScythe, ctx.Hostile);
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    private static float ClampGcds(long ms, long gcdMs) =>
        ms == long.MaxValue ? 120f : Math.Min(120f, Math.Max(0L, ms) / (float)gcdMs);
}
