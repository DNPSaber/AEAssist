using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 同标聚集（StackTogetherComponent）组件（零堆分配）：
/// 仅要求持有相同标点/状态的被点名成员彼此集合分摊，未点名成员自动避开或独立站位。
/// </summary>
public sealed class StackTogetherComponent : EncounterComponent
{
    /// <summary>最大同时追踪被点名成员数。</summary>
    public const int MaxMarkedPlayers = 8;

    private readonly ulong[] _markedIds = new ulong[MaxMarkedPlayers];
    private int _markedCount;
    private float _startSec;
    private float _endSec;

    /// <summary>构造同标聚集组件。</summary>
    public StackTogetherComponent(
        EncounterModule module,
        uint iconId,
        uint statusId = 0u,
        float radiusYalms = 5f,
        float durationSec = 5f,
        uint resolveActionId = 0u)
        : base(module)
    {
        IconId = iconId;
        StatusId = statusId;
        RadiusYalms = MathF.Max(1f, radiusYalms);
        DurationSec = MathF.Max(0.5f, durationSec);
        ResolveActionId = resolveActionId;
    }

    /// <summary>触发头顶标点 ID。</summary>
    public uint IconId { get; }
    /// <summary>触发状态 ID（可选）。</summary>
    public uint StatusId { get; }
    /// <summary>聚集/判定半径。</summary>
    public float RadiusYalms { get; }
    /// <summary>默认持续秒数。</summary>
    public float DurationSec { get; }
    /// <summary>结算动作 ID（可选）。</summary>
    public uint ResolveActionId { get; }
    /// <summary>当前被点名成员数量。</summary>
    public int MarkedCount => _markedCount;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_markedIds, 0, _markedCount);
        _markedCount = 0;
        _startSec = 0f;
        _endSec = 0f;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (IconId != 0u)
            sink.RegisterOwnedHeadmarkerId(IconId);
        if (ResolveActionId != 0u)
            sink.RegisterOwnedActionId(ResolveActionId);
    }

    /// <inheritdoc />
    public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
    {
        if (IconId == 0u || iconId != IconId || targetEntityId == 0UL)
            return;
        AddMarked(targetEntityId, nowSec, nowSec + DurationSec);
    }

    /// <inheritdoc />
    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (StatusId == 0u || status.StatusId != StatusId || actor.EntityId == 0UL)
            return;
        AddMarked(actor.EntityId, nowSec, nowSec + MathF.Max(0.5f, status.RemainingSec));
    }

    /// <inheritdoc />
    public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (StatusId != 0u && status.StatusId == StatusId)
            RemoveMarked(actor.EntityId);
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ResolveActionId != 0u && cast.ActionId == ResolveActionId)
            Reset();
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (_markedCount > 0 && world.NowSec > _endSec + 0.5f)
            Reset();
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_markedCount == 0)
            return;

        var selfId = world.Player.EntityId;
        var selfMarked = false;
        var sum = Vector2.Zero;
        var aliveCount = 0;

        for (var i = 0; i < _markedCount; i++)
        {
            var id = _markedIds[i];
            if (id == selfId)
                selfMarked = true;
            if (!world.TryFindActor(id, out var actor) || actor.IsDead)
                continue;
            sum += actor.PosXZ;
            aliveCount++;
        }

        if (aliveCount == 0)
            return;

        if (selfMarked)
        {
            if (aliveCount >= 2)
            {
                var centroid = sum / aliveCount;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = centroid,
                    RadiusYalms = MathF.Max(1f, RadiusYalms * 0.6f),
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 6f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
            return;
        }

        var hzStart = MathF.Max(world.NowSec, _endSec - 0.35f);
        var hintBaseId = ResolveActionId != 0u ? ResolveActionId : (IconId != 0u ? IconId : StatusId);
        for (var i = 0; i < _markedCount; i++)
        {
            var id = _markedIds[i];
            if (!world.TryFindActor(id, out var actor) || actor.IsDead)
                continue;
            sink.SubmitHazard(HazardSpec.Circle(
                actor.PosXZ, RadiusYalms, hzStart, _endSec,
                HazardCertainty.AllyOwnedDynamic, id, hintBaseId ^ unchecked((uint)id), dangerWeight: 2f, actionId: ResolveActionId));
        }
    }

    private void AddMarked(ulong entityId, float nowSec, float endSec)
    {
        if (_markedCount == 0)
        {
            _startSec = nowSec;
            _endSec = endSec;
        }
        else if (endSec > _endSec)
        {
            _endSec = endSec;
        }

        for (var i = 0; i < _markedCount; i++)
        {
            if (_markedIds[i] == entityId)
                return;
        }
        if (_markedCount < MaxMarkedPlayers)
            _markedIds[_markedCount++] = entityId;
    }

    private void RemoveMarked(ulong entityId)
    {
        for (var i = _markedCount - 1; i >= 0; i--)
        {
            if (_markedIds[i] != entityId)
                continue;
            var remaining = _markedCount - i - 1;
            if (remaining > 0) Array.Copy(_markedIds, i + 1, _markedIds, i, remaining);
            _markedIds[--_markedCount] = 0UL;
        }
    }
}
