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
    Chains = 2,
    /// <summary>死刑连线（InterceptTetherAOE / TankbusterTether）。</summary>
    TankbusterTether = 3
}

/// <summary>通用连线（TetherComponent）组件（零堆分配，支持 Stretch/Intercept/Chains/TankbusterTether、好坏双线切换及靠近/拉远模式）。</summary>
public sealed class TetherComponent : EncounterComponent
{
    /// <summary>最大追踪连线数。</summary>
    public const int MaxTethers = 16;

    private struct TetherEntry
    {
        public ulong SourceId;
        public ulong TargetId;
        public uint ActiveTetherId;
        public float StartSec;
        public float EndSec;
        public float InitialDistanceYalms;
        public bool HasInitialDistance;
        public bool IsGoodState;
        public bool IsUntethered;
    }

    private readonly TetherEntry[] _tethers = new TetherEntry[MaxTethers];
    private int _count;

    /// <summary>构造通用连线组件。</summary>
    public TetherComponent(
        EncounterModule module,
        uint tetherId,
        TetherMechanicKind kind,
        float distanceYalms = 20f,
        float durationSec = 15f,
        bool tanksOnlyIntercept = true,
        uint actionId = 0u,
        float relativeBreakDeltaYalms = 0f,
        bool useRelativeBreakDistance = false,
        bool spreadChains = true,
        uint badTetherId = 0u,
        bool knockbackImmunity = false,
        HazardShape? aoeShape = null,
        float aoeParam1 = 0f,
        float aoeParam2 = 0f,
        float untetherGraceSec = 0f)
        : base(module)
    {
        TetherId = tetherId;
        BadTetherId = badTetherId;
        Kind = kind;
        DistanceYalms = MathF.Max(2f, distanceYalms);
        DurationSec = MathF.Max(1f, durationSec);
        TanksOnlyIntercept = tanksOnlyIntercept;
        ActionId = actionId;
        RelativeBreakDeltaYalms = MathF.Max(0f, relativeBreakDeltaYalms);
        UseRelativeBreakDistance = useRelativeBreakDistance;
        SpreadChains = spreadChains;
        KnockbackImmunity = knockbackImmunity;
        AoeShape = aoeShape;
        AoeParam1 = MathF.Max(0f, aoeParam1);
        AoeParam2 = MathF.Max(0f, aoeParam2);
        UntetherGraceSec = MathF.Max(0f, untetherGraceSec);
    }

    /// <summary>主连线/安全状态连线 ID。</summary>
    public uint TetherId { get; }
    /// <summary>危险状态连线 ID（0 表示不启用好坏双线切换）。</summary>
    public uint BadTetherId { get; }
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
    /// <summary>锁链模式下相对初始连线间距的最小拉断增量（yalms）。</summary>
    public float RelativeBreakDeltaYalms { get; }
    /// <summary>锁链模式下是否始终按初始间距 + <see cref="RelativeBreakDeltaYalms"/> 计算拉断距离。</summary>
    public bool UseRelativeBreakDistance { get; }
    /// <summary>true = 需拉远超出距离；false = 需保持在距离内（靠近）。</summary>
    public bool SpreadChains { get; }
    /// <summary>防击退免疫是否可豁免本连线伤害/危险。</summary>
    public bool KnockbackImmunity { get; }
    /// <summary>可选拦截/死刑连线附带的 AoE 形状。</summary>
    public HazardShape? AoeShape { get; }
    /// <summary>可选 AoE 主尺寸。</summary>
    public float AoeParam1 { get; }
    /// <summary>可选 AoE 次尺寸。</summary>
    public float AoeParam2 { get; }
    /// <summary>断线后保留活跃危险与提示的可选宽限窗秒数（0 表示断线立即清除；附带 AoE 的射线/死刑连线可显式开启如 0.5s 防止早于 ActionEffect 清除）。</summary>
    public float UntetherGraceSec { get; }
    /// <summary>Some encounters report the tether from a player to the enemy.</summary>
    public bool AcceptPlayerSource { get; init; }
    /// <summary>Only intercept a link that still targets this NPC.</summary>
    public uint ProtectedTargetDataId { get; init; }
    /// <summary>Do not take another link with the specified vulnerability.</summary>
    public uint InterceptBlockedStatusId { get; init; }
    /// <summary>当前活跃连线数。</summary>
    public int TetherCount => _count;

