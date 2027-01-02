using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

internal sealed partial class BlackMageTracker
{
    /// <summary>移动承诺决策翻转的默认滞回驻留窗口（毫秒）。</summary>
    internal const long CommitmentHysteresisDwellMs = 220L;

    private const CasterMoveCommitmentFlags CommitmentDecisionMask =
        CasterMoveCommitmentFlags.NeedStopBeforeNextCast
        | CasterMoveCommitmentFlags.RequestSlidecastAdvance;

    private bool _hasCommittedPlan;
    private int _commitmentPlanEpoch;
    private CasterMoveCommitmentFlags _lastCommittedDecisionFlags;
    private int _lastCommittedPlannedCastMs;
    private bool _lastCommittedHasPlannedCast;
    private byte _lastCommittedAvailableInstants;
    private bool _lastCommittedWasCasting;
    private uint _lastCommittedCastActionId;
    private long _lastCommittedSampledAtMs = long.MinValue;
    private long _commitmentHysteresisUntilMs = long.MinValue;

    /// <summary>获取最近一次计算得到的零分配移动承诺。</summary>
    internal CasterMoveCommitment LatestCommitment => _latestCommitment;

    /// <summary>获取当前移动承诺计划代次号（仅在实质提交切换时递增）。</summary>
    internal int CommitmentPlanEpoch => _latestCommitment.IsValid ? _commitmentPlanEpoch : 0;

    /// <summary>复位移动承诺滞回驻留与代次状态。</summary>
    internal void ResetCommitmentHysteresis()
    {
        _hasCommittedPlan = false;
        _commitmentPlanEpoch = 0;
        _lastCommittedDecisionFlags = CasterMoveCommitmentFlags.None;
        _lastCommittedPlannedCastMs = 0;
        _lastCommittedHasPlannedCast = false;
        _lastCommittedAvailableInstants = 0;
        _lastCommittedWasCasting = false;
        _lastCommittedCastActionId = 0u;
        _lastCommittedSampledAtMs = long.MinValue;
        _commitmentHysteresisUntilMs = long.MinValue;
    }

    /// <summary>在不改动战斗追踪状态的前提下刷新最新移动承诺（零堆分配，含滞回驻留与代次追踪）。</summary>
    internal CasterMoveCommitment RefreshCommitment(
        ICombatFrame frame,
        byte playerBuffs,
        long dotRemainingMs,
        bool hasAttackTarget)
    {
        if (!_latestCommitment.IsValid && _hasCommittedPlan)
            ResetCommitmentHysteresis();

        var level = frame.Player.Level ?? 0;
        var gcdMs = frame.ExecutionWindow.GcdDurationMs is > 0 and var rawGcd
            ? (int)Math.Clamp(rawGcd, 1_500L, 3_000L)
            : 2_500;
        var gauge = frame.JobGauge?.BlackMage;
        var eval = EvaluateMovementPlan(frame, level, gauge, playerBuffs, dotRemainingMs, gcdMs, hasAttackTarget, in _lastDowntime);
        var isEmergency = frame.WorldHints.CasterMobility.IsAvailable
            && frame.WorldHints.CasterMobility.Regime == CasterMovementRegime.EmergencyBreak;
        var rawCommitment = eval.Commitment;
        _latestCommitment = ApplyCommitmentHysteresis(
            in rawCommitment,
            frame.Header.SampledAtMs,
            frame.Player.IsCasting == true,
            frame.Player.CastActionId ?? 0u,
            isEmergency);
        _planUsesSlidecastChain = eval.UsesSlidecastChain;
        _planSlidecastChainK = eval.SlidecastChainK;
        _planSlidecastCastMs = eval.PlannedSlidecastCastMs;
        _planAllDowntime = eval.AllDowntime;
        return _latestCommitment;
    }

