namespace AEAssist4.Mechanics;

/// <summary>单条战斗协同提示注册规则。</summary>
public readonly struct CombatHintRule
{
    /// <summary>提示类型（Raidwide/TankBuster/Cleanse/Interrupt/Dispel/TankSwap/HealCheck）。</summary>
    public CombatHintKind Kind { get; init; }
    /// <summary>触发技能 ActionId（0 表示不按咏唱触发）。</summary>
    public uint ActionId { get; init; }
    /// <summary>无独立咏唱的关联结算技能 ActionId（如全屏伤害预告读条与真实伤害结算分离时，用于同步写入 KnownRaidwideActionIds 而不额外抢占 OwnedActionIds）。</summary>
    public uint ResolveActionId { get; init; }
    /// <summary>触发状态 StatusId（0 表示不按状态触发）。</summary>
    public uint StatusId { get; init; }
    /// <summary>须抑制的关联头顶标点 ID（0 表示不接管头顶标点）。</summary>
    public uint HeadmarkerId { get; init; }
    /// <summary>严重度等级（1..5）。</summary>
    public byte Severity { get; init; }
    /// <summary>ASCII 提示编码。</summary>
    public string HintCode { get; init; }
}

/// <summary>
/// 统一战斗协同提示（CombatHintsComponent）组件（零堆分配）：
/// 覆盖 Raidwide / TankBuster / Cleanse / Interrupt / Dispel / TankSwap / HealCheck。
/// </summary>
public sealed class CombatHintsComponent : EncounterComponent
{
    /// <summary>最大并发活跃提示数。</summary>
    public const int MaxActiveHints = 16;

    private struct ActiveHint
    {
        public CombatHintKind Kind;
        public ulong SourceEntityId;
        public ulong TargetEntityId;
        public uint Id;
        public uint ResolveId;
        public float TriggerAtSec;
        public byte Severity;
        public bool IsActionBased;
        public string HintCode;
    }

    private readonly CombatHintRule[] _rules;
    private readonly ActiveHint[] _active = new ActiveHint[MaxActiveHints];
    private int _count;

    /// <summary>构造统一战斗协同提示组件。</summary>
    public CombatHintsComponent(EncounterModule module, CombatHintRule[] rules)
        : base(module)
    {
        _rules = rules ?? [];
    }

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_active, 0, _count);
        _count = 0;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        for (var i = 0; i < _rules.Length; i++)
        {
            var r = _rules[i];
            // 仅注册显式 ActionId != 0 的咏唱类提示；纯 StatusId 触发（ActionId == 0）绝不误写入 OwnedActionIds。
            if (r.ActionId != 0u
                && r.Kind is CombatHintKind.Raidwide or CombatHintKind.TankBuster or CombatHintKind.Interrupt or CombatHintKind.HealCheck or CombatHintKind.Mitigation)
                sink.RegisterOwnedActionId(r.ActionId);
            if (r.HeadmarkerId != 0u)
                sink.RegisterOwnedHeadmarkerId(r.HeadmarkerId);
        }
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        for (var i = 0; i < _rules.Length; i++)
        {
            ref readonly var r = ref _rules[i];
            if (r.ActionId == 0u || r.ActionId != cast.ActionId)
                continue;
            AddHint(r.Kind, caster.EntityId, cast.TargetEntityId, cast.ActionId, r.ResolveActionId, cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f, r.Severity, r.HintCode, isActionBased: true);
        }
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_active[i].IsActionBased && _active[i].SourceEntityId == caster.EntityId && _active[i].Id == cast.ActionId)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        for (var i = 0; i < _rules.Length; i++)
        {
            ref readonly var r = ref _rules[i];
            if (r.StatusId == 0u || r.StatusId != status.StatusId)
                continue;
            AddHint(r.Kind, status.SourceEntityId, actor.EntityId, status.StatusId, 0u, nowSec + MathF.Max(0.5f, status.RemainingSec), r.Severity, r.HintCode, isActionBased: false);
        }
    }

    /// <inheritdoc />
    public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (!_active[i].IsActionBased && _active[i].TargetEntityId == actor.EntityId && _active[i].Id == status.StatusId)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            ref var h = ref _active[i];
            // CastStarted 事件可能比实体 IsCasting 快照早 1 帧到达，补齐实时剩余咏唱时间避免沿用 4s 回退值截断。
            if (h.IsActionBased
                && h.SourceEntityId != 0UL
                && h.Id != 0u
                && h.Kind is CombatHintKind.Raidwide or CombatHintKind.TankBuster or CombatHintKind.Interrupt or CombatHintKind.HealCheck or CombatHintKind.Mitigation
                && world.TryFindActor(h.SourceEntityId, out var src)
                && src.IsCasting
                && src.CastActionId == h.Id
                && src.ResolveRemainingSecOrCast > 0.05f)
            {
                h.TriggerAtSec = world.NowSec + src.ResolveRemainingSecOrCast;
                continue;
            }

            if (world.NowSec > h.TriggerAtSec + 0.5f)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var h = ref _active[i];
            var severity = h.Severity > 0 ? h.Severity : (byte)3;
            var targetPartyMask = h.Kind is CombatHintKind.Cleanse or CombatHintKind.TankBuster
                ? (world.TryFindPartySlot(h.TargetEntityId, out var slot) ? PartyBitMask.FromSlot(slot) : PartyBitMask.Empty)
                : PartyBitMask.Empty;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = h.Kind,
                SourceEntityId = h.SourceEntityId,
                TargetEntityId = h.TargetEntityId,
                TargetPartyMask = targetPartyMask,
                ActionOrStatusId = h.Id,
                TriggerAtSec = h.TriggerAtSec,
                Severity = severity,
                HintCode = h.HintCode
            });
            // 同步发射无独立咏唱的全屏结算 ActionId，使宿主 KnownRaidwideActionIds 精确覆盖预告/结算分离技能。
            if (h.Kind == CombatHintKind.Raidwide && h.ResolveId != 0u && h.ResolveId != h.Id)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = h.Kind,
                    SourceEntityId = h.SourceEntityId,
                    TargetEntityId = h.TargetEntityId,
                    ActionOrStatusId = h.ResolveId,
                    TriggerAtSec = h.TriggerAtSec,
                    Severity = severity,
                    HintCode = h.HintCode
                });
            }
        }
    }

    private void AddHint(CombatHintKind kind, ulong sourceId, ulong targetId, uint id, uint resolveId, float triggerAtSec, byte severity, string hintCode, bool isActionBased)
    {
        if (_count >= MaxActiveHints)
            return;
        _active[_count++] = new ActiveHint
        {
            Kind = kind,
            SourceEntityId = sourceId,
            TargetEntityId = targetId,
            Id = id,
            ResolveId = resolveId,
            TriggerAtSec = triggerAtSec,
            Severity = severity,
            IsActionBased = isActionBased,
            HintCode = hintCode
        };
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_active, index + 1, _active, index, remaining);
        _active[--_count] = default;
    }
}
