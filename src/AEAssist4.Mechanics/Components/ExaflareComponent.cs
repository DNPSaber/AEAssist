using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>行进连爆地火（ExaflareComponent）组件（零堆分配，支持最多 16 条轨迹、任意形状、CastFinished 推进及前瞻波）。</summary>
public sealed class ExaflareComponent : EncounterComponent
{
    /// <summary>最大并发地火轨迹数。</summary>
    public const int MaxLines = 16;

    /// <summary>最小并发序列数保障。</summary>
    public const int MaxSequences = 8;

    private const int MaxFutureSteps = 2;
    private const float PreSnapshotSec = 0.35f;
    private const float PostHitSec = 0.15f;

    private struct ExaLine
    {
        public ulong CasterId;
        public uint WaveId;
        public Vector2 NextPosXZ;
        public Vector2 DirectionXZ;
        public float FacingRad;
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
        int totalExplosions = 5,
        bool advanceOnCastFinished = false,
        HazardShape shape = HazardShape.Circle,
        float param2 = 0f,
        float param3 = 0f)
        : base(module)
    {
        FirstActionId = firstActionId;
        RestActionId = restActionId;
        RadiusYalms = MathF.Max(0.5f, radiusYalms);
        StepDistanceYalms = MathF.Max(0.5f, stepDistanceYalms);
        IntervalSec = MathF.Max(0.2f, intervalSec);
        TotalExplosions = Math.Clamp(totalExplosions, 1, 12);
        AdvanceOnCastFinished = advanceOnCastFinished;
        Shape = shape;
        Param2 = MathF.Max(0f, param2);
        Param3 = MathF.Max(0f, param3);
    }

    /// <summary>首跳咏唱动作 ID。</summary>
    public uint FirstActionId { get; }
    /// <summary>后续推进动作 ID。</summary>
    public uint RestActionId { get; }
    /// <summary>单次爆炸半径或主尺寸。</summary>
    public float RadiusYalms { get; }
    /// <summary>次尺寸（月环内径/半宽/半角）。</summary>
    public float Param2 { get; }
    /// <summary>第三尺寸（后向长度等）。</summary>
    public float Param3 { get; }
    /// <summary>单次爆炸形状（默认圆形）。</summary>
    public HazardShape Shape { get; }
    /// <summary>是否在 CastFinished 事件推进首跳。</summary>
    public bool AdvanceOnCastFinished { get; }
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
            CasterId = caster.EntityId,
            WaveId = FirstActionId ^ (_nextSeq++ * 2654435761u),
            NextPosXZ = origin,
            DirectionXZ = MechanicsMath.DirectionFromFacing(cast.RotationRad),
            FacingRad = cast.RotationRad,
            NextHitSec = hitAt,
            ExplosionsLeft = TotalExplosions
        };
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (!AdvanceOnCastFinished)
            return;
        if (cast.ActionId != FirstActionId && (RestActionId == 0u || cast.ActionId != RestActionId))
            return;
        AdvanceLine(in caster, in cast, nowSec);
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != FirstActionId && (RestActionId == 0u || cast.ActionId != RestActionId))
            return;
        AdvanceLine(in caster, in cast, nowSec);
    }

    private void AdvanceLine(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        for (var i = _count - 1; i >= 0; i--)
        {
            var posMatch = Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) <= 2.25f;
            var actorMatch = AdvanceOnCastFinished && _lines[i].CasterId != 0UL && _lines[i].CasterId == caster.EntityId;
            if (!posMatch && !actorMatch)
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

            var activeActionId = l.ExplosionsLeft < TotalExplosions && RestActionId != 0u ? RestActionId : FirstActionId;
            if (Shape == HazardShape.Circle)
            {
                sink.SubmitTrailingWave(new TrailingWaveSpec
                {
                    WaveId = l.WaveId,
                    ActionId = activeActionId,
                    OriginXZ = l.NextPosXZ,
                    DirectionXZ = l.DirectionXZ,
                    RadiusYalms = RadiusYalms,
                    StepDistanceYalms = StepDistanceYalms,
                    IntervalSec = IntervalSec,
                    FirstHitAtSec = l.NextHitSec,
                    RemainingSteps = l.ExplosionsLeft
                });
            }
            else if (l.NextHitSec > world.NowSec)
            {
                var startSec = MathF.Max(world.NowSec, l.NextHitSec - preSnapshot);
                var spec = BuildStepSpec(l.NextPosXZ, l.FacingRad, startSec, l.NextHitSec, l.WaveId, activeActionId);
                sink.SubmitHazard(in spec);
            }

            if (l.ExplosionsLeft <= 1)
                continue;

            var dirLenSq = l.DirectionXZ.LengthSquared();
            var dir = dirLenSq > 1e-6f ? l.DirectionXZ / MathF.Sqrt(dirLenSq) : Vector2.UnitX;
            var futureSteps = Math.Min(MaxFutureSteps, l.ExplosionsLeft - 1);
            var futureActionId = RestActionId != 0u ? RestActionId : FirstActionId;
            for (var step = 1; step <= futureSteps; step++)
            {
                var hitAtSec = l.NextHitSec + (IntervalSec * step);
                var endSec = hitAtSec + PostHitSec;
                if (endSec <= world.NowSec)
                    continue;

                var startSec = MathF.Max(world.NowSec, hitAtSec - preSnapshot);
                var center = l.NextPosXZ + (dir * (StepDistanceYalms * step));
                var futureSpec = BuildStepSpec(center, l.FacingRad, startSec, hitAtSec, unchecked(l.WaveId + (uint)step), futureActionId);
                futureSpec = futureSpec with { EndSec = endSec, IsTrailingWave = true };
                sink.SubmitFutureHazard(in futureSpec);
            }
        }
    }

    private HazardSpec BuildStepSpec(Vector2 center, float facingRad, float startSec, float endSec, uint id, uint actionId) =>
        Shape switch
        {
            HazardShape.Donut => HazardSpec.Donut(center, Param2, RadiusYalms, startSec, endSec, id: id, actionId: actionId),
            HazardShape.Rect => HazardSpec.Rect(center, facingRad, RadiusYalms, Param2, startSec, endSec, Param3, id: id, actionId: actionId),
            HazardShape.Cross => HazardSpec.Cross(center, facingRad, RadiusYalms, Param2, startSec, endSec, id: id, actionId: actionId),
            HazardShape.Cone => HazardSpec.Cone(center, facingRad, RadiusYalms, Param2, startSec, endSec, id: id, actionId: actionId),
            _ => HazardSpec.Circle(center, RadiusYalms, startSec, endSec, id: id, isTrailingWave: true, actionId: actionId)
        };

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_lines, index + 1, _lines, index, remaining);
        _lines[--_count] = default;
    }
}
