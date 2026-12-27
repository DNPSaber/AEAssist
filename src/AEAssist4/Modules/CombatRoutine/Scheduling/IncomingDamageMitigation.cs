using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Automation;
using AEAssist4.Framework.Log;
using AEAssist4.Jobs;

namespace AEAssist4.CombatRoutine;

// 调试 RPC 报告候选的触发依据；职业回调仍使用原有请求契约。
internal enum MitigationHintSource : byte { EnemyCast, DamageMarker, BossModRaidwide, BossModTankBuster, TimelineEvent, BossCast }

// 候选保留已核验的目标、施法者以及用于去重的命中时间。
internal readonly record struct IncomingMitigation(MitigationRequest Request, MitigationHintSource Source);

// 候选所属通道：脚本接管匹配按通道校验时间轴事件类别（团伤与死刑互不跨类）。
internal enum MitigationChannel : byte { Aoe, TankBuster }

// 从在线名单、副本时间轴事件、周边 Boss 读条、特效标记与 BMR 提示中选择团减及死刑候选，并跟踪提交与重试。
internal sealed class IncomingDamageMitigation(Func<IReadOnlySet<uint>?>? aoeActions, Func<IReadOnlySet<uint>?>? tankBusterActions,
    DamageMarkerTracker? damageMarkers, Func<IReadOnlyList<TimelineEncounterEvent>?>? timelineEvents = null,
    Func<(TimelineSchedule? Schedule, TimelinePhaseState PhaseState)>? timelineContext = null,
    Func<string?, string, bool>? isMitigationEventCovered = null)
{
    internal const long LeadMs = 3_000;
    internal const long TankBusterLeadMs = 4_500;
    internal const long PhantomLeadMs = 4_000;
    private const long ApplicationMarginMs = 650;
    // 请求命中时刻与时间轴事件命中时刻的容差：已由职业脚本接管的事件不再由自动减伤重复响应。
    private const long ScriptCoveredImpactToleranceMs = 1_200;
    private const long ImpactToleranceMs = 400;
    private const long MarkerCastEarlyToleranceMs = 1_500;
    private const long MarkerCastLateToleranceMs = 2_500;
    private const long RetryDelayMs = 250;
    private readonly List<Reaction> _reactions = [];
    private LogChangeGate _skipLogGate;

    public (IncomingMitigation? TankBuster, IncomingMitigation? Aoe, IncomingMitigation? AllyTankBuster) Find(
        in CombatFrame frame, bool allowAoe, bool allowTankBuster, bool includePartyTargets, long leadMs = LeadMs,
        long? raidwideAtMs = null, long? tankBusterAtMs = null, long tankBusterLeadMs = TankBusterLeadMs,
        ulong tankBusterPlayersMask = 0, long? bmrRaidwideLeadMs = null, long? bmrTankBusterLeadMs = null)
    {
        if (frame.Encounter.InCombat != true)
        {
            Reset();
            return default;
        }
        if (!CanObserve(frame) || frame.Player.IsDead == true)
            return default;

        var now = frame.Header.SampledAtMs;
        for (var i = _reactions.Count - 1; i >= 0; i--)
        {
            var reaction = _reactions[i];
            if (now > reaction.Request.ImpactAtMs + ImpactToleranceMs || now >= reaction.RetryAtMs)
                _reactions.RemoveAt(i);
        }

        var canMitigateTankBuster = allowTankBuster && frame.Player.ObjectId > 0;
        var observeThreats = allowAoe || canMitigateTankBuster;
        var knownAoeActions = observeThreats ? aoeActions?.Invoke() : null;
        var knownTankBusters = observeThreats ? tankBusterActions?.Invoke() : null;
        IReadOnlyList<TimelineEncounterEvent>? globalEvents = null;
        TimelinePhase? activePhase = null;
        TimelinePhaseState activePhaseState = default;
        if (observeThreats)
        {
            if (timelineContext is not null)
            {
                (var schedule, activePhaseState) = timelineContext();
                globalEvents = schedule?.Events;
                activePhase = FindPhase(schedule?.PhaseGraph, activePhaseState.PhaseId);
                if (globalEvents is null && activePhase is null && timelineEvents is not null)
                    globalEvents = timelineEvents();
            }
            else
            {
                globalEvents = timelineEvents?.Invoke();
            }
        }
        var phaseEvents = activePhase?.Events;
        var scriptCoverage = new ScriptCoverage(activePhaseState.PhaseId, activePhaseState.PhaseElapsedMs,
            phaseEvents, globalEvents, isMitigationEventCovered);
        var partyMarker = allowAoe ? damageMarkers?.Party : null;
        var tankMarkers = observeThreats && damageMarkers is not null ? damageMarkers.TankBusters : [];
        const int MaxStackTankMarkers = 32;
        Span<bool> matchedTankMarkers = tankMarkers.Length <= MaxStackTankMarkers
            ? stackalloc bool[tankMarkers.Length]
            : new bool[tankMarkers.Length];
        matchedTankMarkers.Clear();
        Span<ObservedBusterImpact> observedBusters = stackalloc ObservedBusterImpact[16];
        var observedBusterCount = 0;

        IncomingMitigation? earliestTankBuster = null;
        IncomingMitigation? earliestAllyTankBuster = null;
        IncomingMitigation? earliestAoe = null;
        var effectiveBusterLeadMs = canMitigateTankBuster ? Math.Max(leadMs, tankBusterLeadMs) : leadMs;
        var effectiveBmrRaidwideLeadMs = bmrRaidwideLeadMs ?? leadMs;
        var effectiveBmrBusterLeadMs = bmrTankBusterLeadMs ?? effectiveBusterLeadMs;
        var observeBusterLeadMs = Math.Max(leadMs, Math.Max(effectiveBusterLeadMs, effectiveBmrBusterLeadMs));
        var matchBmrBuster = observeThreats && tankBusterAtMs is { } bmrImpact
            && bmrImpact - now > ApplicationMarginMs && bmrImpact - now <= observeBusterLeadMs;
        EntitySnapshot? matchingCast = null;
        var ambiguous = false;
        foreach (ref readonly var enemy in frame.Entities.Span)
        {
            if (enemy is not { ObjectId: > 0, Category: CombatEntityCategory.Hostile, IsHostile: true, IsDead: false,
                    IsDummy: not true, IsCasting: true, CastActionId: > 0 and { } actionId,
                    CastRemainingMs: > ApplicationMarginMs and { } remaining })
                continue;

            var withinAoeWindow = remaining <= leadMs;
            var withinBusterObserveWindow = remaining <= observeBusterLeadMs;
            var withinBusterWindow = remaining <= effectiveBusterLeadMs;
            var timelineEvent = FindTimelineEvent(phaseEvents, globalEvents, activePhaseState.PhaseId, actionId);
            var listedAoe = knownAoeActions?.Contains(actionId) == true;
            var timelineAoe = timelineEvent is { Kind: TimelineEncounterEventKind.Raidwide or TimelineEncounterEventKind.MultiHit
                or TimelineEncounterEventKind.Bleed or TimelineEncounterEventKind.Stack or TimelineEncounterEventKind.Spread };
            var listedBuster = knownTankBusters?.Contains(actionId) == true;
            var timelineBuster = timelineEvent is { Kind: TimelineEncounterEventKind.TankBuster };
            var impactAtMs = now + remaining;
            var request = new MitigationRequest(enemy.ObjectId, actionId, impactAtMs);
            var explicitCastTarget = enemy.CastTargetObjectId ?? 0UL;
            var hasExplicitTarget = explicitCastTarget != 0 && explicitCastTarget != enemy.ObjectId;
            var targetsPartyTank = hasExplicitTarget && IsPartyTank(frame, explicitCastTarget);
            var hasMatchingPartyMarker = partyMarker is { } earlyOrActivePartyMarker
                && MatchesPartyMarker(request, enemy.CastTargetObjectId, earlyOrActivePartyMarker);
            var hasMatchingTankMarker = HasMatchingTankMarker(request, enemy.CastTargetObjectId, hasExplicitTarget, tankMarkers);
            var matchesBmrBusterOnly = tankBusterAtMs is { } bmrTb && SameImpact(impactAtMs, bmrTb)
                && (raidwideAtMs is not { } bmrRw || !SameImpact(impactAtMs, bmrRw))
                && hasExplicitTarget
                && DamageMarkerTracker.IsPartyRecipient(frame, explicitCastTarget);
            var matchesBmrRaidwideOnly = raidwideAtMs is { } bmrRwOnly && SameImpact(impactAtMs, bmrRwOnly)
                && (tankBusterAtMs is not { } bmrTbOnly || !SameImpact(impactAtMs, bmrTbOnly));
            var isConfirmedTankBusterCast = timelineBuster
                || (!timelineAoe && (listedBuster || hasMatchingTankMarker || matchesBmrBusterOnly));
            var isTankBusterCast = isConfirmedTankBusterCast
                || (!timelineAoe && targetsPartyTank && !hasMatchingPartyMarker && !matchesBmrRaidwideOnly);
            var isEffectiveAoe = timelineAoe || (listedAoe && !isTankBusterCast);

            if (isConfirmedTankBusterCast && withinBusterObserveWindow)
                AddObservedBuster(observedBusters, ref observedBusterCount, impactAtMs, isMarkerOnly: false);

            if (!withinAoeWindow && allowAoe && isEffectiveAoe && hasMatchingPartyMarker)
            {
                // 长读条团伤尚未进入 leadMs 减伤窗口时暂缓同机制特效标记单独触发，待读条进入窗口后合并提交。
                partyMarker = null;
            }
            if (!withinAoeWindow && !withinBusterWindow)
                continue;

            if (timelineEvent is not null)
            {
                request = request with
                {
                    DamageType = timelineEvent.DamageType,
                    Severity = timelineEvent.Severity,
                    IsMultiHit = timelineEvent.Kind == TimelineEncounterEventKind.MultiHit
                };
            }

            if (withinBusterObserveWindow && matchBmrBuster && SameImpact(request.ImpactAtMs, tankBusterAtMs!.Value))
            {
                ambiguous |= matchingCast.HasValue;
                matchingCast = enemy;
            }

            if (allowAoe && withinAoeWindow && isEffectiveAoe)
            {
                var source = listedAoe ? MitigationHintSource.EnemyCast : MitigationHintSource.TimelineEvent;
                Consider(in scriptCoverage, WithMatchingPartyMarker(request, enemy.CastTargetObjectId, ref partyMarker), ref earliestAoe, now,
                    MitigationChannel.Aoe, source);
            }

            if (!canMitigateTankBuster || !withinBusterWindow)
                continue;

            var unlistedBossBuster = !listedBuster && !timelineBuster
                && enemy.IsBoss == true && enemy.IsCastInterruptible != true && enemy.InCombat != false
                && !timelineAoe && !hasMatchingPartyMarker && !matchesBmrRaidwideOnly;

            ulong? resolvedTarget = null;
            if (listedBuster || timelineBuster)
            {
                if (enemy.CastTargetObjectId is > 0 and var castTarget
                    && (castTarget == frame.Player.ObjectId || includePartyTargets && DamageMarkerTracker.IsPartyRecipient(frame, castTarget)))
                    resolvedTarget = castTarget;
                else if (enemy.IsBoss == true && (enemy.CastTargetObjectId is null or 0 || enemy.CastTargetObjectId == enemy.ObjectId)
                    && enemy.CurrentTargetObjectId is > 0 and var aggroTarget
                    && (aggroTarget == frame.Player.ObjectId && IsTankMember(frame.Player.Role, frame.Player.JobId)
                        || includePartyTargets && IsPartyTank(frame, aggroTarget)))
                    resolvedTarget = aggroTarget;
            }
            else if (unlistedBossBuster
                && enemy.CastTargetObjectId is > 0 and var bossTarget
                && bossTarget != enemy.ObjectId
                && (bossTarget == frame.Player.ObjectId && IsTankMember(frame.Player.Role, frame.Player.JobId)
                    || includePartyTargets && IsPartyTank(frame, bossTarget)))
            {
                resolvedTarget = bossTarget;
            }

            if (resolvedTarget is { } target)
            {
                var buster = request with { TargetObjectId = target };
                for (var i = 0; i < tankMarkers.Length; i++)
                {
                    if (!MatchesTankMarker(buster, target, tankMarkers[i]))
                        continue;
                    matchedTankMarkers[i] = true;
                    buster = WithMarker(buster, tankMarkers[i]);
                    break;
                }
                var busterSource = listedBuster ? MitigationHintSource.EnemyCast
                    : timelineBuster ? MitigationHintSource.TimelineEvent
                    : MitigationHintSource.BossCast;
                ref var earliest = ref (target == frame.Player.ObjectId ? ref earliestTankBuster : ref earliestAllyTankBuster);
                Consider(in scriptCoverage, buster, ref earliest, now, MitigationChannel.TankBuster, busterSource);
            }
        }
        if (activePhaseState.PhaseId is { } activePhaseId && observeThreats)
        {
            var primaryBoss = FindPrimaryBoss(in frame);
            ObservePhaseTimelineEvents(
                in frame, in scriptCoverage, phaseEvents, requirePhaseMatch: false, activePhaseId, activePhaseState.PhaseElapsedMs,
                now, allowAoe, canMitigateTankBuster, includePartyTargets, leadMs, effectiveBusterLeadMs, observeBusterLeadMs,
                primaryBoss, tankMarkers, matchedTankMarkers, ref partyMarker,
                observedBusters, ref observedBusterCount,
                ref earliestTankBuster, ref earliestAllyTankBuster, ref earliestAoe);
            ObservePhaseTimelineEvents(
                in frame, in scriptCoverage, globalEvents, requirePhaseMatch: true, activePhaseId, activePhaseState.PhaseElapsedMs,
                now, allowAoe, canMitigateTankBuster, includePartyTargets, leadMs, effectiveBusterLeadMs, observeBusterLeadMs,
                primaryBoss, tankMarkers, matchedTankMarkers, ref partyMarker,
                observedBusters, ref observedBusterCount,
                ref earliestTankBuster, ref earliestAllyTankBuster, ref earliestAoe);
        }
        for (var i = 0; i < tankMarkers.Length; i++)
        {
            if (matchedTankMarkers[i])
                continue;
            var marker = tankMarkers[i];
            AddObservedBuster(observedBusters, ref observedBusterCount, marker.ImpactAtMs, isMarkerOnly: true);
            if (!canMitigateTankBuster)
                continue;
            if (marker.TargetObjectId == frame.Player.ObjectId)
                Consider(in scriptCoverage, marker, ref earliestTankBuster, now, MitigationChannel.TankBuster);
            // 特效标记没有可核对的读条受击目标：队友死刑保护只对坦克队友生效，避免单体圆 AoE 等标记误让奶妈/输出吃到支援减。
            else if (includePartyTargets && IsPartyTank(frame, marker.TargetObjectId))
                Consider(in scriptCoverage, marker, ref earliestAllyTankBuster, now, MitigationChannel.TankBuster);
        }
        if (partyMarker is { } party)
            Consider(in scriptCoverage, party, ref earliestAoe, now, MitigationChannel.Aoe);
        // 优先使用 BMR 提供的死刑受击人位掩码（支持无读条死刑精准识别）；无位掩码时回退到唯一敌方读条反推。
        if (tankBusterPlayersMask != 0UL && tankBusterAtMs is { } bmrTbImpact
            && bmrTbImpact - now > ApplicationMarginMs && bmrTbImpact - now <= effectiveBmrBusterLeadMs)
        {
            var matchedAnyRecipient = false;
            var casterId = !ambiguous && matchingCast is { } mc ? mc.ObjectId : 0UL;
            var actionId = !ambiguous && matchingCast is { CastActionId: { } ma } ? ma : 0u;
            var playerMatchesMask = false;
            if (frame.Player.ObjectId != 0)
            {
                var foundPlayerInParty = false;
                foreach (ref readonly var member in frame.Party.Span)
                {
                    if (member.ObjectId != frame.Player.ObjectId)
                        continue;
                    foundPlayerInParty = true;
                    if (member.Slot is >= 1 and <= 64)
                        playerMatchesMask = ((tankBusterPlayersMask >> (member.Slot - 1)) & 1UL) != 0;
                    break;
                }
                if (!foundPlayerInParty)
                    playerMatchesMask = (tankBusterPlayersMask & 1UL) != 0;
            }
            if (playerMatchesMask)
            {
                matchedAnyRecipient = true;
                if (canMitigateTankBuster)
                {
                    var selfBuster = new MitigationRequest(casterId, actionId, bmrTbImpact) { TargetObjectId = frame.Player.ObjectId };
                    if (earliestTankBuster is not { } localSelfBuster
                        || localSelfBuster.Request.TargetObjectId != frame.Player.ObjectId
                        || !SameImpact(selfBuster.ImpactAtMs, localSelfBuster.Request.ImpactAtMs))
                        Consider(in scriptCoverage, selfBuster, ref earliestTankBuster, now, MitigationChannel.TankBuster,
                            MitigationHintSource.BossModTankBuster);
                }
            }

            ulong? allyTargetId = null;
            ulong firstLivingAllyId = 0UL;
            foreach (ref readonly var member in frame.Party.Span)
            {
                if (member.ObjectId == 0 || member.ObjectId == frame.Player.ObjectId
                    || member.IsDead != false || member.IsTargetable == false
                    || member.Slot is < 1 or > 64 || (tankBusterPlayersMask & (1UL << (member.Slot - 1))) == 0)
                    continue;
                matchedAnyRecipient = true;
                if (firstLivingAllyId == 0UL)
                    firstLivingAllyId = member.ObjectId;
                if (member.Role == JobRole.Tank)
                {
                    allyTargetId = member.ObjectId;
                    break;
                }
            }
            allyTargetId ??= firstLivingAllyId != 0UL ? firstLivingAllyId : null;
            if (canMitigateTankBuster && includePartyTargets && allyTargetId is { } bmrAllyId)
            {
                var allyBuster = new MitigationRequest(casterId, actionId, bmrTbImpact) { TargetObjectId = bmrAllyId };
                if (earliestAllyTankBuster is not { } localAllyBuster
                    || localAllyBuster.Request.TargetObjectId != bmrAllyId
                    || !SameImpact(allyBuster.ImpactAtMs, localAllyBuster.Request.ImpactAtMs))
                    Consider(in scriptCoverage, allyBuster, ref earliestAllyTankBuster, now, MitigationChannel.TankBuster,
                        MitigationHintSource.BossModTankBuster);
            }

            if (matchedAnyRecipient && (actionId == 0 || knownAoeActions?.Contains(actionId) != true))
                AddObservedBuster(observedBusters, ref observedBusterCount, bmrTbImpact, isMarkerOnly: false);
        }
        else if (!ambiguous && matchingCast is { CastTargetObjectId: > 0 and var bmrTarget,
                CastActionId: { } bmrAction, CastRemainingMs: { } bmrRemaining } caster
            && bmrTarget != caster.ObjectId
            && DamageMarkerTracker.IsPartyRecipient(frame, bmrTarget))
        {
            var bmrCastImpactAtMs = now + bmrRemaining;
            if (knownAoeActions?.Contains(bmrAction) != true || IsPartyTank(frame, bmrTarget))
                AddObservedBuster(observedBusters, ref observedBusterCount, bmrCastImpactAtMs, isMarkerOnly: false);

            if (canMitigateTankBuster
                && bmrRemaining <= effectiveBmrBusterLeadMs
                && tankBusterAtMs!.Value - now <= effectiveBmrBusterLeadMs
                && knownTankBusters?.Contains(bmrAction) != true
                && knownAoeActions?.Contains(bmrAction) != true
                && (bmrTarget == frame.Player.ObjectId
                    || includePartyTargets && IsPartyTank(frame, bmrTarget)))
            {
                var buster = new MitigationRequest(caster.ObjectId, bmrAction, bmrCastImpactAtMs) { TargetObjectId = bmrTarget };
                ref var earliest = ref (bmrTarget == frame.Player.ObjectId ? ref earliestTankBuster : ref earliestAllyTankBuster);
                if (earliest is not { } localBuster || localBuster.Request.TargetObjectId != bmrTarget
                    || !SameImpact(buster.ImpactAtMs, localBuster.Request.ImpactAtMs))
                    Consider(in scriptCoverage, buster, ref earliest, now, MitigationChannel.TankBuster,
                        MitigationHintSource.BossModTankBuster);
            }
        }
        // BMR 只给出命中时间。相近的本地读条或标记保留其来源信息，供职业选择定向减伤。
        if (allowAoe && raidwideAtMs is { } impact
            && impact - now > ApplicationMarginMs
            && impact - now <= effectiveBmrRaidwideLeadMs
            && (earliestAoe is not { } local || !SameImpact(impact, local.Request.ImpactAtMs))
            && !MatchesObservedBuster(impact, observedBusters[..observedBusterCount]))
            Consider(in scriptCoverage, new MitigationRequest(0, 0, impact), ref earliestAoe, now, MitigationChannel.Aoe,
                MitigationHintSource.BossModRaidwide);
        return (earliestTankBuster, earliestAoe, earliestAllyTankBuster);
    }

    // 候选对应的机制是否已被职业时间轴脚本的 mit.* 监听接管：按通道校事件类别、按阶段过滤全局事件、动作（含别名）与命中时刻匹配。
    private static bool IsScriptCovered(in ScriptCoverage coverage, MitigationRequest request, long now, MitigationChannel channel)
    {
        if (coverage.IsCovered is not { } isCovered || coverage.PhaseId is not { Length: > 0 } phaseId)
            return false;

        return MatchesScriptCoveredEvent(request, phaseId, coverage.PhaseElapsedMs, now, coverage.PhaseEvents,
                   requirePhaseMatch: false, channel, isCovered)
               || MatchesScriptCoveredEvent(request, phaseId, coverage.PhaseElapsedMs, now, coverage.GlobalEvents,
                   requirePhaseMatch: true, channel, isCovered);
    }

    private static bool MatchesScriptCoveredEvent(
        MitigationRequest request,
        string phaseId,
        long phaseElapsedMs,
        long now,
        IReadOnlyList<TimelineEncounterEvent>? events,
        bool requirePhaseMatch,
        MitigationChannel channel,
        Func<string?, string, bool> isCovered)
    {
        if (events is null)
            return false;

        var enemyActionId = request.EnemyActionId;
        var remainingMs = request.ImpactAtMs - now;
        for (var i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            if (!IsChannelEventKind(ev.Kind, channel))
                continue;
            if (requirePhaseMatch && !string.Equals(ev.PhaseId, phaseId, StringComparison.Ordinal))
                continue;
            if (enemyActionId != 0
                && ev.ActionId != enemyActionId
                && !ContainsActionAlias(ev, enemyActionId))
                continue;
            var expectedRemainingMs = ev.ImpactAtMs - phaseElapsedMs;
            if (expectedRemainingMs - remainingMs > ScriptCoveredImpactToleranceMs
                || remainingMs - expectedRemainingMs > ScriptCoveredImpactToleranceMs)
                continue;
            if (isCovered(phaseId, ev.Id))
                return true;
        }

        return false;
    }

    private static bool IsChannelEventKind(TimelineEncounterEventKind kind, MitigationChannel channel) =>
        channel == MitigationChannel.Aoe
            ? kind is TimelineEncounterEventKind.Raidwide or TimelineEncounterEventKind.MultiHit
                or TimelineEncounterEventKind.Bleed or TimelineEncounterEventKind.Stack or TimelineEncounterEventKind.Spread
            : kind == TimelineEncounterEventKind.TankBuster;

    private static bool ContainsActionAlias(in TimelineEncounterEvent ev, uint actionId)
    {
        var aliases = ev.ActionIds;
        for (var i = 0; i < aliases.Count; i++)
        {
            if (aliases[i] == actionId)
                return true;
        }
        return false;
    }

    private void ObservePhaseTimelineEvents(
        in CombatFrame frame,
        in ScriptCoverage coverage,
        IReadOnlyList<TimelineEncounterEvent>? events,
        bool requirePhaseMatch,
        string activePhaseId,
        long phaseElapsedMs,
        long now,
        bool allowAoe,
        bool canMitigateTankBuster,
        bool includePartyTargets,
        long leadMs,
        long effectiveBusterLeadMs,
        long observeBusterLeadMs,
        EntitySnapshot? primaryBoss,
        ReadOnlySpan<MitigationRequest> tankMarkers,
        Span<bool> matchedTankMarkers,
        ref MitigationRequest? partyMarker,
        Span<ObservedBusterImpact> observedBusters,
        ref int observedBusterCount,
        ref IncomingMitigation? earliestTankBuster,
        ref IncomingMitigation? earliestAllyTankBuster,
        ref IncomingMitigation? earliestAoe)
    {
        if (events is null || events.Count == 0)
            return;

        for (var index = 0; index < events.Count; index++)
        {
            var ev = events[index];
            if (requirePhaseMatch && !string.Equals(ev.PhaseId, activePhaseId, StringComparison.Ordinal))
                continue;
            var qualifies = ev.Severity >= TimelineEventSeverity.High
                || (ev.Severity == TimelineEventSeverity.Medium && ev.Kind is TimelineEncounterEventKind.Raidwide or TimelineEncounterEventKind.MultiHit);
            if (!qualifies)
                continue;
            if (HasMatchingActiveCast(in frame, ev))
                continue;

            var remainingToImpact = ev.ImpactAtMs - phaseElapsedMs;
            if (remainingToImpact <= ApplicationMarginMs)
                continue;

            if (ev.Kind is TimelineEncounterEventKind.Raidwide or TimelineEncounterEventKind.MultiHit
                or TimelineEncounterEventKind.Bleed or TimelineEncounterEventKind.Stack or TimelineEncounterEventKind.Spread)
            {
                if (!allowAoe || remainingToImpact > leadMs)
                    continue;
                var request = new MitigationRequest(primaryBoss?.ObjectId ?? 0UL, ev.ActionId, now + remainingToImpact)
                {
                    DamageType = ev.DamageType,
                    Severity = ev.Severity,
                    IsMultiHit = ev.Kind == TimelineEncounterEventKind.MultiHit
                };
                Consider(in coverage, WithMatchingPartyMarker(request, null, ref partyMarker), ref earliestAoe, now, MitigationChannel.Aoe,
                    MitigationHintSource.TimelineEvent);
            }
            else if (ev.Kind == TimelineEncounterEventKind.TankBuster && remainingToImpact <= observeBusterLeadMs)
            {
                AddObservedBuster(observedBusters, ref observedBusterCount, now + remainingToImpact, isMarkerOnly: false);
                if (!canMitigateTankBuster || remainingToImpact > effectiveBusterLeadMs)
                    continue;
                if (primaryBoss is not { CurrentTargetObjectId: > 0 and var aggroTarget } boss)
                {
                    EmitSkip(now, "no_boss_target", ev.ActionId, 0UL);
                    continue;
                }
                if (!(aggroTarget == frame.Player.ObjectId && IsTankMember(frame.Player.Role, frame.Player.JobId)
                        || includePartyTargets && IsPartyTank(frame, aggroTarget)))
                {
                    EmitSkip(now, "non_tank_target", ev.ActionId, aggroTarget);
                    continue;
                }

                var buster = new MitigationRequest(boss.ObjectId, ev.ActionId, now + remainingToImpact)
                {
                    TargetObjectId = aggroTarget,
                    DamageType = ev.DamageType,
                    Severity = ev.Severity
                };
                for (var i = 0; i < tankMarkers.Length; i++)
                {
                    if (!MatchesTankMarker(buster, aggroTarget, tankMarkers[i]))
                        continue;
                    matchedTankMarkers[i] = true;
                    buster = WithMarker(buster, tankMarkers[i]);
                    break;
                }
                ref var earliest = ref (aggroTarget == frame.Player.ObjectId ? ref earliestTankBuster : ref earliestAllyTankBuster);
                Consider(in coverage, buster, ref earliest, now, MitigationChannel.TankBuster, MitigationHintSource.TimelineEvent);
            }
        }
    }

    private static EntitySnapshot? FindPrimaryBoss(in CombatFrame frame)
    {
        EntitySnapshot? fallback = null;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity is not { ObjectId: > 0, Category: CombatEntityCategory.Hostile, IsHostile: true, IsDead: false, IsDummy: not true })
                continue;
            if (entity.IsBoss == true)
                return entity;
            if (fallback is null && entity.CurrentTargetObjectId is > 0)
                fallback = entity;
        }
        return fallback;
    }

    private static bool HasMatchingActiveCast(in CombatFrame frame, TimelineEncounterEvent ev)
    {
        if (ev.ActionId == 0 && ev.ActionIds.Count == 0)
            return false;
        foreach (ref readonly var enemy in frame.Entities.Span)
        {
            if (enemy is { ObjectId: > 0, Category: CombatEntityCategory.Hostile, IsHostile: true, IsDead: false,
                    IsDummy: not true, IsCasting: true, CastActionId: > 0 and { } castActionId }
                && ev.MatchesActionId(castActionId))
                return true;
        }
        return false;
    }

    private static TimelinePhase? FindPhase(TimelinePhaseGraph? graph, string? phaseId)
    {
        if (graph is null || string.IsNullOrEmpty(phaseId))
            return null;
        var phases = graph.Phases;
        for (var i = 0; i < phases.Count; i++)
        {
            if (string.Equals(phases[i].Id, phaseId, StringComparison.Ordinal))
                return phases[i];
        }
        return null;
    }

    private static TimelineEncounterEvent? FindTimelineEvent(
        IReadOnlyList<TimelineEncounterEvent>? phaseEvents,
        IReadOnlyList<TimelineEncounterEvent>? globalEvents,
        string? phaseId,
        uint actionId)
    {
        if (actionId == 0)
            return null;
        if (phaseEvents is not null)
        {
            for (var i = 0; i < phaseEvents.Count; i++)
            {
                var item = phaseEvents[i];
                if (item.MatchesActionId(actionId))
                    return item;
            }
        }
        if (globalEvents is not null)
        {
            for (var i = 0; i < globalEvents.Count; i++)
            {
                var item = globalEvents[i];
                if ((item.PhaseId is null || (phaseId is not null && string.Equals(item.PhaseId, phaseId, StringComparison.Ordinal)))
                    && item.MatchesActionId(actionId))
                    return item;
            }
        }
        return null;
    }

    private static bool IsTankMember(JobRole? role, JobId? jobId) =>
        role == JobRole.Tank
        || jobId is JobId.Gladiator or JobId.Marauder or JobId.Paladin or JobId.Warrior or JobId.DarkKnight or JobId.Gunbreaker;

    internal static bool IsPartyTank(in CombatFrame frame, ulong target)
    {
        if (target == 0)
            return false;
        if (target == frame.Player.ObjectId)
            return IsTankMember(frame.Player.Role, frame.Player.JobId);
        foreach (ref readonly var member in frame.Party.Span)
            if (member.ObjectId == target && member.IsDead != true && IsTankMember(member.Role, member.JobId))
                return true;
        return false;
    }

    private static bool HasMatchingTankMarker(
        MitigationRequest cast,
        ulong? castTarget,
        bool hasExplicitTarget,
        ReadOnlySpan<MitigationRequest> tankMarkers)
    {
        for (var i = 0; i < tankMarkers.Length; i++)
        {
            var marker = tankMarkers[i];
            if (hasExplicitTarget)
            {
                if (MatchesTankMarker(cast, castTarget!.Value, marker))
                    return true;
            }
            else if ((castTarget is null or 0 || castTarget == cast.CasterObjectId)
                && MatchesCastAndMarkerImpact(cast.ImpactAtMs, marker.ImpactAtMs))
            {
                return true;
            }
        }
        return false;
    }

    private static void AddObservedBuster(
        Span<ObservedBusterImpact> buffer,
        ref int count,
        long impactAtMs,
        bool isMarkerOnly)
    {
        if (count >= buffer.Length)
            return;
        buffer[count++] = new(impactAtMs, isMarkerOnly);
    }

    private static bool MatchesObservedBuster(long impactAtMs, ReadOnlySpan<ObservedBusterImpact> buffer)
    {
        for (var i = 0; i < buffer.Length; i++)
        {
            var entry = buffer[i];
            if (entry.IsMarkerOnly
                ? MatchesCastAndMarkerImpact(impactAtMs, entry.ImpactAtMs)
                : SameImpact(impactAtMs, entry.ImpactAtMs))
            {
                return true;
            }
        }
        return false;
    }

    internal static bool CanObserve(in CombatFrame frame) =>
        frame.Encounter is { InCombat: true, IsPvp: false }
        && (frame.Encounter.DutyState == DutyState.InProgress
            || frame.Encounter.DutyState != DutyState.Complete && OccultCrescentActionRules.InOccultCrescent(frame.Header.TerritoryId));

    // 本次 Find 期间的脚本接管上下文；无接管判定函数或当前不在阶段内时 IsScriptCovered 直接返回 false。
    private readonly struct ScriptCoverage(string? phaseId, long phaseElapsedMs,
        IReadOnlyList<TimelineEncounterEvent>? phaseEvents,
        IReadOnlyList<TimelineEncounterEvent>? globalEvents,
        Func<string?, string, bool>? isCovered)
    {
        public string? PhaseId { get; } = phaseId;
        public long PhaseElapsedMs { get; } = phaseElapsedMs;
        public IReadOnlyList<TimelineEncounterEvent>? PhaseEvents { get; } = phaseEvents;
        public IReadOnlyList<TimelineEncounterEvent>? GlobalEvents { get; } = globalEvents;
        public Func<string?, string, bool>? IsCovered { get; } = isCovered;
    }

    private void Consider(in ScriptCoverage coverage, MitigationRequest candidate, ref IncomingMitigation? earliest, long now,
        MitigationChannel channel, MitigationHintSource? source = null)
    {
        if (IsScriptCovered(in coverage, candidate, now, channel))
        {
            EmitSkip(now, "script_covered", candidate.EnemyActionId, candidate.TargetObjectId);
            return;
        }
        if (Deadline(candidate) <= now)
        {
            EmitSkip(now, "deadline_passed", candidate.EnemyActionId, candidate.TargetObjectId);
            return;
        }
        if (IsEarlier(candidate, earliest?.Request) && !AlreadyRequested(candidate))
            earliest = new(candidate, source ?? (candidate.MarkerKind != DamageMarkerKind.None
                ? MitigationHintSource.DamageMarker : MitigationHintSource.EnemyCast));
    }

    internal void LogSkip(long now, string reason, uint enemyActionId, ulong targetObjectId)
        => EmitSkip(now, reason, enemyActionId, targetObjectId);

    private void EmitSkip(long now, string reason, uint enemyActionId, ulong targetObjectId)
    {
        if (!CombatLog.IsActive)
            return;
        var key = HashCode.Combine(reason, enemyActionId, targetObjectId);
        if (!_skipLogGate.ShouldLog(key, now, 2_000, out var suppressed))
            return;
        CombatLog.Debug(
            CombatLogCategory.Req,
            "req.mit.skip",
            nameof(IncomingDamageMitigation),
            null,
            CombatLog.Field("reason", reason),
            CombatLog.Field("enemyActionId", enemyActionId),
            CombatLog.Field("targetId", targetObjectId),
            CombatLog.Field("suppressed", suppressed));
    }

    // 团伤读条常以施法者自身或空目标读条，同时向小队成员挂分摊/分散标记；按受击波次合并为单条请求。
    private static MitigationRequest WithMatchingPartyMarker(MitigationRequest cast, ulong? castTarget, ref MitigationRequest? marker)
    {
        if (marker is not { } observed || !MatchesPartyMarker(cast, castTarget, observed))
            return cast;
        marker = null;
        return WithMarker(cast, observed);
    }

    private static bool MatchesPartyMarker(MitigationRequest cast, ulong? castTarget, MitigationRequest marker) =>
        (castTarget == marker.MarkerTargetObjectId || castTarget is null or 0 || castTarget == cast.CasterObjectId)
        && MatchesCastAndMarkerImpact(cast.ImpactAtMs, marker.ImpactAtMs);

    private static bool MatchesTankMarker(MitigationRequest cast, ulong target, MitigationRequest marker) =>
        target == marker.MarkerTargetObjectId && MatchesCastAndMarkerImpact(cast.ImpactAtMs, marker.ImpactAtMs);

    private static bool SameImpact(long first, long second) => Math.Abs(first - second) <= ImpactToleranceMs;

    // 伤害特效标记无原始施法时长（固定按 EstimatedLeadMs=3000ms 估算），与长/短读条匹配时放宽时间窗。
    private static bool MatchesCastAndMarkerImpact(long castImpactAtMs, long markerImpactAtMs)
    {
        var delta = castImpactAtMs - markerImpactAtMs;
        return delta >= -MarkerCastEarlyToleranceMs && delta <= MarkerCastLateToleranceMs;
    }

    private static MitigationRequest WithMarker(MitigationRequest cast, MitigationRequest marker) =>
        cast with { MarkerKind = marker.MarkerKind, MarkerTargetObjectId = marker.MarkerTargetObjectId };

    private static bool IsEarlier(MitigationRequest request, MitigationRequest? selected)
        => selected is not { } best || request.ImpactAtMs < best.ImpactAtMs
            || request.ImpactAtMs == best.ImpactAtMs && request.CasterObjectId != 0
                && (best.CasterObjectId == 0 || request.CasterObjectId < best.CasterObjectId);

    public static long Deadline(MitigationRequest request) => request.ImpactAtMs - ApplicationMarginMs;

    public void Record(MitigationRequest request, AttemptId? attempt, long now, bool isPreparation = false) =>
        _reactions.Add(new(request, attempt, attempt is null ? now + RetryDelayMs : long.MaxValue, isPreparation));

    public void Confirm(AttemptId attempt, long now)
    {
        for (var i = 0; i < _reactions.Count; i++)
        {
            var reaction = _reactions[i];
            // 客户端确认动作后，给状态下发留出短窗口，再允许作者判断下一步。
            if (reaction.IsPreparation && reaction.Attempt == attempt)
                _reactions[i] = reaction with { Attempt = null, RetryAtMs = now + RetryDelayMs };
        }
    }

    public void Reject(AttemptId attempt, long now)
    {
        for (var i = 0; i < _reactions.Count; i++)
        {
            var reaction = _reactions[i];
            if (reaction.Attempt == attempt)
                _reactions[i] = reaction with { Attempt = null, RetryAtMs = now + RetryDelayMs };
        }
    }

    public void Reset()
    {
        _reactions.Clear();
        _skipLogGate.Reset();
    }

    private bool AlreadyRequested(MitigationRequest request)
    {
        for (var i = 0; i < _reactions.Count; i++)
        {
            var reaction = _reactions[i];
            if (reaction.Request.TargetObjectId != request.TargetObjectId)
                continue;

            if (request.CasterObjectId != 0 && IsMarkerOnly(reaction.Request)
                && MatchesCastAndMarkerImpact(request.ImpactAtMs, reaction.Request.ImpactAtMs))
            {
                // 标记先触发后真实长读条进入窗口：将已记录反应的命中时间推进到真实读条落地时刻，防止标记估算到期后二次触发。
                _reactions[i] = reaction with
                {
                    Request = reaction.Request with
                    {
                        CasterObjectId = request.CasterObjectId,
                        EnemyActionId = request.EnemyActionId,
                        ImpactAtMs = Math.Max(reaction.Request.ImpactAtMs, request.ImpactAtMs)
                    }
                };
                return true;
            }

            if (IsMarkerOnly(request) && reaction.Request.CasterObjectId != 0
                && MatchesCastAndMarkerImpact(reaction.Request.ImpactAtMs, request.ImpactAtMs))
            {
                return true;
            }

            if (SameImpact(reaction.Request.ImpactAtMs, request.ImpactAtMs))
            {
                if (request.CasterObjectId != 0 && reaction.Request.CasterObjectId == request.CasterObjectId
                    && reaction.Request.EnemyActionId == request.EnemyActionId
                    || request.MarkerKind != DamageMarkerKind.None && reaction.Request.MarkerKind != DamageMarkerKind.None
                    || IsRaidwidePrediction(request) || IsRaidwidePrediction(reaction.Request))
                {
                    return true;
                }

                if (reaction.Request.MarkerKind == DamageMarkerKind.None && request.MarkerKind == DamageMarkerKind.None
                    && reaction.Request.EnemyActionId == request.EnemyActionId
                    && (reaction.Request.CasterObjectId == request.CasterObjectId
                        || reaction.Request.CasterObjectId == 0
                        || request.CasterObjectId == 0))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static bool IsCastOnly(MitigationRequest request) =>
        request.CasterObjectId != 0 && request.MarkerKind == DamageMarkerKind.None;

    private static bool IsMarkerOnly(MitigationRequest request) =>
        request.CasterObjectId == 0 && request.MarkerKind != DamageMarkerKind.None;

    private static bool IsRaidwidePrediction(MitigationRequest request) =>
        request is { TargetObjectId: 0, CasterObjectId: 0, EnemyActionId: 0, MarkerKind: DamageMarkerKind.None };

    /// <summary>
    /// 计算叠加技能生效延迟（application delay）后的有效减伤余量（毫秒）。
    /// 未传入自定义委托时默认查询 <see cref="ActionApplicationDelayCatalog.TryGetApplicationDelaySec"/>。
    /// </summary>
    internal static long ComputeEffectiveApplicationMarginMs(
        uint actionId,
        long baseMarginMs,
        Func<uint, long>? getActionApplicationDelayMs = null)
    {
        var baseVal = Math.Max(0L, baseMarginMs);
        if (actionId == 0u)
            return baseVal;
        var extraDelay = getActionApplicationDelayMs is not null
            ? getActionApplicationDelayMs(actionId)
            : (ActionApplicationDelayCatalog.TryGetApplicationDelaySec(actionId, out var delaySec) && delaySec > 0f
                ? (long)MathF.Round(delaySec * 1000f)
                : 0L);
        return extraDelay > 0L ? baseVal + extraDelay : baseVal;
    }

    // 用预计结束时间区分同一敌人连续读同一个技能；容忍采样时钟与读条读数的误差。
    private readonly record struct Reaction(MitigationRequest Request, AttemptId? Attempt, long RetryAtMs, bool IsPreparation);

    private readonly record struct ObservedBusterImpact(long ImpactAtMs, bool IsMarkerOnly);
}
