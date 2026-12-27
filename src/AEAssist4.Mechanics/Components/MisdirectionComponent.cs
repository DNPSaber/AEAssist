namespace AEAssist4.Mechanics;

/// <summary>错乱指路/旋转指针（MisdirectionComponent）组件（零堆分配，内置支持 Spinning 状态 2973u）。</summary>
public sealed class MisdirectionComponent : EncounterComponent
{
    /// <summary>通用旋转晕眩（Spinning）状态 ID。</summary>
    public const uint SpinningStatusId = 2973u;

    private bool _active;
    private uint _activeStatusId;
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
    /// <summary>当前触发的状态 ID（0 表示未激活）。</summary>
    public uint ActiveStatusId => _activeStatusId;
    /// <summary>当前是否处于错乱或旋转状态。</summary>
    public bool IsMisdirectionActive => _active;

    /// <inheritdoc />
    public override void Reset()
    {
        _active = false;
        _activeStatusId = 0u;
    }

    /// <inheritdoc />
    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (!actor.IsLocalPlayer || !IsTrackedStatus(status.StatusId))
            return;
        _active = true;
        _activeStatusId = status.StatusId;
        _startSec = nowSec;
        _endSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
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
            ExtraParam = (int)_activeStatusId,
            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
        });
    }

    private bool IsTrackedStatus(uint statusId) =>
        (StatusId != 0u && statusId == StatusId) || statusId == SpinningStatusId;
}
