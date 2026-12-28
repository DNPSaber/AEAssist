namespace AEAssist4.Mechanics;

/// <summary>冰面滑行（ThinIceComponent）组件（零堆分配，支持 <c>0.1f * ExtraParam</c> 动态滑行距离、停墙及禁区生成选项）。</summary>
public sealed class ThinIceComponent : EncounterComponent
{
    private bool _active;
    private float _startSec;
    private float _endSec;
    private float _activeSlideDistanceYalms;

    /// <summary>构造冰面滑行组件。</summary>
    public ThinIceComponent(
        EncounterModule module,
        uint statusId,
        float slideDistanceYalms = 10f,
        bool stopAtWall = false,
        bool createForbiddenZones = false)
        : base(module)
    {
        StatusId = statusId;
        SlideDistanceYalms = MathF.Max(1f, slideDistanceYalms);
        _activeSlideDistanceYalms = SlideDistanceYalms;
        StopAtWall = stopAtWall;
        CreateForbiddenZones = createForbiddenZones;
    }

    /// <summary>冰面滑行状态 ID。</summary>
    public uint StatusId { get; }
    /// <summary>默认滑行距离。</summary>
    public float SlideDistanceYalms { get; }
    /// <summary>当前生效的滑行距离（当状态 ExtraParam &gt; 0 时取 <c>0.1f * ExtraParam</c>）。</summary>
    public float ActiveSlideDistanceYalms => _activeSlideDistanceYalms;
    /// <summary>碰场地边缘是否停下。</summary>
    public bool StopAtWall { get; }
    /// <summary>是否在冰滑时生成禁区提示。</summary>
    public bool CreateForbiddenZones { get; }

    /// <inheritdoc />
    public override void Reset()
    {
        _active = false;
        _activeSlideDistanceYalms = SlideDistanceYalms;
    }

    /// <inheritdoc />
    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (!actor.IsLocalPlayer || status.StatusId != StatusId)
            return;
        _active = true;
        _startSec = nowSec;
        _endSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
        _activeSlideDistanceYalms = status.ExtraParam > 0 ? MathF.Max(0.1f, status.ExtraParam * 0.1f) : SlideDistanceYalms;
    }

    /// <inheritdoc />
    public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (actor.IsLocalPlayer && status.StatusId == StatusId)
        {
            _active = false;
            _activeSlideDistanceYalms = SlideDistanceYalms;
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active)
            return;
        var optimalFacing = ForcedMarch.SolveOptimalFacingRad(in world, 0f, _activeSlideDistanceYalms, StopAtWall);
        sink.SubmitKinematicsOverride(new KinematicsSpec
        {
            Kind = KinematicsKind.ThinIce,
            OriginXZ = world.Player.PosXZ,
            DirectionRad = optimalFacing,
            DistanceYalms = _activeSlideDistanceYalms,
            StartSec = _startSec,
            EndSec = _endSec,
            StopAtWall = StopAtWall,
            ExtraParam = CreateForbiddenZones ? 1 : 0,
            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
        });
    }
}
