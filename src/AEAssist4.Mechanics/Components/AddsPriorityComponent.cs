namespace AEAssist4.Mechanics;

/// <summary>转火小怪优先级（AddsPriorityComponent）组件（零堆分配）。</summary>
public sealed class AddsPriorityComponent : EncounterComponent
{
    private readonly uint[] _addDataIds;
    private readonly int _priority;
    private readonly PriorityTargetKind _kind;
    private readonly string _reasonCode;

    /// <summary>构造转火小怪优先级组件。</summary>
    public AddsPriorityComponent(
        EncounterModule module,
        uint[] addDataIds,
        int priority = 10,
        PriorityTargetKind kind = PriorityTargetKind.FocusAdd,
        string reasonCode = "focus_add")
        : base(module)
    {
        _addDataIds = addDataIds ?? [];
        _priority = priority;
        _kind = kind;
        _reasonCode = reasonCode;
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < world.Actors.Length; i++)
        {
            ref readonly var actor = ref world.Actors[i];
            if (actor.IsDead || !actor.IsTargetable || !actor.IsHostile || actor.DataId == 0u)
                continue;

            for (var k = 0; k < _addDataIds.Length; k++)
            {
                if (_addDataIds[k] != actor.DataId)
                    continue;

                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = actor.EntityId,
                    DataId = actor.DataId,
                    Kind = _kind,
                    Priority = _priority,
                    ReasonCode = _reasonCode
                });
                break;
            }
        }
    }
}
