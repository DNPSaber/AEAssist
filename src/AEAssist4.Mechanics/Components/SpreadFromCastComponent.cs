namespace AEAssist4.Mechanics;

/// <summary>
/// 咏唱点名分散（SpreadFromCast）组件（零堆分配）：
/// 自动注册接管的 ActionId 与可选 SuppressHeadmarkerId，并支持障碍物保护禁区
/// （自动跳过已被活跃地面 AoE 覆盖的障碍物）。
/// </summary>
public sealed class SpreadFromCastComponent : EncounterComponent
{
    /// <summary>最大并发分散点名数量。</summary>
    public const int MaxSpreads = 8;

    private const float SnapshotWindowSec = 0.35f;

    private struct SpreadEntry
    {
        public ulong CasterId;
        public ulong TargetId;
        public float StartSec;
        public float EndSec;
    }

    private readonly SpreadEntry[] _spreads = new SpreadEntry[MaxSpreads];
    private int _count;
    private readonly uint[] _protectObstacleDataIds;
    private readonly uint[] _skipCoveredByActionIds;
    private readonly float _skipCoveringRadiusYalms;

    /// <summary>构造咏唱点名分散组件。</summary>
    public SpreadFromCastComponent(
        EncounterModule module,
        uint actionId,
        float radiusYalms,
        uint suppressHeadmarkerId = 0u,
        uint[]? protectObstacleDataIds = null,
        uint[]? skipCoveredByActionIds = null,
        float skipCoveringRadiusYalms = 5f,
        float defaultDurationSec = 5f)
        : base(module)
    {
        ActionId = actionId;
        RadiusYalms = MathF.Max(0.5f, radiusYalms);
        SuppressHeadmarkerId = suppressHeadmarkerId;
        _protectObstacleDataIds = protectObstacleDataIds ?? [];
        _skipCoveredByActionIds = skipCoveredByActionIds ?? [];
        _skipCoveringRadiusYalms = skipCoveringRadiusYalms;
        DefaultDurationSec = MathF.Max(0.5f, defaultDurationSec);
    }

    /// <summary>分散技能 ActionId。</summary>
    public uint ActionId { get; }
    /// <summary>分散半径。</summary>
    public float RadiusYalms { get; }
    /// <summary>须抑制的关联头顶标点 ID。</summary>
    public uint SuppressHeadmarkerId { get; }
    /// <summary>默认持续秒数。</summary>
    public float DefaultDurationSec { get; }
    /// <summary>当前活跃分散数。</summary>
    public int SpreadCount => _count;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_spreads, 0, _count);
        _count = 0;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
        if (SuppressHeadmarkerId != 0u)
            sink.RegisterOwnedHeadmarkerId(SuppressHeadmarkerId);
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId || _count >= MaxSpreads)
            return;
        var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
        if (targetId == 0UL)
            return;

        _spreads[_count++] = new SpreadEntry
        {
            CasterId = caster.EntityId,
            TargetId = targetId,
            StartSec = nowSec,
            EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec
        };
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId)
            return;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_spreads[i].CasterId == caster.EntityId)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _spreads[i].EndSec + 0.15f)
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
            var id = ActionId ^ unchecked((uint)s.TargetId) ^ unchecked((uint)(s.TargetId >> 32));
            // 队友分散圈作为实时跟踪的确定性排除区立即送入求解器，避免 SRD TrustOwner 延后与遮蔽其他队友圈。
            sink.SubmitHazard(HazardSpec.Circle(
                target.PosXZ, RadiusYalms, startSec, s.EndSec,
                HazardCertainty.DeterministicStatic, s.TargetId, id, dangerWeight: 2f, actionId: ActionId));
        }

        if (selfTargeted && _protectObstacleDataIds.Length > 0)
        {
            var protectStart = MathF.Max(world.NowSec, selfEnd - SnapshotWindowSec);
            ObstacleProtectionHelper.EmitCircleProtectionZones(
                in world, sink, _protectObstacleDataIds, RadiusYalms,
                protectStart, selfEnd, ActionId ^ 0x51000000u,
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
