using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>连线机制类别。</summary>
public enum TetherMechanicKind : byte
{
    /// <summary>拉远/拉断（StretchTether）。</summary>
    StretchTether = 0,
    /// <summary>坦克接线拦截（InterceptTether）。</summary>
    InterceptTether = 1,
    /// <summary>队友锁链拉断（Chains）。</summary>
    Chains = 2
}

/// <summary>通用连线（TetherComponent）组件（零堆分配，支持 StretchTether / InterceptTether / Chains）。</summary>
public sealed class TetherComponent : EncounterComponent
{
    /// <summary>最大追踪连线数。</summary>
    public const int MaxTethers = 16;

    private struct TetherEntry
    {
        public ulong SourceId;
        public ulong TargetId;
        public float StartSec;
        public float InitialDistanceYalms;
        public bool HasInitialDistance;
    }

    private readonly TetherEntry[] _tethers = new TetherEntry[MaxTethers];
    private int _count;

    /// <summary>构造通用连线组件。</summary>
    public TetherComponent(
        EncounterModule module,
        uint tetherId,
        TetherMechanicKind kind,
        float distanceYalms = 20f,
        float durationSec = 8f,
        bool tanksOnlyIntercept = true,
        uint actionId = 0u,
        float relativeBreakDeltaYalms = 12f,
        bool useRelativeBreakDistance = false)
        : base(module)
    {
        TetherId = tetherId;
        Kind = kind;
        DistanceYalms = MathF.Max(2f, distanceYalms);
        DurationSec = MathF.Max(1f, durationSec);
        TanksOnlyIntercept = tanksOnlyIntercept;
        ActionId = actionId;
        RelativeBreakDeltaYalms = MathF.Max(0f, relativeBreakDeltaYalms);
        UseRelativeBreakDistance = useRelativeBreakDistance;
    }

    /// <summary>连线 ID。</summary>
    public uint TetherId { get; }
    /// <summary>连线机制类别。</summary>
    public TetherMechanicKind Kind { get; }
    /// <summary>拉断/安全距离。</summary>
    public float DistanceYalms { get; }
    /// <summary>连线持续秒数。</summary>
    public float DurationSec { get; }
    /// <summary>是否仅坦克需拦截连线。</summary>
    public bool TanksOnlyIntercept { get; }
    /// <summary>关联伤害技能 ActionId（可选，用于归属注册）。</summary>
    public uint ActionId { get; }
    /// <summary>锁链模式下相对初始连线间距的最小拉断增量（雅尔姆）。</summary>
    public float RelativeBreakDeltaYalms { get; }
    /// <summary>锁链模式下是否始终按初始间距 + <see cref="RelativeBreakDeltaYalms"/> 计算拉断距离。</summary>
    public bool UseRelativeBreakDistance { get; }
    /// <summary>当前活跃连线数。</summary>
    public int TetherCount => _count;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_tethers, 0, _count);
        _count = 0;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (TetherId != 0u)
            sink.RegisterOwnedTetherId(TetherId);
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
    }

    /// <inheritdoc />
    public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (tether.TetherId != TetherId)
            return;
        for (var i = 0; i < _count; i++)
        {
            if (_tethers[i].SourceId == source.EntityId && _tethers[i].TargetId == tether.TargetEntityId)
            {
                _tethers[i].StartSec = nowSec;
                return;
            }
        }
        if (_count < MaxTethers)
            _tethers[_count++] = new TetherEntry { SourceId = source.EntityId, TargetId = tether.TargetEntityId, StartSec = nowSec };
    }

    /// <inheritdoc />
    public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (tether.TetherId != 0u && tether.TetherId != TetherId)
            return;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_tethers[i].SourceId != source.EntityId)
                continue;
            if (tether.TargetEntityId != 0UL && _tethers[i].TargetId != tether.TargetEntityId)
                continue;
            RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _tethers[i].StartSec + DurationSec)
            {
                RemoveAt(i);
                continue;
            }

            if (Kind == TetherMechanicKind.Chains && !_tethers[i].HasInitialDistance
                && world.TryFindActor(_tethers[i].SourceId, out var src)
                && world.TryFindActor(_tethers[i].TargetId, out var dst))
            {
                _tethers[i].InitialDistanceYalms = Vector2.Distance(src.PosXZ, dst.PosXZ);
                _tethers[i].HasInitialDistance = true;
            }
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var selfId = world.Player.EntityId;
        for (var i = 0; i < _count; i++)
        {
            ref var t = ref _tethers[i];
            if (!world.TryFindActor(t.SourceId, out var src) || !world.TryFindActor(t.TargetId, out var dst))
                continue;
            if (Kind == TetherMechanicKind.Chains && !t.HasInitialDistance)
            {
                t.InitialDistanceYalms = Vector2.Distance(src.PosXZ, dst.PosXZ);
                t.HasInitialDistance = true;
            }

            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = (uint)(8600 + i),
                Kind = RadarMarkerKind.LineLink,
                PosXZ = src.PosXZ,
                SecondaryXZ = dst.PosXZ,
                Label = Kind == TetherMechanicKind.InterceptTether ? "TANK" : "TETHER"
            });

            if (Kind == TetherMechanicKind.InterceptTether)
            {
                if (TanksOnlyIntercept && world.Player.Role != JobRole.Tank)
                    continue;
                if (t.TargetId == selfId)
                    continue;
                var mid = Vector2.Lerp(src.PosXZ, dst.PosXZ, 0.5f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = mid,
                    RadiusYalms = 1.5f,
                    Weight = 6f,
                    StartSec = t.StartSec,
                    EndSec = t.StartSec + DurationSec,
                    DeadbandYalms = 1.0f,
                    IsMandatory = true
                });
                continue;
            }

            if (selfId != t.SourceId && selfId != t.TargetId)
                continue;

            var partner = selfId == t.SourceId ? dst : src;
            var requiredDist = ResolveDistance(in t);
            sink.SubmitCoupledBand(new CoupledBandSpec
            {
                RuleId = 8600u ^ TetherId,
                Kind = CoupledBandKind.PairDistanceBand,
                PartnerEntityId = partner.EntityId,
                AnchorXZ = partner.PosXZ,
                MinDistanceYalms = requiredDist,
                StartSec = t.StartSec,
                EndSec = t.StartSec + DurationSec,
                Weight = 8f
            });
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StayOutside,
                TargetXZ = partner.PosXZ,
                RadiusYalms = requiredDist,
                TargetEntityId = partner.EntityId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 8f,
                StartSec = t.StartSec,
                EndSec = t.StartSec + DurationSec,
                IsMandatory = true
            });
        }
    }

    private float ResolveDistance(in TetherEntry entry)
    {
        if (Kind != TetherMechanicKind.Chains || !entry.HasInitialDistance)
            return DistanceYalms;
        if (UseRelativeBreakDistance)
            return MathF.Max(2f, entry.InitialDistanceYalms + RelativeBreakDeltaYalms);
        // 锁链建链初始间距已不小于阈值时补充相对增量，避免 L0Stay 站死不拉断。
        if (RelativeBreakDeltaYalms > 0f && entry.InitialDistanceYalms >= DistanceYalms)
            return entry.InitialDistanceYalms + RelativeBreakDeltaYalms;
        return DistanceYalms;
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_tethers, index + 1, _tethers, index, remaining);
        _tethers[--_count] = default;
    }
}
