using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>黑魔法师 oGCD 纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class BlackMageOgcdRules
{
    private const long TargetLostTransposeDebounceMs = 1_500;
    internal const string TransposeStarSpiritRuleId = "blm.ogcd.transpose-star-spirit";

    /// <summary>自顶向下求值的静态 oGCD 优先级规则表。</summary>
    public static readonly PriorityRule<BlackMageContext>[] Rules =
    [
        new("blm.ogcd.transpose-target-lost", TransposeTargetLost),
        new("blm.ogcd.between-the-lines", BetweenTheLinesRule),
        new("blm.ogcd.retrace", RetraceRule),
        new("blm.ogcd.aetherial-manipulation", AetherialManipulationRule),
        new("blm.ogcd.manafont", ManafontRule),
        new("blm.ogcd.transpose-endgame", TransposeEndgame),
        new("blm.ogcd.transpose-aoe", TransposeAoe),
        new("blm.ogcd.transpose-before-manafont", TransposeBeforeManafont),
        new("blm.ogcd.transpose-ice-entry", TransposeIceEntry),
        new("blm.ogcd.precast-instant-before-despair", PrecastInstantBeforeDespair),
        new("blm.ogcd.star-spirit-triplecast-setup", StarSpiritTriplecastSetup),
        new(TransposeStarSpiritRuleId, TransposeStarSpirit),
        new("blm.ogcd.star-spirit-instant", StarSpiritInstant),
        new("blm.ogcd.transpose-instant-fire-iii", TransposeInstantFireIII),
        new("blm.ogcd.swiftcast-ice-blizzard-iii", SwiftcastIceBlizzardIII),
        new("blm.ogcd.transpose-firestarter", TransposeFirestarter),
        new("blm.ogcd.ley-lines", LeyLinesRule),
        new("blm.ogcd.amplifier", AmplifierRule),
        new("blm.ogcd.triplecast", TriplecastRule),
        new("blm.ogcd.potion", BurstPotion),
        new("blm.ogcd.swiftcast", SwiftcastRule),
        new("blm.ogcd.transpose-low-level", TransposeLowLevel),
    ];

    /// <summary>按优先级链评估黑魔法师 oGCD 动作，并输出命中的稳定规则标识。</summary>
    public static ResolverResult Evaluate(in BlackMageContext ctx, out string? matchedRuleId, bool idleOnly = false)
    {
        if (ctx.PrecombatOgcdBlocked)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        if (!idleOnly)
            return PriorityChain.Evaluate(Rules, in ctx, out matchedRuleId);

        for (var i = 0; i < Rules.Length; i++)
        {
            var result = Rules[i].Evaluate(in ctx);
            if (result.Outcome == ResolverOutcome.NoDecision)
                continue;
            if (result.Outcome == ResolverOutcome.Execute && result.Intent.OgcdWeavePolicy == OgcdWeavePolicy.Standard)
                continue;
            matchedRuleId = Rules[i].Id;
            return result;
        }

        matchedRuleId = null;
        return ResolverResult.NoDecision;
    }

    // 0. 战斗中失目标防抖：失目标超过阈值时用星灵移位从星极火切回灵极冰。
    private static ResolverResult TransposeTargetLost(in BlackMageContext ctx)
    {
        if (ctx.HasTarget)
            return ResolverResult.NoDecision;

        var targetLostMs = ctx.TrackerSnapshot.TargetLostDurationMs;
        if (ctx.InCombat
            && targetLostMs >= TargetLostTransposeDebounceMs
            && ctx.Gauge.InAstralFire
            && ctx.Level >= UmbralSoulLevel
            && ctx.Gauge.AstralSoulStacks < AstralSoulCap
            && ctx.Ready(Transpose))
        {
            return SelfOgcd(Transpose, allowIdle: true);
        }

        return ResolverResult.NoDecision;
    }

    // 魔纹步与魔纹搬迁的安全停留时长阈值（毫秒；与宿主 10s 前瞻窗口配合）。
    private const int MinBtlSafeDwellMs = 4_000;
    private const int MinRetraceSafeDwellMs = 6_000;
    private const int RetraceDwellAdvantageMs = 3_000;
    private const long RetraceFastConfirmMs = 500L;

    // 0.1. 魔纹步回跳：离纹但纹心与路径安全、非手动离纹冷却、非机制/追踪期且未来停留收益高于搬迁/等待时才回黑魔纹。
    private static ResolverResult BetweenTheLinesRule(in BlackMageContext ctx)
    {
        if (!CanUseBetweenTheLinesNow(in ctx, out var urgent))
            return ResolverResult.NoDecision;

        if (!urgent && !ctx.Frame.ExecutionWindow.CanSubmitOgcd)
            return ResolverResult.NoDecision;

        return SelfOgcd(BetweenTheLines, allowIdle: urgent);
    }

    private static bool CanUseBetweenTheLinesNow(in BlackMageContext ctx, out bool urgent)
    {
        urgent = false;
        if (ctx.Level < BetweenTheLinesLevel
            || !ctx.LeyLinesActive
            || ctx.CircleOfPowerActive
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, BetweenTheLines.Key, 1_500)
            || !ctx.Ready(BetweenTheLines))
        {
            return false;
        }

        var lease = ctx.TrackerSnapshot.TurretLease;
        if (!ctx.AutoMobilityEnabled && !lease.BtlRequested)
            return false;
        if (ctx.Frame.WorldHints.ImminentSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic or WorldSpecialMode.Freezing)
            return false;
        if (!lease.BtlRequested && (ctx.Moving || ctx.Frame.WorldHints.ForbiddenDirectionsActive))
            return false;

        var retraceReady = ctx.AutoRetraceEnabled && ctx.Level >= RetraceLevel && ctx.Ready(Retrace);
        if (lease.RetraceRequested
            || (lease.RetraceMode == BlmRetraceMode.PreferMove && retraceReady && !lease.BtlRequested))
        {
            return false;
        }

        var mob = ctx.Frame.WorldHints.CasterMobility;
        if (!mob.IsAvailable || !mob.IsStationAnchorCenterSafe || !mob.IsStationReturnPathSafe)
            return false;

        var selfUnsafe = FrameQuery.IsPositionUnsafe(ctx.Frame);
        var emergencySafeReturn = mob.Regime == CasterMovementRegime.EmergencyBreak && selfUnsafe;

        if (!lease.BtlRequested)
        {
            // 手动走出黑魔纹后在冷却期内抑制自动回跳，防止把玩家强行拉回纹内（紧急求生或显式租约除外）。
            if (!emergencySafeReturn && ctx.TrackerSnapshot.IsManualLeyLinesExitSuppressed(ctx.Frame))
                return false;

            // 非紧急求生时严格要求处于安全停稳的 TurretHold，禁止在任何避险/微调/滑步/追踪机制期间误回跳。
            if (!emergencySafeReturn)
            {
                if (ctx.Frame.HoldCasts
                    || selfUnsafe
                    || mob.Regime != CasterMovementRegime.TurretHold)
                {
                    return false;
                }

                if (mob.TimeUntilMandatoryMoveMs is > 0 and < MinBtlSafeDwellMs
                    || mob.UpcomingMoveDeadlineMs is > 0 and < MinBtlSafeDwellMs
                    || ctx.Frame.WorldHints.MaxCastTimeMs is >= 0 and < MinBtlSafeDwellMs)
                {
                    return false;
                }

                var plan = ctx.Frame.WorldHints.MovementPlan;
                if (plan.IsAvailable && plan.SegmentCount > 0)
                {
                    var seg0 = plan.Segments[0];
                    if ((seg0.Flags & MovementSegmentFlags.OverlapsUntargetable) == 0
                        && (seg0.Flags & (MovementSegmentFlags.ContinuousRequired | MovementSegmentFlags.RequiresSprint)) != 0
                        && seg0.StartEarliestMs <= MinBtlSafeDwellMs)
                    {
                        return false;
                    }
                }
            }

            // 宿主提供了停留时长预测时：旧纹即将被机制覆盖或当前安全区明显更稳则放弃回跳（让位给 Retrace 或等待）。
            if (mob.ExpectedSafeDwellAtTargetMs != 0)
            {
                var requiredBtlDwell = Math.Min(MinBtlSafeDwellMs, (int)Math.Max(1_000L, ctx.LeyLinesRemainingMs));
                if (mob.ExpectedSafeDwellAtTargetMs < requiredBtlDwell)
                    return false;

                var retraceMinRemMs = (long)Math.Round(BlackMageTuning.Active.RetraceMinRemainingMs);
                if (retraceReady
                    && lease.RetraceMode == BlmRetraceMode.Auto
                    && ctx.LeyLinesRemainingMs >= retraceMinRemMs
                    && mob.ExpectedSafeDwellAtCurrentMs >= MinRetraceSafeDwellMs
                    && mob.ExpectedSafeDwellAtCurrentMs >= mob.ExpectedSafeDwellAtTargetMs + RetraceDwellAdvantageMs)
                {
                    return false;
                }
            }

            var minRemMs = (long)Math.Round(BlackMageTuning.Active.BetweenTheLinesMinRemainingMs);
            if (ctx.LeyLinesRemainingMs < minRemMs)
                return false;
        }

        urgent = lease.BtlRequested
            || emergencySafeReturn
            || ctx.LeyLinesRemainingMs <= 6_000L;
        return true;
    }

    // 0.2. 以太步：规划瞬发/紧急逃生且推荐安全队友净收益达标时飞跃队友（凝视/禁用/不安全/主动手动移动绝不触发）。
    private static ResolverResult AetherialManipulationRule(in BlackMageContext ctx)
    {
        if (!ctx.AutoMobilityEnabled
            || ctx.Level < AetherialManipulationLevel
            || ctx.Frame.WorldHints.ForbiddenDirectionsActive
            || ctx.Frame.WorldHints.ImminentSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic or WorldSpecialMode.Freezing
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, AetherialManipulation.Key, 1_500)
            || !ctx.Ready(AetherialManipulation))
        {
            return ResolverResult.NoDecision;
        }

        var lease = ctx.TrackerSnapshot.TurretLease;
        if (lease.AmMode == BlmAmMode.Disabled)
            return ResolverResult.NoDecision;

        // A confirmed stack walk sets IsMoving before the teleport window opens.
        var plan = ctx.Frame.WorldHints.MovementPlan;
        var autoStack = plan.IsAvailable && (plan.IntentFlags & MovementIntentFlags.IsAutoStackApproach) != 0;
        if (ctx.Moving && !autoStack && lease.AmMode != BlmAmMode.Aggressive)
            return ResolverResult.NoDecision;

        var mob = ctx.Frame.WorldHints.CasterMobility;
        if (!mob.IsAvailable
            || !mob.IsTeleportLandingSafe
            || mob.RecommendedTeleportAllyObjectId == 0
            || mob.Regime is not (CasterMovementRegime.PlannedInstant or CasterMovementRegime.EmergencyBreak))
        {
            return ResolverResult.NoDecision;
        }

        var defaultMinGain = lease.AmMode == BlmAmMode.Aggressive
            ? 4.0f
            : (float)BlackMageTuning.Active.AetherialManipMinGainYalms;
        var explicitAmOverride = lease.AmMode == BlmAmMode.Aggressive || float.IsFinite(lease.AmMinDistanceYalms);
        var effectiveMinGain = float.IsFinite(lease.AmMinDistanceYalms)
            ? lease.AmMinDistanceYalms
            : (mob.Regime == CasterMovementRegime.PlannedInstant && lease.AmMode != BlmAmMode.Aggressive
                ? MathF.Max(defaultMinGain, 8.0f)
                : defaultMinGain);
        if (mob.TeleportGainYalms < effectiveMinGain)
            return ResolverResult.NoDecision;

        if (mob.Regime == CasterMovementRegime.PlannedInstant && !explicitAmOverride)
        {
            if (mob.RequiredMoveDistanceYalms > 0f && mob.RequiredMoveDistanceYalms < 9.0f)
                return ResolverResult.NoDecision;

            var seg0Urgent = plan.IsAvailable
                && plan.SegmentCount > 0
                && (plan.Segments[0].Flags & (MovementSegmentFlags.RequiresSprint | MovementSegmentFlags.ContinuousRequired)) != 0;
            if (!seg0Urgent && mob.RequiredMoveDurationMs > 0 && HasReadyInstantForMovement(in ctx))
            {
                // 单 GCD 步程可直接靠手头无损瞬发走完，不浪费以太步。
                if (mob.RequiredMoveDurationMs <= ctx.GcdMs)
                    return ResolverResult.NoDecision;

                // 多 GCD 步程但 MovementPlan 第一段仍有充足时间裕度（>= 1.2s）且手头有瞬发：优先常规走位。
                if (plan.IsAvailable && plan.SegmentCount > 0)
                {
                    var seg0 = plan.Segments[0];
                    if (seg0.DeadlineMs > 0 && mob.RequiredMoveDurationMs <= seg0.DeadlineMs - 1_200)
                        return ResolverResult.NoDecision;
                }
            }
        }

        return ResolverResult.Execute(
            IntentBuild.Ogcd(
                AetherialManipulation.Key,
                target: ActionTarget.ForObjectId(mob.RecommendedTeleportAllyObjectId)).Intent
            with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
    }

    private static bool IsStationaryInSafeSpot(in BlackMageContext ctx, in CasterMobilityHints mob) =>
        !ctx.Moving
        && !FrameQuery.IsPositionUnsafe(ctx.Frame)
        && !ctx.Frame.HoldCasts
        && (mob.Regime == CasterMovementRegime.TurretHold
            || (mob.Regime is CasterMovementRegime.SlidecastRatchet or CasterMovementRegime.PlannedInstant
                && mob.RequiredMoveDistanceYalms is > 0f and <= 0.35f));

    // 0.15. 魔纹搬迁（Retrace）：确认旧纹不可用/短命且当前已落稳在未来安全停留充足的区域时，把魔纹搬到脚下。
    private static ResolverResult RetraceRule(in BlackMageContext ctx)
    {
        if (!CanRetraceNow(in ctx, out var urgent))
            return ResolverResult.NoDecision;

        if (!urgent && !ctx.Frame.ExecutionWindow.CanSubmitOgcd)
            return ResolverResult.NoDecision;

        return SelfOgcd(Retrace, allowIdle: urgent);
    }

    private static bool CanRetraceNow(in BlackMageContext ctx, out bool urgent)
    {
        urgent = false;
        if (ctx.Level < RetraceLevel
            || !ctx.LeyLinesActive
            || ctx.CircleOfPowerActive
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Retrace.Key, 1_500)
            || !ctx.Ready(Retrace))
        {
            return false;
        }

        var lease = ctx.TrackerSnapshot.TurretLease;
        if (!ctx.AutoRetraceEnabled && !lease.RetraceRequested)
            return false;
        if (lease.RetraceMode is BlmRetraceMode.Hold or BlmRetraceMode.Disabled)
            return false;

        var mob = ctx.Frame.WorldHints.CasterMobility;
        if (!mob.IsAvailable)
            return false;

        // 非时间轴强制搬迁时，禁止在移动中、不安全站位或未站稳（SlidecastRatchet 等）期间浪费 40s 冷却搬纹。
        if (!lease.RetraceRequested && !IsStationaryInSafeSpot(in ctx, in mob))
        {
            return false;
        }

        var oldLlUnusable = !mob.CanStayInStationAnchor && (!mob.IsStationAnchorCenterSafe || !mob.IsStationReturnPathSafe);
        var oldLlShortDwell = mob.ExpectedSafeDwellAtTargetMs != 0 && mob.ExpectedSafeDwellAtTargetMs < MinBtlSafeDwellMs;
        var currentSignificantlySafer = mob.ExpectedSafeDwellAtCurrentMs >= MinRetraceSafeDwellMs
            && mob.ExpectedSafeDwellAtTargetMs != 0
            && mob.ExpectedSafeDwellAtCurrentMs >= mob.ExpectedSafeDwellAtTargetMs + RetraceDwellAdvantageMs;
        if (!lease.RetraceRequested
            && lease.RetraceMode != BlmRetraceMode.PreferMove
            && !oldLlUnusable
            && !oldLlShortDwell
            && !currentSignificantlySafer)
        {
            return false;
        }

        // 校验当前位置未来一段时间确实安全可驻留，避免刚挪完就又要躲下一个机制。
        if (!lease.RetraceRequested)
        {
            if (mob.ExpectedSafeDwellAtCurrentMs != 0)
            {
                var requiredCurrentDwell = Math.Min(MinRetraceSafeDwellMs, (int)Math.Max(3_000L, ctx.LeyLinesRemainingMs));
                if (mob.ExpectedSafeDwellAtCurrentMs < requiredCurrentDwell)
                    return false;
            }
            if (mob.UpcomingMoveDeadlineMs is > 0 and < MinRetraceSafeDwellMs)
                return false;
            if (lease.RetraceMode != BlmRetraceMode.PreferMove
                && mob.HasStochasticPrior
                && mob.StochasticStationDwellProb > 0f
                && mob.StochasticStationDwellProb < 0.35f
                && ctx.LeyLinesRemainingMs > 8_000L)
            {
                return false;
            }
        }

        ref readonly var tune = ref BlackMageTuning.Active;
        var effectiveMinRem = lease.RetraceMinRemainingMs >= 0
            ? lease.RetraceMinRemainingMs
            : (long)Math.Round(tune.RetraceMinRemainingMs);
        if (ctx.LeyLinesRemainingMs < effectiveMinRem)
            return false;

        var confirmMs = oldLlUnusable && mob.ExpectedSafeDwellAtCurrentMs >= MinRetraceSafeDwellMs
            ? Math.Min(RetraceFastConfirmMs, (long)Math.Round(tune.RetraceDisplacedConfirmMs))
            : (long)Math.Round(tune.RetraceDisplacedConfirmMs);
        var displacedMs = Math.Max((long)mob.StationDisplacedDurationMs, lease.LeyLinesDisplacedDurationMs);
        if (!lease.RetraceRequested
            && lease.RetraceMode != BlmRetraceMode.PreferMove
            && displacedMs < confirmMs)
        {
            return false;
        }

        // 避免 effectiveMinRem (6s) 与 <= 6s 仅交于单点死窗：临近下限（effectiveMinRem + 2.5s）或持续离纹超过 4.5s 无织入窗时允许空插回收剩余魔纹加速。
        var urgentRemainingCeilingMs = Math.Max(8_500L, effectiveMinRem + 2_500L);
        var sustainedDisplacementMs = Math.Max(4_500L, confirmMs + 2_500L);
        urgent = lease.RetraceRequested
            || ctx.LeyLinesRemainingMs <= urgentRemainingCeilingMs
            || displacedMs >= sustainedDisplacementMs;
        return true;
    }

    private static bool IsRetraceOrBtlPendingWeave(in BlackMageContext ctx)
    {
        if (!ctx.LeyLinesActive || ctx.CircleOfPowerActive)
            return false;

        return CanRetraceNow(in ctx, out _) || CanUseBetweenTheLinesNow(in ctx, out _);
    }

    // 1. 魔泉：星极火耗尽魔力且不覆盖 6 层星极魂时立即补满 10000 MP + 3 灵极心 + 悖论 + 云砧；无插槽时优先打无损瞬发开窗防卡 GCD。
    private static ResolverResult ManafontRule(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget || !ctx.InCombat || !ctx.CanUseManafontNow)
            return ResolverResult.NoDecision;

        var allowIdle = !ctx.HasZeroClipManafontFiller;
        return SelfOgcd(Manafont, allowIdle: allowIdle);
    }

    // 1.2. 终战/停手最后 5–6 GCD 微搜索要求星灵移位抢出瞬发悖论或火苗爆炎。
    private static ResolverResult TransposeEndgame(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget
            || !ctx.InCombat
            || ctx.PrecombatEngaging
            || ctx.AoeOrCleave
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
            || !ctx.Ready(Transpose))
        {
            return ResolverResult.NoDecision;
        }

        var mini = ctx.MiniState;
        return BlackMageMicroRollout.ShouldWeaveEndgameTranspose(in mini)
            ? SelfOgcd(Transpose, allowIdle: true)
            : ResolverResult.NoDecision;
    }

    // 1.5. 群体/2 目标星灵移位：100 级 3+ 目标火末直接切灵极冰打玄冰；冰相就绪时切入星极火直打核爆 + 耀星（2T 无插槽时让位给瞬发填充避免 600ms IdleOgcd 卡 GCD）。
    private static ResolverResult TransposeAoe(in BlackMageContext ctx)
    {
        if (PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs))
            return ResolverResult.NoDecision;

        if (ctx.ShouldAoETransposeToIce)
            return SelfOgcd(Transpose, allowIdle: true);

        if (!ctx.ShouldAoETranspose)
            return ResolverResult.NoDecision;

        var allowIdle = !(ctx.Cleave2 && !ctx.Aoe && !ctx.Frame.ExecutionWindow.CanSubmitOgcd && ctx.HasZeroClipCleaveTransposeFiller);
        return SelfOgcd(Transpose, allowIdle: allowIdle);
    }

    internal static ResolverResult EvaluateGcdTailTranspose(in BlackMageContext ctx, out string? matchedRuleId)
    {
        if ((ctx.AoeOrCleave || ctx.ShouldAoETransposeToIce)
            && !ctx.PrecombatEngaging
            && (ctx.ShouldAoETranspose || ctx.ShouldAoETransposeToIce)
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs))
        {
            matchedRuleId = "blm.ogcd.transpose-aoe";
            return ResolverResult.Execute(
                IntentBuild.Ogcd(Transpose.Key, target: ActionTarget.Self).Intent
                with { OgcdWeavePolicy = OgcdWeavePolicy.AllowGcdTail });
        }

        matchedRuleId = null;
        return ResolverResult.NoDecision;
    }

    // 1.6. 魔泉将好（约 1.5–4.5 GCD）时跳过冰三+冰四：星灵移位切灵极冰 I 吃冰悖论与瞬发填充，再切回星极火 I 衔接魔泉。
    internal static ResolverResult TransposeBeforeManafont(in BlackMageContext ctx)
    {
        if (PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
            || !ctx.Ready(Transpose))
            return ResolverResult.NoDecision;

        // 从星极火 III 切入灵极冰 I（必须在零卡顿织入窗内）。
        if (ctx.ShouldEnterBeforeManafontMiniIce && ctx.Frame.ExecutionWindow.CanSubmitOgcd)
            return SelfOgcd(Transpose, allowIdle: false);

        // 在灵极冰 I 迷你冰阶段打完冰悖论且魔泉已就绪或 1 GCD 内就绪时，切回星极火 I 衔接魔泉。
        if (ctx.InBeforeManafontMiniIce && !ctx.Gauge.IsParadoxActive)
        {
            var mfCd = ctx.ManafontCooldownMs;
            var canBridgeInAf = (ctx.Firestarter || ctx.Gauge.PolyglotStacks > 0) && mfCd <= ctx.GcdMs + 1_200L;
            if (mfCd <= 1_200L || canBridgeInAf)
            {
                var hasUiFiller = ctx.Gauge.PolyglotStacks > 0
                    || (ctx.Thunderhead && !ctx.DotBlacklisted && !ctx.SkipDotForDyingTrash && ctx.DotRemainingMs <= 10_000);
                var allowIdle = mfCd <= 1_200L && !hasUiFiller;
                return SelfOgcd(Transpose, allowIdle: allowIdle);
            }
        }

        return ResolverResult.NoDecision;
    }

    // 1.7. 7.58 标准单体进冰：火末绝望后先插即刻/三连再插星灵移位切灵极冰 I 打瞬发 UI1 冰三（+87p，绝不无瞬发裸读 3.5s 冰三）。
    private static ResolverResult TransposeIceEntry(in BlackMageContext ctx)
    {
        if (ctx.Level < FlareStarLevel
            || !ctx.CanEnterIceViaTranspose
            || !ctx.Frame.ExecutionWindow.CanSubmitOgcd)
            return ResolverResult.NoDecision;

        if (ctx.InstantReady)
            return SelfOgcd(Transpose, allowIdle: false);

        if (ctx.Frame.ExecutionWindow.RemainingWeaveCapacity < 2)
            return ResolverResult.NoDecision;

        // 避免在多连发通晓爆发期提前浪费即刻（10s 持续）。
        if (ctx.InHighBuff && ctx.Gauge.PolyglotStacks >= 2)
            return ResolverResult.NoDecision;

        if (CanSpendSwiftForIceEntry(in ctx) && IsSwiftcastReady(in ctx))
            return SelfOgcd(Swiftcast, allowIdle: false);

        if (!ctx.TrackerSnapshot.TurretLease.ReserveConservative
            && CanSpendGreedyTriple(in ctx) && IsTriplecastReady(in ctx))
            return SelfOgcd(Triplecast, allowIdle: false);

        return ResolverResult.NoDecision;
    }

    // 1.6. 单体火相尾：下一发确为冰封 III 且有现成或可织入的瞬发时，先用星灵移位进冰（避开星极火 III 的 30% 冰伤惩罚）。
    private static ResolverResult TransposeStarSpirit(in BlackMageContext ctx)
    {
        if (!CanStartStarSpirit(in ctx))
            return ResolverResult.NoDecision;

        return NextGcdIsBlizzardIII(in ctx)
            ? SelfOgcd(Transpose, allowIdle: true)
            : ResolverResult.NoDecision;
    }

    internal static bool CanStartStarSpirit(in BlackMageContext ctx)
    {
        var fireTailMpThreshold = ctx.Level >= DespairLevel ? DespairMinMp : ctx.NextFireIVCost;
        if (!ctx.HasTarget
            || !ctx.InCombat
            || ctx.PrecombatEngaging
            || ctx.AoeOrCleave
            || ctx.Level < BlizzardIIILevel
            || !ctx.Gauge.InAstralFire
            || ctx.Gauge.AstralFireStacks < ElementStackCap
            || ctx.Mp is not { } mp
            || mp >= fireTailMpThreshold
            || (ctx.Level >= FlareStarLevel && ctx.Gauge.AstralSoulStacks >= AstralSoulCap)
            || (ctx.Level >= ParadoxLevel && ctx.Gauge.IsParadoxActive && mp >= ParadoxAfMpCost)
            || (ctx.Level >= FlareStarLevel && !ctx.InstantReady)
            || ctx.ShouldWaitForManafont
            || ctx.ShouldBridgeShortManafontInFire
            || ctx.ShouldEnterBeforeManafontMiniIce
            || ctx.IsUntimedDungeonBossFinish
            || (ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying)
            || ctx.ElementTransitionPending
            || ctx.TransposePending
            || ctx.StarSpiritEntryActive
            || !StarSpiritInstantAvailable(in ctx)
            || !ctx.Ready(Transpose)
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs))
        {
            return false;
        }

        return !BlackMageMicroRollout.IsEndgameSearchActive(ctx.MiniState);
    }

    // 1.55. 100 级：在星极火悖论后的双插窗口提前开即刻/三连。悖论与绝望均为瞬发、不消耗瞬发 buff，
    // 绝望后只需织入星灵移位即可瞬发冰封 III，把第二个织入槽位让给黑魔纹/详述/爆发药等 oGCD。
    private static ResolverResult PrecastInstantBeforeDespair(in BlackMageContext ctx)
    {
        var allowSwiftPrecastInLive = ctx.SwiftcastIceEntryEnabled
            && ctx.TrackerSnapshot.TurretLease.ReserveMinInstants <= 0
            && !ctx.Moving
            && !ctx.CastConstrained;
        if (!ctx.HasTarget
            || !ctx.InCombat
            || ctx.PrecombatEngaging
            || ctx.AoeOrCleave
            || ctx.Level < FlareStarLevel
            || !ctx.Frame.ExecutionWindow.CanSubmitOgcd
            || (ctx.Frame.WorldHints.CasterMobility.IsAvailable && ctx.Target.IsDummy != true && !allowSwiftPrecastInLive)
            || !ctx.Gauge.InAstralFire
            || ctx.Gauge.AstralFireStacks < ElementStackCap
            || ctx.Gauge.IsParadoxActive
            || ctx.Mp is not { } mp
            || mp < DespairMinMp
            || mp >= ctx.NextFireIVCost
            || ctx.InstantReady
            || ctx.ElementTransitionPending
            || ctx.TransposePending
            || ctx.ShouldWaitForManafont
            || ctx.ShouldEnterBeforeManafontMiniIce
            || ctx.ShouldBridgeShortManafontInFire
            || ManafontLikelyAfterDespair(in ctx)
            || !ctx.Ready(Transpose)
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
            || BlackMageMicroRollout.IsEndgameSearchActive(ctx.MiniState)
            || !NextGcdIs(in ctx, Despair))
        {
            return ResolverResult.NoDecision;
        }

        // 黑魔纹/详述即将开出多连发通晓爆发时禁止提前开即刻/三连，避免 10s/15s 瞬发被连续异言拖至过期。
        var llOrAmpBurstPending = (ctx.Level >= LeyLinesLevel
                && !ctx.LeyLinesActive
                && !ctx.Frame.BurstDisabled
                && !ctx.TimelineBurstHold
                && (ctx.AutoLeyLinesEnabled || ctx.TrackerSnapshot.TurretLease.LeyLinesRequested)
                && ctx.Ready(LeyLines))
            || (ctx.Level >= AmplifierLevel
                && ctx.Gauge.PolyglotStacks < ctx.MaxPolyglot
                && ctx.Ready(Amplifier));
        if (llOrAmpBurstPending && ctx.Gauge.PolyglotStacks >= 1)
            return ResolverResult.NoDecision;

        if (CanSpendSwiftForIceEntry(in ctx) && IsSwiftcastReady(in ctx))
            return SelfOgcd(Swiftcast);
        if (!(ctx.Frame.WorldHints.CasterMobility.IsAvailable && ctx.Target.IsDummy != true)
            && CanSpendGreedyTriple(in ctx)
            && IsTriplecastReady(in ctx))
            return SelfOgcd(Triplecast);
        return ResolverResult.NoDecision;
    }

    // 100 级即刻/三连任一可覆盖；66–99 级仅在三连可用/生效时进入（三连同时覆盖冰三、冰四与回火的一档火三）。
    private static bool StarSpiritInstantAvailable(in BlackMageContext ctx)
    {
        if (ctx.Level >= FlareStarLevel)
            return ctx.InstantReady
                || (CanSpendSwiftForIceEntry(in ctx) && IsSwiftcastReady(in ctx))
                || (CanSpendGreedyTriple(in ctx) && IsTriplecastReady(in ctx));
        if (ctx.Level >= TriplecastLevel)
            return ctx.TriplecastActive || (CanSpendGreedyTriple(in ctx) && IsTriplecastReady(in ctx));
        return false;
    }

    // 1.65. 90–99 级：悖论后以三连让绝望变为瞬发，随后才能无卡顿地织入星灵移位与瞬发冰封 III。
    private static ResolverResult StarSpiritTriplecastSetup(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget
            || !ctx.InCombat
            || ctx.PrecombatEngaging
            || ctx.AoeOrCleave
            || ctx.Level < ParadoxLevel
            || ctx.Level >= FlareStarLevel
            || !ctx.Gauge.InAstralFire
            || ctx.Gauge.AstralFireStacks < ElementStackCap
            || ctx.Gauge.IsParadoxActive
            || ctx.Mp is not { } mp
            || mp < DespairMinMp
            || mp >= ctx.NextFireIVCost
            || ctx.InstantReady
            || ctx.ElementTransitionPending
            || ctx.TransposePending
            || ctx.ShouldWaitForManafont
            || ManafontLikelyAfterDespair(in ctx)
            || !ctx.Frame.ExecutionWindow.CanSubmitOgcd
            || ctx.TrackerSnapshot.TurretLease.ReserveConservative
            || !CanSpendGreedyTriple(in ctx)
            || !IsTriplecastReady(in ctx)
            || BlackMageMicroRollout.IsEndgameSearchActive(ctx.MiniState))
        {
            return ResolverResult.NoDecision;
        }

        return NextGcdIs(in ctx, Despair) ? SelfOgcd(Triplecast) : ResolverResult.NoDecision;
    }

    private static bool ManafontLikelyAfterDespair(in BlackMageContext ctx)
    {
        if (ctx.Level < ManafontLevel
            || !ctx.ManafontAllowedByEncounter
            || ctx.OgcdDowntimeImminent
            || (ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying))
        {
            return false;
        }

        if (ctx.Ready(Manafont))
            return true;

        // 绝望耗蓝后若魔泉将进入等待窗（ShouldWaitForManafont）或魔泉前迷你冰窗（ShouldEnterBeforeManafontMiniIce），后续将跳过冰封 III，绝不可提前预交即刻/三连。
        var mfCdAfterDespair = Math.Max(0L, ctx.ManafontCooldownMs - ctx.GcdMs);
        if (mfCdAfterDespair <= ctx.GcdMs + 1_200L)
            return true;

        if (ctx.Level >= ParadoxLevel && mfCdAfterDespair <= (long)Math.Round(4.5 * ctx.GcdMs))
        {
            var miniIceThunder = !ctx.DotBlacklisted && !ctx.SkipDotForDyingTrash && ctx.DotRemainingMs <= 10_000 + ctx.GcdMs;
            var polyArrivalHorizonMs = Math.Min(mfCdAfterDespair, (1L + ctx.Gauge.PolyglotStacks + (miniIceThunder ? 1 : 0)) * ctx.GcdMs);
            var extraPoly = (ctx.Gauge.EnochianRemainingMs > 0
                    && ctx.Gauge.EnochianRemainingMs <= polyArrivalHorizonMs + ctx.GcdMs
                    && ctx.Gauge.PolyglotStacks < ctx.MaxPolyglot ? 1 : 0)
                + (ctx.Level >= AmplifierLevel && ctx.Ready(Amplifier) && ctx.Gauge.PolyglotStacks < ctx.MaxPolyglot ? 1 : 0);
            var uiFillers = 1 + (miniIceThunder ? 1 : 0) + ctx.Gauge.PolyglotStacks + extraPoly;
            var afFillers = ctx.Firestarter ? 1 : 0;
            if (uiFillers >= 2 && mfCdAfterDespair <= (long)(uiFillers + afFillers) * ctx.GcdMs + 1_200L)
                return true;
        }

        return false;
    }

    // 1.68. 冰相 III 就绪且自身已有瞬发（三连剩余段数或即刻）但无火苗时，先星灵移位进星极火 I 再用瞬发爆炎拿到 1.4 倍威力。
    private static ResolverResult TransposeInstantFireIII(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget
            || !ctx.InCombat
            || ctx.PrecombatEngaging
            || ctx.Aoe
            || ctx.Level < FireIIILevel
            || ctx.Level < TransposeLevel
            || !ctx.Gauge.InUmbralIce
            || !ctx.IceReadyToLeave
            || ctx.Firestarter
            || !ctx.InstantReadyAfterWeave
            || (ctx.Level >= ParadoxLevel && ctx.Gauge.IsParadoxActive)
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
            || !ctx.Ready(Transpose))
        {
            return ResolverResult.NoDecision;
        }

        return SelfOgcd(Transpose, allowIdle: true);
    }

    // 1.7. 星灵进冰已提交：在瞬发状态落地前优先织入即刻（首选）或三连，供下一发瞬发冰封 III 使用。
    private static ResolverResult StarSpiritInstant(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget
            || !ctx.InCombat
            || ctx.PrecombatEngaging
            || !ctx.StarSpiritEntryActive
            || ctx.InstantReady
            || ctx.TransposePending)
        {
            return ResolverResult.NoDecision;
        }

        var waitingForTranspose = ctx.Gauge.InAstralFire && ctx.Gauge.AstralFireStacks >= ElementStackCap;
        var waitingForIce = ctx.Gauge.InUmbralIce && ctx.Gauge.UmbralIceStacks < ElementStackCap;
        if (!waitingForTranspose && !waitingForIce)
            return ResolverResult.NoDecision;

        if (ctx.Level >= FlareStarLevel)
        {
            if (CanSpendGreedySwift(in ctx) && IsSwiftcastReady(in ctx))
                return SelfOgcd(Swiftcast, allowIdle: true);
            if (CanSpendGreedyTriple(in ctx) && IsTriplecastReady(in ctx))
                return SelfOgcd(Triplecast, allowIdle: true);
        }
        else
        {
            if (CanSpendGreedyTriple(in ctx) && IsTriplecastReady(in ctx))
                return SelfOgcd(Triplecast, allowIdle: true);
            if (CanSpendGreedySwift(in ctx) && IsSwiftcastReady(in ctx))
                return SelfOgcd(Swiftcast, allowIdle: true);
        }

        return ResolverResult.NoDecision;
    }

    private static bool NextGcdIsBlizzardIII(in BlackMageContext ctx)
    {
        var next = ctx.Policy.ForecastGcd(
            ctx.Frame,
            ctx.Target,
            ctx.CircleHits,
            GcdEvalMode.ForecastUnconstrained,
            ctx.ResolverContext,
            ignoreWorldMaxCastTime: true,
            out _);
        return next.Outcome == ResolverOutcome.Execute && next.Intent.ActionKey == BlizzardIII.Key;
    }

    // 1.69. 35–57 级冰相回蓝：用即刻冰封 III 替换冰结 I，补满魔力的同时多拿到约 110 点威力。
    private static ResolverResult SwiftcastIceBlizzardIII(in BlackMageContext ctx)
    {
        if (!CanUseSwiftcastIceBlizzardIII(in ctx))
            return ResolverResult.NoDecision;

        return NextGcdIs(in ctx, Blizzard)
            ? SelfOgcd(Swiftcast, allowIdle: true)
            : ResolverResult.NoDecision;
    }

    internal static bool CanUseSwiftcastIceBlizzardIII(in BlackMageContext ctx) =>
        ctx.HasTarget
        && ctx.InCombat
        && !ctx.PrecombatEngaging
        && !ctx.Aoe
        && ctx.Level >= BlizzardIIILevel
        && ctx.Level < BlizzardIVLevel
        && ctx.Gauge.InUmbralIce
        && ctx.Gauge.UmbralIceStacks >= ElementStackCap
        && ctx.EffectiveIceMp < 9_000
        && !ctx.IceMpPending
        && !ctx.InstantReady
        && !ctx.TransposePending
        && !ctx.ElementTransitionPending
        && !(ctx.TrackerSnapshot.TurretLease.ReserveBlocksGreedySwift && ctx.FightRemainingMs > 12_000)
        && IsSwiftcastReady(in ctx)
        && !BlackMageMicroRollout.IsEndgameSearchActive(ctx.MiniState);

    private static bool NextGcdIs(in BlackMageContext ctx, ActionCatalogEntry action)
    {
        var next = ctx.Policy.ForecastGcd(
            ctx.Frame,
            ctx.Target,
            ctx.CircleHits,
            GcdEvalMode.ForecastConstrained,
            ctx.ResolverContext,
            ignoreWorldMaxCastTime: false,
            out _);
        return next.Outcome == ResolverOutcome.Execute && next.Intent.ActionKey == action.Key;
    }

    // 实际放纹和预判穿插窗口共用同一组道中条件。
    private static bool CanPlaceDungeonLeyLines(in BlackMageContext ctx, long capGuardMs)
    {
        var action = FrameQuery.Action(ctx.Frame, LeyLines.Key);
        var chargeReady = (action?.MaximumCharges ?? 1) < 2
            || (action?.CurrentCharges ?? 0) >= 2
            || WillCap(ctx.Frame, LeyLines, capGuardMs);
        return chargeReady && ctx.TrackerSnapshot.IsSettled(ctx.Frame, 1_500)
            && ctx.CircleHits >= 3 && ctx.Policy.HasHealthyLeyLinesPack(ctx.Frame, ctx.Target);
    }

    // 2. 黑魔纹：开场或团辅窗口/不溢出 2 层充能时释放（允许在 UI3 爆发窗/准备泄通晓时提前铺纹打破 2m 冰相锁死）。
    private static ResolverResult LeyLinesRule(in BlackMageContext ctx)
    {
        var minLeyLinesWindowMs = Math.Max(10_000L, ctx.GcdMs * 4L);
        if (!ctx.HasTarget
            || !ctx.InCombat
            || ctx.Frame.BurstDisabled
            || ctx.IsUntimedDungeonBossFinish
            || ctx.Level < LeyLinesLevel
            || ctx.LeyLinesActive
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, LeyLines.Key, 1_500)
            || ctx.Moving
            || FrameQuery.IsPositionUnsafe(ctx.Frame)
            || ctx.TimelineBurstHold
            || ctx.NextDowntimeInMs <= minLeyLinesWindowMs
            || ctx.FightRemainingMs <= minLeyLinesWindowMs
            || !ctx.Ready(LeyLines))
        {
            return ResolverResult.NoDecision;
        }

        var lease = ctx.TrackerSnapshot.TurretLease;
        if (!ctx.AutoLeyLinesEnabled && !lease.LeyLinesRequested)
            return ResolverResult.NoDecision;
        if (lease.LeyLinesHeld && !(lease.LeyLinesRequested && lease.LeyLinesForceOverHold))
            return ResolverResult.NoDecision;

        if (lease.LeyLinesRequested)
            return SelfOgcd(LeyLines);

        ref readonly var tune = ref BlackMageTuning.Active;
        var capGuardMs = (long)Math.Round(tune.LeyLinesCapGuardMs);
        var endFightDumpMs = (long)Math.Round(tune.LeyLinesEndFightDumpMs);
        var llAction = FrameQuery.Action(ctx.Frame, LeyLines.Key);
        var willCap = WillCap(ctx.Frame, LeyLines, capGuardMs);
        var endDump = ctx.FightRemainingMs <= endFightDumpMs;
        if (IsLeyLinesDeferredByMobility(in ctx, willCap, endDump, llAction))
            return ResolverResult.NoDecision;

        var inFireWithWork = ctx.Gauge.InAstralFire
            && (ctx.HasFireCastAhead || ctx.Mp >= DespairMinMp || (ctx.Level >= FlareStarLevel && ctx.Gauge.AstralSoulStacks >= AstralSoulCap));
        var inIceForBurst = ctx.Gauge.InUmbralIce
            && !ctx.IsDungeonTrash
            && (ctx.InHighBuff || ctx.InBurstOpenPhase || willCap || endDump)
            && (ctx.Gauge.UmbralIceStacks >= ElementStackCap || ctx.IceReadyToLeave || ctx.Gauge.PolyglotStacks >= 2);
        if (!inFireWithWork && !inIceForBurst)
            return ResolverResult.NoDecision;

        // 开场首轮刚入火尚未打出炽炎时（AS=0）：让位给详述与三连咏唱双插，解放后续 3 发瞬发炽炎无损织入黑魔纹与爆发药。
        if (ctx.IsFreshBurstOpen
            && ctx.Gauge.InAstralFire
            && ctx.Gauge.AstralSoulStacks == 0
            && !ctx.TriplecastActive
            && !ctx.AoeOrCleave
            && !ctx.IsDungeonTrash
            && ShouldDeferOpeningLeyLines(in ctx))
        {
            return ResolverResult.NoDecision;
        }

        bool llOpen;
        if (ctx.IsDungeonTrash && ctx.SaveBurst)
        {
            llOpen = CanPlaceDungeonLeyLines(in ctx, capGuardMs);
        }
        else
        {
            var nextChargeMs = llAction?.NextChargeRemainingMs ?? 0;
            var nextBurstInMs = NextBurstStartInMs(in ctx);
            var freshFirePhase = ctx.Gauge.InAstralFire
                && BlackMageMicroRollout.EstimateUsefulFireGcdsRemaining(ctx.MiniState) >= (int)Math.Round(tune.LeyLinesMinUsefulFireGcds);
            var slackMs = (long)Math.Round(tune.LeyLinesSpareChargeSlackMs);
            var noUpcomingBurst = nextBurstInMs == long.MaxValue;
            var spareChargeForNextBurst = (llAction?.CurrentCharges ?? 0) >= 1
                && freshFirePhase
                && ctx.NextDowntimeInMs > Math.Max(15_000L, ctx.GcdMs * 6L)
                && ctx.FightRemainingMs > Math.Max(18_000L, ctx.GcdMs * 7L)
                && (noUpcomingBurst
                    || nextChargeMs <= nextBurstInMs + slackMs
                    || ctx.FightRemainingMs <= nextBurstInMs + 10_000);
            llOpen = ctx.InBurstOpenPhase || ctx.InHighBuff || !RaidBuffQuery.HasPartyBuffer(ctx.Frame)
                || willCap || endDump
                || spareChargeForNextBurst;
        }

        // B15b 实验（默认关闭）：仅在 30s 窗口内两处锚点的有效区间、实际位移/落点与按段收益均可证实时，
        // 允许第二层充能在第二锚点延迟开启；任一证据缺失保持原 llOpen（回退原规则）。
        if (!llOpen
            && ctx.AutoLeyLinesEnabled
            && !ctx.IsDungeonTrash
            && ctx.ExperimentDoubleLeyLinesEnabled
            && ctx.Policy.Experiments.TryProveSecondAnchor(in ctx, out var doubleProof))
        {
            llOpen = true;
            ctx.Policy.Experiments.NoteDoubleLeyLinesTrigger(in ctx, in doubleProof);
        }

        return llOpen ? SelfOgcd(LeyLines) : ResolverResult.NoDecision;
    }

    // 2.5. 爆发药（可选开关，双数分钟团辅落地或临近开窗时在详述/三连之后织入）。
    private static ResolverResult BurstPotion(in BlackMageContext ctx)
    {
        var potionExpMs = (long)Math.Round(BlackMageTuning.Active.PotionExpectedInMaxMs);
        var burst = ctx.BurstWindow;
        var inHighBuff = burst.RemainingMs > 0;
        var buffAligned = RaidBuffQuery.HasPartyBuffer(ctx.Frame)
            ? (inHighBuff || (burst.ExpectedInMs is { } expMs && expMs <= potionExpMs))
            : (ctx.LeyLinesActive
                || inHighBuff
                || FrameQuery.RecentlyUsedAction(ctx.Frame, Manafont.Key, 15_000)
                || (ctx.Level < LeyLinesLevel && ctx.Gauge.InAstralFire));
        if (ctx.HasTarget
            && ctx.InCombat
            && ctx.Frame.AutoPotionEnabled
            && !ctx.IsUntimedDungeonBossFinish
            && !ctx.TimelineBurstHold
            && ctx.InPotionBurstWindow
            && buffAligned
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.FightRemainingMs, ctx.NextDowntimeInMs, BlackMageMicroRollout.IsBossOrHighEndTarget(in ctx)))
        {
            return IntentBuild.Potion(Potion.Key);
        }

        return ResolverResult.NoDecision;
    }

    // 3. 详述：非满层通晓且处于星极火/灵极冰时卡 CD 释放；临近 2m 团辅且不溢层时微持进爆发。
    private static ResolverResult AmplifierRule(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget
            || !ctx.InCombat
            || ctx.Level < AmplifierLevel
            || !(ctx.Gauge.InAstralFire || ctx.Gauge.InUmbralIce)
            || ctx.Gauge.PolyglotStacks >= ctx.MaxPolyglot
            || ctx.FightRemainingMs <= 6_000
            || (ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying && ctx.Gauge.PolyglotStacks >= ctx.MaxPolyglot - 1)
            || !ctx.Ready(Amplifier))
        {
            return ResolverResult.NoDecision;
        }

        if (ctx.Gauge.PolyglotStacks >= ctx.MaxPolyglot - 1
            && ctx.BurstWindow.ExpectedInMs is { } expMs and > 0 and <= 10_000
            && ctx.Gauge.EnochianRemainingMs > expMs + ctx.GcdMs)
        {
            return ResolverResult.NoDecision;
        }

        return SelfOgcd(Amplifier);
    }

    // 4. 三连咏唱：移动/读条受限急需瞬发（且无现成瞬发、非小怪残血、非即刻更合适），或爆发/充能防溢出窗口（核验下发确需读条）。
    private static ResolverResult TriplecastRule(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget)
            return ResolverResult.NoDecision;

        if (!IsTriplecastReady(in ctx))
            return ResolverResult.NoDecision;

        var swiftReady = IsSwiftcastReady(in ctx);
        var hasReadyInstantForMovement = HasReadyInstantForMovement(in ctx);
        var needsMultiGcdMove = RequiresMultiGcdMovement(in ctx);

        if (ctx.Moving || ctx.HardcastRepeatedlyCancelled)
        {
            var preferSwiftOverTriple = swiftReady && !needsMultiGcdMove;
            if (!hasReadyInstantForMovement && !ctx.TransposePending
                && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying)
                && !preferSwiftOverTriple)
                return SelfOgcd(Triplecast, allowIdle: true);
            return ResolverResult.NoDecision;
        }

        EvaluateStationaryNextGcd(in ctx, hasReadyInstantForMovement, out var nextGcdNeedsCast, out var nextGcdBlockedByMaxCastTime, out var nextGcdCastMs, out var nextGcdKey);
        var tripleWillCap = ctx.InCombat
            && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying)
            && !ctx.IsUntimedDungeonBossFinish
            && WillCap(ctx.Frame, Triplecast, Math.Max(7_500L, (long)(ctx.GcdMs * BlackMageTuning.Active.TripleCapGuardGcds)));
        if (!nextGcdBlockedByMaxCastTime && !tripleWillCap && SlidecastCoversNonUrgentMove(in ctx, nextGcdCastMs))
            return ResolverResult.NoDecision;

        var windowRescueInstant = NeedsWindowEndInstant(in ctx, hasReadyInstantForMovement);
        var castBlockedInstantNeeded = (nextGcdBlockedByMaxCastTime && !hasReadyInstantForMovement || windowRescueInstant)
            && !ctx.TransposePending
            && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying);
        var preferSwiftForSingleCastBlock = swiftReady && !needsMultiGcdMove && nextGcdBlockedByMaxCastTime && !windowRescueInstant;

        if (ctx.InCombat && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying) && !ctx.IsUntimedDungeonBossFinish)
        {
            var tripleAction = FrameQuery.Action(ctx.Frame, Triplecast.Key);
            var hasSpareCharge = (tripleAction?.CurrentCharges ?? 0) >= 2;
            var willCap = tripleWillCap;
            var blockGreedyTriple = !CanSpendGreedyTriple(in ctx);
            var liveMechConservative = ctx.TrackerSnapshot.TurretLease.ReserveConservative;

            // 灵极冰 I 下发为 3.5s 冰三且即刻冷却时，交三连咏唱加速冰三 + 冰四（实战保守机动期或 CVaR 预留缺口期暂缓非防溢出加速）。
            var ui1BlizzardSpeedup = !blockGreedyTriple
                && !liveMechConservative
                && ctx.Gauge.InUmbralIce
                && ctx.Gauge.UmbralIceStacks < ElementStackCap
                && !ctx.InBeforeManafontMiniIce
                && nextGcdKey == BlizzardIII.Key
                && !swiftReady
                && ctx.Frame.ExecutionWindow.CanSubmitOgcd;
            if (ui1BlizzardSpeedup)
                return SelfOgcd(Triplecast, allowIdle: false);

            var needsWeaveSlot = NeedsWeaveSlotForBurstOgcd(in ctx);
            var realCastSpeedup = nextGcdCastMs > ctx.GcdMs;
            var aoeFreezeOrHb2 = ctx.Aoe && (nextGcdKey == Freeze.Key || nextGcdKey == HighBlizzardII.Key);
            var cleave2SuperLoop = ctx.Cleave2 && !ctx.Aoe && ctx.Level >= FlareStarLevel
                && ctx.Gauge.InAstralFire
                && ctx.Gauge.AstralSoulStacks >= AstralSoulCap
                && ctx.TransposeCooldownMs <= ctx.GcdMs
                && nextGcdKey == FlareStar.Key
                && ctx.Frame.ExecutionWindow.CanSubmitOgcd;
            // 移动换位先打绝望后余 6 层星极魂且无蓝：在绝望织入窗交三连，使耀星 -> 星灵移位 -> 瞬发 UI1 冰三 -> 冰四零卡顿完成。
            var postDespairFlareStarExit = !ctx.AoeOrCleave
                && ctx.Level >= FlareStarLevel
                && ctx.Gauge.InAstralFire
                && ctx.Gauge.AstralFireStacks >= ElementStackCap
                && ctx.Gauge.AstralSoulStacks >= AstralSoulCap
                && (ctx.Mp ?? 0) < DespairMinMp
                && !ctx.ShouldWaitForManafont
                && !ctx.ShouldBridgeShortManafontInFire
                && !ctx.ShouldEnterBeforeManafontMiniIce
                && ctx.TransposeCooldownMs <= ctx.GcdMs
                && nextGcdKey == FlareStar.Key
                && ctx.Frame.ExecutionWindow.CanSubmitOgcd
                && !BlackMageMicroRollout.IsEndgameSearchActive(ctx.MiniState);
            var buffTailSnap = IsBuffTailCastSnapshotNeeded(in ctx, nextGcdCastMs, nextGcdKey, requireHighValue: false);
            var highValueFullCast = nextGcdKey == FireIV.Key || nextGcdKey == FlareStar.Key || nextGcdKey == Flare.Key;

            var shouldBurstTriple = (nextGcdNeedsCast || (nextGcdBlockedByMaxCastTime && !preferSwiftForSingleCastBlock))
                && !ctx.OgcdDowntimeImminent
                && !blockGreedyTriple
                && ctx.FightRemainingMs > Math.Max(5_500L, ctx.GcdMs * 5L / 2)
                && (liveMechConservative
                    ? (willCap && highValueFullCast)
                    : (aoeFreezeOrHb2
                        || cleave2SuperLoop
                        || postDespairFlareStarExit
                        || buffTailSnap
                        || (ctx.HasFireCastAhead
                            && (willCap
                                || needsWeaveSlot
                                || realCastSpeedup
                                || (hasSpareCharge && (ctx.InHighBuff || ctx.LeyLinesActive || ctx.InBurstOpenPhase))
                                || (ctx.IsDungeonTrash && ctx.Aoe && ctx.HasHealthyPack)))));
            if (shouldBurstTriple)
                return SelfOgcd(Triplecast, allowIdle: nextGcdBlockedByMaxCastTime);
        }

        if (castBlockedInstantNeeded && (!swiftReady || needsMultiGcdMove))
            return SelfOgcd(Triplecast, allowIdle: true);

        return ResolverResult.NoDecision;
    }

    // 5. 即刻咏唱：移动/读条受限兜底、灵极冰 I 3.5s 冰三加速与 3+ AoE 3.0s 读条加速（7.58 不再对站桩 2.0s 炽炎空烧）。
    private static ResolverResult SwiftcastRule(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget || !IsSwiftcastReady(in ctx))
            return ResolverResult.NoDecision;

        var hasReadyInstantForMovement = HasReadyInstantForMovement(in ctx);
        if (ctx.Moving || ctx.HardcastRepeatedlyCancelled)
        {
            if (!hasReadyInstantForMovement && !ctx.TransposePending && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying))
                return SelfOgcd(Swiftcast, allowIdle: true);
            return ResolverResult.NoDecision;
        }

        EvaluateStationaryNextGcd(in ctx, hasReadyInstantForMovement, out var nextGcdNeedsCast, out var nextGcdBlockedByMaxCastTime, out var nextGcdCastMs, out var nextGcdKey);
        if (!nextGcdBlockedByMaxCastTime && SlidecastCoversNonUrgentMove(in ctx, nextGcdCastMs))
            return ResolverResult.NoDecision;

        var windowRescueInstant = NeedsWindowEndInstant(in ctx, hasReadyInstantForMovement);
        var castBlockedInstantNeeded = (nextGcdBlockedByMaxCastTime && !hasReadyInstantForMovement || windowRescueInstant)
            && !ctx.TransposePending
            && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying);

        if (castBlockedInstantNeeded)
            return SelfOgcd(Swiftcast, allowIdle: true);

        if (ctx.InCombat && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying) && !ctx.IsUntimedDungeonBossFinish
            && !ctx.OgcdDowntimeImminent
            && ctx.Frame.ExecutionWindow.CanSubmitOgcd)
        {
            // 已在灵极冰 I 且下发为 3.5s 冰三：交即刻消除 1.0s 读条税（开启「即刻火转冰」时也允许在实战保守期使用）。
            if (ctx.Gauge.InUmbralIce
                && ctx.Gauge.UmbralIceStacks < ElementStackCap
                && !ctx.InBeforeManafontMiniIce
                && nextGcdKey == BlizzardIII.Key
                && CanSpendSwiftForIceEntry(in ctx))
            {
                return SelfOgcd(Swiftcast, allowIdle: false);
            }

            if (CanSpendGreedySwift(in ctx))
            {
                // 任何读条超过 GCD 时长的法术（如 3.0s 高冰冻/高烈炎、Lv72–99 3.0s 绝望、3.5s 无属性读条）：交即刻省真实 GCD 时间。
                if (nextGcdCastMs > ctx.GcdMs)
                    return SelfOgcd(Swiftcast, allowIdle: false);

                // Lv50–99（无瞬发绝望/低等级缺瞬发插槽）：当火相高优能力技等待插槽时交即刻开织入窗。
                if (ctx.Level < FlareStarLevel
                    && ctx.HasFireCastAhead
                    && nextGcdNeedsCast
                    && NeedsUrgentWeaveSlotInFire(in ctx))
                {
                    return SelfOgcd(Swiftcast, allowIdle: false);
                }

                // 魔泉就绪且耀星后无任何瞬发填充（防 600ms IdleOgcd 卡 GCD：+140p > UI1 冰三 +87p）：交即刻使耀星瞬发零卡顿织入魔泉。
                if (ctx.Level >= ManafontLevel
                    && ctx.ManafontAllowedByEncounter
                    && ctx.Gauge.InAstralFire
                    && ctx.Gauge.AstralSoulStacks >= AstralSoulCap
                    && (ctx.Mp ?? 0) < DespairMinMp
                    && !ctx.HasZeroClipManafontFiller
                    && !ctx.AoeOrCleave
                    && nextGcdKey == FlareStar.Key
                    && ctx.Ready(Manafont))
                {
                    return SelfOgcd(Swiftcast, allowIdle: false);
                }

                // 团辅尾窗抢快照（耀星 +135..239p 或爆发药炽炎 +143p，优于留给 UI1 冰三的 +87p）。
                if (IsBuffTailCastSnapshotNeeded(in ctx, nextGcdCastMs, nextGcdKey, requireHighValue: true))
                    return SelfOgcd(Swiftcast, allowIdle: false);
            }
        }

        return ResolverResult.NoDecision;
    }

    // 5.5. 灵极冰补齐资源并打完冰悖论后，用星灵移位切入星极火 I：持火苗打瞬发 AF1 爆炎，无火苗（Lv90+ 满 3 灵极心）打 AF1 悖论 -> 火苗爆炎（零硬读火三）。
    private static ResolverResult TransposeFirestarter(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget
            || !ctx.InCombat
            || ctx.Aoe
            || ctx.Level < FireIIILevel
            || ctx.Level < TransposeLevel
            || !ctx.Gauge.InUmbralIce
            || !(ctx.EffectiveIceMp >= 9_000 || ctx.IceMpPending)
            || (ctx.Level >= ParadoxLevel && ctx.Gauge.IsParadoxActive)
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
            || !ctx.Ready(Transpose))
        {
            return ResolverResult.NoDecision;
        }

        if (!ctx.Firestarter)
        {
            return ctx.ShouldTransposeIceExitWithoutFirestarter
                ? SelfOgcd(Transpose, allowIdle: true)
                : ResolverResult.NoDecision;
        }

        var mini = ctx.MiniState;
        var fullIceReady = ctx.Gauge.UmbralIceStacks >= ElementStackCap
            && (ctx.Level < BlizzardIVLevel
                || ctx.Gauge.UmbralHearts >= UmbralHeartCap
                || ctx.IceHeartsPending
                || BlackMageMicroRollout.ShouldLeaveIceEarlyWithoutBlizzardIV(in mini));
        var incompleteIceReady = ctx.Gauge.UmbralIceStacks < ElementStackCap
            && BlackMageMicroRollout.ShouldTransposeIncompleteIceWithFirestarter(in mini);

        var allowIdle = !(!ctx.Frame.ExecutionWindow.CanSubmitOgcd && ctx.HasZeroClipFirestarterTransposeFiller);
        return fullIceReady || incompleteIceReady
            ? SelfOgcd(Transpose, allowIdle: allowIdle)
            : ResolverResult.NoDecision;
    }

    // 6. 低等级（Lv4–34 习得冰封/爆炎前）使用星灵移位切换火/冰并触发云砧。
    private static ResolverResult TransposeLowLevel(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget
            || !ctx.InCombat
            || ctx.Level >= BlizzardIIILevel
            || ctx.Level < TransposeLevel
            || ctx.ElementTransitionPending
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
            || !ctx.Ready(Transpose))
        {
            return ResolverResult.NoDecision;
        }

        if (ctx.Gauge.InAstralFire && ctx.Mp < FireMpCost * 2)
        {
            var recoverPack = ctx.NeedsLowLevelAoeIceEntry;
            if (recoverPack && (ctx.TransposePending || !ctx.CanTransposeIntoLowLevelAoeIce))
                return ResolverResult.NoDecision;

            return SelfOgcd(Transpose, allowIdle: recoverPack);
        }
        if (ctx.Gauge.InUmbralIce && ctx.EffectiveIceMp >= 9_000)
            return SelfOgcd(Transpose, allowIdle: ctx.Aoe && ctx.Level >= FireIILevel);

        return ResolverResult.NoDecision;
    }

    private static bool CanSpendGreedySwift(in BlackMageContext ctx)
    {
        var lease = ctx.TrackerSnapshot.TurretLease;
        // 终战收尾/停手迫近只放宽自动储备；显式脚本/人工保留下限（ReserveMinInstants）仍须遵守。
        if (lease.ReserveMinInstants <= 0 && (ctx.OgcdDowntimeImminent || ctx.FightRemainingMs <= 12_000))
            return true;

        return !lease.ReserveBlocksGreedySwift;
    }

    private static bool CanSpendSwiftForIceEntry(in BlackMageContext ctx) =>
        CanSpendGreedySwift(in ctx)
        || (ctx.SwiftcastIceEntryEnabled && ctx.TrackerSnapshot.TurretLease.ReserveMinInstants <= 0);

    private static bool CanSpendGreedyTriple(in BlackMageContext ctx)
    {
        var lease = ctx.TrackerSnapshot.TurretLease;
        // 终战收尾/停手迫近只放宽自动储备；显式脚本/人工保留下限（ReserveMinInstants）仍须遵守。
        if (lease.ReserveMinInstants <= 0 && (ctx.OgcdDowntimeImminent || ctx.FightRemainingMs <= 20_000))
            return true;

        if (!lease.ReserveBlocksGreedyTriple)
            return true;

        // 保留三连防溢出逃生阀：即使保守/预留缺口，即将溢出时仍可放出；三连本身不会减少可用瞬发总数，不突破显式下限。
        var capGuardMs = Math.Max(7_500L, (long)(ctx.GcdMs * BlackMageTuning.Active.TripleCapGuardGcds));
        return WillCap(ctx.Frame, Triplecast, capGuardMs);
    }

    private static bool RequiresMultiGcdMovement(in BlackMageContext ctx)
    {
        var mob = ctx.Frame.WorldHints.CasterMobility;
        if (!mob.IsAvailable)
            return false;

        if (mob.RequiredMoveDurationMs > ctx.GcdMs)
            return true;

        if (mob.RequiredMoveDistanceYalms > 0f)
        {
            var singleInstantReachYalms = ctx.GcdMs * 0.001f * BlackMageContext.PlayerMoveSpeedYps;
            if (mob.RequiredMoveDistanceYalms > singleInstantReachYalms)
                return true;
        }

        return false;
    }

    private static bool SlidecastCoversNonUrgentMove(in BlackMageContext ctx, long castMs)
    {
        if (ctx.Frame.WorldHints.MovementPlan.IsAvailable
            && ctx.TrackerSnapshot.TurretLease.PlanUsesSlidecastChain
            && castMs <= ctx.TrackerSnapshot.TurretLease.PlanSlidecastCastMs)
        {
            return true;
        }

        var mob = ctx.Frame.WorldHints.CasterMobility;
        if (!mob.IsAvailable
            || mob.Regime != CasterMovementRegime.SlidecastRatchet
            || (mob.RequiredMoveDistanceYalms <= 0f && mob.RequiredMoveDurationMs <= 0))
        {
            return false;
        }

        var freeSec = BlackMageContext.ComputeFreeMoveSec(castMs, ctx.GcdMs);
        var requiredSec = mob.RequiredMoveDurationMs > 0
            ? mob.RequiredMoveDurationMs * 0.001f
            : 0f;
        if (mob.RequiredMoveDistanceYalms > 0f)
            requiredSec = Math.Max(requiredSec, mob.RequiredMoveDistanceYalms / BlackMageContext.PlayerMoveSpeedYps);

        return requiredSec <= freeSec;
    }

    /// <summary>判断当前受限窗口是否应暂缓崩溃，让位给即刻咏唱/三连咏唱（或其刚提交后的待生效窗）。</summary>
    internal static bool ShouldYieldScatheForMovementInstant(in BlackMageContext ctx)
    {
        if (ctx.InstantReady)
            return false;

        if (PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Triplecast.Key, 1_500)
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500))
        {
            return true;
        }

        var ogcdAllowed = ctx.InCombat
            || (!ctx.IsProactiveAttack
                && TargetSelection.PhaseOf(ctx.Frame) != TargetSelectionPhase.Countdown
                && ctx.Target.InCombat == true);
        if (!ogcdAllowed
            || ctx.TransposePending
            || (ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying)
            || (!IsTriplecastReady(in ctx) && !IsSwiftcastReady(in ctx)))
        {
            return false;
        }

        var hasReadyInstant = HasReadyInstantForMovement(in ctx);
        if (ctx.Moving || ctx.HardcastRepeatedlyCancelled)
            return !hasReadyInstant;

        if (NeedsWindowEndInstant(in ctx, hasReadyInstant))
            return true;

        if (ctx.WorldMaxCastTimeMs is { } maxCastLimit && !hasReadyInstant)
        {
            var unconstrainedNextGcd = ctx.Policy.ForecastGcd(
                ctx.Frame,
                ctx.Target,
                ctx.CircleHits,
                GcdEvalMode.ForecastUnconstrained,
                ctx.ResolverContext,
                ignoreWorldMaxCastTime: true,
                out _);
            return NextGcdCastTimeMs(ctx.Frame, in unconstrainedNextGcd, ctx.Firestarter || ctx.FirestarterPending, ctx.Thunderhead) > maxCastLimit;
        }

        return false;
    }

    private static bool IsSwiftcastReady(in BlackMageContext ctx) =>
        ctx.Level >= SwiftcastLevel
        && !ctx.SwiftcastActive
        && !ctx.TriplecastActive
        && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Triplecast.Key, 1_500)
        && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500)
        && ctx.Ready(Swiftcast);

    private static bool IsTriplecastReady(in BlackMageContext ctx) =>
        ctx.Level >= TriplecastLevel
        && !ctx.SwiftcastActive
        && !ctx.TriplecastActive
        && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Triplecast.Key, 1_500)
        && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500)
        && ctx.Ready(Triplecast);

    private static bool HasReadyInstantForMovement(in BlackMageContext ctx) =>
        ctx.Policy.ForecastGcd(
            ctx.Frame,
            ctx.Target,
            ctx.CircleHits,
            GcdEvalMode.ForecastLosslessInstant,
            ctx.ResolverContext,
            ignoreWorldMaxCastTime: false,
            out _).Outcome == ResolverOutcome.Execute;

    private static void EvaluateStationaryNextGcd(
        in BlackMageContext ctx,
        bool hasReadyInstantForMovement,
        out bool nextGcdNeedsCast,
        out bool nextGcdBlockedByMaxCastTime,
        out long nextGcdCastMs,
        out ActionCatalogKey nextGcdKey)
    {
        nextGcdNeedsCast = false;
        nextGcdBlockedByMaxCastTime = false;
        nextGcdCastMs = 0;
        nextGcdKey = default;
        if (ctx.InCombat)
        {
            var nextGcd = ctx.Policy.ForecastGcd(
                ctx.Frame,
                ctx.Target,
                ctx.CircleHits,
                GcdEvalMode.ForecastConstrained,
                ctx.ResolverContext,
                ignoreWorldMaxCastTime: false,
                out _);
            nextGcdCastMs = NextGcdCastTimeMs(ctx.Frame, in nextGcd, ctx.Firestarter || ctx.FirestarterPending, ctx.Thunderhead);
            nextGcdNeedsCast = nextGcdCastMs > 0;
            if (nextGcd.Outcome == ResolverOutcome.Execute)
                nextGcdKey = nextGcd.Intent.ActionKey;
        }

        if (ctx.WorldMaxCastTimeMs is { } maxCastLimit && !hasReadyInstantForMovement)
        {
            var unconstrainedNextGcd = ctx.Policy.ForecastGcd(
                ctx.Frame,
                ctx.Target,
                ctx.CircleHits,
                GcdEvalMode.ForecastUnconstrained,
                ctx.ResolverContext,
                ignoreWorldMaxCastTime: true,
                out _);
            nextGcdBlockedByMaxCastTime = NextGcdCastTimeMs(
                ctx.Frame, in unconstrainedNextGcd, ctx.Firestarter || ctx.FirestarterPending, ctx.Thunderhead) > maxCastLimit;
        }
    }

    /// <summary>判断火相中是否有高优先级能力技（黑魔纹、爆发药或详述）就绪且急需瞬发插槽（纯标量判定，绝不递归调用 ForecastGcd）。</summary>
    internal static bool NeedsUrgentWeaveSlotInFire(in BlackMageContext ctx)
    {
        if (!ctx.HasTarget || !ctx.InCombat || !ctx.Gauge.InAstralFire)
            return false;

        if (BurstPotion(in ctx).Outcome == ResolverOutcome.Execute)
            return true;
        if (AmplifierRule(in ctx).Outcome == ResolverOutcome.Execute)
            return true;
        if (IsRetraceOrBtlPendingWeave(in ctx))
            return true;

        var minLeyLinesWindowMs = Math.Max(10_000L, ctx.GcdMs * 4L);
        var llLease = ctx.TrackerSnapshot.TurretLease;
        if (ctx.Level >= LeyLinesLevel
            && !ctx.Frame.BurstDisabled
            && !ctx.IsUntimedDungeonBossFinish
            && !ctx.LeyLinesActive
            && !(llLease.LeyLinesHeld && !(llLease.LeyLinesRequested && llLease.LeyLinesForceOverHold))
            && (ctx.AutoLeyLinesEnabled || llLease.LeyLinesRequested)
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, LeyLines.Key, 1_500)
            && !ctx.Moving
            && !FrameQuery.IsPositionUnsafe(ctx.Frame)
            && !ctx.TimelineBurstHold
            && ctx.NextDowntimeInMs > minLeyLinesWindowMs
            && ctx.FightRemainingMs > minLeyLinesWindowMs
            && !(ctx.IsFreshBurstOpen && ctx.Gauge.AstralSoulStacks == 0 && !ctx.TriplecastActive)
            && ctx.Ready(LeyLines))
        {
            if (llLease.LeyLinesRequested)
                return true;

            ref readonly var tune = ref BlackMageTuning.Active;
            var capGuardMs = (long)Math.Round(tune.LeyLinesCapGuardMs);
            var endFightDumpMs = (long)Math.Round(tune.LeyLinesEndFightDumpMs);
            var llAction = FrameQuery.Action(ctx.Frame, LeyLines.Key);
            var willCap = WillCap(ctx.Frame, LeyLines, capGuardMs);
            var endDump = ctx.FightRemainingMs <= endFightDumpMs;
            if (!IsLeyLinesDeferredByMobility(in ctx, willCap, endDump, llAction))
            {
                if (ctx.IsDungeonTrash && ctx.SaveBurst)
                {
                    if (CanPlaceDungeonLeyLines(in ctx, capGuardMs))
                        return true;
                }
                else
                {
                    var nextChargeMs = llAction?.NextChargeRemainingMs ?? 0;
                    var nextBurstInMs = NextBurstStartInMs(in ctx);
                    var freshFirePhase = BlackMageMicroRollout.EstimateUsefulFireGcdsRemaining(ctx.MiniState) >= (int)Math.Round(tune.LeyLinesMinUsefulFireGcds);
                    var slackMs = (long)Math.Round(tune.LeyLinesSpareChargeSlackMs);
                    var noUpcomingBurst = nextBurstInMs == long.MaxValue;
                    var spareChargeForNextBurst = (llAction?.CurrentCharges ?? 0) >= 1
                        && freshFirePhase
                        && ctx.NextDowntimeInMs > Math.Max(15_000L, ctx.GcdMs * 6L)
                        && ctx.FightRemainingMs > Math.Max(18_000L, ctx.GcdMs * 7L)
                        && (noUpcomingBurst
                            || nextChargeMs <= nextBurstInMs + slackMs
                            || ctx.FightRemainingMs <= nextBurstInMs + 10_000);
                    if (ctx.InBurstOpenPhase || ctx.InHighBuff || !RaidBuffQuery.HasPartyBuffer(ctx.Frame)
                        || willCap || endDump
                        || spareChargeForNextBurst)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static bool IsBuffTailCastSnapshotNeeded(
        in BlackMageContext ctx,
        long nextGcdCastMs,
        ActionCatalogKey nextGcdKey,
        bool requireHighValue)
    {
        if (ctx.InstantReady
            || !ctx.Gauge.InAstralFire
            || ctx.RaidBuffLeftMs <= 0
            || nextGcdCastMs <= 0
            || !ctx.Frame.ExecutionWindow.CanSubmitOgcd)
        {
            return false;
        }

        if (nextGcdKey != FlareStar.Key && nextGcdKey != FireIV.Key && nextGcdKey != Flare.Key)
            return false;

        if (requireHighValue && nextGcdKey != FlareStar.Key && !ctx.HasMedicated)
            return false;

        var effectiveBuffLeftMs = ctx.RaidBuffLeftMs - Math.Max(0L, ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0);
        return effectiveBuffLeftMs > 150 && effectiveBuffLeftMs < nextGcdCastMs + 150;
    }

    private static bool NeedsWeaveSlotForBurstOgcd(in BlackMageContext ctx)
    {
        if (ctx.IsFreshBurstOpen && ctx.Gauge.AstralSoulStacks == 0)
            return true;

        if (BurstPotion(in ctx).Outcome == ResolverOutcome.Execute)
            return true;

        var llLease = ctx.TrackerSnapshot.TurretLease;
        var leyLinesNeedsWeave = ctx.Level >= LeyLinesLevel
            && !ctx.LeyLinesActive
            && !(llLease.LeyLinesHeld && !(llLease.LeyLinesRequested && llLease.LeyLinesForceOverHold))
            && !ctx.Moving
            && !ctx.Frame.BurstDisabled
            && !ctx.TimelineBurstHold
            && (ctx.InHighBuff
                || ctx.InBurstOpenPhase
                || !RaidBuffQuery.HasPartyBuffer(ctx.Frame)
                || WillCap(ctx.Frame, LeyLines, (long)Math.Round(BlackMageTuning.Active.LeyLinesCapGuardMs)))
            && ctx.Ready(LeyLines);
        if (leyLinesNeedsWeave)
            return true;

        var ampNeedsWeave = ctx.Level >= AmplifierLevel
            && ctx.Gauge.PolyglotStacks < ctx.MaxPolyglot
            && ctx.FightRemainingMs > 6_000
            && (ctx.InHighBuff || ctx.InBurstOpenPhase)
            && ctx.Ready(Amplifier);
        if (ampNeedsWeave)
            return true;

        // 魔泉就绪且火尾无任何瞬发填充（0 通晓/无悖论/无火苗，如起手 F4 -> 核爆/炽炎 -> 耀星 -> 魔泉）：交三连打开魔泉织入窗，消除 600ms IdleOgcd 卡 GCD。
        return ctx.Level >= ManafontLevel
            && ctx.ManafontAllowedByEncounter
            && ctx.Gauge.InAstralFire
            && ctx.Gauge.UmbralHearts == 0
            && ctx.Gauge.AstralSoulStacks >= 3
            && (ctx.Mp ?? 0) <= 5_200
            && ctx.Gauge.PolyglotStacks == 0
            && !ctx.Gauge.IsParadoxActive
            && !ctx.Firestarter
            && !ctx.AoeOrCleave
            && ctx.Ready(Manafont);
    }

    private static long NextGcdCastTimeMs(
        ICombatFrame frame,
        in ResolverResult nextGcd,
        bool firestarter,
        bool thunderhead)
    {
        if (nextGcd.Outcome != ResolverOutcome.Execute)
            return 0;
        var key = nextGcd.Intent.ActionKey;
        if ((firestarter && key == FireIII.Key) || (thunderhead && IsThunderKey(key)))
            return 0;
        return FrameQuery.Action(frame, key)?.CastTimeMs ?? 0;
    }

    private static bool NextGcdNeedsCast(
        ICombatFrame frame,
        in ResolverResult nextGcd,
        bool firestarter,
        bool thunderhead) =>
        NextGcdCastTimeMs(frame, in nextGcd, firestarter, thunderhead) > 0;

    private static bool IsThunderKey(ActionCatalogKey key) =>
        key == Thunder.Key
        || key == ThunderII.Key
        || key == ThunderIII.Key
        || key == ThunderIV.Key
        || key == HighThunder.Key
        || key == HighThunderII.Key;

    private static bool WillCap(ICombatFrame frame, ActionCatalogEntry action, long withinMs) =>
        FrameQuery.Action(frame, action.Key) is { CurrentCharges: { } current, MaximumCharges: { } maximum, NextChargeRemainingMs: var nextMs }
        && (current >= maximum || current == maximum - 1 && nextMs <= withinMs);

    private static bool IsLeyLinesDeferredByMobility(
        in BlackMageContext ctx,
        bool willCap,
        bool endDump,
        ActionStateSnapshot? llAction)
    {
        var retraceReady = ctx.AutoRetraceEnabled && ctx.Level >= RetraceLevel && ctx.Ready(Retrace);
        var bypassStochasticGate = willCap || endDump || ((llAction?.CurrentCharges ?? 0) >= 2 && retraceReady);
        var mob = ctx.Frame.WorldHints.CasterMobility;
        if (bypassStochasticGate || !mob.IsAvailable)
            return false;

        if (mob.HasStochasticPrior && mob.StochasticStationDwellProb < (float)BlackMageTuning.Active.LeyLinesMinDwellProb)
            return true;

        var strongBurstTail = ctx.InHighBuff && ctx.RaidBuffLeftMs is > 0 and <= 12_000;
        var immediateForcedMove = mob.UpcomingMoveDeadlineMs is > 0 and < 8_500;
        return !willCap && !endDump && !strongBurstTail
            && (immediateForcedMove || (mob.UpcomingMoveDeadlineMs is > 0 and < 12_000 && !retraceReady));
    }

    private static bool ShouldDeferOpeningLeyLines(in BlackMageContext ctx)
    {
        var ampPending = ctx.Level >= AmplifierLevel
            && ctx.Gauge.PolyglotStacks < ctx.MaxPolyglot
            && ctx.FightRemainingMs > 6_000
            && ctx.Ready(Amplifier);
        if (ampPending)
            return true;

        if (!IsTriplecastReady(in ctx)
            || !CanSpendGreedyTriple(in ctx)
            || ctx.IsUntimedDungeonBossFinish
            || ctx.OgcdDowntimeImminent
            || ctx.FightRemainingMs <= 6_000
            || !ctx.HasFireCastAhead)
        {
            return false;
        }

        var hasReadyInstant = HasReadyInstantForMovement(in ctx);
        EvaluateStationaryNextGcd(in ctx, hasReadyInstant, out var nextGcdNeedsCast, out var nextGcdBlockedByMaxCastTime, out _, out var nextGcdKey);
        if (ctx.TrackerSnapshot.TurretLease.ReserveConservative
            && !nextGcdBlockedByMaxCastTime
            && nextGcdKey != FireIV.Key
            && nextGcdKey != FlareStar.Key
            && nextGcdKey != Flare.Key)
        {
            return false;
        }

        return nextGcdNeedsCast || nextGcdBlockedByMaxCastTime;
    }

    private static long NextBurstStartInMs(in BlackMageContext ctx)
    {
        if (ctx.Timeline.HasBurstWindows)
            return ctx.Timeline.NextAllowedBurstInMs(ctx.NowMs);
        var burst = ctx.BurstWindow;
        if (burst.ExpectedInMs is { } expectedIn)
            return expectedIn;
        if (ctx.Level >= AmplifierLevel && burst.HasOpenedBurst)
            return burst.UntilNextBurstMs;
        return long.MaxValue;
    }

    private static bool NeedsWindowEndInstant(in BlackMageContext ctx, bool hasReadyInstantForMovement)
    {
        if (!ctx.InCombat || ctx.InstantReady || !ctx.Gauge.InAstralFire || ctx.PrecombatEngaging)
            return false;

        var mini = ctx.MiniState;
        if (mini.WindowRemainingMs == long.MaxValue || mini.WindowRemainingMs <= 200)
            return false;

        if (BlackMageMicroRollout.IsEndgameSearchActive(in mini))
            return BlackMageMicroRollout.ShouldWeaveEndgameInstant(in mini);

        // 耀星 (900p) 严格高于瞬发绝望 (630p)：临停手读条无法落定时优先用即刻/三连抢出耀星。
        if (ctx.Level >= FlareStarLevel && ctx.Gauge.AstralSoulStacks >= AstralSoulCap)
            return !BlackMageMicroRollout.CanFitCastBeforeWindowEnd(mini.FlareStarCastMs, mini.WindowRemainingMs);

        if (!hasReadyInstantForMovement && ctx.Level >= FireIVLevel && (ctx.Mp ?? 0) >= ctx.NextFireIVCost)
            return !BlackMageMicroRollout.CanFitCastBeforeWindowEnd(mini.FireIVCastMs, mini.WindowRemainingMs);

        if (!hasReadyInstantForMovement && ctx.Level >= DespairLevel && ctx.Level < FlareStarLevel && (ctx.Mp ?? 0) >= DespairMinMp)
        {
            var despairCastMs = FrameQuery.Action(ctx.Frame, Despair.Key)?.CastTimeMs is > 0 and var raw
                ? (int)raw
                : (ctx.HasLeyLinesHaste ? (int)(3_000 * LeyLinesHasteMultiplier) : 3_000);
            return !BlackMageMicroRollout.CanFitCastBeforeWindowEnd(despairCastMs, mini.WindowRemainingMs);
        }

        return false;
    }

    private static ResolverResult SelfOgcd(ActionCatalogEntry action, bool allowIdle = false) =>
        ResolverResult.Execute(IntentBuild.Ogcd(action.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = allowIdle ? OgcdWeavePolicy.AllowIdle : OgcdWeavePolicy.Standard });
}