    /// <summary>对移动承诺应用 220ms 滞回驻留并维护 <see cref="CasterMoveCommitment.PlanEpoch"/>。</summary>
    internal CasterMoveCommitment ApplyCommitmentHysteresis(
        in CasterMoveCommitment raw,
        long nowMs,
        bool isCasting,
        uint castActionId,
        bool isEmergency)
    {
        if (!raw.IsValid)
        {
            ResetCommitmentHysteresis();
            return raw;
        }

        if (_lastCommittedSampledAtMs != long.MinValue && nowMs < _lastCommittedSampledAtMs)
            ResetCommitmentHysteresis();

        var rawDecisionFlags = raw.Flags & CommitmentDecisionMask;
        var rawHasPlannedCast = raw.PlannedNextCastMs > 0;

        if (!_hasCommittedPlan)
        {
            _hasCommittedPlan = true;
            _commitmentPlanEpoch = 1;
            _lastCommittedDecisionFlags = rawDecisionFlags;
            _lastCommittedPlannedCastMs = raw.PlannedNextCastMs;
            _lastCommittedHasPlannedCast = rawHasPlannedCast;
            _lastCommittedAvailableInstants = raw.AvailableInstantGcds;
            _lastCommittedWasCasting = isCasting;
            _lastCommittedCastActionId = castActionId;
            _lastCommittedSampledAtMs = nowMs;
            _commitmentHysteresisUntilMs = nowMs + CommitmentHysteresisDwellMs;
            return raw with
            {
                Flags = raw.Flags & ~CasterMoveCommitmentFlags.HysteresisHeld,
                PlanEpoch = _commitmentPlanEpoch,
            };
        }

        var castStarted = isCasting && (!_lastCommittedWasCasting || castActionId != _lastCommittedCastActionId);
        var castCompleted = !isCasting && _lastCommittedWasCasting;
        var instantsDropped = raw.AvailableInstantGcds < _lastCommittedAvailableInstants;
        var immediateTransition = isEmergency || castStarted || castCompleted || instantsDropped;

        var decisionChanged = rawDecisionFlags != _lastCommittedDecisionFlags
            || rawHasPlannedCast != _lastCommittedHasPlannedCast
            || (!isCasting && raw.PlannedNextCastMs != _lastCommittedPlannedCastMs);

        if (!decisionChanged)
        {
            _lastCommittedPlannedCastMs = raw.PlannedNextCastMs;
            _lastCommittedAvailableInstants = raw.AvailableInstantGcds;
            _lastCommittedWasCasting = isCasting;
            _lastCommittedCastActionId = castActionId;
            _lastCommittedSampledAtMs = nowMs;
            if (immediateTransition)
                _commitmentHysteresisUntilMs = long.MinValue;
            return raw with
            {
                Flags = raw.Flags & ~CasterMoveCommitmentFlags.HysteresisHeld,
                PlanEpoch = _commitmentPlanEpoch,
            };
        }

        if (!immediateTransition
            && _commitmentHysteresisUntilMs != long.MinValue
            && nowMs < _commitmentHysteresisUntilMs)
        {
            _lastCommittedAvailableInstants = raw.AvailableInstantGcds;
            _lastCommittedWasCasting = isCasting;
            _lastCommittedCastActionId = castActionId;
            _lastCommittedSampledAtMs = nowMs;
            var heldFlags = (raw.Flags & ~CommitmentDecisionMask)
                | _lastCommittedDecisionFlags
                | CasterMoveCommitmentFlags.HysteresisHeld;
            return raw with
            {
                PlannedNextCastMs = _lastCommittedPlannedCastMs,
                Flags = heldFlags,
                PlanEpoch = _commitmentPlanEpoch,
            };
        }

        _commitmentPlanEpoch = _commitmentPlanEpoch == int.MaxValue ? 1 : _commitmentPlanEpoch + 1;
        _lastCommittedDecisionFlags = rawDecisionFlags;
        _lastCommittedPlannedCastMs = raw.PlannedNextCastMs;
        _lastCommittedHasPlannedCast = rawHasPlannedCast;
        _lastCommittedAvailableInstants = raw.AvailableInstantGcds;
        _lastCommittedWasCasting = isCasting;
        _lastCommittedCastActionId = castActionId;
        _lastCommittedSampledAtMs = nowMs;
        _commitmentHysteresisUntilMs = nowMs + CommitmentHysteresisDwellMs;
        return raw with
        {
            Flags = raw.Flags & ~CasterMoveCommitmentFlags.HysteresisHeld,
            PlanEpoch = _commitmentPlanEpoch,
        };
    }

