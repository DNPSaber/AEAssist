using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;

namespace AEAssist.ACR.MachinistAI;

/// <summary>禁止溅射时为执行、整备和爆发前瞻提供同一份动作视图，仅在当前回调内借用源帧。</summary>
internal sealed class MachinistNoSplashFrame : ICombatFrame, IDisposable
{
    // 朝向投影会把相切的碰撞圈算到边界外几个浮点单位。
    private const float ContactToleranceYalms = 0.0001f;

    private ICombatFrame? _source;
    private ActionStateSnapshot[] _actions = new ActionStateSnapshot[MachinistActions.Catalog.Entries.Count];

    public bool BlocksCircle { get; private set; }

    public MachinistNoSplashFrame? Bind(ICombatFrame source, ICallbackContext? context)
    {
        if (!MachinistSettings.NoSplash(context))
            return null;

        var states = source.ActionStates.Span;
        if (_actions.Length < states.Length)
            _actions = new ActionStateSnapshot[states.Length];

        var (circle, line) = MeasureRisk(source);
        BlocksCircle = circle;
        // 维持宿主索引和槽位，按当前形态和命中区域屏蔽技能。低等级虹吸弹没有溅射。
        for (var i = 0; i < states.Length; i++)
        {
            ref readonly var state = ref states[i];
            _actions[i] = MachinistActions.Catalog.TryGetEntry(state.ActionKey, out var entry)
                && entry.HasAreaDamageAt(state.ResolvedId)
                && (state.ResolvedId switch
                {
                    MachinistJobFacts.ChainSaw => line,
                    MachinistJobFacts.DoubleCheck or MachinistJobFacts.Ricochet or MachinistJobFacts.Checkmate
                        or MachinistJobFacts.Excavator or MachinistJobFacts.FullMetalField => circle,
                    _ => true, // 纯群攻及未知范围技不进入单体循环。
                })
                ? default(ActionStateSnapshot) with
                {
                    ActionKey = state.ActionKey,
                    CanonicalId = state.CanonicalId,
                    Availability = Availability.Unavailable,
                }
                : state;
        }
        ActionStates = _actions.AsMemory(0, states.Length);
        _source = source;
        return this;
    }

    // 用整帧实体判断。选敌候选可能不包含尚未进战或被控制的敌人。
    private static (bool Circle, bool Line) MeasureRisk(ICombatFrame frame)
    {
        if (!FrameQuery.TryCurrentEntity(frame, out var target)
            || target.PositionYalms is not { } center || !Geometry.IsFinite(center))
            return (true, true);

        var circle = new AoeCircle(center, MachinistJobFacts.AbilityAoeRadiusYalms);
        var origin = frame.Player.PositionYalms;
        var facing = origin is { } from && Geometry.IsFinite(from)
            ? AoeTargetingHelper.FacingTowards(from, center, frame.Player.FacingRadians)
            : float.NaN;
        var line = new AoeRect(origin.GetValueOrDefault(), facing,
            MachinistJobFacts.WeaponRangeYalms, MachinistJobFacts.ChainSawHalfWidthYalms);
        var circleRisk = false;
        var lineRisk = !float.IsFinite(facing);
        foreach (ref readonly var other in frame.Entities.Span)
        {
            if (other.ObjectId == target.ObjectId || !TargetQuery.CanBeHitByAoe(in other))
                continue;

            // 距离已扣除副目标碰撞半径。缺失位置或碰撞半径时不能确认安全。
            circleRisk = circleRisk || !circle.TryDistance(in other, out var circleGap) || circleGap <= ContactToleranceYalms;
            lineRisk = lineRisk || !line.TryDistance(in other, out var lineGap) || lineGap <= ContactToleranceYalms;
            if (circleRisk && lineRisk)
                break;
        }
        return (circleRisk, lineRisk);
    }

    public void Dispose()
    {
        _source = null;
        ActionStates = default;
    }

    public bool AoeDisabled => true;
    public AoeTargetingDecision AoeTargeting => default;
    public ReadOnlyMemory<ActionStateSnapshot> ActionStates { get; private set; }
    public CombatFrameHeader Header => _source!.Header;
    public PlayerSnapshot Player => _source!.Player;
    public CurrentTargetSnapshot CurrentTarget => _source!.CurrentTarget;
    public ReadOnlyMemory<PartyMemberSnapshot> Party => _source!.Party;
    public ReadOnlyMemory<EntitySnapshot> Entities => _source!.Entities;
    public ReadOnlyMemory<StatusSnapshot> Statuses => _source!.Statuses;
    public JobGaugePayload? JobGauge => _source!.JobGauge;
    public bool? IsActionTargetReachable(ActionCatalogKey action, ulong targetObjectId) =>
        _source!.IsActionTargetReachable(action, targetObjectId);
    public bool IsGcdRetryDeferred(ActionCatalogKey action, ulong targetObjectId) =>
        _source!.IsGcdRetryDeferred(action, targetObjectId);
    public EncounterSnapshot Encounter => _source!.Encounter;
    public ExecutionWindow ExecutionWindow => _source!.ExecutionWindow;
    public CombatEventBatch Events => _source!.Events;
    public ExecutionHistory ExecutionHistory => _source!.ExecutionHistory;
    public PriorityRequestHistory PriorityRequestHistory => _source!.PriorityRequestHistory;
    public TargetMemorySnapshot TargetMemory => _source!.TargetMemory;
    public ActionStateIndex ActionIndex => _source!.ActionIndex;
    public StatusIndex StatusIndex => _source!.StatusIndex;
    public EntityIndex EntityIndex => _source!.EntityIndex;
    public EnemyListSnapshot EnemyList => _source!.EnemyList;
    public ReadOnlyMemory<BlockedTarget> BlockedTargets => _source!.BlockedTargets;
    public bool AutoMitigationEnabled => _source!.AutoMitigationEnabled;
    public bool AutoPotionEnabled => _source!.AutoPotionEnabled;
    public bool AutoTrueNorthEnabled => _source!.AutoTrueNorthEnabled;
    public bool BurstDisabled => _source!.BurstDisabled;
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