    private bool MatchesTetherId(uint tetherId) =>
        (TetherId != 0u && tetherId == TetherId)
        || (BadTetherId != 0u && tetherId == BadTetherId);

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
        if (BadTetherId != 0u)
            sink.RegisterOwnedTetherId(BadTetherId);
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
    }

    /// <inheritdoc />
    public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (!MatchesTetherId(tether.TetherId))
            return;
        var reverse = AcceptPlayerSource && (source.IsPlayer || source.IsLocalPlayer
            || source.Category == CombatEntityCategory.PartyMember || source.PartyPosition != PartyPosition.None);
        var sourceId = reverse ? tether.TargetEntityId : source.EntityId;
        var targetId = reverse ? source.EntityId : tether.TargetEntityId;
        var isGood = BadTetherId != 0u && tether.TetherId == TetherId;
        for (var i = 0; i < _count; i++)
        {
            if (_tethers[i].SourceId == sourceId && _tethers[i].TargetId == targetId)
            {
                _tethers[i].ActiveTetherId = tether.TetherId;
                _tethers[i].StartSec = nowSec;
                _tethers[i].EndSec = nowSec + DurationSec;
                _tethers[i].InitialDistanceYalms = 0f;
                _tethers[i].HasInitialDistance = false;
                _tethers[i].IsGoodState = isGood;
                _tethers[i].IsUntethered = false;
                return;
            }
        }
        if (_count < MaxTethers)
        {
            _tethers[_count++] = new TetherEntry
            {
                SourceId = sourceId,
                TargetId = targetId,
                ActiveTetherId = tether.TetherId,
                StartSec = nowSec,
                EndSec = nowSec + DurationSec,
                IsGoodState = isGood
            };
        }
    }

    /// <inheritdoc />
    public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (tether.TetherId != 0u && !MatchesTetherId(tether.TetherId))
            return;
        for (var i = _count - 1; i >= 0; i--)
        {
            var directMatch = _tethers[i].SourceId == source.EntityId
                && (tether.TargetEntityId == 0UL || _tethers[i].TargetId == tether.TargetEntityId);
            var reverseMatch = _tethers[i].TargetId == source.EntityId
                && (tether.TargetEntityId == 0UL || _tethers[i].SourceId == tether.TargetEntityId);
            if (!directMatch && !reverseMatch)
                continue;
            if (UntetherGraceSec > 0f)
            {
                // 仅在显式开启宽限窗时延迟清除，避免断线包早于 ActionEffect 结算前丢掉活跃危险。
                var lingerEnd = nowSec + UntetherGraceSec;
                if (!_tethers[i].IsUntethered || lingerEnd < _tethers[i].EndSec)
                    _tethers[i].EndSec = MathF.Min(_tethers[i].StartSec + DurationSec, lingerEnd);
                _tethers[i].IsUntethered = true;
                continue;
            }
            RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (UntetherGraceSec <= 0f || ActionId == 0u || cast.ActionId != ActionId
            || Kind is not (TetherMechanicKind.InterceptTether or TetherMechanicKind.TankbusterTether))
            return;

        // Prefer the complete pair. Helper and self hits can identify only one endpoint.
        var targeted = cast.TargetEntityId != 0UL && cast.TargetEntityId != caster.EntityId;
        var fallback = -1;
        var matches = 0;
        var knownSource = false;
        for (var i = 0; i < _count; i++)
        {
            ref readonly var link = ref _tethers[i];
            if (nowSec > link.EndSec)
                continue;
            var sameSource = link.SourceId == caster.EntityId;
            knownSource |= sameSource;
            if (targeted ? link.TargetId != cast.TargetEntityId : !sameSource)
                continue;
            if (targeted && sameSource)
            {
                RemoveAt(i);
                return;
            }
            fallback = i;
            matches++;
        }

        if (matches == 1 && (!targeted || !knownSource))
            RemoveAt(fallback);
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _tethers[i].EndSec)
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
        var hasKbImmunity = KnockbackImmunity && world.HasKnockbackImmunity(selfId);
        var selfAlreadyHoldingTether = false;
        if (Kind is TetherMechanicKind.InterceptTether or TetherMechanicKind.TankbusterTether)
        {
            for (var i = 0; i < _count; i++)
            {
                if (!_tethers[i].IsUntethered && _tethers[i].TargetId == selfId)
                {
                    selfAlreadyHoldingTether = true;
                    break;
                }
            }
        }
        var bestInterceptIdx = -1;
        var bestInterceptPriority = int.MaxValue;
        var bestInterceptDistSq = float.PositiveInfinity;
        Vector2 bestInterceptMid = default;

        for (var i = 0; i < _count; i++)
        {
            ref var t = ref _tethers[i];
            if (!world.TryFindActor(t.SourceId, out var src) || src.IsDead
                || !world.TryFindActor(t.TargetId, out var dst) || dst.IsDead)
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
                Label = Kind is TetherMechanicKind.InterceptTether or TetherMechanicKind.TankbusterTether ? "TANK" : "TETHER"
            });

            if (Kind == TetherMechanicKind.TankbusterTether)
            {
                var tbMask = world.TryFindPartySlot(t.TargetId, out var tbSlot) ? PartyBitMask.FromSlot(tbSlot) : PartyBitMask.Empty;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = t.SourceId,
                    TargetEntityId = t.TargetId,
                    TargetPartyMask = tbMask,
                    ActionOrStatusId = ActionId != 0u ? ActionId : t.ActiveTetherId,
                    TriggerAtSec = t.EndSec,
                    Severity = 4,
                    HintCode = "tether_tankbuster"
                });
            }

            if (AoeShape is { } aoeShape && AoeParam1 > 0f && t.TargetId != selfId && !hasKbImmunity)
            {
                var facing = MechanicsMath.FacingBetween(src.PosXZ, dst.PosXZ);
                var sourceKey = HazardSpec.InstanceId(ActionId != 0u ? ActionId : t.ActiveTetherId, t.SourceId);
                var hzId = HazardSpec.InstanceId(sourceKey, t.TargetId);
                var hzStart = t.IsUntethered ? world.NowSec : MathF.Max(world.NowSec, t.EndSec - 0.35f);
                var hzEnd = t.EndSec;
                var spec = aoeShape switch
                {
                    HazardShape.Rect => HazardSpec.Rect(src.PosXZ, facing, AoeParam1, AoeParam2, hzStart, hzEnd, ownerEntityId: t.TargetId, id: hzId, dangerWeight: 2f, actionId: ActionId),
                    HazardShape.Cone => HazardSpec.Cone(src.PosXZ, facing, AoeParam1, AoeParam2, hzStart, hzEnd, ownerEntityId: t.TargetId, id: hzId, dangerWeight: 2f, actionId: ActionId),
                    _ => HazardSpec.Circle(dst.PosXZ, AoeParam1, hzStart, hzEnd, ownerEntityId: t.TargetId, id: hzId, dangerWeight: 2f, actionId: ActionId)
                };
                sink.SubmitHazard(in spec);
            }

            if (Kind is TetherMechanicKind.InterceptTether or TetherMechanicKind.TankbusterTether)
            {
                if (t.IsUntethered || selfAlreadyHoldingTether)
                    continue;
                if (ProtectedTargetDataId != 0u && dst.DataId != ProtectedTargetDataId)
                    continue;
                if (InterceptBlockedStatusId != 0u && world.HasStatus(selfId, InterceptBlockedStatusId))
                    continue;
                if (TanksOnlyIntercept && world.Player.Role != JobRole.Tank)
                    continue;
                if (t.TargetId == selfId)
                    continue;
                var mid = Vector2.Lerp(src.PosXZ, dst.PosXZ, 0.5f);
                var targetIsTank = dst.Role == JobRole.Tank;
                var sameLp = PartyGroupHelper.AreSameLightParty(world.Player.PartyPosition, dst.PartyPosition);
                var prio = (targetIsTank ? 2 : 0) + (sameLp ? 0 : 1);
                var dSq = Vector2.DistanceSquared(world.Player.PosXZ, mid);
                if (prio < bestInterceptPriority || (prio == bestInterceptPriority && dSq < bestInterceptDistSq))
                {
                    bestInterceptIdx = i;
                    bestInterceptPriority = prio;
                    bestInterceptDistSq = dSq;
                    bestInterceptMid = mid;
                }
                continue;
            }

            if (selfId != t.SourceId && selfId != t.TargetId)
                continue;

            // 双线好坏切换模式下，已达标（good tether）或防击退豁免时不再发出强制拉线/靠近指令。
            if (BadTetherId != 0u && t.IsGoodState)
                continue;
            if (hasKbImmunity)
                continue;

            var partner = selfId == t.SourceId ? dst : src;
            var arenaSpec = world.Arena;
            var requiredDist = ClampDistanceToArenaExtent(ResolveDistance(in t), partner.PosXZ, in arenaSpec);
            var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

            if (!SpreadChains)
            {
                sink.SubmitCoupledBand(new CoupledBandSpec
                {
                    RuleId = 8600u ^ t.ActiveTetherId,
                    Kind = CoupledBandKind.PairDistanceBand,
                    PartnerEntityId = partner.EntityId,
                    AnchorXZ = partner.PosXZ,
                    MinDistanceYalms = 0f,
                    MaxDistanceYalms = requiredDist,
                    StartSec = t.StartSec,
                    EndSec = t.EndSec,
                    Weight = 8f,
                    ActionId = ActionId,
                    IsContinuous = Kind == TetherMechanicKind.Chains
                });
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = partner.PosXZ,
                    RadiusYalms = MathF.Max(1f, requiredDist * 0.8f),
                    TargetEntityId = partner.EntityId,
                    TargetPartyMask = selfMask,
                    Weight = 8f,
                    StartSec = t.StartSec,
                    EndSec = t.EndSec,
                    IsMandatory = true
                });
            }
            else
            {
                sink.SubmitCoupledBand(new CoupledBandSpec
                {
                    RuleId = 8600u ^ t.ActiveTetherId,
                    Kind = CoupledBandKind.PairDistanceBand,
                    PartnerEntityId = partner.EntityId,
                    AnchorXZ = partner.PosXZ,
                    MinDistanceYalms = requiredDist,
                    StartSec = t.StartSec,
                    EndSec = t.EndSec,
                    Weight = 8f,
                    ActionId = ActionId,
                    IsContinuous = Kind == TetherMechanicKind.Chains
                });
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StayOutside,
                    TargetXZ = partner.PosXZ,
                    RadiusYalms = requiredDist,
                    TargetEntityId = partner.EntityId,
                    TargetPartyMask = selfMask,
                    Weight = 8f,
                    StartSec = t.StartSec,
                    EndSec = t.EndSec,
                    IsMandatory = true
                });
            }
        }

        if (bestInterceptIdx >= 0)
        {
            ref readonly var chosen = ref _tethers[bestInterceptIdx];
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = bestInterceptMid,
                RadiusYalms = 1.5f,
                Weight = 6f,
                StartSec = chosen.StartSec,
                EndSec = chosen.EndSec,
                DeadbandYalms = 1.0f,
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
        if (RelativeBreakDeltaYalms > 0f)
            return MathF.Max(DistanceYalms, entry.InitialDistanceYalms + RelativeBreakDeltaYalms);
        return DistanceYalms;
    }

    /// <summary>按场地最大可行跨度裁剪拉断距离，避免超过场地极限强行触发 Unavoidable（零堆分配）。</summary>
    internal static float ClampDistanceToArenaExtent(float requiredDist, Vector2 partnerPosXZ, in ArenaBoundsSpec arena)
    {
        var maxDist = ComputeMaxFeasibleDistance(partnerPosXZ, in arena);
        if (!float.IsFinite(maxDist) || maxDist <= 0.1f)
            return requiredDist;
        return MathF.Min(requiredDist, maxDist);
    }

    private static float ComputeMaxFeasibleDistance(Vector2 originXZ, in ArenaBoundsSpec arena)
    {
        var inset = MathF.Max(0f, arena.PlayerEdgeInsetYalms);
        if (arena.Shape == ArenaShape.Unbounded)
            return float.PositiveInfinity;

        if (arena.Shape == ArenaShape.ConvexPolygon || (arena.Shape == ArenaShape.CustomDiff && arena.VertexCount >= 3))
        {
            var count = Math.Min(arena.VertexCount, (byte)8);
            var verts = arena.Vertices;
            var bestSq = 0f;
            for (var i = 0; i < count; i++)
            {
                var dSq = Vector2.DistanceSquared(originXZ, verts[i]);
                if (dSq > bestSq)
                    bestSq = dSq;
            }
            return bestSq > 0f ? MathF.Max(0f, MathF.Sqrt(bestSq) - inset) : float.PositiveInfinity;
        }

        if (arena.HalfLength > 0f && arena.Shape is ArenaShape.Rect or ArenaShape.CustomDiff)
        {
            var effW = MathF.Max(0f, arena.HalfWidthOrRadius - inset);
            var effL = MathF.Max(0f, arena.HalfLength - inset);
            var (sin, cos) = MathF.SinCos(arena.RotationRad);
            var f = new Vector2(sin, cos) * effL;
            var s = new Vector2(cos, -sin) * effW;
            var d0 = Vector2.DistanceSquared(originXZ, arena.CenterXZ + f + s);
            var d1 = Vector2.DistanceSquared(originXZ, arena.CenterXZ + f - s);
            var d2 = Vector2.DistanceSquared(originXZ, arena.CenterXZ - f + s);
            var d3 = Vector2.DistanceSquared(originXZ, arena.CenterXZ - f - s);
            return MathF.Sqrt(MathF.Max(MathF.Max(d0, d1), MathF.Max(d2, d3)));
        }

        if (arena.Shape is ArenaShape.Circle or ArenaShape.CustomDiff && arena.HalfWidthOrRadius > 0f)
        {
            var effR = MathF.Max(0f, arena.HalfWidthOrRadius - inset);
            return Vector2.Distance(originXZ, arena.CenterXZ) + effR;
        }

        return float.PositiveInfinity;
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_tethers, index + 1, _tethers, index, remaining);
        _tethers[--_count] = default;
    }
}