    /// <summary>评估 <see cref="MovementPlanIntent"/> 的目标可选中感知瞬发需求、k=1..4 滑步链与零分配移动承诺。</summary>
    internal static BlmMovementPlanEval EvaluateMovementPlan(
        ICombatFrame frame,
        byte level,
        BlackMageGauge? gauge,
        byte playerBuffs,
        long dotRemainingMs,
        int gcdMs,
        bool hasAttackTarget,
        in BlackMageDowntimeBudget downtime)
    {
        var plan = frame.WorldHints.MovementPlan;
        var hasValidTarget = plan.IsAvailable ? plan.HasValidTarget : hasAttackTarget;

        var polyglot = gauge?.PolyglotStacks ?? 0;
        var maxPoly = MaxPolyglotForLevel(level);
        var tripleAction = level >= TriplecastLevel ? FrameQuery.Action(frame, Triplecast.Key) : null;
        var tripleCharges = tripleAction?.CurrentCharges ?? 0;
        var swiftActive = (playerBuffs & BlackMagePolicy.BuffSwiftcast) != 0;
        var tripleActive = (playerBuffs & BlackMagePolicy.BuffTriplecast) != 0;
        var tripleActiveStacks = tripleActive
            ? (playerBuffs & BlackMagePolicy.TriplecastStacksMask) >> BlackMagePolicy.TriplecastStacksShift
            : 0;
        var swiftAction = level >= SwiftcastLevel ? FrameQuery.Action(frame, Swiftcast.Key) : null;
        var swiftReady = level >= SwiftcastLevel && !swiftActive && BlackMagePolicy.Ready(frame, Swiftcast);
        var swiftAvail = (swiftActive ? 1 : 0) + (swiftReady ? 1 : 0);
        var tripleStacks = tripleCharges * 3 + tripleActiveStacks;

        var paradoxReady = level >= ParadoxLevel && gauge is { IsParadoxActive: true } ? 1 : 0;
        var f3pReady = (playerBuffs & BlackMagePolicy.BuffFirestarter) != 0 ? 1 : 0;
        var thunderhead = (playerBuffs & BlackMagePolicy.BuffThunderhead) != 0;
        var lowDot = dotRemainingMs <= (long)Math.Round(BlackMageTuning.Active.MoveThunderMaxRemainingMs);
        var thunderUrgent = thunderhead && lowDot ? 1 : 0;
        var nextFireIVCost = (gauge?.UmbralHearts ?? 0) > 0 ? FireIVMpCost : FireIVMpCost * 2;
        var despairReady = level >= FlareStarLevel
            && gauge is { InAstralFire: true } afGauge
            && (frame.Player.CurrentMp ?? 0) >= DespairMinMp
            && ((frame.Player.CurrentMp ?? 0) < nextFireIVCost
                || afGauge.AstralSoulStacks >= AstralSoulCap)
            ? 1
            : 0;

        // 无有效目标时屏蔽全部需目标瞬发 GCD（异言/悖论/火苗/雷/绝望）。
        var maskedPoly = hasValidTarget ? polyglot : 0;
        var maskedParadox = hasValidTarget ? paradoxReady : 0;
        var maskedF3p = hasValidTarget ? f3pReady : 0;
        var maskedThunder = hasValidTarget ? thunderUrgent : 0;
        var maskedDespair = hasValidTarget ? despairReady : 0;

        var availableInstantGcds = (byte)Math.Clamp(
            tripleStacks + swiftAvail + maskedPoly + maskedParadox + maskedF3p + maskedThunder + maskedDespair,
            0,
            255);
        var breakdown = (byte)(
            Math.Clamp(maskedPoly, 0, 3)
            | (Math.Clamp(tripleCharges + (tripleActive ? 1 : 0), 0, 3) << 2)
            | (swiftAvail > 0 ? (1 << 4) : 0)
            | (maskedParadox > 0 ? (1 << 5) : 0)
            | (maskedF3p > 0 ? (1 << 6) : 0)
            | ((maskedThunder > 0 || maskedDespair > 0) ? (1 << 7) : 0));

        // 计算跨上天被动 CD / 通晓回复（仅用于上天后的位移段）；停手起点/时长与储备、倾泻、读条上限同源。
        var postDowntimeRegen = 0.0;
        var dtStart = downtime.IsKnown
            ? (int)Math.Min(int.MaxValue, downtime.NextDowntimeInMs)
            : -1;
        var dtDuration = dtStart >= 0
            ? (int)Math.Min(int.MaxValue, downtime.NextDowntimeDurationMs)
            : 0;
        var dtEnd = dtStart >= 0 && dtDuration > 0 ? (long)dtStart + dtDuration : -1L;
        if (dtStart >= 0 && dtDuration > 0)
        {
            double dtMs = dtDuration;
            var keepingAspect = gauge is { IsEnochianActive: true } aspectGauge
                && (aspectGauge.InAstralFire || aspectGauge.InUmbralIce);
            var polyRegen = keepingAspect
                ? Math.Min(Math.Max(0, maxPoly - polyglot), dtMs / (double)EnochianTimerMs)
                : 0.0;

            var swiftCdMs = swiftAction?.CooldownRemainingMs is > 0 and var scd ? scd : 0L;
            var swiftRegen = level >= SwiftcastLevel && !swiftReady && !swiftActive
                ? (swiftCdMs > 0 ? (dtMs >= swiftCdMs ? 1.0 : 0.0) : Math.Min(1.0, dtMs / 40_000.0))
                : 0.0;

            var maxMissingTriple = level >= TriplecastLevel ? Math.Max(0, 2 - tripleCharges) : 0;
            var tripleRegen = 0.0;
            if (maxMissingTriple > 0)
            {
                var tripleNextCdMs = tripleAction?.NextChargeRemainingMs is > 0 and var tcd
                    ? tcd
                    : (tripleAction?.CooldownRemainingMs is > 0 and var trcd ? trcd : 0L);
                if (tripleNextCdMs > 0)
                {
                    var gained = dtMs >= tripleNextCdMs
                        ? Math.Min(maxMissingTriple, 1 + (int)((dtMs - tripleNextCdMs) / 60_000.0))
                        : 0;
                    tripleRegen = gained * 3.0;
                }
                else
                {
                    tripleRegen = Math.Min(maxMissingTriple, dtMs / 60_000.0) * 3.0;
                }
            }

            postDowntimeRegen = polyRegen + swiftRegen + tripleRegen;
        }

        var hasPlan = plan.IsAvailable && (plan.CurrentlyUntargetable || plan.SegmentCount > 0);
        var anyTargetableSegment = false;
        var hasChosenSeg = false;
        var chosenStartMs = int.MaxValue;
        var chosenDeadlineMs = int.MaxValue;
        var chosenIsContinuous = false;
        var chosenIsSlidecast = false;
        var chosenCastMs = 0;
        byte chosenK = 0;
        var preDtDemand = 0.0;
        var postDtDemand = 0.0;

        if (plan.IsAvailable && plan.SegmentCount > 0 && !plan.CurrentlyUntargetable)
        {
            var mobility = frame.WorldHints.CasterMobility;
            var canRelaxPlannedInstantStop = mobility.IsAvailable
                && mobility.Regime == CasterMovementRegime.PlannedInstant
                && frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.Pyretic
                && frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.Freezing;
            const int snapshotCushionMs = 350;
            for (var i = 0; i < plan.SegmentCount; i++)
            {
                var seg = plan.GetSegment(i);
                if (seg.Probability <= 0f || (seg.Flags & MovementSegmentFlags.OverlapsUntargetable) != 0)
                    continue;

                var isFutureSeg = (seg.Flags & MovementSegmentFlags.IsFutureLookahead) != 0;
                var evalSeg = seg;
                if (!isFutureSeg
                    && canRelaxPlannedInstantStop
                    && (seg.Flags & MovementSegmentFlags.RequiresSprint) == 0
                    && seg.MaxSingleStopMs == 0
                    && seg.DeadlineMs > seg.StartEarliestMs)
                {
                    var physMoveMs = (int)Math.Ceiling(Math.Max(0f, seg.DistanceYalms) / BlackMageContext.PlayerMoveSpeedYps * 1_000.0);
                    var physStopMs = seg.DeadlineMs - seg.StartEarliestMs - physMoveMs - snapshotCushionMs;
                    if (physStopMs > 0)
                    {
                        evalSeg = seg with
                        {
                            MaxSingleStopMs = physStopMs,
                            Flags = seg.Flags & ~MovementSegmentFlags.ContinuousRequired
                        };
                    }
                }

                anyTargetableSegment = true;
                var isContinuous = (evalSeg.Flags & MovementSegmentFlags.ContinuousRequired) != 0
                    || evalSeg.MaxSingleStopMs == 0;
                var segMoveMs = Math.Max(0f, evalSeg.DistanceYalms) / BlackMageContext.PlayerMoveSpeedYps * 1_000.0;
                var segCastMs = 0;
                byte segK = 0;
                var slidecastOk = !isContinuous
                    && TryPlanSlidecastChain(in evalSeg, gcdMs, segMoveMs, out segCastMs, out segK);

                var segInstantGcds = slidecastOk
                    ? 0.0
                    : Math.Max(1.0, Math.Ceiling(segMoveMs / Math.Max(1_500.0, gcdMs)))
                        * Math.Clamp(seg.Probability, 0f, 1f);
                var isPostDt = dtEnd > 0 && seg.StartEarliestMs >= dtEnd;
                if (isPostDt)
                    postDtDemand += segInstantGcds;
                else
                    preDtDemand += segInstantGcds;

                if (!hasChosenSeg
                    || seg.StartEarliestMs < chosenStartMs
                    || (seg.StartEarliestMs == chosenStartMs && seg.DeadlineMs < chosenDeadlineMs))
                {
                    hasChosenSeg = true;
                    chosenStartMs = seg.StartEarliestMs;
                    chosenDeadlineMs = seg.DeadlineMs;
                    chosenIsContinuous = isContinuous;
                    chosenIsSlidecast = slidecastOk;
                    chosenCastMs = slidecastOk ? segCastMs : 0;
                    chosenK = slidecastOk ? segK : (byte)0;
                }
            }
        }

        var allDowntime = hasPlan && (plan.CurrentlyUntargetable || !anyTargetableSegment);
        var netPostDtDemand = Math.Max(0.0, postDtDemand - postDowntimeRegen);
        var totalPlanDemand = allDowntime ? 0 : (int)Math.Ceiling(preDtDemand + netPostDtDemand);

        var llActive = (playerBuffs & BlackMagePolicy.BuffLeyLines) != 0;
        var llInCircle = (playerBuffs & BlackMagePolicy.BuffCircleOfPower) != 0;
        var llRemainingMs = llActive
            ? Math.Max(0L, FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, LeyLinesStatus) ?? 0L)
            : 0L;
        var btlReady = level >= BetweenTheLinesLevel && llActive && !llInCircle && BlackMagePolicy.Ready(frame, BetweenTheLines);
        var retraceReady = level >= RetraceLevel && llActive && !llInCircle && BlackMagePolicy.Ready(frame, Retrace);
        var amReady = level >= AetherialManipulationLevel
            && !frame.WorldHints.ForbiddenDirectionsActive
            && BlackMagePolicy.Ready(frame, AetherialManipulation);

