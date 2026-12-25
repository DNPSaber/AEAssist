using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>行进连爆地火（ExaflareComponent）组件（零堆分配，通过 <c>SubmitTrailingWave</c> 展开并向 <c>SubmitFutureHazard</c> 发射后续 1~2 步推进威胁）。</summary>
public sealed class ExaflareComponent : EncounterComponent
{
    /// <summary>最大并发地火轨迹数。</summary>
    public const int MaxLines = 16;

    private const int MaxFutureSteps = 2;
    private const float PreSnapshotSec = 0.35f;
    private const float PostHitSec = 0.15f;

    private struct ExaLine
    {
        public uint WaveId;
        public Vector2 NextPosXZ;
        public Vector2 DirectionXZ;
        public float NextHitSec;
        public int ExplosionsLeft;
    }

    private readonly ExaLine[] _lines = new ExaLine[MaxLines];
    private int _count;
    private uint _nextSeq = 1u;

    /// <summary>构造行进连爆地火组件。</summary>
    public ExaflareComponent(
        EncounterModule module,
        uint firstActionId,
        uint restActionId,
        float radiusYalms,
        float stepDistanceYalms,
        float intervalSec,
        int totalExplosions = 5)
        : base(module)
    {
        FirstActionId = firstActionId;
        RestActionId = restActionId;
        RadiusYalms = MathF.Max(0.5f, radiusYalms);
        StepDistanceYalms = MathF.Max(0.5f, stepDistanceYalms);
        IntervalSec = MathF.Max(0.2f, intervalSec);
        TotalExplosions = Math.Clamp(totalExplosions, 1, 12);
    }

    /// <summary>首跳咏唱动作 ID。</summary>
    public uint FirstActionId { get; }
    /// <summary>后续推进动作 ID。</summary>
    public uint RestActionId { get; }
    /// <summary>单次爆炸半径。</summary>
    public float RadiusYalms { get; }
    /// <summary>每步前进距离。</summary>
    public float StepDistanceYalms { get; }
    /// <summary>每步时间间隔。</summary>
    public float IntervalSec { get; }
    /// <summary>单条地火总爆炸次数。</summary>
    public int TotalExplosions { get; }
    /// <summary>当前活跃地火轨迹数。</summary>
    public int LineCount => _count;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_lines, 0, _count);
        _count = 0;
        _nextSeq = 1u;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (FirstActionId != 0u)
            sink.RegisterOwnedActionId(FirstActionId);
        if (RestActionId != 0u)
            sink.RegisterOwnedActionId(RestActionId);
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != FirstActionId || _count >= MaxLines)
            return;
        var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        var hitAt = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
        _lines[_count++] = new ExaLine
        {
            WaveId = FirstActionId ^ (_nextSeq++ * 2654435761u),
            NextPosXZ = origin,
            DirectionXZ = MechanicsMath.DirectionFromFacing(cast.RotationRad),
            NextHitSec = hitAt,
            ExplosionsLeft = TotalExplosions
        };
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != FirstActionId && (RestActionId == 0u || cast.ActionId != RestActionId))
            return;

        var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) > 2.25f)
                continue;
            _lines[i].ExplosionsLeft--;
            if (_lines[i].ExplosionsLeft <= 0)
                RemoveAt(i);
            else
            {
                _lines[i].NextPosXZ += _lines[i].DirectionXZ * StepDistanceYalms;
                _lines[i].NextHitSec = nowSec + IntervalSec;
            }
            return;
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _lines[i].NextHitSec + (IntervalSec * 2f))
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var preSnapshot = MathF.Min(PreSnapshotSec, IntervalSec * 0.5f);
        for (var i = 0; i < _count; i++)
        {
            ref readonly var l = ref _lines[i];
            if (l.ExplosionsLeft <= 0)
                continue;

            sink.SubmitTrailingWave(new TrailingWaveSpec
            {
                WaveId = l.WaveId,
                ActionId = l.ExplosionsLeft < TotalExplosions && RestActionId != 0u ? RestActionId : FirstActionId,
                OriginXZ = l.NextPosXZ,
                DirectionXZ = l.DirectionXZ,
                RadiusYalms = RadiusYalms,
                StepDistanceYalms = StepDistanceYalms,
                IntervalSec = IntervalSec,
                FirstHitAtSec = l.NextHitSec,
                RemainingSteps = l.ExplosionsLeft
            });

            if (l.ExplosionsLeft <= 1)
                continue;

            var dirLenSq = l.DirectionXZ.LengthSquared();
            var dir = dirLenSq > 1e-6f ? l.DirectionXZ / MathF.Sqrt(dirLenSq) : Vector2.UnitX;
            var futureSteps = Math.Min(MaxFutureSteps, l.ExplosionsLeft - 1);
            for (var step = 1; step <= futureSteps; step++)
            {
                var hitAtSec = l.NextHitSec + (IntervalSec * step);
                var endSec = hitAtSec + PostHitSec;
                if (endSec <= world.NowSec)
                    continue;

                var startSec = MathF.Max(world.NowSec, hitAtSec - preSnapshot);
                var center = l.NextPosXZ + (dir * (StepDistanceYalms * step));
                var futureSpec = HazardSpec.Circle(
                    center,
                    RadiusYalms,
                    startSec,
                    endSec,
                    certainty: HazardCertainty.DeterministicStatic,
                    id: unchecked(l.WaveId + (uint)step),
                    dangerWeight: 1f,
                    isTrailingWave: true,
                    actionId: RestActionId != 0u ? RestActionId : FirstActionId);
                sink.SubmitFutureHazard(in futureSpec);
            }
        }
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_lines, index + 1, _lines, index, remaining);
        _lines[--_count] = default;
    }
}
