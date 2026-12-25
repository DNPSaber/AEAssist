namespace AEAssist4.Mechanics;

/// <summary>冰面滑行（ThinIceComponent）组件（零堆分配）。</summary>
public sealed class ThinIceComponent : EncounterComponent
{
    private bool _active;
    private float _startSec;
    private float _endSec;

    /// <summary>构造冰面滑行组件。</summary>
    public ThinIceComponent(EncounterModule module, uint statusId, float slideDistanceYalms = 10f)
        : base(module)
    {
        StatusId = statusId;
        SlideDistanceYalms = MathF.Max(1f, slideDistanceYalms);
    }

    /// <summary>冰面滑行状态 ID。</summary>
    public uint StatusId { get; }
    /// <summary>预计滑行距离。</summary>
    public float SlideDistanceYalms { get; }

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
        var optimalFacing = ForcedMarch.SolveOptimalFacingRad(in world, 0f, SlideDistanceYalms);
        sink.SubmitKinematicsOverride(new KinematicsSpec
        {
            Kind = KinematicsKind.ThinIce,
            OriginXZ = world.Player.PosXZ,
            DirectionRad = optimalFacing,
            DistanceYalms = SlideDistanceYalms,
            StartSec = _startSec,
            EndSec = _endSec,
            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
        });
    }
}
