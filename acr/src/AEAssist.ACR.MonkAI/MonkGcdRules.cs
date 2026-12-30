using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Monk;
using static AEAssist4.Jobs.Monk.MonkActions;
using static AEAssist4.Jobs.Monk.MonkJobFacts;

namespace AEAssist.ACR.MonkAI;

/// <summary>武僧 GCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配且无写入副作用）。</summary>
internal static class MonkGcdRules
{
    private const long ProcMarginMs = 250;
    private const long PullLeadMs = 500;

    private static readonly PriorityRule<MonkGcdContext>[] ReplyAndFinisherRules =
    [
        new("mnk.gcd.six-sided-star", GcdSixSidedStar),
        new("mnk.gcd.urgent-reply", GcdUrgentReply),
        new("mnk.gcd.reply", GcdReply),
    ];

    private static readonly PriorityRule<MonkGcdContext>[] FormComboAndRangedRules =
    [
        new("mnk.gcd.aoe-combo", GcdAoeCombo),
        new("mnk.gcd.single-combo", GcdSingleCombo),
        new("mnk.gcd.downtime-fallback", GcdDowntimeFallback),
    ];

    /// <summary>分层路由求值的静态 GCD 优先级阶段表。</summary>
    public static readonly PriorityPhase<MonkGcdContext>[] Phases =
    [
        PriorityPhase<MonkGcdContext>.Rule(
            "mnk.gcd.pull",
            GcdPull,
            guard: static (in MonkGcdContext ctx) => ctx.IsPullOnlyPhase),
        PriorityPhase<MonkGcdContext>.Rule(
            "mnk.gcd.downtime-prep",
            GcdDowntimePrep,
            guard: static (in MonkGcdContext ctx) => ctx.IsDowntimePhase),
        PriorityPhase<MonkGcdContext>.Rule(
            "mnk.gcd.end-window-rollout",
            GcdEndWindowRollout,
            guard: static (in MonkGcdContext ctx) =>
                ctx.IsCombatActive
                && ctx.WithinMeleeRange
                && ctx.MeleeReachable
                && !ctx.UseAoeCombo
                && ctx.IsEndWindowActive),
        PriorityPhase<MonkGcdContext>.Rule(
            "mnk.gcd.blitz",
            GcdBlitz,
            guard: static (in MonkGcdContext ctx) => ctx.IsCombatActive),
        PriorityPhase<MonkGcdContext>.Table(
            guard: static (in MonkGcdContext ctx) => MonkResidualRules.GcdRules.Length > 0 && IsResidualGcdEnabled(in ctx),
            MonkResidualRules.GcdRules),
        PriorityPhase<MonkGcdContext>.Rule(
            "mnk.gcd.residual-override",
            MonkResidualOverride.EvaluateGcd,
            guard: static (in MonkGcdContext ctx) => MonkResidualOverride.IsActive && IsResidualGcdEnabled(in ctx)),
        PriorityPhase<MonkGcdContext>.Table(
            guard: static (in MonkGcdContext ctx) => ctx.IsCombatActive,
            ReplyAndFinisherRules),
        PriorityPhase<MonkGcdContext>.Rule(
            "mnk.gcd.perfect-balance",
            GcdPerfectBalance,
            guard: static (in MonkGcdContext ctx) => ctx.IsCombatActive && ctx.PbStacks > 0),
        PriorityPhase<MonkGcdContext>.Table(
            guard: static (in MonkGcdContext ctx) => ctx.IsCombatActive && !ctx.ProtectPerfectBalance,
            FormComboAndRangedRules),
    ];

    private static bool IsResidualGcdEnabled(in MonkGcdContext ctx) =>
        !ctx.Forecast
        && ctx.IsCombatActive
        && ctx.Level >= MaxLevel
        && ctx.Hits == 1
        && ctx.MeleeReachable
        && !ctx.Frame.BurstDisabled
        && !ctx.DumpSoon
        && ctx.Target is { } resTarget
        && (resTarget.IsDummy == true || !ctx.Policy.MeasureTrashCached(ctx.Frame, in resTarget).IsDungeonTrash);

