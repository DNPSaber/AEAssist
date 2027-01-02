using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.WhiteMageAI.WhiteMagePolicy;
using static AEAssist4.Jobs.WhiteMage.WhiteMageActions;
using static AEAssist4.Jobs.WhiteMage.WhiteMageJobFacts;

namespace AEAssist.ACR.WhiteMageAI;

/// <summary>由血线、在途持续治疗、时间轴前瞻与覆盖决定治疗优先级，团伤减伤走宿主的伤害机制回调。</summary>
internal sealed class WhiteMageHealing
{
    internal const int CriticalHp = 25;
    private const int EmergencyGcdHp = 35;
    private const int CureIIHp = 25;
    private const int CureIIWithoutLilyHp = 50;
    private const int SolaceHp = 35;
    private const int CriticalGroupHp = 45;
    private const int SingleSupportHp = 55;
    private const int GroupGcdHp = 65;
    internal const int GroupAbilityHp = 80;
    internal const int GroupSize = 3;
    private const long BellExpiringMs = 2_500;
    private const byte CaressLevel = 100;

    // 限制等待前置状态、动画锁及提交确认的总时间，避免异常时卡住循环。
    private const long CaressTimeoutMs = 2_500;

    // 标记减伤与治疗前瞻可能在不同穿插窗口发现同一波伤害。
    private Preplacement? _asylum;
    private Preplacement? _bell;

    public WhiteMageStackPlenary StackPlenary { get; } = new();

    public void Reset()
    {
        StackPlenary.Reset();
        _asylum = null;
        _bell = null;
    }

