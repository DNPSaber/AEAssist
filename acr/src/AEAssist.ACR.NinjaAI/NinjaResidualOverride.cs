using System.Diagnostics.CodeAnalysis;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Ninja.NinjaActions;
using static AEAssist4.Jobs.Ninja.NinjaJobFacts;

namespace AEAssist.ACR.NinjaAI;

/// <summary>
/// 忍者残差候选规则热加载与零分配求值器：
/// 供离线 <c>eval-worker</c> / <c>optimize-acr</c> 通过纯基元数组注入候选残差规则，并在未激活时零开销直通。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Offline eval-worker candidate rule override seam; initialized once before combat enable on the framework thread.")]
internal static class NinjaResidualOverride
{
    private static int _ruleCount;
    private static bool _hasSuppressRules;
    private static int[] _laneAndActionCodes = [];
    private static int[] _rulePredCounts = [];
    private static int[] _featIdx = [];
    private static int[] _ops = [];
    private static float[] _thresholds = [];

    /// <summary>忍者 GCD 残差特征名表（与 <see cref="EvaluateGcdFeature"/> 索引 0..28 一一对应）。</summary>
    public static readonly string[] GcdFeatureNames =
    [
        "level",                  // 0
        "self_hits",              // 1
        "target_aoe_hits",        // 2
        "within_melee",           // 3
        "melee_reachable",        // 4
        "ninki",                  // 5
        "kazematoi",              // 6
        "shadow_walker_gcds",     // 7
        "kassatsu_gcds",          // 8
        "raiju_stacks",           // 9
        "raiju_rem_gcds",         // 10
        "kamaitachi_rem_gcds",    // 11
        "mudra_charges",          // 12
        "mudra_next_charge_gcds", // 13
        "mudra_cap_gcds",         // 14
        "kunai_cd_gcds",          // 15
        "dokumori_cd_gcds",       // 16
        "in_burst",               // 17
        "expected_soon",          // 18
        "hold_mudra_for_burst",   // 19
        "combo_step",             // 20
        "fight_rem_gcds",         // 21
        "downtime_in_gcds",       // 22
        "burst_expected_in_gcds", // 23
        "burst_rem_gcds",         // 24
        "dump_before_end",        // 25
        "downtime_soon",          // 26
        "has_doton",              // 27
        "distance_yalms",         // 28
        "tcj_ready",              // 29
        "kassatsu_ready",         // 30
        "bunshin_ready",          // 31
        "kunai_rem_gcds",         // 32
    ];

    /// <summary>忍者 oGCD 残差特征名表（与 <see cref="EvaluateOgcdFeature"/> 索引 0..39 一一对应）。</summary>
    public static readonly string[] OgcdFeatureNames =
    [
        "level",                  // 0
        "within_melee",           // 1
        "melee_reachable",        // 2
        "self_hits",              // 3
        "target_aoe_hits",        // 4
        "frog_hits",              // 5
        "ninki",                  // 6
        "effective_ninki",        // 7
        "next_gcd_ninki_gain",    // 8
        "will_ninki_overcap",     // 9
        "will_dokumori_overcap",  // 10
        "shadow_walker_gcds",     // 11
        "has_higi",               // 12
        "has_meisui",             // 13
        "has_tenri_ready",        // 14
        "has_bunshin",            // 15
        "kunai_cd_gcds",          // 16
        "dokumori_cd_gcds",       // 17
        "bunshin_cd_gcds",        // 18
        "kassatsu_cd_gcds",       // 19
        "tcj_cd_gcds",            // 20
        "assassinate_cd_gcds",    // 21
        "meisui_cd_gcds",         // 22
        "kunai_rem_gcds",         // 23
        "in_burst",               // 24
        "hold_burst_for_raid",    // 25
        "expected_soon",          // 26
        "burst_observed",         // 27
        "burst_active",           // 28
        "since_last_burst_gcds",  // 29
        "until_next_burst_gcds",  // 30
        "raid_expected_in_gcds",  // 31
        "gcd_rem_gcds",           // 32
        "fight_rem_gcds",         // 33
        "downtime_in_gcds",       // 34
        "can_fit_tcj",            // 35
        "potion_ready",           // 36
        "is_moving",              // 37
        "mudra_charges",          // 38
        "distance_yalms",         // 39
    ];

