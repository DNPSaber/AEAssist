using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>Callback-scoped view for probing the next GCD without observing a new frame.</summary>
public sealed class GcdPreviewFrame : ICombatFrame, ICallbackContext
{
    private ICombatFrame? _inner;
    private DecisionView _view;

    private ICombatFrame Inner => _inner!;
    public bool RequireInstant { get; set; }
    public bool PredictStop { get; set; }

    public void Bind(ICombatFrame inner, in DecisionView view)
    {
        _inner = inner;
        _view = view;
    }

    public void Reset()
    {
        _inner = null;
        _view = default;
        RequireInstant = false;
        PredictStop = false;
    }

    public long ExecutionEpoch => _view.ExecutionEpoch;
    public InvocationIdentity Invocation => _view.InvocationKey;
    public bool TryGetSetting(string key, out SettingValue value) => _view.SettingsRead.TryGetSetting(key, out value);

    public CombatFrameHeader Header => Inner.Header;
    public PlayerSnapshot Player => PredictStop ? Inner.Player with { IsMoving = false } : Inner.Player;
    public CurrentTargetSnapshot CurrentTarget => Inner.CurrentTarget;
    public ReadOnlyMemory<PartyMemberSnapshot> Party => Inner.Party;
    public ReadOnlyMemory<EntitySnapshot> Entities => Inner.Entities;
    public ReadOnlyMemory<StatusSnapshot> Statuses => Inner.Statuses;
    public JobGaugePayload? JobGauge => Inner.JobGauge;
    public ReadOnlyMemory<ActionStateSnapshot> ActionStates => Inner.ActionStates;
    public bool? IsActionTargetReachable(ActionCatalogKey action, ulong targetObjectId) => Inner.IsActionTargetReachable(action, targetObjectId);
    public bool IsGcdRetryDeferred(ActionCatalogKey action, ulong targetObjectId) => Inner.IsGcdRetryDeferred(action, targetObjectId);
    public EncounterSnapshot Encounter => Inner.Encounter;
    public ExecutionWindow ExecutionWindow => Inner.ExecutionWindow with { CanSubmitGcd = true };
    public CombatEventBatch Events => Inner.Events;
    public ExecutionHistory ExecutionHistory => Inner.ExecutionHistory;
    public PriorityRequestHistory PriorityRequestHistory => Inner.PriorityRequestHistory;
    public TargetMemorySnapshot TargetMemory => Inner.TargetMemory;
    public ActionStateIndex ActionIndex => Inner.ActionIndex;
    public StatusIndex StatusIndex => Inner.StatusIndex;
    public EntityIndex EntityIndex => Inner.EntityIndex;
    public EnemyListSnapshot EnemyList => Inner.EnemyList;
    public ReadOnlyMemory<BlockedTarget> BlockedTargets => Inner.BlockedTargets;
    public AoeTargetingDecision AoeTargeting => Inner.AoeTargeting;
    public bool AutoMitigationEnabled => Inner.AutoMitigationEnabled;
    public bool AutoPotionEnabled => Inner.AutoPotionEnabled;
    public bool AutoTrueNorthEnabled => Inner.AutoTrueNorthEnabled;
    public bool BurstDisabled => Inner.BurstDisabled;
    public bool AoeDisabled => Inner.AoeDisabled;
    public bool DungeonSaveBurstDisabled => Inner.DungeonSaveBurstDisabled;
    public float? DamageDashMaxRangeYalms => Inner.DamageDashMaxRangeYalms;
    public bool IsProactiveAttack => Inner.IsProactiveAttack;
    public WorldHints WorldHints => RequireInstant ? Inner.WorldHints with { MaxCastTimeMs = 0 } : Inner.WorldHints;
    public EncounterTimingProjection TimingProjection => Inner.TimingProjection;
    public bool HoldCasts => RequireInstant || Inner.HoldCasts;
    public bool? HasAnyDispellableStatus => Inner.HasAnyDispellableStatus;
    public FieldWaymarkSnapshot FieldWaymarks => Inner.FieldWaymarks;
    public TargetSignSnapshot TargetSigns => Inner.TargetSigns;
    public long? NextPartyRaidBuffInMs => Inner.NextPartyRaidBuffInMs;
    public bool AnyPartyInterruptReady => Inner.AnyPartyInterruptReady;
}
