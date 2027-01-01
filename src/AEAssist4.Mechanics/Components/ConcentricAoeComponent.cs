using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>同心扩散/收缩环（ConcentricAoeComponent）组件（零堆分配，支持最多 8 并发序列与任意形状）。</summary>
public sealed class ConcentricAoeComponent : EncounterComponent
{
    /// <summary>最大并发同心序列数。</summary>
    public const int MaxSequences = 8;

    private const int MaxFutureSteps = 2;
    private const float PreSnapshotSec = 0.35f;

    private struct SequenceEntry
    {
        public ulong CasterId;
        public int CurrentIndex;
        public bool HasAdvanced;
        public Vector2 CenterXZ;
        public float FacingRad;
        public float NextHitSec;
    }

    private readonly SequenceEntry[] _sequences = new SequenceEntry[MaxSequences];
    private int _seqCount;
    private readonly uint[] _actionIds;
    private readonly float[] _innerRadii;
    private readonly float[] _outerRadii;
    private readonly float _intervalSec;
    private readonly bool _reverseOrder;
    private readonly HazardShape _shape;
    private readonly float _param3;

    /// <summary>构造同心扩散/收缩环组件。</summary>
    public ConcentricAoeComponent(
        EncounterModule module,
        uint[] actionIds,
        float[] innerRadii,
        float[] outerRadii,
        float intervalSec = 2f,
        bool reverseOrder = false,
        HazardShape shape = HazardShape.Donut,
        float param3 = 0f)
        : base(module)
    {
        _actionIds = actionIds ?? [];
        _innerRadii = innerRadii ?? [];
        _outerRadii = outerRadii ?? [];
        _intervalSec = MathF.Max(0.2f, intervalSec);
        _reverseOrder = reverseOrder;
        _shape = shape;
        _param3 = MathF.Max(0f, param3);
    }

    /// <summary>当前活跃序列数。</summary>
    public int ActiveSequenceCount => _seqCount;
    /// <summary>首个活跃环序号（-1 表示未激活）。</summary>
    public int CurrentStepIndex => _seqCount > 0 ? _sequences[0].CurrentIndex : -1;

