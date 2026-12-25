namespace AEAssist4.Mechanics;

/// <summary>定向招架/反击护盾（DirectionalParryComponent）组件（零堆分配）。</summary>
public sealed class DirectionalParryComponent : EncounterComponent
{
    private bool _active;
    private ulong _sourceEntityId;
    private float _directionOffsetRad;
    private float _halfAngleRad;
    private float _triggerAtSec;

    /// <summary>构造定向招架提示组件。</summary>
    public DirectionalParryComponent(
        EncounterModule module,
        uint statusId,
        float directionOffsetRad = 0f,
        float halfAngleRad = MathF.PI * 0.25f)
        : base(module)
    {
        StatusId = statusId;
        _directionOffsetRad = directionOffsetRad;
        _halfAngleRad = Math.Clamp(halfAngleRad, 0.05f, MathF.PI);
    }

    /// <summary>定向招架状态 ID。</summary>
    public uint StatusId { get; }

    /// <inheritdoc />
    public override void Reset()
    {
        _active = false;
        _sourceEntityId = 0UL;
    }

    /// <inheritdoc />
    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (status.StatusId != StatusId)
            return;
        _active = true;
        _sourceEntityId = actor.EntityId;
        _triggerAtSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
    }

    /// <inheritdoc />
    public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (status.StatusId == StatusId && actor.EntityId == _sourceEntityId)
            _active = false;
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active || _sourceEntityId == 0UL || !world.TryFindActor(_sourceEntityId, out var actor) || actor.IsDead)
            return;
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.DirectionalParry,
            SourceEntityId = actor.EntityId,
            ActionOrStatusId = StatusId,
            TriggerAtSec = _triggerAtSec,
            DirectionRad = MechanicsMath.NormalizeSignedAngle(actor.FacingRad + _directionOffsetRad),
            ArcHalfAngleRad = _halfAngleRad,
            Severity = 3,
            HintCode = "directional_parry"
        });
    }
}