    /// <summary>当前是否已注入有效的候选残差规则。</summary>
    public static bool IsActive => _ruleCount > 0;

    /// <summary>当前注入的残差规则中是否包含 oGCD 抑制规则。</summary>
    public static bool HasSuppressRules => _hasSuppressRules;

    /// <summary>将标准 <c>lane + actionKey</c> 映射为忍者残差动作编码。</summary>
    public static int ResolveLaneAndActionCode(string lane, string actionKey)
    {
        var normLane = lane.Trim().ToLowerInvariant();
        var normKey = actionKey.Trim().ToLowerInvariant();

        if (normLane is "suppress-ogcd" or "suppress")
        {
            return normKey switch
            {
                "mug" or "dokumori" => -1,
                "trick-attack" or "kunais-bane" => -2,
                "potion" => -3,
                "kassatsu" => -4,
                "ten-chi-jin" => -5,
                "bunshin" => -6,
                "assassinate" or "dream-within-a-dream" => -7,
                "meisui" => -8,
                "ninki-spender" or "bhavacakra" or "zesho-meppo" => -9,
                "true-north" => -10,
                _ => throw new ArgumentException($"Unsupported NIN suppress-ogcd action key '{actionKey}'."),
            };
        }

        if (normLane == "ogcd")
        {
            return normKey switch
            {
                "mug" or "dokumori" => 101,
                "trick-attack" or "kunais-bane" => 102,
                "potion" => 103,
                "kassatsu" => 104,
                "ten-chi-jin" => 105,
                "bunshin" => 106,
                "assassinate" or "dream-within-a-dream" => 107,
                "meisui" => 108,
                "bhavacakra" => 109,
                "zesho-meppo" => 110,
                "hellfrog-medium" => 111,
                "deathfrog-medium" => 112,
                "tenri-jindo" => 113,
                _ => throw new ArgumentException($"Unsupported NIN oGCD residual action key '{actionKey}'."),
            };
        }

        return normKey switch
        {
            "spinning-edge" => 1,
            "gust-slash" => 2,
            "aeolian-edge" => 3,
            "armor-crush" => 4,
            "death-blossom" => 5,
            "hakke-mujinsatsu" => 6,
            "throwing-dagger" => 7,
            "fleeting-raiju" => 8,
            "forked-raiju" => 9,
            "phantom-kamaitachi" => 10,
            "mudra-raiton" or "raiton" => 11,
            "mudra-suiton" or "suiton" => 12,
            "mudra-katon" or "katon" => 13,
            "mudra-hyosho" or "hyosho" => 14,
            _ => throw new ArgumentException($"Unsupported NIN GCD residual action key '{actionKey}'."),
        };
    }

    /// <summary>通过纯基元数组设置候选残差规则（正值 1..99 为 GCD，101..199 为 oGCD，-1..-10 为 oGCD 抑制位）。</summary>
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
    public static ResolverResult EvaluateGcd(in NinjaGcdContext ctx)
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
    public static ResolverResult EvaluateOgcd(in NinjaOgcdContext ctx)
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

