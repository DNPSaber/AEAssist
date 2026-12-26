using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>旋转光束/扇形/十字（RotatingAoeComponent）组件（零堆分配，向 <c>SubmitFutureHazard</c> 发射后续 1~2 个步进旋转角度）。</summary>
public sealed class RotatingAoeComponent : EncounterComponent
{
    private const int MaxFutureSteps = 2;
    private const float PreSnapshotSec = 0.35f;

    private bool _active;
    private Vector2 _originXZ;
    private float _currentFacingRad;
    private float _nextActivationSec;
    private int _remainingRotations;

    /// <summary>构造旋转 AoE 组件。</summary>
    public RotatingAoeComponent(
        EncounterModule module,
        uint startActionId,
        uint stepActionId,
        HazardShape shape,
        float param1,
        float param2,
        float incrementRad,
        float timeBetweenActivationsSec,
        int maxRotations = 8)
        : base(module)
    {
        StartActionId = startActionId;
        StepActionId = stepActionId;
        Shape = shape;
        Param1 = MathF.Max(1f, param1);
        Param2 = MathF.Max(0.1f, param2);
        IncrementRad = incrementRad;
        TimeBetweenActivationsSec = MathF.Max(0.2f, timeBetweenActivationsSec);
        MaxRotations = Math.Clamp(maxRotations, 1, 24);
    }

    /// <summary>起始动作 ID。</summary>
    public uint StartActionId { get; }
    /// <summary>步进动作 ID。</summary>
    public uint StepActionId { get; }
    /// <summary>旋转形状（Cone/Rect/Cross）。</summary>
    public HazardShape Shape { get; }
    /// <summary>主尺寸。</summary>
    public float Param1 { get; }
    /// <summary>次尺寸。</summary>
    public float Param2 { get; }
    /// <summary>单步旋转弧度（正=顺时针，负=逆时针）。</summary>
    public float IncrementRad { get; }
    /// <summary>单步间隔秒数。</summary>
    public float TimeBetweenActivationsSec { get; }
    /// <summary>最大旋转次数。</summary>
    public int MaxRotations { get; }
    /// <summary>剩余旋转次数。</summary>
    public int RemainingRotations => _remainingRotations;

    /// <inheritdoc />
    public override void Reset()
    {
        _active = false;
        _remainingRotations = 0;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (StartActionId != 0u)
            sink.RegisterOwnedActionId(StartActionId);
        if (StepActionId != 0u)
            sink.RegisterOwnedActionId(StepActionId);
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != StartActionId)
            return;
        _active = true;
        _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        _currentFacingRad = cast.RotationRad;
        _nextActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + TimeBetweenActivationsSec;
        _remainingRotations = MaxRotations;
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_active && cast.ActionId == StartActionId && _remainingRotations == MaxRotations)
        {
            _active = false;
            _remainingRotations = 0;
        }
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (!_active)
            return;
        if (cast.ActionId == StartActionId || (StepActionId != 0u && cast.ActionId == StepActionId))
        {
            _remainingRotations--;
            if (_remainingRotations <= 0)
            {
                _active = false;
            }
            else
            {
                _currentFacingRad = MechanicsMath.NormalizeSignedAngle(_currentFacingRad + IncrementRad);
                _nextActivationSec = nowSec + TimeBetweenActivationsSec;
            }
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (_active && world.NowSec > _nextActivationSec + (TimeBetweenActivationsSec * 2f))
        {
            _active = false;
            _remainingRotations = 0;
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active || _remainingRotations <= 0)
            return;

        var preSnapshot = MathF.Min(PreSnapshotSec, TimeBetweenActivationsSec * 0.5f);
        if (_nextActivationSec > world.NowSec)
        {
            var startSec = MathF.Max(world.NowSec, _nextActivationSec - preSnapshot);
            var spec = CreateStepSpec(_currentFacingRad, startSec, _nextActivationSec, StartActionId, StartActionId);
            sink.SubmitHazard(in spec);
        }

        var futureSteps = Math.Min(MaxFutureSteps, _remainingRotations - 1);
        if (futureSteps <= 0)
            return;

        var baseId = StepActionId != 0u ? StepActionId : StartActionId;
        for (var step = 1; step <= futureSteps; step++)
        {
            var hitSec = _nextActivationSec + (TimeBetweenActivationsSec * step);
            if (hitSec <= world.NowSec)
                continue;

            var startSec = MathF.Max(world.NowSec, hitSec - preSnapshot);
            var futureFacing = MechanicsMath.NormalizeSignedAngle(_currentFacingRad + (IncrementRad * step));
            var futureId = unchecked(baseId ^ ((uint)step * 2654435761u));
            var futureSpec = CreateStepSpec(futureFacing, startSec, hitSec, futureId, baseId);
            sink.SubmitFutureHazard(in futureSpec);
        }
    }

    private HazardSpec CreateStepSpec(float facingRad, float startSec, float endSec, uint id, uint actionId) =>
        Shape switch
        {
            HazardShape.Cross => HazardSpec.Cross(_originXZ, facingRad, Param1, Param2, startSec, endSec, id: id, actionId: actionId),
            HazardShape.Rect => HazardSpec.Rect(_originXZ, facingRad, Param1, Param2, startSec, endSec, id: id, actionId: actionId),
            _ => HazardSpec.Cone(_originXZ, facingRad, Param1, Param2, startSec, endSec, id: id, actionId: actionId)
        };
}