        var flags = CasterMoveCommitmentFlags.IsValid;
        if (amReady || btlReady || retraceReady)
            flags |= CasterMoveCommitmentFlags.CanWeaveTeleport;
        if (btlReady)
            flags |= CasterMoveCommitmentFlags.SelfAnchorReturnReady;
        if (amReady)
            flags |= CasterMoveCommitmentFlags.DashToAllyReady;

        int plannedNextCastMs;
        const int stopFlushMarginMs = 60;
        if (hasChosenSeg)
        {
            if (chosenIsContinuous)
            {
                plannedNextCastMs = 0;
            }
            else if (chosenIsSlidecast)
            {
                plannedNextCastMs = chosenCastMs;
                flags |= CasterMoveCommitmentFlags.RequestSlidecastAdvance | CasterMoveCommitmentFlags.NeedStopBeforeNextCast;
            }
            else
            {
                plannedNextCastMs = 0;
            }
        }
        else if (frame.Player.IsCasting == true)
        {
            plannedNextCastMs = (int)Math.Clamp(frame.Player.CastRemainingMs ?? 0L, 0L, int.MaxValue);
            flags |= CasterMoveCommitmentFlags.RequestSlidecastAdvance | CasterMoveCommitmentFlags.NeedStopBeforeNextCast;
        }
        else
        {
            plannedNextCastMs = (swiftActive || tripleActive) ? 0 : 2_000;
            if (plannedNextCastMs > 0)
            {
                var slidecastRegime = frame.WorldHints.CasterMobility.IsAvailable
                    && frame.WorldHints.CasterMobility.Regime == CasterMovementRegime.SlidecastRatchet;
                if (slidecastRegime || frame.Player.IsMoving == true)
                    flags |= CasterMoveCommitmentFlags.NeedStopBeforeNextCast;
                if (slidecastRegime)
                    flags |= CasterMoveCommitmentFlags.RequestSlidecastAdvance;
            }
        }

