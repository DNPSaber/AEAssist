namespace AEAssist4.Mechanics;

/// <summary>头顶标点分散（SpreadFromIcon）组件（零堆分配，支持障碍物保护禁区）。</summary>
public sealed class SpreadFromIconComponent : EncounterComponent
{
    /// <summary>最大并发分散人数。</summary>
    public const int MaxSpreads = 8;

    private const float SnapshotWindowSec = 0.35f;

    private struct IconSpread
    {
        public ulong TargetId;
        public float StartSec;
        public float EndSec;
    }

    private readonly IconSpread[] _spreads = new IconSpread[MaxSpreads];
    private int _count;
    private readonly uint[] _protectObstacleDataIds;
    private readonly uint[] _skipCoveredByActionIds;
    private readonly float _skipCoveringRadiusYalms;

    /// <summary>构造头顶标点分散组件。</summary>
    public SpreadFromIconComponent(
        EncounterModule module,
        uint iconId,
        float radiusYalms,
        float durationSec = 5f,
        uint clearActionId = 0u,
        uint[]? protectObstacleDataIds = null,
        uint[]? skipCoveredByActionIds = null,
        float skipCoveringRadiusYalms = 5f)
        : base(module)
    {
        IconId = iconId;
        RadiusYalms = MathF.Max(0.5f, radiusYalms);
        DurationSec = MathF.Max(0.5f, durationSec);
        ClearActionId = clearActionId;
        _protectObstacleDataIds = protectObstacleDataIds ?? [];
        _skipCoveredByActionIds = skipCoveredByActionIds ?? [];
        _skipCoveringRadiusYalms = skipCoveringRadiusYalms;
    }

    /// <summary>头顶标点 ID。</summary>
    public uint IconId { get; }
    /// <summary>分散半径。</summary>
    public float RadiusYalms { get; }
    /// <summary>标点持续秒数。</summary>
    public float DurationSec { get; }
    /// <summary>结算清除动作 ID（可选）。</summary>
    public uint ClearActionId { get; }

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_spreads, 0, _count);
        _count = 0;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (IconId != 0u)
            sink.RegisterOwnedHeadmarkerId(IconId);
        if (ClearActionId != 0u)
            sink.RegisterOwnedActionId(ClearActionId);
    }

    /// <inheritdoc />
    public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
    {
        if (iconId != IconId || targetEntityId == 0UL)
            return;
        for (var i = 0; i < _count; i++)
        {
            if (_spreads[i].TargetId == targetEntityId)
            {
                _spreads[i].StartSec = nowSec;
                _spreads[i].EndSec = nowSec + DurationSec;
                return;
            }
        }
        if (_count < MaxSpreads)
            _spreads[_count++] = new IconSpread { TargetId = targetEntityId, StartSec = nowSec, EndSec = nowSec + DurationSec };
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ClearActionId != 0u && cast.ActionId == ClearActionId)
            Reset();
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _spreads[i].EndSec + 0.1f)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_count == 0)
            return;

        var selfId = world.Player.EntityId;
        var selfTargeted = false;
        var selfEnd = 0f;

        for (var i = 0; i < _count; i++)
        {
            ref readonly var s = ref _spreads[i];
            if (s.TargetId == selfId)
            {
                selfTargeted = true;
                selfEnd = s.EndSec;
                continue;
            }

            if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                continue;

            var startSec = MathF.Max(world.NowSec, s.EndSec - SnapshotWindowSec);
            var id = IconId ^ unchecked((uint)s.TargetId) ^ unchecked((uint)(s.TargetId >> 32));
            // 队友分散圈作为实时跟踪的确定性排除区立即送入求解器，避免 SRD TrustOwner 延后与遮蔽其他队友圈。
            sink.SubmitHazard(HazardSpec.Circle(
                target.PosXZ, RadiusYalms, startSec, s.EndSec,
                HazardCertainty.DeterministicStatic, s.TargetId, id, dangerWeight: 2f, actionId: ClearActionId));
        }

        if (selfTargeted && _protectObstacleDataIds.Length > 0)
        {
            var protectStart = MathF.Max(world.NowSec, selfEnd - SnapshotWindowSec);
            ObstacleProtectionHelper.EmitCircleProtectionZones(
                in world, sink, _protectObstacleDataIds, RadiusYalms,
                protectStart, selfEnd, IconId ^ 0x52000000u,
                _skipCoveredByActionIds, _skipCoveringRadiusYalms);
        }
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_spreads, index + 1, _spreads, index, remaining);
        _spreads[--_count] = default;
    }
}
