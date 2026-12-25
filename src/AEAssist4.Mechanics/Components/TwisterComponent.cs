using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>延时旋风/脚下快照圈（TwisterComponent）组件（零堆分配）。</summary>
public sealed class TwisterComponent : EncounterComponent
{
    /// <summary>最大追踪旋风快照数量。</summary>
    public const int MaxTwisters = 16;

    private struct TwisterEntry
    {
        public uint HazardId;
        public Vector2 PosXZ;
        public float StartSec;
        public float EndSec;
    }

    private readonly TwisterEntry[] _entries = new TwisterEntry[MaxTwisters];
    private int _count;
    private bool _pendingSnapshot;
    private uint _nextSeq = 1u;

    /// <summary>构造延时脚下快照圈组件。</summary>
    public TwisterComponent(EncounterModule module, uint castActionId, float radiusYalms = 2f, float durationSec = 4f)
        : base(module)
    {
        CastActionId = castActionId;
        RadiusYalms = MathF.Max(0.5f, radiusYalms);
        DurationSec = MathF.Max(0.5f, durationSec);
    }

    /// <summary>触发快照的咏唱动作 ID。</summary>
    public uint CastActionId { get; }
    /// <summary>旋风半径。</summary>
    public float RadiusYalms { get; }
    /// <summary>旋风持续秒数。</summary>
    public float DurationSec { get; }

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_entries, 0, _count);
        _count = 0;
        _pendingSnapshot = false;
        _nextSeq = 1u;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (CastActionId != 0u)
            sink.RegisterOwnedActionId(CastActionId);
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == CastActionId)
            _pendingSnapshot = true;
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (_pendingSnapshot)
        {
            _pendingSnapshot = false;
            for (var i = 0; i < world.Party.Length && _count < MaxTwisters; i++)
            {
                ref readonly var member = ref world.Party[i];
                if (member.IsDead)
                    continue;
                _entries[_count++] = new TwisterEntry
                {
                    HazardId = CastActionId ^ (_nextSeq++ * 2654435761u),
                    PosXZ = member.PosXZ,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + DurationSec
                };
            }
        }

        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _entries[i].EndSec)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var e = ref _entries[i];
            sink.SubmitHazard(HazardSpec.Circle(e.PosXZ, RadiusYalms, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: 5f, actionId: CastActionId));
        }
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_entries, index + 1, _entries, index, remaining);
        _entries[--_count] = default;
    }
}
