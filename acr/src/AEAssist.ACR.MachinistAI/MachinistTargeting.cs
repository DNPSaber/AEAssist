using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.Jobs.Machinist;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.MachinistAI;

// 按战技或能力技分别预估候选目标的范围收益，评估期间不推进执行记忆。
internal sealed class MachinistTargeting(MachinistPolicy policy)
{
    private const int PreferGcdWithinMs = 700;
    private readonly PreviewFrame _preview = new();

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (MachinistSettings.NoSplash(context)
            || !AoeTargetingHelper.CanEvaluateAoe(frame, in targets) || frame.Player.JobId != JobId.Machinist)
            return default;

        if (frame.ExecutionWindow.GcdRemainingMs > PreferGcdWithinMs
            && HasReadyAreaOgcd(frame)
            && BestTarget(frame, context, in targets, weave: true) is { IsValid: true } ogcd)
        {
            return ogcd;
        }

        return BestTarget(frame, context, in targets, weave: false);
    }

    private static bool HasReadyAreaOgcd(ICombatFrame frame) =>
        ActionReadyQuery.TryReadyResolved(FrameQuery.Action(frame, MachinistActions.Ricochet.Key), MachinistActions.Ricochet, frame.AoeDisabled, out _)
        || ActionReadyQuery.TryReadyResolved(FrameQuery.Action(frame, MachinistActions.Gauss.Key), MachinistActions.Gauss, frame.AoeDisabled, out var gaussId)
            && gaussId == MachinistJobFacts.DoubleCheck;

    private AoeTargetingDecision BestTarget(ICombatFrame frame, ICallbackContext context, in AoeTargetingContext targets, bool weave)
    {
        var wildfireTarget = weave ? default : CurrentWildfireTarget(frame, in targets);
        var best = default(AoeTargetingDecision);
        var bestPriority = double.NegativeInfinity;
        try
        {
            _preview.PrepareMode(frame, targets.Enemies, weave);
            foreach (ref readonly var candidate in targets.Candidates.Span)
            {
                if (!HasMultiTargetGeometryHit(frame, targets.Enemies.Span, candidate.Entity, weave))
                    continue;
                _preview.SetTarget(candidate.Entity);
                var intent = weave
                    ? policy.PreviewOgcd(_preview, context)
                    : policy.PreviewGcd(_preview, context);
                if (intent.Outcome != ResolverOutcome.Execute
                    || FrameQuery.Action(frame, intent.Intent.ActionKey)?.ResolvedId is not { } action)
                    continue;
                var maxRange = IsConeAction(intent.Intent.ActionKey)
                    ? MachinistJobFacts.AoeRangeYalms
                    : MachinistJobFacts.WeaponRangeYalms;
                if (!AoeTargetingHelper.CanAim(frame, candidate.Entity, intent.Intent.ActionKey, maxRange))
                    continue;
                var decision = Score(frame, targets, candidate, action, intent.Intent.ActionKey, in wildfireTarget);
                if (!AoeTargetingQuery.IsBetter(decision, candidate, best, bestPriority, targets.CurrentTargetObjectId))
                    continue;
                best = decision;
                bestPriority = candidate.PriorityScore;
            }
            return best;
        }
        finally
        {
            _preview.Clear();
        }
    }

    // 宿主可能复用前帧建议。提交和下一拍前瞻都按本帧的野火、准入与位置复核。
    internal static bool CanAimAdvice(ICombatFrame frame, EntitySnapshot candidate, ActionCatalogKey key)
    {
        var current = frame.CurrentTarget.ObjectId;
        if ((frame.Encounter.InCombat != true && candidate.ObjectId != current)
            || !CanAim(frame, in candidate, key))
            return false;

        // 双将和将死不增加野火层数，允许它们在战技间隙瞄准另一组敌人。
        if (key == MachinistActions.Ricochet.Key || key == MachinistActions.Gauss.Key)
            return true;

        if (current is not { } id || id == candidate.ObjectId || !WildfireAtGcd(frame, id)
            || !TargetSelection.TryFindEntity(frame, id, out var marked)
            || !marked.PositionYalms.HasValue || !TargetQuery.CanBeHitByAoe(marked)
            || !CanAim(frame, in marked, key))
            return true;

        if (candidate.PositionYalms is not { } position)
            return false;
        if (key == MachinistActions.FullMetal.Key || key == MachinistActions.Excavator.Key)
            return Circle(position).Contains(marked);
        if (frame.Player.PositionYalms is not { } origin)
            return false;
        var facing = AoeTargetingHelper.FacingTowards(origin, position, frame.Player.FacingRadians);
        return key == MachinistActions.ChainSaw.Key
            ? Line(origin, facing).Contains(marked)
            : IsConeAction(key) && Cone(origin, facing).Contains(marked);
    }

    private static bool WildfireAtGcd(ICombatFrame frame, ulong target) =>
        FrameQuery.OwnedStatusRemaining(frame, target, MachinistJobFacts.WildfireStatus) is { } remaining
        && remaining > Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0);

    // 只保留当前仍在准入名单内的本人野火目标，换目标、退场或下一拍前到期时不再干预选优。
    private static EntitySnapshot CurrentWildfireTarget(ICombatFrame frame, in AoeTargetingContext targets)
    {
        if (targets.CurrentTargetObjectId is not { } current || frame.CurrentTarget.ObjectId != current
            || !WildfireAtGcd(frame, current))
            return default;

        foreach (ref readonly var candidate in targets.Candidates.Span)
            if (candidate.Entity.ObjectId == current && candidate.Entity.PositionYalms.HasValue)
                return candidate.Entity;
        return default;
    }

    private static AoeCircle Circle(Vector3 center) =>
        new(center, MachinistJobFacts.AbilityAoeRadiusYalms);

    private static AoeCone Cone(Vector3 origin, float facing) =>
        new(origin, facing, MachinistJobFacts.AoeRangeYalms, MachinistJobFacts.AoeHalfAngleRadians);

    private static AoeRect Line(Vector3 origin, float facing) =>
        new(origin, facing, MachinistJobFacts.WeaponRangeYalms, MachinistJobFacts.ChainSawHalfWidthYalms);

    private static bool HasMultiTargetGeometryHit(
        ICombatFrame frame,
        ReadOnlySpan<EntitySnapshot> enemies,
        in EntitySnapshot candidate,
        bool weave)
    {
        if (candidate.PositionYalms is not { } position)
            return false;

        var circle = Circle(position);
        var hits = 0;
        foreach (ref readonly var enemy in enemies)
        {
            if (circle.Contains(enemy) && ++hits >= 2)
                return true;
        }

        if (weave || frame.Player.PositionYalms is not { } origin)
            return false;

        var facing = AoeTargetingHelper.FacingTowards(origin, position, frame.Player.FacingRadians);
        var cone = Cone(origin, facing);
        hits = 0;
        foreach (ref readonly var enemy in enemies)
        {
            if (cone.Contains(enemy) && ++hits >= 2)
                return true;
        }

        var line = Line(origin, facing);
        hits = 0;
        foreach (ref readonly var enemy in enemies)
        {
            if (line.Contains(enemy) && ++hits >= 2)
                return true;
        }

        return false;
    }

    private static bool CanAim(ICombatFrame frame, in EntitySnapshot target, ActionCatalogKey key) =>
        AoeTargetingHelper.CanAim(frame, in target, key,
            IsConeAction(key) ? MachinistJobFacts.AoeRangeYalms : MachinistJobFacts.WeaponRangeYalms);

    private static bool IsConeAction(ActionCatalogKey key) =>
        key == MachinistActions.Spread.Key
        || key == MachinistActions.Bioblaster.Key
        || key == MachinistActions.Crossbow.Key;

    private static AoeTargetingDecision ScoreArea<TShape>(ICombatFrame frame, in AoeTargetingContext targets,
        in AoeTargetCandidate candidate, ActionCatalogKey key, in EntitySnapshot wildfireTarget,
        in TShape shape, in AoeTargetDamage damage) where TShape : struct, IAoeShape
    {
        // 允许换圆心或朝向，只要仍能命中野火。原目标已不可达时保留正常范围建议。
        if (wildfireTarget.ObjectId != 0 && !shape.Contains(wildfireTarget)
            && CanAim(frame, in wildfireTarget, key))
            return default;
        return AoeTargetingQuery.Score(frame, targets, candidate, key, shape, damage);
    }

    private static AoeTargetingDecision Score(ICombatFrame frame, in AoeTargetingContext targets,
        in AoeTargetCandidate candidate, uint action, ActionCatalogKey key, in EntitySnapshot wildfireTarget)
    {
        if (frame.Player.PositionYalms is not { } origin || candidate.Entity.PositionYalms is not { } position)
            return default;
        var facing = AoeTargetingHelper.FacingTowards(origin, position, frame.Player.FacingRadians);
        var cone = Cone(origin, facing);
        switch (action)
        {
            case MachinistJobFacts.SpreadShot:
                return ScoreArea(frame, targets, candidate, key, wildfireTarget, cone, new(MachinistJobFacts.SpreadPotency, MachinistJobFacts.SpreadPotency));
            case MachinistJobFacts.Scattergun:
                return ScoreArea(frame, targets, candidate, key, wildfireTarget, cone, new(MachinistJobFacts.ScattergunPotency, MachinistJobFacts.ScattergunPotency));
            case MachinistJobFacts.AutoCrossbow:
                var level = RoutineGuard.EffectiveLevel(frame);
                var potency = level >= MachinistJobFacts.EnhancedDrillLevel
                    ? MachinistJobFacts.AutoCrossbowPotency : MachinistJobFacts.BasicAutoCrossbowPotency;
                return ScoreArea(frame, targets, candidate, key, wildfireTarget, cone, new(potency, potency));
            case MachinistJobFacts.Bioblaster:
                return ScoreArea(frame, targets, candidate, key, wildfireTarget, cone,
                    new(MachinistJobFacts.BioblasterPotency, MachinistJobFacts.BioblasterPotency,
                        MachinistJobFacts.BioblasterStatus, MachinistJobFacts.BioblasterDurationMs, 3_000, MachinistJobFacts.BioblasterDotPotency));
            case MachinistJobFacts.ChainSaw:
                return ScoreArea(frame, targets, candidate, key, wildfireTarget, Line(origin, facing),
                    new(MachinistJobFacts.ToolPotency, MachinistJobFacts.ToolPotency * MachinistJobFacts.ToolSplashMultiplier));
            case MachinistJobFacts.Excavator:
            case MachinistJobFacts.FullMetalField:
                var primary = action == MachinistJobFacts.FullMetalField ? MachinistJobFacts.FullMetalPotency : MachinistJobFacts.ToolPotency;
                return ScoreArea(frame, targets, candidate, key, wildfireTarget, Circle(position),
                    new(primary, primary * MachinistJobFacts.ToolSplashMultiplier));
            case MachinistJobFacts.Ricochet:
            case MachinistJobFacts.Checkmate:
            case MachinistJobFacts.DoubleCheck:
                var chargePotency = action == MachinistJobFacts.Ricochet
                    ? MachinistJobFacts.BasicChargeShotPotency
                    : MachinistJobFacts.ChargeShotPotency;
                return AoeTargetingQuery.Score(frame, targets, candidate, key,
                    new AoeCircle(position, MachinistJobFacts.AbilityAoeRadiusYalms),
                    new(chargePotency, chargePotency * MachinistJobFacts.RicochetSplashMultiplier));
            default:
                return default;
        }
    }

    // 每个候选只替换当前目标与可攻击敌人视图；回调结束时清空借用引用。
    internal sealed class PreviewFrame : ICombatFrame
    {
        private ICombatFrame? _source;
        private EntitySnapshot _target;
        private bool _weave;
        private ActionStateSnapshot[] _actions = new ActionStateSnapshot[64];
        public ReadOnlyMemory<EntitySnapshot> Entities { get; private set; }
        public ReadOnlyMemory<ActionStateSnapshot> ActionStates { get; private set; }
        public void Prepare(ICombatFrame source, ReadOnlyMemory<EntitySnapshot> enemies) =>
            PrepareMode(source, enemies, weave: false);
        internal void PrepareMode(ICombatFrame source, ReadOnlyMemory<EntitySnapshot> enemies, bool weave)
        {
            _source = source;
            _weave = weave;
            Entities = enemies;
            var states = source.ActionStates.Span;
            if (states.Length > _actions.Length)
                _actions = new ActionStateSnapshot[Math.Max(states.Length, _actions.Length * 2)];
            if (weave)
            {
                states.CopyTo(_actions);
                ActionStates = _actions.AsMemory(0, states.Length);
                return;
            }
            var untilGcd = Math.Max(0, source.ExecutionWindow.GcdRemainingMs ?? 0);
            for (var i = 0; i < states.Length; i++)
            {
                var state = states[i];
                // 只推算下一格 GCD 时的复唱；实际提交仍由宿主按实时动作状态复核。
                if (state is { IsUnlocked: true, IsResourceSufficient: not false, CooldownRemainingMs: >= 0 and { } cooldown }
                    && cooldown <= untilGcd)
                    for (var entryIndex = 0; entryIndex < MachinistActions.Catalog.Entries.Count; entryIndex++)
                    {
                        var entry = MachinistActions.Catalog.Entries[entryIndex];
                        if (entry.Kind == ActionKind.Gcd && entry.Key == state.ActionKey)
                        {
                            state = state with { IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 };
                            break;
                        }
                    }
                _actions[i] = state;
            }
            ActionStates = _actions.AsMemory(0, states.Length);
        }
        public void SetTarget(EntitySnapshot target) => _target = target;
        public void Clear() { _source = null; _target = default; _weave = false; Entities = default; ActionStates = default; }
        public PlayerSnapshot Player => _source!.Player with { CurrentTargetObjectId = _target.ObjectId };
        public CurrentTargetSnapshot CurrentTarget => new(_target.ObjectId);
        public ExecutionWindow ExecutionWindow => _weave
            ? _source!.ExecutionWindow with { CanSubmitOgcd = true, PrePullOpenMs = null }
            : _source!.ExecutionWindow with { CanSubmitGcd = true, PrePullOpenMs = null, GcdRemainingMs = 0 };
        public CombatFrameHeader Header => _source!.Header;
        public ReadOnlyMemory<PartyMemberSnapshot> Party => _source!.Party;
        public ReadOnlyMemory<StatusSnapshot> Statuses => _source!.Statuses;
        public JobGaugePayload? JobGauge => _source!.JobGauge;
        public bool? IsActionTargetReachable(ActionCatalogKey action, ulong targetObjectId) => _source!.IsActionTargetReachable(action, targetObjectId);
        public bool IsGcdRetryDeferred(ActionCatalogKey action, ulong targetObjectId) => _source!.IsGcdRetryDeferred(action, targetObjectId);
        public EncounterSnapshot Encounter => _source!.Encounter;
        public CombatEventBatch Events => _source!.Events;
        public ExecutionHistory ExecutionHistory => _source!.ExecutionHistory;
        public PriorityRequestHistory PriorityRequestHistory => _source!.PriorityRequestHistory;
        public TargetMemorySnapshot TargetMemory => _source!.TargetMemory;
        public ActionStateIndex ActionIndex => _source!.ActionIndex;
        public StatusIndex StatusIndex => _source!.StatusIndex;
        // Entities 已被替换为候选敌人子切片，旧帧实体索引的槽位不再对应；显式留空以回退线扫。
        public EntityIndex EntityIndex => default;
        public EnemyListSnapshot EnemyList => _source!.EnemyList;
        public ReadOnlyMemory<BlockedTarget> BlockedTargets => _source!.BlockedTargets;
        // 预览阶段评估候选本身，显式清空外部 AoE 决策避免短路返回上一帧建议。
        public AoeTargetingDecision AoeTargeting => default;
        public bool AutoMitigationEnabled => _source!.AutoMitigationEnabled;
        public bool AutoPotionEnabled => _source!.AutoPotionEnabled;
        public bool AutoTrueNorthEnabled => _source!.AutoTrueNorthEnabled;
        public bool BurstDisabled => _source!.BurstDisabled;
        public bool AoeDisabled => _source!.AoeDisabled;
        public bool DungeonSaveBurstDisabled => _source!.DungeonSaveBurstDisabled;
        public float? DamageDashMaxRangeYalms => _source!.DamageDashMaxRangeYalms;
        public bool IsProactiveAttack => _source!.IsProactiveAttack;
        public WorldHints WorldHints => _source!.WorldHints;
        public EncounterTimingProjection TimingProjection => _source!.TimingProjection;
        public bool HoldCasts => _source!.HoldCasts;
        public bool? HasAnyDispellableStatus => _source!.HasAnyDispellableStatus;
        public FieldWaymarkSnapshot FieldWaymarks => _source!.FieldWaymarks;
        public TargetSignSnapshot TargetSigns => _source!.TargetSigns;
        public long? NextPartyRaidBuffInMs => _source!.NextPartyRaidBuffInMs;
        public bool AnyPartyInterruptReady => _source!.AnyPartyInterruptReady;
    }
}
