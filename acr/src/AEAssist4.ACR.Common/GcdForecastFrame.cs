using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>
/// 供 <c>.AoeTargeting</c> 在 GCD 滚动期（<c>GcdRemainingMs &gt; 0</c>）零堆分配预览下一发 GCD 的只读帧包装器。
/// 仅在回调内推进已解锁且资源充足的 GCD 动作至就绪，其余状态与原帧保持 1:1 一致；回调结束时必须调用 <see cref="Clear"/>。
/// </summary>
public sealed class GcdForecastFrame : ICombatFrame
{
    private ICombatFrame? _source;
    private ActionStateSnapshot[] _actions = new ActionStateSnapshot[64];
    private ReadOnlyMemory<ActionStateSnapshot> _actionStates;

    /// <summary>基于源帧与职业动作目录准备前瞻帧；若 GCD 已归零或缺失则直接返回源帧（零拷贝）。</summary>
    public ICombatFrame Prepare(ICombatFrame source, ActionCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(catalog);

        var untilGcd = source.ExecutionWindow.GcdRemainingMs ?? 0;
        if (untilGcd <= 0 && source.ExecutionWindow.CanSubmitGcd)
            return source;

        _source = source;
        var states = source.ActionStates.Span;
        if (states.Length > _actions.Length)
            _actions = new ActionStateSnapshot[Math.Max(states.Length, _actions.Length * 2)];

        var entries = catalog.Entries;
        var maxLead = Math.Max(0L, untilGcd);
        for (var i = 0; i < states.Length; i++)
        {
            var state = states[i];
            if (maxLead > 0
                && state is
                {
                    Availability: Availability.Available,
                    IsUnlocked: true,
                    IsResourceSufficient: not false,
                    IsUsable: not true,
                    IsOffCooldown: false,
                    CooldownRemainingMs: > 0 and { } cooldown
                }
                && cooldown <= maxLead
                && IsGcdAction(entries, state.ActionKey))
            {
                state = state with { IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 };
            }

            _actions[i] = state;
        }

        _actionStates = _actions.AsMemory(0, states.Length);
        return this;
    }

    /// <summary>释放对借用源帧与动作缓冲切片的引用。</summary>
    public void Clear()
    {
        _source = null;
        _actionStates = default;
    }

    private static bool IsGcdAction(IReadOnlyList<ActionCatalogEntry> entries, ActionCatalogKey key)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (entry.Key == key)
                return entry.Kind == ActionKind.Gcd;
        }

        return false;
    }

    public CombatFrameHeader Header => _source!.Header;
    public PlayerSnapshot Player => _source!.Player;
    public CurrentTargetSnapshot CurrentTarget => _source!.CurrentTarget;
    public ReadOnlyMemory<PartyMemberSnapshot> Party => _source!.Party;
    public ReadOnlyMemory<EntitySnapshot> Entities => _source!.Entities;
    public ReadOnlyMemory<StatusSnapshot> Statuses => _source!.Statuses;
    public JobGaugePayload? JobGauge => _source!.JobGauge;
    public ReadOnlyMemory<ActionStateSnapshot> ActionStates => _actionStates;
    public bool? IsActionTargetReachable(ActionCatalogKey action, ulong targetObjectId) => _source!.IsActionTargetReachable(action, targetObjectId);
    public bool IsGcdRetryDeferred(ActionCatalogKey action, ulong targetObjectId) => _source!.IsGcdRetryDeferred(action, targetObjectId);
    public EncounterSnapshot Encounter => _source!.Encounter;
    public ExecutionWindow ExecutionWindow => _source!.ExecutionWindow with { CanSubmitGcd = true, PrePullOpenMs = null, GcdRemainingMs = 0 };
    public CombatEventBatch Events => _source!.Events;
    public ExecutionHistory ExecutionHistory => _source!.ExecutionHistory;
    public PriorityRequestHistory PriorityRequestHistory => _source!.PriorityRequestHistory;
    public TargetMemorySnapshot TargetMemory => _source!.TargetMemory;
    public ActionStateIndex ActionIndex => _source!.ActionIndex;
    public StatusIndex StatusIndex => _source!.StatusIndex;
    public EntityIndex EntityIndex => _source!.EntityIndex;
    public EnemyListSnapshot EnemyList => _source!.EnemyList;
    public ReadOnlyMemory<BlockedTarget> BlockedTargets => _source!.BlockedTargets;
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