    /// <summary>求值注入的残差 oGCD 抑制掩码（bits 0..9）。</summary>
    public static ulong GetSuppressedOgcdMask(in NinjaOgcdContext ctx)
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
            if (code is >= -10 and <= -1 && MatchesOgcdPredicates(in ctx, predOffset, predCount))
                mask |= 1UL << (-code - 1);
            predOffset += predCount;
        }

        return mask;
    }

    /// <summary>供外层在命中结印起手残差规则时纯推导对应的忍术目标。</summary>
    internal static MudraGoal ResolveMatchedMudraGoal(in NinjaGcdContext ctx, string? matchedRuleId, in ResolverResult result)
    {
        if (result.Outcome != ResolverOutcome.Execute)
            return MudraGoal.None;

        if (result.Intent.ActionKey == Chi.Key)
            return ctx.Kassatsu > 0
                ? NinjaGcdRules.ChooseKassatsuGoal(ctx.Frame, ctx.Level, ctx.TargetAoeHits)
                : ctx.Frame.AoeDisabled ? MudraGoal.None : MudraGoal.Katon;

        if (result.Intent.ActionKey != Ten.Key)
            return MudraGoal.None;

        if (ctx.Kassatsu > 0)
            return NinjaGcdRules.ChooseKassatsuGoal(ctx.Frame, ctx.Level, ctx.TargetAoeHits);

        if (matchedRuleId is not null && matchedRuleId.Contains("suiton", StringComparison.OrdinalIgnoreCase))
            return MudraGoal.Suiton;

        var count = _ruleCount;
        if (count > 0)
        {
            var predOffset = 0;
            for (var r = 0; r < count; r++)
            {
                var code = _laneAndActionCodes[r];
                var predCount = _rulePredCounts[r];
                if (code is 11 or 12 or 14 && MatchesGcdPredicates(in ctx, predOffset, predCount))
                {
                    return code switch
                    {
                        12 => MudraGoal.Suiton,
                        14 => MudraGoal.Hyosho,
                        _ => MudraGoal.Raiton,
                    };
                }
                predOffset += predCount;
            }
        }

        return MudraGoal.Raiton;
    }

    private static bool MatchesGcdPredicates(in NinjaGcdContext ctx, int offset, int predCount)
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

    private static bool MatchesOgcdPredicates(in NinjaOgcdContext ctx, int offset, int predCount)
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

    /// <summary>按索引读取与 <see cref="GcdFeatureNames"/> 1:1 对齐的忍者 GCD 特征值（零堆分配）。</summary>
    internal static float EvaluateGcdFeature(in NinjaGcdContext ctx, int featureIndex)
    {
        var gcdMs = Math.Max(1L, ctx.GcdMs);
        var mudraState = FrameQuery.Action(ctx.Frame, Ten.Key);
        return featureIndex switch
        {
            0 => ctx.Level,
            1 => ctx.SelfHits,
            2 => ctx.TargetAoeHits,
            3 => ctx.WithinMeleeRange ? 1f : 0f,
            4 => NinjaPolicy.CanReach(ctx.Frame, SpinningEdge, ctx.Target, ctx.WithinMeleeRange) ? 1f : 0f,
            5 => ctx.Ninki,
            6 => ctx.Kazematoi,
            7 => ctx.ShadowWalker / (float)gcdMs,
            8 => ctx.Kassatsu / (float)gcdMs,
            9 => ctx.RaijuStacks,
            10 => ctx.RaijuRemaining / (float)gcdMs,
            11 => ctx.KamaitachiRemaining / (float)gcdMs,
            12 => mudraState?.CurrentCharges ?? 0,
            13 => (mudraState?.NextChargeRemainingMs ?? 0L) / (float)gcdMs,
            14 => NinjaMicroRollout.ComputeMudraTimeToCapMs(ctx.BuildMiniState(mudraState)) / (float)gcdMs,
            15 => Math.Min(60f, ctx.KunaiCd / (float)gcdMs),
            16 => Math.Min(60f, ctx.DokumoriCd / (float)gcdMs),
            17 => ctx.InBurst ? 1f : 0f,
            18 => ctx.ExpectedSoon ? 1f : 0f,
            19 => NinjaMicroRollout.ShouldHoldMudraForBurst(
                ctx.BuildMiniState(mudraState),
                NinjaPolicy.NearChargeCap(mudraState, 2 * ctx.GcdMs + 1500),
                ctx.TargetAoeHits,
                ctx.Frame.AoeDisabled,
                ctx.Timeline is { HasBurstWindows: true },
                ctx.BurstClock.HasOpenedBurst) ? 1f : 0f,
            20 => ComboStepCode(ctx.Combo),
            21 => ClampGcds(ctx.FightRemainingMs, gcdMs),
            22 => ClampGcds(ctx.DowntimeInMs, gcdMs),
            23 => ctx.BurstClock.ExpectedInMs is { } exp ? exp / (float)gcdMs : 999f,
            24 => ctx.BurstClock.RemainingMs / (float)gcdMs,
            25 => ctx.DumpBeforeFightEnd ? 1f : 0f,
            26 => ctx.DowntimeSoon ? 1f : 0f,
            27 => NinjaPolicy.HasStatus(ctx.Frame, DotonStatus) ? 1f : 0f,
            28 => ctx.Distance ?? 99f,
            29 => (ctx.Level >= TenChiJinLevel && ctx.Frame.Player.IsMoving != true && NinjaPolicy.Ready(ctx.Frame, TenChiJin)) ? 1f : 0f,
            30 => (ctx.Level >= KassatsuLevel && NinjaPolicy.Ready(ctx.Frame, Kassatsu)) ? 1f : 0f,
            31 => (ctx.Level >= BunshinLevel && ctx.Ninki >= NinkiCost && NinjaPolicy.Ready(ctx.Frame, Bunshin)) ? 1f : 0f,
            32 => NinjaPolicy.KunaiOrTrickRemaining(ctx.Frame, ctx.Target) / (float)gcdMs,
            _ => 0f,
        };
    }

    /// <summary>按索引读取与 <see cref="OgcdFeatureNames"/> 1:1 对齐的忍者 oGCD 特征值（零堆分配）。</summary>
    internal static float EvaluateOgcdFeature(in NinjaOgcdContext ctx, int featureIndex)
    {
        var gcdMs = Math.Max(1L, ctx.GcdMs);
        var mini = ctx.BuildMiniState();
        var clock = ctx.BurstClock;
        return featureIndex switch
        {
            0 => ctx.Level,
            1 => ctx.WithinMeleeRange ? 1f : 0f,
            2 => ctx.MeleeReachable ? 1f : 0f,
            3 => ctx.SelfHits,
            4 => ctx.TargetAoeHits,
            5 => ctx.FrogHits,
            6 => ctx.Ninki,
            7 => ctx.EffectiveNinki,
            8 => mini.NextGcdNinkiGain,
            9 => NinjaMicroRollout.WillNinkiOvercapNextGcd(in mini, 85) ? 1f : 0f,
            10 => NinjaMicroRollout.WillDokumoriOvercapNinki(in mini) ? 1f : 0f,
            11 => ctx.ShadowWalker / (float)gcdMs,
            12 => ctx.HasHigi ? 1f : 0f,
            13 => ctx.HasMeisui ? 1f : 0f,
            14 => ctx.HasTenriReady ? 1f : 0f,
            15 => mini.HasBunshin ? 1f : 0f,
            16 => Math.Min(60f, ctx.KunaiCd / (float)gcdMs),
            17 => Math.Min(60f, ctx.DokumoriCd / (float)gcdMs),
            18 => Math.Min(60f, ctx.BunshinCd / (float)gcdMs),
            19 => Math.Min(60f, NinjaPolicy.CooldownRemaining(ctx.Frame, Kassatsu) / (float)gcdMs),
            20 => Math.Min(60f, NinjaPolicy.CooldownRemaining(ctx.Frame, TenChiJin) / (float)gcdMs),
            21 => Math.Min(60f, NinjaPolicy.CooldownRemaining(ctx.Frame, Assassinate) / (float)gcdMs),
            22 => Math.Min(60f, NinjaPolicy.CooldownRemaining(ctx.Frame, Meisui) / (float)gcdMs),
            23 => ctx.KunaiOrTrickRemainingMs / (float)gcdMs,
            24 => ctx.InBurst ? 1f : 0f,
            25 => ctx.HoldBurstForRaid ? 1f : 0f,
            26 => ctx.ExpectedSoon ? 1f : 0f,
            27 => clock.HasOpenedBurst ? 1f : 0f,
            28 => clock.InActiveBurst ? 1f : 0f,
            29 => clock.SinceBurstStartMs is { } since ? since / (float)gcdMs : -1f,
            30 => clock.UntilNextBurstMs >= 999_000L ? 999f : clock.UntilNextBurstMs / (float)gcdMs,
            31 => clock.ExpectedInMs is { } exp ? exp / (float)gcdMs : 999f,
            32 => (ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L) / (float)gcdMs,
            33 => ClampGcds(ctx.FightRemainingMs, gcdMs),
            34 => ClampGcds(ctx.DowntimeInMs, gcdMs),
            35 => NinjaMicroRollout.CanFitTenChiJin(in mini) ? 1f : 0f,
            36 => IsNinjaPotionReady(in ctx) ? 1f : 0f,
            37 => ctx.Frame.Player.IsMoving == true ? 1f : 0f,
            38 => mini.MudraCharges,
            39 => ctx.Distance ?? 99f,
            _ => 0f,
        };
    }

    /// <summary>按动作编码零分配分发忍者 GCD 技能。</summary>
    internal static bool TryDispatchGcdByCode(in NinjaGcdContext ctx, int actionCode, out ResolverResult result)
    {
        result = ResolverResult.NoDecision;
        switch (actionCode)
        {
            case 1:
                if (NinjaPolicy.ReadyOnTarget(ctx.Frame, SpinningEdge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
                {
                    result = NinjaPolicy.WeaponSkill(SpinningEdge, ctx.Hostile);
                    return true;
                }
                return false;
            case 2:
                if (ctx.Level >= GustSlashLevel
                    && ctx.Combo == SpinningEdge.CanonicalId
                    && NinjaPolicy.ReadyOnTarget(ctx.Frame, GustSlash, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
                {
                    result = NinjaPolicy.WeaponSkill(GustSlash, ctx.Hostile);
                    return true;
                }
                return false;
            case 3:
                if (ctx.Level >= AeolianEdgeLevel
                    && ctx.Combo == GustSlash.CanonicalId
                    && NinjaPolicy.ReadyOnTarget(ctx.Frame, AeolianEdge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
                {
                    result = NinjaPolicy.WeaponSkill(AeolianEdge, ctx.Hostile);
                    return true;
                }
                return false;
            case 4:
                if (ctx.Level >= ArmorCrushLevel
                    && ctx.Combo == GustSlash.CanonicalId
                    && NinjaPolicy.ReadyOnTarget(ctx.Frame, ArmorCrush, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
                {
                    result = NinjaPolicy.WeaponSkill(ArmorCrush, ctx.Hostile);
                    return true;
                }
                return false;
            case 5:
                if (!ctx.Frame.AoeDisabled
                    && ctx.Level >= DeathBlossomLevel
                    && ctx.SelfHits > 0
                    && NinjaPolicy.Ready(ctx.Frame, DeathBlossom, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(DeathBlossom.Key, ActionTarget.Self);
                    return true;
                }
                return false;
            case 6:
                if (!ctx.Frame.AoeDisabled
                    && ctx.Level >= HakkeMujinsatsuLevel
                    && ctx.SelfHits > 0
                    && ctx.Combo == DeathBlossom.CanonicalId
                    && NinjaPolicy.Ready(ctx.Frame, HakkeMujinsatsu, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(HakkeMujinsatsu.Key, ActionTarget.Self);
                    return true;
                }
                return false;
            case 7:
                if (ctx.Level >= ThrowingDaggerLevel
                    && ctx.AllowLowPotencyRangedFiller
                    && NinjaPolicy.ReadyOnTarget(ctx.Frame, ThrowingDagger, ctx.Target, ctx.Distance is <= RangedReach, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(ThrowingDagger.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 8:
                if (ctx.Level >= RaijuLevel
                    && ctx.RaijuStacks > 0
                    && NinjaPolicy.ReadyOnTarget(ctx.Frame, FleetingRaiju, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(FleetingRaiju.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 9:
                if (ctx.Level >= RaijuLevel
                    && ctx.RaijuStacks > 0
                    && !ctx.WithinMeleeRange
                    && ctx.AutoDamageDashEnabled
                    && !ctx.Frame.IsProactiveAttack
                    && ctx.Frame.WorldHints.IsDashSafe != false
                    && ctx.Frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.NoMovement
                    && DamageDashRangeGuard.Allows(ctx.Frame, ctx.Distance)
                    && !PendingEffectQuery.WasActionRecentlyRejected(ctx.Frame, ForkedRaiju.Key, 500)
                    && NinjaPolicy.ReadyOnTarget(ctx.Frame, ForkedRaiju, ctx.Target, ctx.Distance is <= RangedReach, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(ForkedRaiju.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 10:
                if (ctx.Level >= PhantomKamaitachiLevel
                    && ctx.KamaitachiRemaining > 0
                    && NinjaPolicy.ReadyOnTarget(ctx.Frame, PhantomKamaitachi, ctx.Target, ctx.Distance is <= RangedReach, ctx.Forecast))
                {
                    result = IntentBuild.Gcd(PhantomKamaitachi.Key, ctx.Hostile);
                    return true;
                }
                return false;
            case 11:
                return TryDispatchMudraGoal(in ctx, MudraGoal.Raiton, out result);
            case 12:
                return TryDispatchMudraGoal(in ctx, MudraGoal.Suiton, out result);
            case 13:
                return !ctx.Frame.AoeDisabled && TryDispatchMudraGoal(in ctx, MudraGoal.Katon, out result);
            case 14:
                return ctx.Kassatsu > 0 && TryDispatchMudraGoal(in ctx, MudraGoal.Hyosho, out result);
            default:
                return false;
        }
    }

    /// <summary>按动作编码零分配分发忍者 oGCD 技能。</summary>
    internal static bool TryDispatchOgcdByCode(in NinjaOgcdContext ctx, int actionCode, out ResolverResult result)
    {
        result = ResolverResult.NoDecision;
        switch (actionCode)
        {
            case 101:
                if (ctx.BurstAllowed && !ctx.HoldLongTrashBurst)
                {
                    var mugReach = ctx.Level >= DokumoriLevel ? DokumoriRange : MeleeRange;
                    if (NinjaPolicy.ReadyOnTarget(ctx.Frame, Mug, ctx.Target, ctx.Distance <= mugReach))
                    {
                        result = IntentBuild.Ogcd(Mug.Key, target: ctx.Hostile);
                        return true;
                    }
                }
                return false;
            case 102:
                if (ctx.BurstAllowed
                    && !ctx.HoldShortTrashBurst
                    && !ctx.IsMeisuiPending
                    && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, TrickAttack.Key, NinjaPolicy.TransitionGraceMs)
                    && (ctx.ShadowWalker > 0 || NinjaPolicy.HasStatus(ctx.Frame, HideStatus))
                    && NinjaPolicy.ReadyOnTarget(ctx.Frame, TrickAttack, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = IntentBuild.Ogcd(TrickAttack.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 103:
                if (IsNinjaPotionReady(in ctx))
                {
                    result = IntentBuild.Potion(Potion.Key);
                    return true;
                }
                return false;
            case 104:
                if (ctx.BurstAllowed
                    && !ctx.HoldShortTrashBurst
                    && ctx.Level >= KassatsuLevel
                    && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Kassatsu.Key, NinjaPolicy.TransitionGraceMs)
                    && ctx.Target is { } kTarget
                    && TargetQuery.CanReach(ctx.Frame, Ninjutsu.Key, kTarget.ObjectId, ctx.Distance is <= NinjutsuLongReach)
                    && NinjaPolicy.Ready(ctx.Frame, Kassatsu))
                {
                    result = NinjaPolicy.SelfOgcd(Kassatsu);
                    return true;
                }
                return false;
            case 105:
                if (ctx.BurstAllowed
                    && !ctx.HoldLongTrashBurst
                    && !(ctx.IsDyingNonBossTarget && !ctx.DumpBeforeFightEnd)
                    && ctx.Level >= TenChiJinLevel
                    && ctx.CanSafelyTenChiJin
                    && !NinjaPolicy.HasStatus(ctx.Frame, KassatsuStatus)
                    && !NinjaPolicy.IsKassatsuPending(ctx.Frame)
                    && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, TenChiJin.Key, NinjaPolicy.TransitionGraceMs)
                    && ctx.Target is { } tTarget
                    && TargetQuery.CanReach(ctx.Frame, ThrowingDagger.Key, tTarget.ObjectId, ctx.Distance is <= RangedReach)
                    && NinjaPolicy.Ready(ctx.Frame, TenChiJin))
                {
                    result = NinjaPolicy.SelfOgcd(TenChiJin);
                    return true;
                }
                return false;
            case 106:
                if (ctx.BurstAllowed
                    && !ctx.HoldLongTrashBurst
                    && ctx.Level >= BunshinLevel
                    && ctx.EffectiveNinki >= NinkiCost
                    && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Bunshin.Key, NinjaPolicy.TransitionGraceMs)
                    && (ctx.MeleeReachable || ctx.HasNearbyHostile)
                    && NinjaPolicy.Ready(ctx.Frame, Bunshin))
                {
                    result = NinjaPolicy.SelfOgcd(Bunshin);
                    return true;
                }
                return false;
            case 107:
                if (ctx.Level >= AssassinateLevel
                    && ctx.BurstAllowed
                    && !ctx.HoldShortTrashBurst
                    && NinjaPolicy.ReadyOnTarget(ctx.Frame, Assassinate, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = IntentBuild.Ogcd(Assassinate.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 108:
                if (ctx.Level >= MeisuiLevel
                    && !ctx.HoldLongTrashBurst
                    && !ctx.IsTrickAttackPending
                    && !ctx.IsMeisuiPending
                    && ctx.ShadowWalker > 0
                    && ctx.EffectiveNinki <= NinkiCap - 50
                    && NinjaPolicy.Ready(ctx.Frame, Meisui))
                {
                    result = NinjaPolicy.SelfOgcd(Meisui);
                    return true;
                }
                return false;
            case 109:
                if (ctx.EffectiveNinki >= NinkiCost
                    && ctx.Level >= BhavacakraLevel
                    && NinjaPolicy.ReadyOnTarget(ctx.Frame, Bhavacakra, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = IntentBuild.Ogcd(Bhavacakra.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 110:
                if (ctx.HasHigi
                    && ctx.Level >= HigiLevel
                    && ctx.EffectiveNinki >= NinkiCost
                    && NinjaPolicy.ReadyOnTarget(ctx.Frame, ZeshoMeppo, ctx.Target, ctx.WithinMeleeRange))
                {
                    result = IntentBuild.Ogcd(ZeshoMeppo.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 111:
                if (!ctx.Frame.AoeDisabled
                    && ctx.EffectiveNinki >= NinkiCost
                    && ctx.Level >= HellfrogMediumLevel
                    && ctx.FrogHits > 0
                    && NinjaPolicy.ReadyOnTarget(ctx.Frame, HellfrogMedium, ctx.Target, ctx.Distance is <= NinjutsuLongReach))
                {
                    result = IntentBuild.Ogcd(HellfrogMedium.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 112:
                if (!ctx.Frame.AoeDisabled
                    && ctx.HasHigi
                    && ctx.Level >= HigiLevel
                    && ctx.EffectiveNinki >= NinkiCost
                    && ctx.FrogHits > 0
                    && NinjaPolicy.ReadyOnTarget(ctx.Frame, DeathfrogMedium, ctx.Target, ctx.Distance is <= NinjutsuLongReach))
                {
                    result = IntentBuild.Ogcd(DeathfrogMedium.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            case 113:
                if (ctx.HasTenriReady
                    && NinjaPolicy.ReadyOnTarget(ctx.Frame, TenriJindo, ctx.Target, ctx.Distance is <= RangedReach))
                {
                    result = IntentBuild.Ogcd(TenriJindo.Key, target: ctx.Hostile);
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    private static bool TryDispatchMudraGoal(in NinjaGcdContext ctx, MudraGoal goal, out ResolverResult result)
    {
        result = ResolverResult.NoDecision;
        if (ctx.IsNinjutsuLocked || ctx.IsKassatsuPending || ctx.Level < NinjutsuLevel)
            return false;

        if (!NinjaGcdRules.CanStartGoal(ctx.Frame, goal, ctx.Target, ctx.Distance, ctx.SelfHits))
            return false;

        var res = NinjaGcdRules.TryStartMudra(ctx.Frame, goal, ctx.Forecast);
        if (res.Outcome != ResolverOutcome.Execute)
            return false;

        result = res;
        return true;
    }

    private static bool IsNinjaPotionReady(in NinjaOgcdContext ctx) =>
        ctx.Frame.AutoPotionEnabled
        && ctx.BurstAllowed
        && !ctx.HoldLongTrashBurst
        && ctx.MeleeReachable
        && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs);

    private static float ComboStepCode(uint combo)
    {
        if (combo == SpinningEdge.CanonicalId)
            return 1f;
        if (combo == GustSlash.CanonicalId)
            return 2f;
        if (combo == DeathBlossom.CanonicalId)
            return 3f;
        return 0f;
    }

    private static float ClampGcds(long ms, long gcdMs) =>
        ms == long.MaxValue ? 120f : Math.Min(120f, Math.Max(0L, ms) / (float)gcdMs);
}