    internal bool MatchesActionId(uint actionId)
    {
        if (actionId == 0u)
            return false;
        for (var i = 0; i < _actionIds.Length; i++)
        {
            if (_actionIds[i] == actionId)
                return true;
        }
        return false;
    }

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_sequences, 0, _seqCount);
        _seqCount = 0;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        for (var i = 0; i < _actionIds.Length; i++)
        {
            if (_actionIds[i] != 0u)
                sink.RegisterOwnedActionId(_actionIds[i]);
        }
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_actionIds.Length == 0 || cast.ActionId != _actionIds[0])
            return;
        var center = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        var startIdx = _reverseOrder ? _actionIds.Length - 1 : 0;
        var hitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;

        for (var i = 0; i < _seqCount; i++)
        {
            if (_sequences[i].CasterId == caster.EntityId && caster.EntityId != 0UL)
            {
                _sequences[i] = new SequenceEntry
                {
                    CasterId = caster.EntityId,
                    CurrentIndex = startIdx,
                    HasAdvanced = false,
                    CenterXZ = center,
                    FacingRad = cast.RotationRad,
                    NextHitSec = hitSec
                };
                return;
            }
        }
        if (_seqCount >= MaxSequences)
            return;
        _sequences[_seqCount++] = new SequenceEntry
        {
            CasterId = caster.EntityId,
            CurrentIndex = startIdx,
            HasAdvanced = false,
            CenterXZ = center,
            FacingRad = cast.RotationRad,
            NextHitSec = hitSec
        };
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_actionIds.Length == 0 || cast.ActionId != _actionIds[0])
            return;
        for (var i = _seqCount - 1; i >= 0; i--)
        {
            if (!_sequences[i].HasAdvanced && (_sequences[i].CasterId == 0UL || _sequences[i].CasterId == caster.EntityId))
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_seqCount == 0)
            return;

        var matchedIdx = -1;
        for (var i = _seqCount - 1; i >= 0; i--)
        {
            ref var seq = ref _sequences[i];
            if (seq.CurrentIndex < 0 || seq.CurrentIndex >= _actionIds.Length)
                continue;
            if (cast.ActionId != _actionIds[seq.CurrentIndex])
                continue;
            if (_seqCount == 1 || seq.CasterId == 0UL || caster.EntityId == 0UL || seq.CasterId == caster.EntityId)
            {
                matchedIdx = i;
                break;
            }
        }

        // 多序列且多 Helper 分离施放（如神龙 49171/49172/49173）时，按圆心距离回退匹配最近同心环序列。
        if (matchedIdx < 0 && _seqCount > 1)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var bestDistSq = 2.25f;
            for (var i = _seqCount - 1; i >= 0; i--)
            {
                ref var seq = ref _sequences[i];
                if (seq.CurrentIndex < 0 || seq.CurrentIndex >= _actionIds.Length)
                    continue;
                if (cast.ActionId != _actionIds[seq.CurrentIndex])
                    continue;
                var distSq = Vector2.DistanceSquared(seq.CenterXZ, origin);
                if (distSq <= bestDistSq)
                {
                    bestDistSq = distSq;
                    matchedIdx = i;
                }
            }
        }

        if (matchedIdx < 0)
            return;

        ref var target = ref _sequences[matchedIdx];
        target.HasAdvanced = true;
        target.CurrentIndex += _reverseOrder ? -1 : 1;
        if (target.CurrentIndex < 0 || target.CurrentIndex >= _actionIds.Length)
            RemoveAt(matchedIdx);
        else
            target.NextHitSec = nowSec + _intervalSec;
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _seqCount - 1; i >= 0; i--)
        {
            if (world.NowSec > _sequences[i].NextHitSec + (_intervalSec * 2f))
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_seqCount == 0)
            return;

        var preSnapshot = MathF.Min(PreSnapshotSec, _intervalSec * 0.5f);
        var stepDir = _reverseOrder ? -1 : 1;

        for (var s = 0; s < _seqCount; s++)
        {
            ref readonly var seq = ref _sequences[s];
            if (seq.CurrentIndex < 0 || seq.CurrentIndex >= _outerRadii.Length)
                continue;

            var seqHash = s == 0 ? 0u : unchecked((uint)seq.CasterId * 2654435761u);
            if (seq.NextHitSec > world.NowSec)
            {
                var inner = seq.CurrentIndex < _innerRadii.Length ? _innerRadii[seq.CurrentIndex] : 0f;
                var outer = _outerRadii[seq.CurrentIndex];
                var actionId = seq.CurrentIndex < _actionIds.Length ? _actionIds[seq.CurrentIndex] : 0u;
                var id = (actionId != 0u ? actionId : 8400u) ^ seqHash;
                var startSec = MathF.Max(world.NowSec, seq.NextHitSec - preSnapshot);
                var spec = BuildRingSpec(seq.CenterXZ, seq.FacingRad, inner, outer, startSec, seq.NextHitSec, id, actionId);
                sink.SubmitHazard(in spec);
            }

            for (var step = 1; step <= MaxFutureSteps; step++)
            {
                var nextIdx = seq.CurrentIndex + (stepDir * step);
                if (nextIdx < 0 || nextIdx >= _outerRadii.Length || (_actionIds.Length > 0 && nextIdx >= _actionIds.Length))
                    break;

                var hitSec = seq.NextHitSec + (_intervalSec * step);
                if (hitSec <= world.NowSec)
                    continue;

                var nextInner = nextIdx < _innerRadii.Length ? _innerRadii[nextIdx] : 0f;
                var nextOuter = _outerRadii[nextIdx];
                if (nextOuter <= 0.05f || (_shape is HazardShape.Circle or HazardShape.Donut && nextOuter <= nextInner + 0.05f))
                    continue;

                var startSec = MathF.Max(world.NowSec, hitSec - preSnapshot);
                var nextActionId = nextIdx < _actionIds.Length ? _actionIds[nextIdx] : 0u;
                var nextId = (nextActionId != 0u ? nextActionId : unchecked(8400u + (uint)nextIdx)) ^ seqHash;
                var futureSpec = BuildRingSpec(seq.CenterXZ, seq.FacingRad, nextInner, nextOuter, startSec, hitSec, nextId, nextActionId);
                sink.SubmitFutureHazard(in futureSpec);
            }
        }
    }

    private HazardSpec BuildRingSpec(Vector2 center, float facingRad, float inner, float outer, float startSec, float endSec, uint id, uint actionId) =>
        _shape switch
        {
            HazardShape.Rect => HazardSpec.Rect(center, facingRad, outer, inner, startSec, endSec, _param3, id: id, actionId: actionId),
            HazardShape.Cross => HazardSpec.Cross(center, facingRad, outer, inner, startSec, endSec, id: id, actionId: actionId),
            HazardShape.Cone => HazardSpec.Cone(center, facingRad, outer, inner, startSec, endSec, id: id, actionId: actionId),
            HazardShape.DonutSector => new HazardSpec
            {
                Id = id, ActionId = actionId, Shape = HazardShape.DonutSector, Certainty = HazardCertainty.DeterministicStatic,
                OriginXZ = center, FacingRad = facingRad, Param1 = outer, Param2 = inner, Param3 = _param3,
                TargetPartyMask = PartyBitMask.All8, StartSec = startSec, EndSec = endSec, DangerWeight = 1f
            },
            _ => inner > 0.05f
                ? HazardSpec.Donut(center, inner, outer, startSec, endSec, id: id, actionId: actionId)
                : HazardSpec.Circle(center, outer, startSec, endSec, id: id, actionId: actionId)
        };

    private void RemoveAt(int index)
    {
        var remaining = _seqCount - index - 1;
        if (remaining > 0) Array.Copy(_sequences, index + 1, _sequences, index, remaining);
        _sequences[--_seqCount] = default;
    }
}
