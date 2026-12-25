namespace AEAssist4.Mechanics;

/// <summary>错乱指路/旋转指针（MisdirectionComponent）组件（零堆分配）。</summary>
public sealed class MisdirectionComponent : EncounterComponent
{
    private bool _active;
    private float _startSec;
    private float _endSec;

    /// <summary>构造错乱指路组件。</summary>
    public MisdirectionComponent(EncounterModule module, uint statusId, float angularSpeedRadPerSec = 2.0f)
        : base(module)
    {
        StatusId = statusId;
        AngularSpeedRadPerSec = angularSpeedRadPerSec;
    }

    /// <summary>错乱状态 ID。</summary>
    public uint StatusId { get; }
    /// <summary>指针旋转角速度（rad/s）。</summary>
    public float AngularSpeedRadPerSec { get; }

    /// <inheritdoc />
    public override void Reset() => _active = false;

    /// <inheritdoc />
    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (!actor.IsPlayer || status.StatusId != StatusId)
            return;
        _active = true;
        _startSec = nowSec;
        _endSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
    }

    /// <inheritdoc />
    public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (actor.IsPlayer && status.StatusId == StatusId)
            _active = false;
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active)
            return;
        sink.SubmitKinematicsOverride(new KinematicsSpec
        {
            Kind = KinematicsKind.Misdirection,
            OriginXZ = world.Player.PosXZ,
            DirectionRad = AngularSpeedRadPerSec,
            StartSec = _startSec,
            EndSec = _endSec,
            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
        });
    }
}
