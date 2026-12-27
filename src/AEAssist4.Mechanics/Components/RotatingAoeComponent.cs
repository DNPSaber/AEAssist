using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>旋转光束/扇形/十字（RotatingAoeComponent）组件（零堆分配，支持最多 8 并发序列、按 ActorId 推进及前瞻步进）。</summary>
public sealed class RotatingAoeComponent : EncounterComponent
{
    /// <summary>最大并发旋转序列数。</summary>
    public const int MaxSequences = 8;

    private const int MaxFutureSteps = 2;
    private const float PreSnapshotSec = 0.35f;

    private struct RotatingSequence
    {
        public ulong CasterId;
        public Vector2 OriginXZ;
        public float CurrentFacingRad;
        public float NextActivationSec;
        public int RemainingRotations;
    }

    private readonly RotatingSequence[] _sequences = new RotatingSequence[MaxSequences];
    private int _seqCount;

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
        int maxRotations = 8,
        bool advanceByActorId = false,
        float param3 = 0f)
        : base(module)
    {
        StartActionId = startActionId;
        StepActionId = stepActionId;
        Shape = shape;
        Param1 = MathF.Max(0.5f, param1);
        Param2 = MathF.Max(0f, param2);
        Param3 = MathF.Max(0f, param3);
        IncrementRad = incrementRad;
        TimeBetweenActivationsSec = MathF.Max(0.2f, timeBetweenActivationsSec);
        MaxRotations = Math.Clamp(maxRotations, 1, 24);
        AdvanceByActorId = advanceByActorId;
    }

    /// <summary>起始动作 ID。</summary>
    public uint StartActionId { get; }
    /// <summary>步进动作 ID。</summary>
    public uint StepActionId { get; }
    /// <summary>旋转形状（支持 Cone/Rect/Cross/Circle/Donut/DonutSector/ArcCapsule）。</summary>
    public HazardShape Shape { get; }
    /// <summary>主尺寸。</summary>
    public float Param1 { get; }
    /// <summary>次尺寸。</summary>
    public float Param2 { get; }
    /// <summary>第三尺寸。</summary>
    public float Param3 { get; }
    /// <summary>单步旋转弧度（正=顺时针，负=逆时针）。</summary>
    public float IncrementRad { get; }
    /// <summary>单步间隔秒数。</summary>
    public float TimeBetweenActivationsSec { get; }
    /// <summary>最大旋转次数。</summary>
    public int MaxRotations { get; }
    /// <summary>是否严格按施法者 ActorId 匹配推进序列。</summary>
    public bool AdvanceByActorId { get; }
    /// <summary>当前活跃旋转序列数。</summary>
    public int ActiveSequenceCount => _seqCount;
    /// <summary>首个活跃序列的剩余旋转次数。</summary>
    public int RemainingRotations => _seqCount > 0 ? _sequences[0].RemainingRotations : 0;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_sequences, 0, _seqCount);
        _seqCount = 0;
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
        var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        var nextSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + TimeBetweenActivationsSec;

        for (var i = 0; i < _seqCount; i++)
        {
            if (_sequences[i].CasterId == caster.EntityId && caster.EntityId != 0UL)
            {
                _sequences[i] = new RotatingSequence
                {
                    CasterId = caster.EntityId,
                    OriginXZ = origin,
                    CurrentFacingRad = cast.RotationRad,
                    NextActivationSec = nextSec,
                    RemainingRotations = MaxRotations
                };
                return;
            }
        }
        if (_seqCount >= MaxSequences)
            return;
        _sequences[_seqCount++] = new RotatingSequence
        {
            CasterId = caster.EntityId,
            OriginXZ = origin,
            CurrentFacingRad = cast.RotationRad,
            NextActivationSec = nextSec,
            RemainingRotations = MaxRotations
        };
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != StartActionId)
            return;
        for (var i = _seqCount - 1; i >= 0; i--)
        {
            if (_sequences[i].RemainingRotations == MaxRotations && (_sequences[i].CasterId == 0UL || _sequences[i].CasterId == caster.EntityId))
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_seqCount == 0)
            return;
        if (cast.ActionId != StartActionId && (StepActionId == 0u || cast.ActionId != StepActionId))
            return;

        for (var i = _seqCount - 1; i >= 0; i--)
        {
            if ((AdvanceByActorId || _seqCount > 1)
                && _sequences[i].CasterId != 0UL
                && caster.EntityId != 0UL
                && _sequences[i].CasterId != caster.EntityId)
            {
                continue;
            }

            _sequences[i].RemainingRotations--;
            if (_sequences[i].RemainingRotations <= 0)
                RemoveAt(i);
            else
            {
                _sequences[i].CurrentFacingRad = MechanicsMath.NormalizeSignedAngle(_sequences[i].CurrentFacingRad + IncrementRad);
                _sequences[i].NextActivationSec = nowSec + TimeBetweenActivationsSec;
            }
            return;
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _seqCount - 1; i >= 0; i--)
        {
            if (world.NowSec > _sequences[i].NextActivationSec + (TimeBetweenActivationsSec * 2f))
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_seqCount == 0)
            return;

        var preSnapshot = MathF.Min(PreSnapshotSec, TimeBetweenActivationsSec * 0.5f);
        var baseId = StepActionId != 0u ? StepActionId : StartActionId;

        for (var s = 0; s < _seqCount; s++)
        {
            ref readonly var seq = ref _sequences[s];
            if (seq.RemainingRotations <= 0)
                continue;

            var seqHash = s == 0 ? 0u : unchecked((uint)seq.CasterId * 2654435761u);
            if (seq.NextActivationSec > world.NowSec)
            {
                var startSec = MathF.Max(world.NowSec, seq.NextActivationSec - preSnapshot);
                var spec = CreateStepSpec(seq.OriginXZ, seq.CurrentFacingRad, startSec, seq.NextActivationSec, StartActionId ^ seqHash, StartActionId);
                sink.SubmitHazard(in spec);
            }

            var futureSteps = Math.Min(MaxFutureSteps, seq.RemainingRotations - 1);
            for (var step = 1; step <= futureSteps; step++)
            {
                var hitSec = seq.NextActivationSec + (TimeBetweenActivationsSec * step);
                if (hitSec <= world.NowSec)
                    continue;

                var startSec = MathF.Max(world.NowSec, hitSec - preSnapshot);
                var futureFacing = MechanicsMath.NormalizeSignedAngle(seq.CurrentFacingRad + (IncrementRad * step));
                var futureId = unchecked(baseId ^ seqHash ^ ((uint)step * 2654435761u));
                var futureSpec = CreateStepSpec(seq.OriginXZ, futureFacing, startSec, hitSec, futureId, baseId);
                sink.SubmitFutureHazard(in futureSpec);
            }
        }
    }

    private HazardSpec CreateStepSpec(Vector2 originXZ, float facingRad, float startSec, float endSec, uint id, uint actionId) =>
        Shape switch
        {
            HazardShape.Cross => HazardSpec.Cross(originXZ, facingRad, Param1, Param2, startSec, endSec, id: id, actionId: actionId),
            HazardShape.Rect => HazardSpec.Rect(originXZ, facingRad, Param1, Param2, startSec, endSec, Param3, id: id, actionId: actionId),
            HazardShape.Donut => HazardSpec.Donut(originXZ, Param2, Param1, startSec, endSec, id: id, actionId: actionId),
            HazardShape.Circle => HazardSpec.Circle(originXZ, Param1, startSec, endSec, id: id, actionId: actionId),
            HazardShape.DonutSector => new HazardSpec
            {
                Id = id, ActionId = actionId, Shape = HazardShape.DonutSector, Certainty = HazardCertainty.DeterministicStatic,
                OriginXZ = originXZ, FacingRad = facingRad, Param1 = Param1, Param2 = Param2, Param3 = Param3,
                TargetPartyMask = PartyBitMask.All8, StartSec = startSec, EndSec = endSec, DangerWeight = 1f
            },
            HazardShape.ArcCapsule => new HazardSpec
            {
                Id = id, ActionId = actionId, Shape = HazardShape.ArcCapsule, Certainty = HazardCertainty.DeterministicStatic,
                OriginXZ = originXZ, FacingRad = facingRad, Param1 = Param1, Param2 = Param2, Param3 = Param3,
                TargetPartyMask = PartyBitMask.All8, StartSec = startSec, EndSec = endSec, DangerWeight = 1f
            },
            _ => HazardSpec.Cone(originXZ, facingRad, Param1, Param2, startSec, endSec, id: id, actionId: actionId)
        };

    private void RemoveAt(int index)
    {
        var remaining = _seqCount - index - 1;
        if (remaining > 0) Array.Copy(_sequences, index + 1, _sequences, index, remaining);
        _sequences[--_seqCount] = default;
    }
}
