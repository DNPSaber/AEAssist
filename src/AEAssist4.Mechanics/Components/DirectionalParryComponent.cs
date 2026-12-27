namespace AEAssist4.Mechanics;

/// <summary>定向招架/反击护盾（DirectionalParryComponent）组件（零堆分配，支持最多 8 目标与 <c>ExtraParam &amp; 0xF</c> 四向位掩码）。</summary>
public sealed class DirectionalParryComponent : EncounterComponent
{
    /// <summary>最大并发追踪目标数。</summary>
    public const int MaxTrackedActors = 8;

    /// <summary>前方招架位（Bit 0）。</summary>
    public const byte SideFront = 1 << 0;
    /// <summary>后方招架位（Bit 1）。</summary>
    public const byte SideBack = 1 << 1;
    /// <summary>左侧招架位（Bit 2）。</summary>
    public const byte SideLeft = 1 << 2;
    /// <summary>右侧招架位（Bit 3）。</summary>
    public const byte SideRight = 1 << 3;

    private struct ParryEntry
    {
        public ulong ActorId;
        public byte SideMask;
        public float TriggerAtSec;
        public bool IsPrediction;
        public bool UseFallbackOffset;
    }

    private readonly ParryEntry[] _parries = new ParryEntry[MaxTrackedActors];
    private int _count;
    private readonly float _directionOffsetRad;
    private readonly float _halfAngleRad;

    /// <summary>构造定向招架提示组件。</summary>
    public DirectionalParryComponent(
        EncounterModule module,
        uint statusId,
        float directionOffsetRad = 0f,
        float halfAngleRad = MathF.PI * 0.25f)
        : base(module)
    {
        StatusId = statusId;
        _directionOffsetRad = directionOffsetRad;
        _halfAngleRad = Math.Clamp(halfAngleRad, 0.05f, MathF.PI);
    }

    /// <summary>定向招架状态 ID。</summary>
    public uint StatusId { get; }

    /// <summary>当前追踪的目标数。</summary>
    public int ActiveCount => _count;

    /// <summary>预注册某个目标的定向招架方位掩码（Front=1, Back=2, Left=4, Right=8），在状态实际落地前提前提示。</summary>
    public void PredictParrySide(ulong actorId, byte sideMask, float endSec)
    {
        var mask = (byte)(sideMask & 0x0F);
        if (actorId == 0UL || mask == 0)
            return;
        UpsertEntry(actorId, mask, endSec, isPrediction: true, useFallbackOffset: false);
    }

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_parries, 0, _count);
        _count = 0;
    }

    /// <inheritdoc />
    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (status.StatusId != StatusId)
            return;
        var mask = (byte)(status.ExtraParam & 0x0F);
        var endSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
        if (mask != 0)
            UpsertEntry(actor.EntityId, mask, endSec, isPrediction: false, useFallbackOffset: false);
        else
            UpsertEntry(actor.EntityId, 0, endSec, isPrediction: false, useFallbackOffset: true);
    }

    /// <inheritdoc />
    public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (status.StatusId != StatusId)
            return;
        RemoveByActor(actor.EntityId, onlyNonPrediction: false);
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByActor(actor.EntityId, onlyNonPrediction: false);

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByActor(actor.EntityId, onlyNonPrediction: false);

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _parries[i].TriggerAtSec + 0.25f)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var entry = ref _parries[i];
            if (entry.ActorId == 0UL || !world.TryFindActor(entry.ActorId, out var actor) || actor.IsDead)
                continue;

            if (entry.UseFallbackOffset || entry.SideMask == 0)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.DirectionalParry,
                    SourceEntityId = actor.EntityId,
                    ActionOrStatusId = StatusId,
                    TriggerAtSec = entry.TriggerAtSec,
                    DirectionRad = MechanicsMath.NormalizeSignedAngle(actor.FacingRad + _directionOffsetRad),
                    ArcHalfAngleRad = _halfAngleRad,
                    Severity = 3,
                    HintCode = "directional_parry"
                });
                continue;
            }

            if ((entry.SideMask & SideFront) != 0)
                EmitSide(sink, actor.EntityId, actor.FacingRad, 0f, entry.TriggerAtSec);
            if ((entry.SideMask & SideBack) != 0)
                EmitSide(sink, actor.EntityId, actor.FacingRad, MathF.PI, entry.TriggerAtSec);
            if ((entry.SideMask & SideLeft) != 0)
                EmitSide(sink, actor.EntityId, actor.FacingRad, MathF.PI * 0.5f, entry.TriggerAtSec);
            if ((entry.SideMask & SideRight) != 0)
                EmitSide(sink, actor.EntityId, actor.FacingRad, -MathF.PI * 0.5f, entry.TriggerAtSec);
        }
    }

    private void EmitSide(IMechanicSink sink, ulong actorId, float actorFacing, float offsetRad, float triggerAtSec)
    {
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.DirectionalParry,
            SourceEntityId = actorId,
            ActionOrStatusId = StatusId,
            TriggerAtSec = triggerAtSec,
            DirectionRad = MechanicsMath.NormalizeSignedAngle(actorFacing + offsetRad),
            ArcHalfAngleRad = _halfAngleRad,
            Severity = 3,
            HintCode = "directional_parry"
        });
    }

    private void UpsertEntry(ulong actorId, byte sideMask, float endSec, bool isPrediction, bool useFallbackOffset)
    {
        for (var i = 0; i < _count; i++)
        {
            if (_parries[i].ActorId != actorId)
                continue;
            _parries[i].SideMask = sideMask;
            _parries[i].TriggerAtSec = endSec;
            _parries[i].IsPrediction = isPrediction;
            _parries[i].UseFallbackOffset = useFallbackOffset;
            return;
        }
        if (_count >= MaxTrackedActors)
            return;
        _parries[_count++] = new ParryEntry
        {
            ActorId = actorId,
            SideMask = sideMask,
            TriggerAtSec = endSec,
            IsPrediction = isPrediction,
            UseFallbackOffset = useFallbackOffset
        };
    }

    private void RemoveByActor(ulong actorId, bool onlyNonPrediction)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_parries[i].ActorId == actorId && (!onlyNonPrediction || !_parries[i].IsPrediction))
                RemoveAt(i);
        }
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_parries, index + 1, _parries, index, remaining);
        _parries[--_count] = default;
    }
}