    /// <summary>按分层优先级阶段求值武僧 GCD 动作并输出命中规则标识。</summary>
    public static ResolverResult Evaluate(in MonkGcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<MonkGcdContext>(Phases, in ctx, out matchedRuleId);

    /// <summary>评估脱战倒计时与战前斗气/演武准备（供 Pull lane 与 GCD PullPhase 共享）。</summary>
    internal static ResolverResult PickPull(
        ICombatFrame frame,
        ICallbackContext? context,
        byte level,
        in MonkGauge gauge)
    {
        if (frame.Encounter.InCombat == true
            || frame.Encounter.DutyState == DutyState.Complete
            || frame.Encounter.IsBetweenAreas == true)
        {
            return ResolverResult.NoDecision;
        }

        var prePullMs = frame.ExecutionWindow.PrePullOpenMs ?? frame.Encounter.CountdownRemainingMs;
        var target = MonkPolicy.AttackTarget(frame);

        if (prePullMs is > 0 and <= PullLeadMs
            && target is { } pullTarget
            && TargetQuery.IsBossOrHighEndTarget(frame, in pullTarget))
        {
            var distance = FrameQuery.HitboxDistanceYalms(frame.Player, pullTarget);
            var hostile = ActionTarget.ForObjectId(pullTarget.ObjectId);
            var opener = level >= DragonKickLevel && gauge.OpoOpoFury == 0 ? DragonKick : Bootshine;
            if (MonkPolicy.ReadyOnTarget(frame, opener, target, distance is <= MeleeRange))
                return IntentBuild.Gcd(opener.Key, hostile, prePull: true);

            var holdThunderclapMoving = SettingQuery.ReadBoolOrDefault(context, MonkSettings.HoldThunderclapWhileMoving, true);
            if (level >= ThunderclapLevel
                && (!holdThunderclapMoving || frame.Player.IsMoving != true)
                && frame.WorldHints.IsDashSafe != false
                && frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.NoMovement
                && !PendingEffectQuery.WasActionRecentlyRejected(frame, Thunderclap.Key, 500)
                && distance is > MeleeRange and <= ThunderclapRange
                && MonkPolicy.ReadyOnTarget(frame, Thunderclap, target, distance is <= ThunderclapRange))
            {
                var ogcd = IntentBuild.Ogcd(Thunderclap.Key, target: hostile);
                return ogcd with { Intent = ogcd.Intent with { PrePull = true } };
            }

            return ResolverResult.NoDecision;
        }

        if (level >= SteelPeakLevel
            && gauge.Chakra < ChakraCap
            && MonkPolicy.Ready(frame, SteeledMeditation))
        {
            return IntentBuild.Gcd(SteeledMeditation.Key, ActionTarget.Self, prePull: true);
        }

        if (level >= FormShiftLevel
            && MonkPolicy.ReadPerfectBalanceStacks(frame) == 0
            && (level < MasterfulBlitzLevel
                || (MonkPolicy.CountBeastChakras(in gauge) < BeastChakraCount && gauge.BlitzRemainingMs <= 0))
            && !MonkPolicy.HasStatus(frame, FormlessFistStatus)
            && (prePullMs is > PullLeadMs and <= 15_000
                || (prePullMs is not (> 0 and <= PullLeadMs)
                    && (target is { IsDummy: true } || frame.Encounter.IsDungeon == true)))
            && MonkPolicy.Ready(frame, FormShift))
        {
            return IntentBuild.Gcd(FormShift.Key, ActionTarget.Self, prePull: true);
        }

        return ResolverResult.NoDecision;
    }

    /// <summary>评估停手或无可攻击目标时的斗气/演武准备动作。</summary>
    internal static ResolverResult PickDowntimeGcd(
        ICombatFrame frame,
        ICallbackContext? context,
        byte level,
        in MonkGauge gauge)
    {
        if (frame.Encounter.DutyState == DutyState.Complete || frame.Encounter.IsBetweenAreas == true)
            return ResolverResult.NoDecision;

        if (level >= SteelPeakLevel
            && gauge.Chakra < ChakraCap
            && MonkPolicy.Ready(frame, SteeledMeditation))
        {
            return IntentBuild.Gcd(SteeledMeditation.Key, ActionTarget.Self);
        }

        if (level >= FormShiftLevel
            && MonkPolicy.ReadPerfectBalanceStacks(frame) == 0
            && (level < MasterfulBlitzLevel
                || (MonkPolicy.CountBeastChakras(in gauge) < BeastChakraCount && gauge.BlitzRemainingMs <= 0))
            && !MonkPolicy.HasStatus(frame, FormlessFistStatus)
            && MonkPolicy.Ready(frame, FormShift))
        {
            return IntentBuild.Gcd(FormShift.Key, ActionTarget.Self);
        }

        return ResolverResult.NoDecision;
    }

    // 0a. 脱战开怪准备（仅非前瞻模式触发）
    private static ResolverResult GcdPull(in MonkGcdContext ctx)
    {
        if (ctx.Forecast)
            return ResolverResult.NoDecision;

        var gauge = ctx.Gauge;
        return PickPull(ctx.Frame, ctx.Context, ctx.Level, in gauge);
    }

    // 0b. 停手/无目标准备
    private static ResolverResult GcdDowntimePrep(in MonkGcdContext ctx)
    {
        var gauge = ctx.Gauge;
        return PickDowntimeGcd(ctx.Frame, ctx.Context, ctx.Level, in gauge);
    }

    // 0c. 终战/停手最后 1–6 GCD 栈上精确微搜索（常规战斗帧由 Phase Guard O(1) 跳过）
    private static ResolverResult GcdEndWindowRollout(in MonkGcdContext ctx)
    {
        var choice = MonkMicroRollout.TryPickEndWindowAction(in ctx);
        return choice switch
        {
            MonkEndAction.BlitzPhantomRush or MonkEndAction.BlitzElixirBurst or MonkEndAction.BlitzRisingPhoenix or MonkEndAction.BlitzCelestial =>
                TryPickBlitz(in ctx, out var blitzAction, out var blitzTarget)
                    ? IntentBuild.Gcd(blitzAction.Key, blitzTarget)
                    : ResolverResult.NoDecision,
            MonkEndAction.FiresReply when ctx.Level >= FiresReplyLevel
                && ctx.FiresReplyLeft > 0
                && MonkPolicy.ReadyOnTarget(ctx.Frame, FiresReply, ctx.Target, ctx.Distance is <= FiresReplyRange, ctx.Forecast) =>
                IntentBuild.Gcd(FiresReply.Key, ctx.Hostile),
            MonkEndAction.WindsReply when ctx.Level >= WindsReplyLevel
                && ctx.WindsReplyLeft > 0
                && MonkPolicy.ReadyOnTarget(ctx.Frame, WindsReply, ctx.Target, ctx.Distance is <= EnlightenmentLineLength, ctx.Forecast) =>
                IntentBuild.Gcd(WindsReply.Key, ctx.Hostile),
            MonkEndAction.SixSidedStar when ctx.Level >= SixSidedStarLevel
                && MonkPolicy.ReadyOnTarget(ctx.Frame, SixSidedStar, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) =>
                IntentBuild.Gcd(SixSidedStar.Key, ctx.Hostile),
            MonkEndAction.DragonKick when ctx.Level >= DragonKickLevel
                && MonkPolicy.ReadyOnTarget(ctx.Frame, DragonKick, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) =>
                MonkPolicy.WeaponSkill(DragonKick, ctx.Hostile),
            MonkEndAction.Bootshine when MonkPolicy.ReadyOnTarget(ctx.Frame, Bootshine, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) =>
                MonkPolicy.WeaponSkill(Bootshine, ctx.Hostile),
            MonkEndAction.TwinSnakes when ctx.Level >= TwinSnakesLevel
                && MonkPolicy.ReadyOnTarget(ctx.Frame, TwinSnakes, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) =>
                MonkPolicy.WeaponSkill(TwinSnakes, ctx.Hostile),
            MonkEndAction.TrueStrike when ctx.Level >= TrueStrikeLevel
                && MonkPolicy.ReadyOnTarget(ctx.Frame, TrueStrike, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) =>
                MonkPolicy.WeaponSkill(TrueStrike, ctx.Hostile),
            MonkEndAction.Demolish when ctx.Level >= DemolishLevel
                && MonkPolicy.ReadyOnTarget(ctx.Frame, Demolish, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) =>
                MonkPolicy.WeaponSkill(Demolish, ctx.Hostile),
            MonkEndAction.SnapPunch when ctx.Level >= SnapPunchLevel
                && MonkPolicy.ReadyOnTarget(ctx.Frame, SnapPunch, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) =>
                MonkPolicy.WeaponSkill(SnapPunch, ctx.Hostile),
            _ => ResolverResult.NoDecision,
        };
    }

    // 1. 必杀技（三枚兽形查克拉已集齐，纯无副作用求值）
    private static ResolverResult GcdBlitz(in MonkGcdContext ctx) =>
        TryPickBlitz(in ctx, out var blitzAction, out var blitzTarget)
            ? IntentBuild.Gcd(blitzAction.Key, blitzTarget)
            : ResolverResult.NoDecision;

    // 2. 六合星导脚（终战或停手前最后一拍高威收尾；若非保护期有更高威的乾坤斗气弹或绝空拳则让路）
    private static ResolverResult GcdSixSidedStar(in MonkGcdContext ctx)
    {
        if (!ctx.FinalGcdBeforeEndOrDowntime || ctx.Level < SixSidedStarLevel)
            return ResolverResult.NoDecision;

        if (!ctx.ProtectPerfectBalance)
        {
            if (ctx.FiresReplyLeft > 0
                && MonkPolicy.ReadyOnTarget(ctx.Frame, FiresReply, ctx.Target, ctx.Distance is <= FiresReplyRange, ctx.Forecast))
            {
                return ResolverResult.NoDecision;
            }

            if (ctx.WindsReplyLeft > 0
                && (ctx.Hits >= 2 || ctx.Gauge.Chakra != 4)
                && MonkPolicy.ReadyOnTarget(ctx.Frame, WindsReply, ctx.Target, ctx.Distance is <= EnlightenmentLineLength, ctx.Forecast))
            {
                return ResolverResult.NoDecision;
            }
        }

        if (MonkPolicy.ReadyOnTarget(ctx.Frame, SixSidedStar, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
            return IntentBuild.Gcd(SixSidedStar.Key, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 3. 临期 100 级爆发回应战技（震脚期间、释放后 1s 内及未打必杀技前防覆盖保护；远离近战且在 10 码内优先绝空拳以保留 20 码乾坤斗气弹）
    private static ResolverResult GcdUrgentReply(in MonkGcdContext ctx)
    {
        var preferWindsAtRange = !ctx.MeleeReachable
            && ctx.WindsReplyLeft > 0
            && !ctx.ProtectPerfectBalance
            && !(ctx.FiresReplyLeft > 0
                && ctx.FiresReplyLeft <= 2 * ctx.GcdMs + ProcMarginMs
                && ctx.FiresReplyLeft < ctx.WindsReplyLeft)
            && MonkPolicy.ReadyOnTarget(ctx.Frame, WindsReply, ctx.Target, ctx.Distance is <= EnlightenmentLineLength, ctx.Forecast);
        if (preferWindsAtRange)
            return IntentBuild.Gcd(WindsReply.Key, ctx.Hostile);

        if (ctx.FiresReplyLeft > 0
            && !ctx.ProtectPerfectBalance
            && (ctx.FiresReplyLeft <= 2 * ctx.GcdMs + ProcMarginMs || ctx.DumpSoon || !ctx.MeleeReachable)
            && MonkPolicy.ReadyOnTarget(ctx.Frame, FiresReply, ctx.Target, ctx.Distance is <= FiresReplyRange, ctx.Forecast))
        {
            return IntentBuild.Gcd(FiresReply.Key, ctx.Hostile);
        }

        if (ctx.WindsReplyLeft > 0
            && !ctx.ProtectPerfectBalance
            && (ctx.WindsReplyLeft <= 2 * ctx.GcdMs + ProcMarginMs || ctx.DumpSoon || !ctx.MeleeReachable)
            && MonkPolicy.ReadyOnTarget(ctx.Frame, WindsReply, ctx.Target, ctx.Distance is <= EnlightenmentLineLength, ctx.Forecast))
        {
            return IntentBuild.Gcd(WindsReply.Key, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 4. 震脚中：按目标命轮构建三枚兽形查克拉
    private static ResolverResult GcdPerfectBalance(in MonkGcdContext ctx)
    {
        if (ctx.PbStacks > 0
            && PickPerfectBalanceGcd(in ctx) is { } pbSkill)
        {
            return MonkPolicy.WeaponSkill(pbSkill, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 5. 常规高威回应战技（绝空拳短对齐即将到来的红莲极意；乾坤斗气弹不覆盖已有的无相身形）
    private static ResolverResult GcdReply(in MonkGcdContext ctx)
    {
        if (ctx.FiresReplyLeft > 0
            && !ctx.ProtectPerfectBalance
            && !ctx.HasFormless
            && MonkPolicy.ReadyOnTarget(ctx.Frame, FiresReply, ctx.Target, ctx.Distance is <= FiresReplyRange, ctx.Forecast))
        {
            return IntentBuild.Gcd(FiresReply.Key, ctx.Hostile);
        }

        if (ctx.WindsReplyLeft > 0
            && !ctx.ProtectPerfectBalance
            && !ctx.HoldWindsForRof
            && MonkPolicy.ReadyOnTarget(ctx.Frame, WindsReply, ctx.Target, ctx.Distance is <= EnlightenmentLineLength, ctx.Forecast))
        {
            return IntentBuild.Gcd(WindsReply.Key, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 6. AoE 群体循环（>=3 目标，或近战单体够不到但自身 5 码范围内有敌人）
    private static ResolverResult GcdAoeCombo(in MonkGcdContext ctx)
    {
        var gauge = ctx.Gauge;
        if (ctx.UseAoeCombo
            && PickAoeFormGcd(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.HasFormless, ctx.UseAoeFinishers, ctx.AreaOnly, ctx.Hits, ctx.Forecast) is { } aoeSkill)
        {
            return IntentBuild.Gcd(aoeSkill.Key, ActionTarget.Self);
        }

        return ResolverResult.NoDecision;
    }

    // 7. 单体身形与功力循环
    private static ResolverResult GcdSingleCombo(in MonkGcdContext ctx)
    {
        var gauge = ctx.Gauge;
        return PickSingleFormGcd(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.HasFormless, ctx.Forecast) is { } singleSkill
            ? MonkPolicy.WeaponSkill(singleSkill, ctx.Hostile)
            : ResolverResult.NoDecision;
    }

    // 8. 远离目标且无远程战技时：避开微退与即将贴脸瞬间，仅在持续离圈时斗气或演武准备
    private static ResolverResult GcdDowntimeFallback(in MonkGcdContext ctx)
    {
        if (!ctx.AllowDowntimeFallback)
            return ResolverResult.NoDecision;

        var gauge = ctx.Gauge;
        return PickDowntimeGcd(ctx.Frame, ctx.Context, ctx.Level, in gauge);
    }

    private static bool TryPickBlitz(
        in MonkGcdContext ctx,
        out ActionCatalogEntry action,
        out ActionTarget actionTarget)
    {
        action = default;
        actionTarget = default;
        if (ctx.Level < MasterfulBlitzLevel)
            return false;

        var frame = ctx.Frame;
        var target = ctx.Target;
        var forecast = ctx.Forecast;
        // 自身圆形必杀技（苍气炮/绝空拳/爆裂脚/凤凰舞）均为 5 米范围技，必须按真实圆形命中判定，避免开启长臂猿后空放。
        var hasSelfBlitzTarget = ctx.Hits > 0;
        var blitzState = FrameQuery.Action(frame, MasterfulBlitz.Key);
        var resolvedOk = ActionReadyQuery.TryReadyResolved(blitzState, MasterfulBlitz, frame.AoeDisabled, out var resolvedBlitzId)
            || (forecast && ActionReadyQuery.TryReadyByResolved(blitzState, MasterfulBlitz,
                Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0), frame.AoeDisabled, out resolvedBlitzId));
        if (resolvedOk
            && Accepts(MasterfulBlitz, resolvedBlitzId)
            && resolvedBlitzId != MasterfulBlitzId)
        {
            var selfBlitz = resolvedBlitzId is ElixirFieldId or ElixirBurstId or FlintStrikeId or RisingPhoenixId;
            if (selfBlitz ? hasSelfBlitzTarget : MonkPolicy.CanReach(frame, MasterfulBlitz, target, ctx.WithinMeleeRange))
            {
                action = MasterfulBlitz;
                actionTarget = selfBlitz ? ActionTarget.Self : ActionTarget.ForObjectId(target!.Value.ObjectId);
                return true;
            }
        }

        var gauge = ctx.Gauge;
        if (MonkPolicy.CountBeastChakras(in gauge) < BeastChakraCount)
            return false;

        var lunarOpen = ctx.IsLunarNadiOpen;
        var solarOpen = ctx.IsSolarNadiOpen;
        if (lunarOpen && solarOpen)
        {
            var rush = ctx.Level >= PhantomRushLevel ? PhantomRush : TornadoKick;
            if (MonkPolicy.ReadyOnTarget(frame, rush, target, ctx.WithinMeleeRange, forecast))
            {
                action = rush;
                actionTarget = ActionTarget.ForObjectId(target!.Value.ObjectId);
                return true;
            }

            if (ctx.Level < PhantomRushLevel && MonkPolicy.ReadyOnTarget(frame, TornadoKick, target, ctx.WithinMeleeRange, forecast))
            {
                action = TornadoKick;
                actionTarget = ActionTarget.ForObjectId(target!.Value.ObjectId);
                return true;
            }
        }

        if (MonkPolicy.IsAllSameBeastChakra(in gauge))
        {
            var elixir = ctx.Level >= BeastChakraMasteryLevel ? ElixirBurst : ElixirField;
            if (hasSelfBlitzTarget && MonkPolicy.Ready(frame, elixir, forecast))
            {
                action = elixir;
                actionTarget = ActionTarget.Self;
                return true;
            }

            if (ctx.Level < BeastChakraMasteryLevel && hasSelfBlitzTarget && MonkPolicy.Ready(frame, ElixirField, forecast))
            {
                action = ElixirField;
                actionTarget = ActionTarget.Self;
                return true;
            }
        }

        if (MonkPolicy.IsAllDistinctBeastChakra(in gauge))
        {
            var phoenix = ctx.Level >= RisingPhoenixLevel ? RisingPhoenix : FlintStrike;
            if (hasSelfBlitzTarget && MonkPolicy.Ready(frame, phoenix, forecast))
            {
                action = phoenix;
                actionTarget = ActionTarget.Self;
                return true;
            }

            if (ctx.Level < RisingPhoenixLevel && hasSelfBlitzTarget && MonkPolicy.Ready(frame, FlintStrike, forecast))
            {
                action = FlintStrike;
                actionTarget = ActionTarget.Self;
                return true;
            }
        }

        if (!(lunarOpen && solarOpen)
            && !MonkPolicy.IsAllSameBeastChakra(in gauge)
            && !MonkPolicy.IsAllDistinctBeastChakra(in gauge)
            && MonkPolicy.ReadyOnTarget(frame, CelestialRevolution, target, ctx.WithinMeleeRange, forecast))
        {
            action = CelestialRevolution;
            actionTarget = ActionTarget.ForObjectId(target!.Value.ObjectId);
            return true;
        }

        return false;
    }

    private static ActionCatalogEntry? PickPerfectBalanceGcd(in MonkGcdContext ctx)
    {
        var gauge = ctx.Gauge;
        var spendOpoFuryIn3Target = ShouldSpendOpoFuryIn3Target(
            ctx.Frame,
            ctx.Level,
            in gauge,
            ctx.Target,
            ctx.WithinMeleeRange,
            ctx.UseAoeFinishers,
            ctx.Hits,
            ctx.Forecast);
        // 已有太阳或双命轮待开时直接同形；起手命轮组合由设置决定（自动沿用团辅/高难时间轴的双太阴策略）。
        var wantDistinct = ctx.WantDistinctBeastChakra;

        if (!wantDistinct)
        {
            var desired = DetermineSameChakraTarget(in ctx, in gauge);
            if (desired == MonkBeastChakra.OpoOpo)
            {
                if (ctx.UseAoeCombo && !spendOpoFuryIn3Target && MonkPolicy.Ready(ctx.Frame, ArmOfTheDestroyer, ctx.Forecast))
                    return ArmOfTheDestroyer;
                if (PickOpoOpoSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } opo)
                    return opo;
            }
            else if (desired == MonkBeastChakra.Raptor)
            {
                if (ctx.UseAoeFinishers && MonkPolicy.Ready(ctx.Frame, FourPointFury, ctx.Forecast))
                    return FourPointFury;
                if (PickRaptorSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } rap)
                    return rap;
            }
            else if (desired == MonkBeastChakra.Coeurl)
            {
                if (ctx.UseAoeFinishers && MonkPolicy.Ready(ctx.Frame, Rockbreaker, ctx.Forecast))
                    return Rockbreaker;
                if (PickCoeurlSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } coe)
                    return coe;
            }
        }

        // 需要太阳命轮（或同形已走歪为不同形）：按红莲极意状态对缺失身形排序——
        // 红莲前（预开震脚）先打无功力低威铺垫技，把高威功力技留进红莲；红莲内优先前置高威功力技。
        var hasOpo = MonkPolicy.HasBeastChakra(in gauge, MonkBeastChakra.OpoOpo);
        var hasRaptor = MonkPolicy.HasBeastChakra(in gauge, MonkBeastChakra.Raptor);
        var hasCoeurl = MonkPolicy.HasBeastChakra(in gauge, MonkBeastChakra.Coeurl);

        // 太阳震脚下若猛豹对应身位当前被机制封锁且仍有无身位魔猿/盗龙待补，先补无身位身形，为机制留出 1–2 个 GCD 走位免真北。
        var expectedCoeurlSide = ctx.Level >= DemolishLevel && gauge.CoeurlFury == 0
            ? JobActionPositional.Rear
            : JobActionPositional.Flank;
        var deferCoeurlForSafety = !ctx.UseAoeCombo
            && !hasCoeurl
            && (!hasOpo || !hasRaptor)
            && ctx.Target is { } pbTarget
            && ctx.Frame.WorldHints.MeleePositional is { IsAvailable: true } pbFeedback
            && (pbFeedback.TargetObjectId == 0 || pbFeedback.TargetObjectId == pbTarget.ObjectId)
            && !pbFeedback.IsWallOrGeometricallyOmni
            && ((pbFeedback.SafeSectorsNowMask != PositionalSectorMask.None && !pbFeedback.IsSideSafeNow(expectedCoeurlSide))
                || (pbFeedback.SafeSectorsNowMask == PositionalSectorMask.None
                    && pbFeedback.SafeSectorsAtHorizonMask != PositionalSectorMask.None
                    && !pbFeedback.IsSideSafeAtHorizon(expectedCoeurlSide)));

        if (!ctx.UseAoeCombo)
        {
            var rofActive = MonkPolicy.HasStatus(ctx.Frame, RiddleOfFireStatus);
            if (!rofActive)
            {
                if (!hasOpo && gauge.OpoOpoFury == 0
                    && PickOpoOpoSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } preOpoGen)
                {
                    return preOpoGen;
                }

                if (!hasRaptor && gauge.RaptorFury == 0
                    && PickRaptorSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } preRapGen)
                {
                    return preRapGen;
                }

                if (!hasCoeurl && !deferCoeurlForSafety && gauge.CoeurlFury == 0
                    && PickCoeurlSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } preCoeGen)
                {
                    return preCoeGen;
                }

                // 缺失身形均持有功力时，由低到高消耗（猛豹 520 → 盗龙 540 → 魔猿 640.55），将最高威魔猿留进红莲。
                if (!hasCoeurl && !deferCoeurlForSafety
                    && PickCoeurlSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } preCoeSpend)
                {
                    return preCoeSpend;
                }

                if (!hasRaptor
                    && PickRaptorSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } preRapSpend)
                {
                    return preRapSpend;
                }

                if (!hasOpo
                    && PickOpoOpoSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } preOpoSpend)
                {
                    return preOpoSpend;
                }
            }
            else
            {
                if (!hasOpo && gauge.OpoOpoFury > 0
                    && PickOpoOpoSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } burstOpo)
                {
                    return burstOpo;
                }

                if (!hasRaptor && gauge.RaptorFury > 0
                    && PickRaptorSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } burstRap)
                {
                    return burstRap;
                }

                if (!hasCoeurl && !deferCoeurlForSafety && gauge.CoeurlFury > 0
                    && PickCoeurlSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } burstCoe)
                {
                    return burstCoe;
                }

                if (!hasRaptor
                    && PickRaptorSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } burstRapGen)
                {
                    return burstRapGen;
                }

                if (!hasCoeurl && !deferCoeurlForSafety
                    && PickCoeurlSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } burstCoeGen)
                {
                    return burstCoeGen;
                }

                if (!hasOpo
                    && PickOpoOpoSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } burstOpoGen)
                {
                    return burstOpoGen;
                }
            }
        }

        if (!hasOpo)
        {
            if (ctx.UseAoeCombo && !spendOpoFuryIn3Target && MonkPolicy.Ready(ctx.Frame, ArmOfTheDestroyer, ctx.Forecast))
                return ArmOfTheDestroyer;
            if (PickOpoOpoSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } opo)
                return opo;
        }

        if (!hasRaptor)
        {
            if (ctx.UseAoeFinishers && MonkPolicy.Ready(ctx.Frame, FourPointFury, ctx.Forecast))
                return FourPointFury;
            if (PickRaptorSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } rap)
                return rap;
        }

        if (!hasCoeurl)
        {
            if (ctx.UseAoeFinishers && MonkPolicy.Ready(ctx.Frame, Rockbreaker, ctx.Forecast))
                return Rockbreaker;
            if (PickCoeurlSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast) is { } coe)
                return coe;
        }

        return ctx.UseAoeCombo && !spendOpoFuryIn3Target && MonkPolicy.Ready(ctx.Frame, ArmOfTheDestroyer, ctx.Forecast)
            ? ArmOfTheDestroyer
            : PickOpoOpoSingle(ctx.Frame, ctx.Level, in gauge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast);
    }

    private static MonkBeastChakra DetermineSameChakraTarget(in MonkGcdContext ctx, in MonkGauge gauge)
    {
        if (gauge.BeastChakra1 == MonkBeastChakra.None)
            return MonkBeastChakra.OpoOpo;

        if (gauge.BeastChakra2 == MonkBeastChakra.None || gauge.BeastChakra1 == gauge.BeastChakra2)
            return gauge.BeastChakra1;

        // 已有两枚不同兽形时若尚无太阳命轮，则改凑三异形凤凰舞（比翻天脚多 300 威力）。
        if (!ctx.IsSolarNadiOpen)
            return ThirdDistinctChakra(gauge.BeastChakra1, gauge.BeastChakra2);

        return MonkBeastChakra.OpoOpo;
    }

    private static MonkBeastChakra ThirdDistinctChakra(MonkBeastChakra a, MonkBeastChakra b)
    {
        if (a != MonkBeastChakra.OpoOpo && b != MonkBeastChakra.OpoOpo)
            return MonkBeastChakra.OpoOpo;
        if (a != MonkBeastChakra.Raptor && b != MonkBeastChakra.Raptor)
            return MonkBeastChakra.Raptor;
        return MonkBeastChakra.Coeurl;
    }

    private static bool ShouldSpendOpoFuryIn3Target(
        ICombatFrame frame,
        byte level,
        in MonkGauge gauge,
        EntitySnapshot? target,
        bool withinMeleeRange,
        bool useAoeFinishers,
        int hits,
        bool forecast) =>
        hits == 3
        && !useAoeFinishers
        && level >= BeastChakraMasteryLevel
        && gauge.OpoOpoFury > 0
        && MonkPolicy.ReadyOnTarget(frame, Bootshine, target, withinMeleeRange, forecast);

    private static ActionCatalogEntry? PickAoeFormGcd(
        ICombatFrame frame,
        byte level,
        in MonkGauge gauge,
        EntitySnapshot? target,
        bool withinMeleeRange,
        bool hasFormless,
        bool useAoeFinishers,
        bool areaOnly,
        int hits,
        bool forecast)
    {
        if (!hasFormless && !areaOnly)
        {
            // 同步到 30–44 级时用单体盗龙推进到地烈劲，避免一直重复破坏神冲。
            if (MonkPolicy.HasStatus(frame, RaptorFormStatus) && (!useAoeFinishers || level is >= RockbreakerLevel and < FourPointFuryLevel))
                return null;
            if (MonkPolicy.HasStatus(frame, CoeurlFormStatus) && !useAoeFinishers)
                return null;
        }

        if (!hasFormless && MonkPolicy.HasStatus(frame, CoeurlFormStatus) && level >= RockbreakerLevel && MonkPolicy.Ready(frame, Rockbreaker, forecast))
            return Rockbreaker;
        if (!hasFormless && MonkPolicy.HasStatus(frame, RaptorFormStatus) && level >= FourPointFuryLevel && MonkPolicy.Ready(frame, FourPointFury, forecast))
            return FourPointFury;
        if ((hasFormless || MonkPolicy.HasStatus(frame, OpoOpoFormStatus))
            && ShouldSpendOpoFuryIn3Target(frame, level, in gauge, target, withinMeleeRange, useAoeFinishers, hits, forecast))
        {
            return null;
        }
        return MonkPolicy.Ready(frame, ArmOfTheDestroyer, forecast) ? ArmOfTheDestroyer : null;
    }

    private static ActionCatalogEntry? PickSingleFormGcd(
        ICombatFrame frame,
        byte level,
        in MonkGauge gauge,
        EntitySnapshot? target,
        bool withinMeleeRange,
        bool hasFormless,
        bool forecast)
    {
        if (!hasFormless)
        {
            if (MonkPolicy.HasStatus(frame, CoeurlFormStatus)
                && PickCoeurlSingle(frame, level, in gauge, target, withinMeleeRange, forecast) is { } coeurl)
            {
                return coeurl;
            }

            if (MonkPolicy.HasStatus(frame, RaptorFormStatus)
                && PickRaptorSingle(frame, level, in gauge, target, withinMeleeRange, forecast) is { } raptor)
            {
                return raptor;
            }
        }

        return PickOpoOpoSingle(frame, level, in gauge, target, withinMeleeRange, forecast);
    }

    private static ActionCatalogEntry? PickOpoOpoSingle(
        ICombatFrame frame,
        byte level,
        in MonkGauge gauge,
        EntitySnapshot? target,
        bool withinMeleeRange,
        bool forecast)
    {
        if (level >= DragonKickLevel && gauge.OpoOpoFury == 0 && MonkPolicy.ReadyOnTarget(frame, DragonKick, target, withinMeleeRange, forecast))
            return DragonKick;
        return MonkPolicy.ReadyOnTarget(frame, Bootshine, target, withinMeleeRange, forecast) ? Bootshine : null;
    }

    private static ActionCatalogEntry? PickRaptorSingle(
        ICombatFrame frame,
        byte level,
        in MonkGauge gauge,
        EntitySnapshot? target,
        bool withinMeleeRange,
        bool forecast)
    {
        if (level >= TwinSnakesLevel && gauge.RaptorFury == 0 && MonkPolicy.ReadyOnTarget(frame, TwinSnakes, target, withinMeleeRange, forecast))
            return TwinSnakes;
        return MonkPolicy.ReadyOnTarget(frame, TrueStrike, target, withinMeleeRange, forecast) ? TrueStrike : null;
    }

    private static ActionCatalogEntry? PickCoeurlSingle(
        ICombatFrame frame,
        byte level,
        in MonkGauge gauge,
        EntitySnapshot? target,
        bool withinMeleeRange,
        bool forecast)
    {
        if (level >= DemolishLevel && gauge.CoeurlFury == 0 && MonkPolicy.ReadyOnTarget(frame, Demolish, target, withinMeleeRange, forecast))
            return Demolish;

        // 持有 1 层猛豹功力时，若机制反馈明确指示侧面被锁且允许重排至安全背面，改打破碎拳避免损失 60 威力或耗费真北。
        if (level >= DemolishLevel
            && gauge.CoeurlFury == 1
            && target is { } enemy
            && frame.WorldHints.MeleePositional is { IsAvailable: true, CanReorderSafely: true, RecommendedSide: JobActionPositional.Rear } feedback
            && (feedback.TargetObjectId == 0 || feedback.TargetObjectId == enemy.ObjectId)
            && MonkPolicy.ReadyOnTarget(frame, Demolish, target, withinMeleeRange, forecast))
        {
            return Demolish;
        }

        return MonkPolicy.ReadyOnTarget(frame, SnapPunch, target, withinMeleeRange, forecast) ? SnapPunch : null;
    }
}
