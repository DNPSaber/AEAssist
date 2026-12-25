namespace AEAssist4.Mechanics;

/// <summary>无敌/禁打状态检测组件：扫描持有指定 StatusId 的实体并提交 <see cref="PriorityTargetKind.Forbidden"/> 抑制（零堆分配）。</summary>
public sealed class InvincibleStatusComponent : EncounterComponent
{
    private readonly uint _statusId;
    private readonly string _reasonCode;

    /// <summary>构造无敌状态抑制组件。</summary>
    public InvincibleStatusComponent(
        EncounterModule module,
        uint statusId = 325u,
        string reasonCode = "invincible_status")
        : base(module)
    {
        _statusId = statusId;
        _reasonCode = reasonCode;
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < world.Statuses.Length; i++)
        {
            ref readonly var s = ref world.Statuses[i];
            if (s.StatusId != _statusId || s.TargetEntityId == 0UL)
                continue;

            sink.SubmitPriorityTarget(new PriorityTargetSpec
            {
                EntityId = s.TargetEntityId,
                Kind = PriorityTargetKind.Forbidden,
                Priority = 100,
                ReasonCode = _reasonCode
            });
        }
    }
}
