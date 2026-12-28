namespace AEAssist4.Mechanics;

/// <summary>停手/静止/持续移动（StayMoveComponent）组件（零堆分配，覆盖 Pyretic/NoMovement/Freezing）。</summary>
public sealed class StayMoveComponent : EncounterComponent
{
    private bool _active;
    private KinematicsKind _activeKind;
    private uint _activeStatusId;
    private float _startSec;
    private float _endSec;

    /// <summary>构造停手/静止/持续移动组件。</summary>
    public StayMoveComponent(
        EncounterModule module,
        uint pyreticStatusId = 0u,
        uint noMovementStatusId = 0u,
        uint freezingStatusId = 0u)
        : base(module)
    {
        PyreticStatusId = pyreticStatusId;
        NoMovementStatusId = noMovementStatusId;
        FreezingStatusId = freezingStatusId;
    }

    /// <summary>热病（禁动且禁技能）状态 ID。</summary>
    public uint PyreticStatusId { get; }
    /// <summary>加速度炸弹（禁动）状态 ID。</summary>
    public uint NoMovementStatusId { get; }
    /// <summary>冻结/冰花（判定时必须持续移动）状态 ID。</summary>
    public uint FreezingStatusId { get; }

    /// <inheritdoc />
    public override void Reset()
    {
        _active = false;
        _activeStatusId = 0u;
    }

    /// <inheritdoc />
    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (!actor.IsLocalPlayer)
            return;
        if (PyreticStatusId != 0u && status.StatusId == PyreticStatusId)
            Activate(KinematicsKind.Pyretic, status.StatusId, nowSec, status.RemainingSec);
        else if (NoMovementStatusId != 0u && status.StatusId == NoMovementStatusId)
            Activate(KinematicsKind.Acceleration, status.StatusId, nowSec, status.RemainingSec);
        else if (FreezingStatusId != 0u && status.StatusId == FreezingStatusId)
            Activate(KinematicsKind.Freezing, status.StatusId, nowSec, status.RemainingSec);
    }

    /// <inheritdoc />
    public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (actor.IsLocalPlayer && _active && status.StatusId == _activeStatusId)
        {
            _active = false;
            _activeStatusId = 0u;
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (_active && world.NowSec > _endSec + 0.1f)
            _active = false;
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active)
            return;
        sink.SubmitKinematicsOverride(new KinematicsSpec
        {
            Kind = _activeKind,
            OriginXZ = world.Player.PosXZ,
            StartSec = _startSec,
            EndSec = _endSec,
            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
        });
    }

    private void Activate(KinematicsKind kind, uint statusId, float nowSec, float remainingSec)
    {
        _active = true;
        _activeKind = kind;
        _activeStatusId = statusId;
        _startSec = nowSec;
        _endSec = nowSec + MathF.Max(0.5f, remainingSec);
    }
}
