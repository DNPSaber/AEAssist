using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>击退/吸引（Knockback）组件（完整支持径向与定向击退语义，保留 TargetPartyMask 与真实 (0, 0) 坐标）。</summary>
public sealed class Knockback : EncounterComponent
{
    private bool _active;
    private Vector2 _originXZ;
    private float _directionRad;
    private float _startSec;
    private float _endSec;

    /// <summary>构造击退/吸引组件。</summary>
    public Knockback(EncounterModule module, uint actionId, float distanceYalms,
        bool isRadial = true, bool ignoreImmunity = false, bool isDrawIn = false,
        float? fixedDirectionRad = null, bool isSplitLeftRight = false, Vector2? fixedOriginXZ = null)
        : base(module)
    {
        ActionId = actionId;
        DistanceYalms = MathF.Max(0.5f, distanceYalms);
        IsRadial = !isSplitLeftRight && isRadial;
        IsSplitLeftRight = isSplitLeftRight;
        IgnoreImmunity = ignoreImmunity;
        IsDrawIn = isDrawIn;
        FixedDirectionRad = fixedDirectionRad;
        FixedOriginXZ = fixedOriginXZ;
    }

    /// <summary>击退动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>击退距离。</summary>
    public float DistanceYalms { get; }
    /// <summary>是否为径向击退（false = 定向击退）。</summary>
    public bool IsRadial { get; }
    /// <summary>是否为左右分裂定向击退（+90° / -90°）。</summary>
    public bool IsSplitLeftRight { get; }
    /// <summary>是否无视防击退免疫。</summary>
    public bool IgnoreImmunity { get; }
    /// <summary>是否为吸引。</summary>
    public bool IsDrawIn { get; }
    /// <summary>可选固定定向击退方向弧度（优先于施法旋转角）。</summary>
    public float? FixedDirectionRad { get; }
    /// <summary>可选固定击退原点/分界线锚点（优先于施法者与地面坐标，如场地正中左右分裂击退）。</summary>
    public Vector2? FixedOriginXZ { get; }

    /// <inheritdoc />
    public override void Reset() => _active = false;

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId) return;
        _active = true;
        _originXZ = FixedOriginXZ ?? (cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
        _directionRad = FixedDirectionRad ?? cast.RotationRad;
        _startSec = nowSec;
        _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == ActionId) _active = false;
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (_active && world.NowSec > _endSec + 0.1f) _active = false;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active) return;
        sink.SubmitKinematicsOverride(new KinematicsSpec
        {
            Kind = KinematicsKind.Knockback,
            OriginXZ = _originXZ,
            DirectionRad = _directionRad,
            DistanceYalms = IsDrawIn ? -DistanceYalms : DistanceYalms,
            StartSec = _startSec,
            EndSec = _endSec,
            IsRadial = IsRadial,
            IsSplitLeftRight = IsSplitLeftRight,
            ImmuneCanNegate = !IgnoreImmunity,
            TargetPartyMask = PartyBitMask.All8
        });
    }
}

/// <summary>强制移动（ForcedMarch）组件。</summary>
public sealed class ForcedMarch : EncounterComponent
{
    private bool _active;
    private uint _activeStatusId;
    private float _directionOffsetRad;
    private float _startSec;
    private float _endSec;

    /// <summary>构造强制移动组件。</summary>
    public ForcedMarch(EncounterModule module, uint forwardStatusId, uint backwardStatusId = 0u,
        uint leftStatusId = 0u, uint rightStatusId = 0u, float marchDistanceYalms = 12f) : base(module)
    {
        ForwardStatusId = forwardStatusId;
        BackwardStatusId = backwardStatusId;
        LeftStatusId = leftStatusId;
        RightStatusId = rightStatusId;
        MarchDistanceYalms = MathF.Max(1f, marchDistanceYalms);
    }

    /// <summary>向前状态 ID。</summary>
    public uint ForwardStatusId { get; }
    /// <summary>向后状态 ID。</summary>
    public uint BackwardStatusId { get; }
    /// <summary>向左状态 ID。</summary>
    public uint LeftStatusId { get; }
    /// <summary>向右状态 ID。</summary>
    public uint RightStatusId { get; }
    /// <summary>移动距离。</summary>
    public float MarchDistanceYalms { get; }

    /// <inheritdoc />
    public override void Reset() { _active = false; _activeStatusId = 0u; }