    // 与宿主合并标记和读条的 400ms 容差一致。纯标记没有动作 ID，只能按落点关联。
    private readonly record struct Preplacement(uint EnemyActionId, long ImpactAtMs, ActionCatalogKey Skill, uint Status)
    {
        public bool Covers(ICombatFrame frame, uint actionId, long impactAtMs)
        {
            if ((EnemyActionId != 0 && actionId != 0 && EnemyActionId != actionId)
                || Math.Abs(ImpactAtMs - impactAtMs) > 400)
                return false;

            // 返回意图不代表成功施放。远处的庇护所可能不覆盖自己，此时以技能冷却为准。
            return FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, Status) > 0
                || FrameQuery.Action(frame, Skill) is { CooldownRemainingMs: > 0 } or { IsOffCooldown: false };
        }
    }

    public static ResolverResult? Gcd(
        ICombatFrame frame,
        HealerPartySnapshot party,
        WhiteMageGauge? gauge,
        bool emergencyOnly,
        AcrTimelineView? timeline = null,
        long timelineNowMs = 0)
    {
        var hasLily = frame.Player.Level >= LilyLevel && gauge is { Lily: > 0 };

        // 暗骑「死而不僵」列为最高优先级单奶急救，优先于常规血线阈值判断。
        if (party.WalkingDead is { } walkingDead
            && !IsBenedictionPendingOn(frame, walkingDead.Id)
            && Single(frame, walkingDead, hasLily, walkingDead: true) is { } walkingDeadHeal)
            return walkingDeadHeal;

        var lowest = party.LowestWithoutLivingDead;
        if (lowest is { Hp: <= EmergencyGcdHp } emergency
            && Single(frame, emergency, hasLily) is { } emergencyHeal)
        {
            if (frame.Encounter.InCombat == true && emergency.Hp > CriticalHp)
                return GroupGcd(frame, party, gauge) ?? emergencyHeal;
            return emergencyHeal;
        }
        if (emergencyOnly)
            return null;

        if (GroupGcd(frame, party, gauge) is { } group)
            return group;
        if (lowest is { Hp: <= CureIIWithoutLilyHp } single)
            return Single(frame, single, hasLily);
        return null;
    }

    internal static ResolverResult? GroupGcd(ICombatFrame frame, HealerPartySnapshot party, WhiteMageGauge? gauge)
    {
        var hasLily = gauge is { Lily: > 0 };
        var bloodFull = gauge is { BloodLily: >= LilyCap };
        var lowest = party.LowestWithoutLivingDead;
        var self = frame.Player.ObjectId;
        var hasActiveHot = HasStatus(frame, self, AsylumStatus)
            || PendingEffectQuery.IsActionOnDebounce(frame, Asylum.Key, 1_500)
            || HasStatus(frame, self, MedicaIIStatus)
            || HasStatus(frame, self, MedicaIIIStatus)
            || HasStatus(frame, self, BellStatus)
            || PendingEffectQuery.IsActionOnDebounce(frame, Bell.Key, 1_500);
        var heavyGroupHurt = party.HurtNearPlayer(GroupHealRadius, CriticalGroupHp) >= GroupSize || lowest is { Hp: <= SingleSupportHp };

        if (party.HurtNearPlayer(GroupHealRadius, GroupGcdHp) >= GroupSize)
        {
            if (hasLily && (!bloodFull || frame.Player.IsMoving == true) && CanCast(frame, Rapture))
                return IntentBuild.Gcd(Rapture.Key, ActionTarget.Self);
            if (CanCast(frame, MedicaII) && !HasStatus(frame, self, MedicaIIStatus, 2500)
                && !HasStatus(frame, self, MedicaIIIStatus, 2500))
                return IntentBuild.Gcd(MedicaII.Key, ActionTarget.Self);
        }

        if (heavyGroupHurt || !hasActiveHot)
        {
            if (CanCast(frame, CureIII) && party.BestCenter(CureIIIRadius, GroupGcdHp, GroupSize) is { } cluster)
                return IntentBuild.Gcd(CureIII.Key, cluster.Target(frame));
            if (party.HurtNearPlayer(GroupHealRadius, GroupGcdHp) >= GroupSize)
            {
                if (hasLily && CanCast(frame, Rapture))
                    return IntentBuild.Gcd(Rapture.Key, ActionTarget.Self);
                if (CanCast(frame, Medica))
                    return IntentBuild.Gcd(Medica.Key, ActionTarget.Self);
            }
        }

        return null;
    }

    public ResolverResult? Ogcd(
        ICombatFrame frame,
        HealerPartySnapshot party,
        bool heal,
        bool delayCaress,
        AcrTimelineView? timeline = null,
        long timelineNowMs = 0)
    {
        var mitigate = frame.AutoMitigationEnabled;
        if (!heal && !mitigate)
            return null;

        if (heal && EmergencyBenediction(frame, party) is { } benediction)
            return benediction;
        if (mitigate && !delayCaress && AwaitingCaress(frame) && CanCastCaress(frame))
            return IntentBuild.Ogcd(Caress.Key, target: ActionTarget.Self);

        var self = frame.Player.ObjectId;
        var incoming = HealerThreatQuery.NextPartyDamage(frame, timeline, timelineNowMs, 6_000, out var partyImpactMs);

        var hurt = party.HurtNearPlayer(AssizeRadius, GroupAbilityHp);
        var groupFirst = frame.Encounter.InCombat == true && hurt >= GroupSize;
        if (heal)
        {
            if (party.WalkingDead is { } walkingDead)
            {
                if (Ready(frame, Tetra)
                    && !IsBenedictionPendingOn(frame, walkingDead.Id)
                    && !PendingEffectQuery.IsActionOnDebounce(frame, Tetra.Key, 1_500, walkingDead.Id))
                    return IntentBuild.Ogcd(Tetra.Key, target: walkingDead.Target(frame));
            }

            if (!groupFirst && SingleOgcd(frame, party) is { } single)
                return single;
        }

        if (heal && hurt >= GroupSize && Ready(frame, Assize))
            return IntentBuild.Ogcd(Assize.Key, target: ActionTarget.Self);
        if (mitigate && hurt >= GroupSize && CanCastCaress(frame))
            return IntentBuild.Ogcd(Caress.Key, target: ActionTarget.Self);

        if (heal)
        {
            // 多段/流血伤害即将命中前预放礼仪之铃；临近到期且仍需抬血时手动引爆剩余层数。
            if (incoming is not null
                && (incoming.Kind is TimelineEncounterEventKind.MultiHit or TimelineEncounterEventKind.Bleed || incoming.Severity >= TimelineEventSeverity.High)
                && partyImpactMs <= 5_000
                && CanPlaceBell(frame)
                && _asylum?.Covers(frame, incoming.ActionId, frame.Header.SampledAtMs + partyImpactMs) != true)
            {
                var bellTarget = party.BestCenter(BellRadius, 100, 1)?.Position ?? frame.Player.PositionYalms;
                if (bellTarget is { } bellPos && Geometry.IsFinite(bellPos))
                {
                    if (frame is not GcdPreviewFrame)
                        _bell = new(incoming.ActionId, frame.Header.SampledAtMs + partyImpactMs, Bell.Key, BellStatus);
                    return IntentBuild.Ogcd(Bell.Key, target: ActionTarget.ForLocation(bellPos));
                }
            }

            if (TryDetonateBell(frame, party, timeline, timelineNowMs) is { } detonateBell)
                return detonateBell;

            var heavyHurt = party.HurtNearPlayer(GroupHealRadius, GroupGcdHp);
            var hasActiveHot = HasStatus(frame, self, AsylumStatus)
                || PendingEffectQuery.IsActionOnDebounce(frame, Asylum.Key, 1_500)
                || HasStatus(frame, self, MedicaIIStatus)
                || HasStatus(frame, self, MedicaIIIStatus)
                || HasStatus(frame, self, BellStatus)
                || PendingEffectQuery.IsActionOnDebounce(frame, Bell.Key, 1_500);

            // 本人告解期间优先用可触发全大赦的群疗，普通分摊的预放仍由 Mitigation 独立处理。
            if (!StackPlenary.Active && hurt >= GroupSize && (heavyHurt >= GroupSize || !hasActiveHot)
                && CanPlaceAsylum(frame) && party.BestCenter(AsylumRadius, GroupAbilityHp, GroupSize) is { Position: { } asylum }
                && Geometry.IsFinite(asylum))
            {
                return IntentBuild.Ogcd(Asylum.Key, target: ActionTarget.ForLocation(asylum));
            }

            if (CanPlaceBell(frame)
                && party.BestCenter(BellRadius, EmergencyGcdHp, GroupSize) is { Position: { } bell } && Geometry.IsFinite(bell))
            {
                return IntentBuild.Ogcd(Bell.Key, target: ActionTarget.ForLocation(bell));
            }

            if (groupFirst && SingleOgcd(frame, party) is { } fallback)
                return fallback;
        }

        // 死刑前瞻单保：读条或时间轴死刑在 4.5s 内落地时预挂神祝祷/神赐之息。
        if (mitigate
            && HealerThreatQuery.TryFindIncomingTankBuster(frame, timeline, timelineNowMs, 4_500, HealRange, out var tbTankId, out _, out _)
            && !HealerStatusQuery.HasLivingDead(frame, tbTankId))
        {
            var tbTarget = tbTankId == self ? ActionTarget.Self : ActionTarget.ForObjectId(tbTankId);
            if (Ready(frame, Aquaveil)
                && !HasStatus(frame, tbTankId, AquaveilStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Aquaveil.Key, 1_500, tbTankId))
                return IntentBuild.Ogcd(Aquaveil.Key, target: tbTarget);
            if (Ready(frame, Benison)
                && !HasStatus(frame, tbTankId, BenisonStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Benison.Key, 1_500, tbTankId))
                return IntentBuild.Ogcd(Benison.Key, target: tbTarget);
        }

        if (mitigate && LowestSupportTank(frame, party) is { Hp: <= SingleSupportHp } tank)
        {
            if (Ready(frame, Aquaveil)
                && !HasStatus(frame, tank.Id, AquaveilStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Aquaveil.Key, 1_500, tank.Id))
                return IntentBuild.Ogcd(Aquaveil.Key, target: tank.Target(frame));
            if (Ready(frame, Benison)
                && !HasStatus(frame, tank.Id, BenisonStatus)
                && !PendingEffectQuery.IsActionOnDebounce(frame, Benison.Key, 1_500, tank.Id))
                return IntentBuild.Ogcd(Benison.Key, target: tank.Target(frame));
        }
        return null;
    }

    private static HealerAlly? LowestSupportTank(ICombatFrame frame, HealerPartySnapshot party)
    {
        // LowestTank 已排除行尸走肉，但仍包含死而不僵。仅在后者出现时重选常规单保目标。
        if (party.WalkingDead is null)
            return party.LowestTank;

        HealerAlly? lowest = null;
        foreach (ref readonly var ally in party.Allies)
        {
            if (ally.Role == JobRole.Tank && (lowest is not { } previous || ally.Hp < previous.Hp)
                && !HealerStatusQuery.HasLivingDead(frame, ally.Id)
                && !HealerStatusQuery.HasWalkingDead(frame, ally.Id, out _))
                lowest = ally;
        }
        return lowest;
    }

    internal static ResolverResult? EmergencyBenediction(ICombatFrame frame, HealerPartySnapshot party)
    {
        var target = party.WalkingDead ?? party.LowestWithoutLivingDead;
        if (target is not { } ally || (party.WalkingDead is null && ally.Hp > CriticalHp)
            || !Ready(frame, Benediction) || IsBenedictionPendingOn(frame, ally.Id))
            return null;
        return IntentBuild.Ogcd(Benediction.Key, target: ally.Target(frame));
    }

    private static ResolverResult? SingleOgcd(ICombatFrame frame, HealerPartySnapshot party)
    {
        if (party.LowestWithoutLivingDead is not { Hp: <= SingleSupportHp } ally || IsBenedictionPendingOn(frame, ally.Id))
            return null;
        return Ready(frame, Tetra) && !PendingEffectQuery.IsActionOnDebounce(frame, Tetra.Key, 1_500, ally.Id)
            ? IntentBuild.Ogcd(Tetra.Key, target: ally.Target(frame))
            : null;
    }

    public MitigationAction? Mitigation(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!TryLevel(frame, out var level))
            return null;
        var impact = request.ImpactAtMs - frame.Header.SampledAtMs;
        var self = frame.Player.ObjectId;
        if (impact <= 0)
            return null;

        // 第二段必须在节制的防重复检查之前处理，且须等神爱抚的前置状态实际生效。
        var multiStack = request.MarkerKind == DamageMarkerKind.MultiHitStack;
        var delayCaress = multiStack && SettingQuery.ReadBoolOrDefault(context, WhiteMageSettings.DelayCaress, false);
        if (multiStack && !delayCaress && AwaitingCaress(frame) && CanCastCaress(frame))
            return new(Caress.Key, ActionTarget.Self);

        // 明确的分摊标记优先于时间轴的通用多段提示。预放无需等队伍掉血。
        var stack = request.MarkerKind == DamageMarkerKind.Stack;
        if ((stack && _bell?.Covers(frame, request.EnemyActionId, request.ImpactAtMs) == true)
            || (!multiStack && request.IsMultiHit && _asylum?.Covers(frame, request.EnemyActionId, request.ImpactAtMs) == true))
            return null;

        var autoHeal = SettingQuery.ReadBoolOrDefault(context, WhiteMageSettings.Heal, true);
        if ((stack || multiStack || request.IsMultiHit)
            && autoHeal
            && (stack ? CanPlaceAsylum(frame) : CanPlaceBell(frame))
            && GroundHealCenter(frame, request.MarkerTargetObjectId) is { } center)
        {
            if (stack)
                _asylum = new(request.EnemyActionId, request.ImpactAtMs, Asylum.Key, AsylumStatus);
            else
                _bell = new(request.EnemyActionId, request.ImpactAtMs, Bell.Key, BellStatus);
            return new(stack ? Asylum.Key : Bell.Key, ActionTarget.ForLocation(center));
        }

        if (HasStatus(frame, self, ConfessionStatus, impact)
            || HasStatus(frame, self, TemperanceStatus, impact) || HasStatus(frame, self, TemperancePartyStatus, impact)
            || PendingEffectQuery.IsActionOnDebounce(frame, Temperance.Key, 1_500)
            || PendingEffectQuery.IsActionOnDebounce(frame, Plenary.Key, 1_500))
            return LethalSelfBenison(frame, request, impact, self);

        // 仅明确的连续分摊在铃铛冷却时优先节制。场上已有铃铛时不额外交节制。
        var stackWithoutBell = multiStack && !HasStatus(frame, self, BellStatus) && OnCooldown(frame, Bell);
        if (stackWithoutBell && Ready(frame, Temperance))
        {
            var followUp = level >= CaressLevel && !delayCaress;
            return new(Temperance.Key, ActionTarget.Self)
            {
                IsPreparation = followUp && MitigationTiming.CanFollowUp(frame.ExecutionWindow, impact)
            };
        }

        // 全大赦 60s（-10%/10s），节制 120s（-10%/20s）；低威胁或近落点优先用短 CD 全大赦，留节制给重伤害或长窗。
        if (impact < 10_000 && Ready(frame, Plenary))
        {
            if (stackWithoutBell && OnCooldown(frame, Temperance) && autoHeal)
                StackPlenary.Begin(frame, request.ImpactAtMs);
            return new(Plenary.Key, ActionTarget.Self);
        }
        if (request.Severity != TimelineEventSeverity.Low && impact < 20_000 && Ready(frame, Temperance))
            return new(Temperance.Key, ActionTarget.Self);
        return LethalSelfBenison(frame, request, impact, self);
    }

    // 宿主预测按当前减伤与护盾会致死时，给自己补神祝祷（队伍减伤仍优先走常规分支）。
    private static MitigationAction? LethalSelfBenison(ICombatFrame frame, in MitigationRequest request, long impact, ulong self)
    {
        if (request.Forecast is not { Lethal: true }
            || !Ready(frame, Benison)
            || HasStatus(frame, self, BenisonStatus, impact)
            || PendingEffectQuery.IsActionOnDebounce(frame, Benison.Key, 1_500, self)
            || PendingEffectQuery.IsActionOnDebounce(frame, Temperance.Key, 1_500)
            || PendingEffectQuery.IsActionOnDebounce(frame, Plenary.Key, 1_500)
            || PendingEffectQuery.IsActionOnDebounce(frame, Caress.Key, 1_500))
            return null;
        return new(Benison.Key, ActionTarget.Self);
    }

    private static ResolverResult? TryDetonateBell(
        ICombatFrame frame,
        HealerPartySnapshot party,
        AcrTimelineView? timeline,
        long timelineNowMs)
    {
        var self = frame.Player.ObjectId;
        var bellRemaining = FrameQuery.OwnedStatusRemaining(frame, self, BellStatus);
        if (bellRemaining is null or > BellExpiringMs)
            return null;

        // 伤害尚未落地前（含最后 650ms 读条末段）不提前手动引爆，留给即将到来的团伤自动触发剩余层数。
        if (HealerThreatQuery.NextActivePartyDamageUntilImpact(
                frame,
                timeline,
                timelineNowMs,
                bellRemaining.Value,
                out var partyImpactMs) is not null
            && partyImpactMs <= bellRemaining.Value)
        {
            return null;
        }

        if (party.HurtNearPlayer(BellRadius, GroupAbilityHp) < GroupSize
            && party.WalkingDead is null
            && party.LowestWithoutLivingDead is not { Hp: <= SingleSupportHp })
            return null;

        if (ActionReadyQuery.TryReadyResolved(FrameQuery.Action(frame, Bell.Key), Bell, frame.AoeDisabled, out var resolved)
            && resolved != Bell.CanonicalId)
        {
            return IntentBuild.Ogcd(Bell.Key, target: ActionTarget.Self);
        }

        return null;
    }

    // Always 先于常规 GCD 决策。最后一插空间不足时保留空转，直至可直接交能力技。
    public static ResolverResult FollowTemperance(ICombatFrame frame, IResolverContext context)
    {
        if (!frame.AutoMitigationEnabled || frame.Encounter.InCombat != true
            || !AwaitingCaress(frame) || SettingQuery.ReadBoolOrDefault(context, WhiteMageSettings.DelayCaress, false))
            return ResolverResult.NoDecision;

        var window = frame.ExecutionWindow;
        if ((!window.CanSubmitOgcd && !window.CanSubmitIdleOgcd) || !CanCastCaress(frame))
            return ResolverResult.StopForFrame;

        var next = IntentBuild.Ogcd(Caress.Key, target: ActionTarget.Self);
        return ResolverResult.Execute(next.Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
    }

    private static bool AwaitingCaress(ICombatFrame frame) =>
        TryLevel(frame, out var level) && level >= CaressLevel
        && PendingEffectQuery.IsActionOnDebounce(frame, Temperance.Key, CaressTimeoutMs)
        && FrameQuery.Action(frame, Caress.Key) is { IsUnlocked: true }
        && !HasStatus(frame, frame.Player.ObjectId, DivineCaressStatus)
        && !PendingEffectQuery.IsActionOnDebounce(frame, Caress.Key, CaressTimeoutMs)
        && RecentActionUse.Find(frame.ExecutionHistory, Caress.Key, frame.Header.SampledAtMs - CaressTimeoutMs).Confirmed is null;

    private static bool CanCastCaress(ICombatFrame frame) =>
        HasStatus(frame, frame.Player.ObjectId, DivineGraceStatus) && Ready(frame, Caress)
        && !PendingEffectQuery.IsActionOnDebounce(frame, Caress.Key, CaressTimeoutMs);

    private static bool OnCooldown(ICombatFrame frame, ActionCatalogEntry action) =>
        FrameQuery.Action(frame, action.Key) is { IsUnlocked: true } state
        && state.ResolvedId == action.CanonicalId && (state.IsOffCooldown == false || state.CooldownRemainingMs > 0);

    private static bool IsBenedictionPendingOn(ICombatFrame frame, ulong targetId) =>
        PendingEffectQuery.IsActionOnDebounce(frame, Benediction.Key, 1_500, targetId);

    private static bool CanPlaceAsylum(ICombatFrame frame) =>
        Ready(frame, Asylum)
        && !HasStatus(frame, frame.Player.ObjectId, AsylumStatus)
        && !PendingEffectQuery.IsActionOnDebounce(frame, Asylum.Key, 1_500);

    private static bool CanPlaceBell(ICombatFrame frame) =>
        Ready(frame, Bell)
        && !HasStatus(frame, frame.Player.ObjectId, BellStatus)
        && !PendingEffectQuery.IsActionOnDebounce(frame, Bell.Key, 1_500)
        && FrameQuery.Action(frame, Bell.Key)?.ResolvedId == Bell.CanonicalId;

    private static Vector3? GroundHealCenter(ICombatFrame frame, ulong markedTarget)
    {
        foreach (ref readonly var member in frame.Party.Span)
            if (member.ObjectId == markedTarget && HealerPartySnapshot.InReach(frame, member, HealRange)
                && member.PositionYalms is { } markedPosition && Geometry.IsFinite(markedPosition))
                return markedPosition;
        return frame.Player.PositionYalms is { } self && Geometry.IsFinite(self) ? self : null;
    }

    private static ResolverResult? Single(ICombatFrame frame, in HealerAlly ally, bool hasLily, bool walkingDead = false)
    {
        if (IsBenedictionPendingOn(frame, ally.Id))
            return null;

        var target = ally.Target(frame);
        if (hasLily && (walkingDead || ally.Hp <= SolaceHp) && CanCast(frame, Solace))
            return IntentBuild.Gcd(Solace.Key, target);
        // 仅未解锁安慰之心或确实无花时放宽救疗阈值，红花已满不影响治疗用花。
        var cureThreshold = hasLily ? CureIIHp : CureIIWithoutLilyHp;
        if (CanCast(frame, CureII))
            return walkingDead || ally.Hp <= cureThreshold ? IntentBuild.Gcd(CureII.Key, target) : null;
        if (CanCast(frame, Cure))
            return IntentBuild.Gcd(Cure.Key, target);
        if (CanCast(frame, Regen) && !HasStatus(frame, ally.Id, RegenStatus, 2500))
            return IntentBuild.Gcd(Regen.Key, target);
        return null;
    }
}