        var commitment = new CasterMoveCommitment
        {
            PlannedNextCastMs = plannedNextCastMs,
            StopFlushMarginMs = stopFlushMarginMs,
            SelfAnchorRemainingMs = (int)Math.Clamp(llRemainingMs, 0L, int.MaxValue),
            AvailableInstantGcds = availableInstantGcds,
            InstantGcdBreakdown = breakdown,
            Flags = flags,
            PlanEpoch = 0,
        };

        return new BlmMovementPlanEval(
            HasPlan: hasPlan,
            AllDowntime: allDowntime,
            DemandInstantGcds: totalPlanDemand,
            UsesSlidecastChain: chosenIsSlidecast,
            SlidecastChainK: chosenK,
            PlannedSlidecastCastMs: chosenCastMs,
            Commitment: commitment);
    }

    private static bool TryPlanSlidecastChain(
        in MovementSegment seg,
        int gcdMs,
        double segMoveMs,
        out int candidateCastMs,
        out byte k)
    {
        const int slidecastMs = 450;
        var availableMs = seg.DeadlineMs > seg.StartEarliestMs
            ? seg.DeadlineMs - seg.StartEarliestMs
            : int.MaxValue;

        // 优先零成本 F4(2000ms) 滑步链，其次半读条 AF3 冰三/UI3 火三(1750ms) 滑步链（k = 1..4）。
        if (TryFitSlidecastCandidate(2_000, slidecastMs, seg.MaxSingleStopMs, gcdMs, segMoveMs, availableMs, out k))
        {
            candidateCastMs = 2_000;
            return true;
        }

        if (TryFitSlidecastCandidate(1_750, slidecastMs, seg.MaxSingleStopMs, gcdMs, segMoveMs, availableMs, out k))
        {
            candidateCastMs = 1_750;
            return true;
        }

        candidateCastMs = 0;
        k = 0;
        return false;
    }

    private static bool TryFitSlidecastCandidate(
        int castMs,
        int slidecastMs,
        int maxSingleStopMs,
        int gcdMs,
        double segMoveMs,
        int availableMs,
        out byte k)
    {
        var lockedMs = Math.Max(0, castMs - slidecastMs);
        if (maxSingleStopMs < lockedMs)
        {
            k = 0;
            return false;
        }

        var freeMsPerCast = Math.Min(gcdMs, slidecastMs + Math.Max(0, gcdMs - castMs));
        if (freeMsPerCast <= 0)
        {
            k = 0;
            return false;
        }

        var neededK = segMoveMs <= 0.0 ? 1 : (int)Math.Ceiling(segMoveMs / freeMsPerCast);
        if (neededK is < 1 or > 4)
        {
            k = 0;
            return false;
        }

        var chainDurationMs = (neededK - 1) * gcdMs + lockedMs;
        if (availableMs < chainDurationMs)
        {
            k = 0;
            return false;
        }

        k = (byte)neededK;
        return true;
    }
}