    /// <inheritdoc />
    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (!actor.IsPlayer) return;
        if (ForwardStatusId != 0u && status.StatusId == ForwardStatusId) Activate(status.StatusId, 0f, nowSec, status.RemainingSec);
        else if (BackwardStatusId != 0u && status.StatusId == BackwardStatusId) Activate(status.StatusId, MathF.PI, nowSec, status.RemainingSec);
        else if (LeftStatusId != 0u && status.StatusId == LeftStatusId) Activate(status.StatusId, MathF.PI * 0.5f, nowSec, status.RemainingSec);
        else if (RightStatusId != 0u && status.StatusId == RightStatusId) Activate(status.StatusId, -MathF.PI * 0.5f, nowSec, status.RemainingSec);
    }

    /// <inheritdoc />
    public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (actor.IsPlayer && _active && status.StatusId == _activeStatusId)
        {
            _active = false;
            _activeStatusId = 0u;
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active) return;
        var optimalFacingRad = SolveOptimalFacingRad(in world, _directionOffsetRad, MarchDistanceYalms);
        var travelDirRad = MechanicsMath.NormalizeSignedAngle(optimalFacingRad + _directionOffsetRad);
        sink.SubmitKinematicsOverride(new KinematicsSpec
        {
            Kind = KinematicsKind.ForcedMarch, OriginXZ = world.Player.PosXZ,
            DirectionRad = travelDirRad,
            DistanceYalms = MarchDistanceYalms, StartSec = _startSec, EndSec = _endSec,
            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
        });
    }

    /// <summary>求解保持强制移动终点与路径落在场地边界内的最优玩家朝向弧度（零堆分配）。</summary>
    public static float SolveOptimalFacingRad(in EncounterWorldView world, float directionOffsetRad, float marchDistanceYalms)
    {
        var arena = world.Arena.ToArenaBounds();
        var currentFacing = world.Player.FacingRad;
        if (arena.IsUnbounded)
            return MechanicsMath.NormalizeSignedAngle(currentFacing);

        var pos = world.Player.PosXZ;
        var dist = MathF.Max(0.5f, marchDistanceYalms);
        var bestFacing = MechanicsMath.NormalizeSignedAngle(currentFacing);
        var bestScore = float.NegativeInfinity;
        const int SampleCount = 24;

        for (var i = 0; i < SampleCount; i++)
        {
            var deltaAng = (MechanicsMath.TwoPi / SampleCount) * i;
            var candFacing = MechanicsMath.NormalizeSignedAngle(currentFacing + deltaAng);
            var marchDir = MechanicsMath.DirectionFromFacing(candFacing + directionOffsetRad);
            var landing = pos + (marchDir * dist);
            var endSdf = arena.SignedDistanceInside(landing, applyPlayerInset: true);

            // 检查中段采样，防止路径穿过场地中间空洞。
            var pathMinSdf = endSdf;
            for (var s = 1; s <= 4; s++)
            {
                var pt = pos + (marchDir * (dist * (s * 0.2f)));
                var segSdf = arena.SignedDistanceInside(pt, applyPlayerInset: true);
                if (segSdf < pathMinSdf)
                    pathMinSdf = segSdf;
            }

            var turnPenalty = MathF.Abs(MechanicsMath.AngleDelta(currentFacing, candFacing)) * 0.15f;
            var score = pathMinSdf - turnPenalty;
            if (pathMinSdf >= 0f && endSdf >= 0f)
                score += 100f;

            if (score > bestScore)
            {
                bestScore = score;
                bestFacing = candFacing;
            }
        }

        return bestFacing;
    }

    private void Activate(uint statusId, float offsetRad, float nowSec, float remainingSec)
    {
        _active = true; _activeStatusId = statusId; _directionOffsetRad = offsetRad; _startSec = nowSec; _endSec = nowSec + MathF.Max(0.5f, remainingSec);
    }
}

/// <summary>凝视背对（Gaze）组件。</summary>
public sealed class Gaze : EncounterComponent
{
    private bool _active;
    private ulong _sourceEntityId;
    private Vector2 _originXZ;
    private float _startSec;
    private float _endSec;

    /// <summary>构造凝视组件。</summary>
    public Gaze(EncounterModule module, uint actionId, bool invertLookAt = false) : base(module)
    {
        ActionId = actionId;
        InvertLookAt = invertLookAt;
    }

    /// <summary>凝视动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>是否反向直视。</summary>
    public bool InvertLookAt { get; }

    /// <inheritdoc />
    public override void Reset() => _active = false;

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId) return;
        _active = true;
        _sourceEntityId = caster.EntityId;
        _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        _startSec = nowSec;
        _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == ActionId) _active = false;
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (_active && world.NowSec > _endSec + 0.1f) _active = false;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active) return;
        sink.SubmitKinematicsOverride(new KinematicsSpec
        {
            Kind = KinematicsKind.Gaze, OriginXZ = _originXZ, StartSec = _startSec, EndSec = _endSec,
            ActionId = ActionId, SourceEntityId = _sourceEntityId,
            ExtraParam = InvertLookAt ? 1 : 0, TargetPartyMask = PartyBitMask.All8
        });
    }
}
