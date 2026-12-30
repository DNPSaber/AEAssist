using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 直线分摊（LineStack）组件（零堆分配）：
/// 由头顶标点或咏唱触发；当本地玩家为被点名者且配置了受保护障碍物时，
/// 在每个存活障碍物后方发射锥形排斥阴影防止直线激光击毁岩石（如 D121 <c>RayOfLightning</c>）。
/// </summary>
public sealed class LineStackComponent : EncounterComponent
{
    private const float SnapshotWindowSec = 0.35f;
    /// <summary>最大并发直线分摊数量。</summary>
    public const int MaxStacks = 4;

    private struct LineStackEntry
    {
        public ulong SourceId;
        public ulong TargetId;
        public float StartSec;
        public float EndSec;
        public int CastsRemaining;
    }

    private readonly LineStackEntry[] _stacks = new LineStackEntry[MaxStacks];
    private int _count;
    private readonly uint[] _protectObstacleDataIds;
    private readonly uint[] _skipCoveredByActionIds;
    private readonly float _skipCoveringRadiusYalms;
    private PartyBitMask _dynamicForbiddenPlayers;

    /// <summary>构造直线分摊组件。</summary>
    public LineStackComponent(
        EncounterModule module,
        uint iconId,
        uint resolveActionId,
        float lengthYalms = 50f,
        float halfWidthYalms = 2.5f,
        float durationSec = 6.2f,
        uint[]? protectObstacleDataIds = null,
        uint[]? skipCoveredByActionIds = null,
        float skipCoveringRadiusYalms = 5f,
        uint castActionId = 0u,
        int maxCasts = 1,
        int minStackSize = 0,
        bool markerIsFinalTarget = true,
        PartyBitMask forbiddenPlayers = default,
        PartyGroupingMode groupingMode = PartyGroupingMode.Auto,
        uint forbiddenStatusId = 0u)
        : base(module)
    {
        IconId = iconId;
        ResolveActionId = resolveActionId;
        CastActionId = castActionId;
        LengthYalms = MathF.Max(5f, lengthYalms);
        HalfWidthYalms = MathF.Max(0.5f, halfWidthYalms);
        DurationSec = MathF.Max(0.5f, durationSec);
        _protectObstacleDataIds = protectObstacleDataIds ?? [];
        _skipCoveredByActionIds = skipCoveredByActionIds ?? [];
        _skipCoveringRadiusYalms = skipCoveringRadiusYalms;
        MaxCasts = Math.Max(1, maxCasts);
        MinStackSize = Math.Max(0, minStackSize);
        MarkerIsFinalTarget = markerIsFinalTarget;
        ForbiddenPlayers = forbiddenPlayers;
        GroupingMode = groupingMode;
        ForbiddenStatusId = forbiddenStatusId;
    }

    /// <summary>头顶标点 ID。</summary>
    public uint IconId { get; }
    /// <summary>结算动作 ID。</summary>
    public uint ResolveActionId { get; }
    /// <summary>可选咏唱触发动作 ID。</summary>
    public uint CastActionId { get; }
    /// <summary>直线长度。</summary>
    public float LengthYalms { get; }
    /// <summary>直线半宽。</summary>
    public float HalfWidthYalms { get; }
    /// <summary>持续秒数。</summary>
    public float DurationSec { get; }
    /// <summary>最大连续结算次数。</summary>
    public int MaxCasts { get; }
    /// <summary>最小分摊人数。</summary>
    public int MinStackSize { get; }
    /// <summary>头顶标点目标是否为最终目标（false 时表示头标在施法起点或需按施法方向修正）。</summary>
    public bool MarkerIsFinalTarget { get; }
    /// <summary>禁止参与直线分摊的队员位掩码。</summary>
    public PartyBitMask ForbiddenPlayers { get; }
    /// <summary>并发直线分摊分组模式。</summary>
    public PartyGroupingMode GroupingMode { get; }
    /// <summary>持有该状态时自动禁止参与分摊（0 表示不启用）。</summary>
    public uint ForbiddenStatusId { get; }
    /// <summary>动态覆盖禁止分摊的队员掩码。</summary>
    public void SetForbiddenPlayers(PartyBitMask mask) => _dynamicForbiddenPlayers = mask;
    /// <summary>动态追加单个禁止分摊队员槽位（0..7）。</summary>
    public void AddForbiddenPlayer(int partySlot) { if ((uint)partySlot < 8u) _dynamicForbiddenPlayers |= PartyBitMask.FromSlot(partySlot); }
    /// <summary>清空动态禁止分摊掩码。</summary>
    public void ClearDynamicForbiddenPlayers() => _dynamicForbiddenPlayers = PartyBitMask.Empty;
    /// <summary>剩余结算次数。</summary>
    public int CastsRemaining => _count > 0 ? _stacks[0].CastsRemaining : 0;
    /// <summary>当前活跃直线分摊数。</summary>
    public int ActiveCount => _count;
    /// <summary>当前是否活跃。</summary>
    public bool IsStackActive => _count > 0;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_stacks, 0, _count);
        _count = 0;
        _dynamicForbiddenPlayers = PartyBitMask.Empty;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (IconId != 0u)
            sink.RegisterOwnedHeadmarkerId(IconId);
        if (ResolveActionId != 0u)
            sink.RegisterOwnedActionId(ResolveActionId);
        if (CastActionId != 0u)
            sink.RegisterOwnedActionId(CastActionId);
    }

    /// <inheritdoc />
    public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
    {
        if (IconId == 0u || iconId != IconId || targetEntityId == 0UL)
            return;
        // 同一目标已由咏唱绑定的施法者保持不变；新头标事件清除残留旧 SourceId 且绝不把被点名队员记为施法者。
        var inferredSource = actor.EntityId == targetEntityId || IsPartyLikeActor(in actor) ? 0UL : actor.EntityId;
        UpsertEntry(inferredSource, targetEntityId, nowSec, nowSec + DurationSec, preserveExistingSource: true);
    }

    private static bool IsPartyLikeActor(in EncounterActor actor) =>
        !actor.IsHostile
        && (actor.PartySlot >= 0
            || actor.IsPlayer
            || actor.IsNpcBuddy
            || actor.Category == CombatEntityCategory.PartyMember);

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (CastActionId == 0u || cast.ActionId != CastActionId)
            return;
        var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
        var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DurationSec;
        UpsertEntry(caster.EntityId, targetId, nowSec, endSec, preserveExistingSource: false);
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (CastActionId == 0u || cast.ActionId != CastActionId)
            return;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_stacks[i].CastsRemaining == MaxCasts
                && (_stacks[i].SourceId == 0UL || _stacks[i].SourceId == caster.EntityId))
            {
                RemoveAt(i);
            }
        }
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByActor(actor.EntityId);

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByActor(actor.EntityId);

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        // 支持 0.0s 瞬发点名提示技能（CastActionId != ResolveActionId）仅触发 OnEventCast 时激活直线分摊。
        if (CastActionId != 0u && CastActionId != ResolveActionId && cast.ActionId == CastActionId)
        {
            var cueTargetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            if (cueTargetId != 0UL && !HasEntryForTarget(cueTargetId))
            {
                var inferredSource = caster.EntityId == cueTargetId || IsPartyLikeActor(in caster) ? 0UL : caster.EntityId;
                UpsertEntry(inferredSource, cueTargetId, nowSec, nowSec + DurationSec, preserveExistingSource: false);
            }
            return;
        }

        if (_count == 0 || ResolveActionId == 0u || cast.ActionId != ResolveActionId)
            return;
        var matchedIdx = -1;
        if (cast.TargetEntityId != 0UL)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_stacks[i].TargetId == cast.TargetEntityId)
                {
                    matchedIdx = i;
                    break;
                }
            }
        }
        if (matchedIdx < 0)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                var matchCaster = _stacks[i].SourceId != 0UL && _stacks[i].SourceId == caster.EntityId;
                if (matchCaster || _count == 1)
                {
                    matchedIdx = i;
                    break;
                }
            }
        }
        if (matchedIdx < 0)
            return;
        _stacks[matchedIdx].CastsRemaining--;
        if (_stacks[matchedIdx].CastsRemaining <= 0)
            RemoveAt(matchedIdx);
        else
            _stacks[matchedIdx].EndSec = nowSec + DurationSec;
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _stacks[i].EndSec + 0.50f)
                RemoveAt(i);
        }
    }

    private bool HasEntryForTarget(ulong targetId)
    {
        for (var i = 0; i < _count; i++)
        {
            if (_stacks[i].TargetId == targetId)
                return true;
        }
        return false;
    }

    private void UpsertEntry(ulong sourceId, ulong targetId, float startSec, float endSec, bool preserveExistingSource)
    {
        if (targetId == 0UL)
            return;
        for (var i = 0; i < _count; i++)
        {
            if (_stacks[i].TargetId == targetId)
            {
                if (!preserveExistingSource || _stacks[i].SourceId == 0UL)
                    _stacks[i].SourceId = sourceId;
                _stacks[i].StartSec = startSec;
                _stacks[i].EndSec = endSec;
                _stacks[i].CastsRemaining = MaxCasts;
                return;
            }
        }
        if (_count >= MaxStacks)
            return;
        _stacks[_count++] = new LineStackEntry
        {
            SourceId = sourceId,
            TargetId = targetId,
            StartSec = startSec,
            EndSec = endSec,
            CastsRemaining = MaxCasts
        };
    }

    private void RemoveByActor(ulong actorId)
    {
        if (actorId == 0UL)
            return;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_stacks[i].SourceId == actorId || _stacks[i].TargetId == actorId)
                RemoveAt(i);
        }
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0)
            Array.Copy(_stacks, index + 1, _stacks, index, remaining);
        _stacks[--_count] = default;
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_count == 0)
            return;

        var selfId = world.Player.EntityId;
        var selfSlot = world.PlayerSlot;
        var effectiveForbidden = ForbiddenPlayers | _dynamicForbiddenPlayers;
        if (ForbiddenStatusId != 0u)
        {
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var m = ref world.Party[i];
                var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                if ((uint)slot < 8u && m.EntityId != 0UL && world.HasStatus(m.EntityId, ForbiddenStatusId))
                    effectiveForbidden |= PartyBitMask.FromSlot(slot);
            }
        }
        var selfHasForbiddenStatus = ForbiddenStatusId != 0u
            && selfId != 0UL
            && world.HasStatus(selfId, ForbiddenStatusId);
        if (selfHasForbiddenStatus && selfSlot >= 0)
            effectiveForbidden |= PartyBitMask.FromSlot(selfSlot);
        var selfForbidden = (selfSlot >= 0 && effectiveForbidden.Has(selfSlot)) || selfHasForbiddenStatus;
        var allowedMask = PartyBitMask.All8 & ~effectiveForbidden;
        var hintActionId = ResolveActionId != 0u ? ResolveActionId : (CastActionId != 0u ? CastActionId : IconId);

        Span<int> validIdx = stackalloc int[MaxStacks];
        Span<ulong> targetIds = stackalloc ulong[MaxStacks];
        Span<Vector2> sourcePositions = stackalloc Vector2[MaxStacks];
        Span<Vector2> targetPositions = stackalloc Vector2[MaxStacks];
        Span<PartyPosition> carrierPositions = stackalloc PartyPosition[MaxStacks];
        var validCount = 0;
        var selfValidIdx = -1;

        for (var i = 0; i < _count; i++)
        {
            ref readonly var st = ref _stacks[i];
            if (st.TargetId == 0UL)
                continue;

            Vector2 sourcePos;
            if (st.SourceId != 0UL && world.TryFindActor(st.SourceId, out var src))
                sourcePos = src.PosXZ;
            else if (world.HasPrimaryBoss)
                sourcePos = world.PrimaryBoss.PosXZ;
            else
                continue;

            var isSelf = st.TargetId == selfId;
            Vector2 targetPos;
            PartyPosition carrierPos;
            if (isSelf)
            {
                if (world.Player.IsDead)
                    continue;
                targetPos = world.Player.PosXZ;
                carrierPos = world.Player.PartyPosition;
            }
            else if (!world.TryFindActor(st.TargetId, out var target) || target.IsDead)
            {
                continue;
            }
            else
            {
                targetPos = target.PosXZ;
                carrierPos = target.PartyPosition;
            }

            if (isSelf)
                selfValidIdx = validCount;
            validIdx[validCount] = i;
            targetIds[validCount] = st.TargetId;
            sourcePositions[validCount] = sourcePos;
            targetPositions[validCount] = targetPos;
            carrierPositions[validCount] = carrierPos;
            validCount++;
        }

        if (validCount == 0)
            return;

        for (var v = 0; v < validCount; v++)
        {
            ref readonly var st = ref _stacks[validIdx[v]];
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.PersonalDamage,
                TargetEntityId = st.TargetId,
                TargetPartyMask = allowedMask,
                ActionOrStatusId = hintActionId,
                TriggerAtSec = MathF.Max(world.NowSec, st.EndSec),
                Severity = 3,
                HintCode = "line_stack_soak"
            });
        }

        if (selfForbidden)
        {
            for (var v = 0; v < validCount; v++)
            {
                ref readonly var st = ref _stacks[validIdx[v]];
                EmitLineAvoidHazard(sink, sourcePositions[v], targetPositions[v], st.TargetId, st.EndSec, world.NowSec, hintActionId);
            }
            return;
        }

        if (selfValidIdx >= 0)
        {
            ref readonly var selfSt = ref _stacks[validIdx[selfValidIdx]];
            var sourcePos = sourcePositions[selfValidIdx];
            if (_protectObstacleDataIds.Length > 0)
            {
                var protectStart = MathF.Max(world.NowSec, selfSt.EndSec - SnapshotWindowSec);
                ObstacleProtectionHelper.EmitLineStackProtectionCones(
                    in world, sink, sourcePos, _protectObstacleDataIds, HalfWidthYalms, LengthYalms * 2f,
                    protectStart, selfSt.EndSec, (ResolveActionId != 0u ? ResolveActionId : IconId) ^ 0x53000000u,
                    _skipCoveredByActionIds, _skipCoveringRadiusYalms,
                    actionId: 0u);
            }

            for (var v = 0; v < validCount; v++)
            {
                if (v == selfValidIdx)
                    continue;
                ref readonly var other = ref _stacks[validIdx[v]];
                EmitLineAvoidHazard(sink, sourcePositions[v], targetPositions[v], other.TargetId, other.EndSec, world.NowSec, hintActionId);
            }

            var selfAllowedGroup = PartyGroupHelper.TryResolveCarrierGroupMask(
                GroupingMode, carrierPositions[..validCount], selfValidIdx, out var gm)
                ? gm
                : PartyPositionMask.All;
            if (StackGatherHelper.TryResolveSelfLineStackTarget(
                    in world,
                    sourcePos,
                    HalfWidthYalms,
                    LengthYalms,
                    out var gatherCenter,
                    out var minAlong,
                    forbiddenPlayers: effectiveForbidden,
                    excludedEntityIds: targetIds[..validCount],
                    allowedPositions: selfAllowedGroup))
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.LineStack,
                    OriginXZ = sourcePos,
                    TargetXZ = gatherCenter,
                    RadiusYalms = MathF.Max(1f, HalfWidthYalms),
                    LengthYalms = LengthYalms,
                    MinAlongYalms = minAlong,
                    TargetEntityId = 0UL,
                    TargetPartyMask = allowedMask,
                    Weight = 5f,
                    StartSec = selfSt.StartSec,
                    EndSec = selfSt.EndSec,
                    IsMandatory = true
                });
            }
            return;
        }

        var chosenIdx = 0;
        if (validCount >= 2)
        {
            chosenIdx = -1;
            var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                ? world.Player.PartyPosition.ToMask()
                : PartyPositionMask.None;
            for (var v = 0; v < validCount; v++)
            {
                if (PartyGroupHelper.TryResolveCarrierGroupMask(GroupingMode, carrierPositions[..validCount], v, out var gm)
                    && selfPosBit != PartyPositionMask.None
                    && (gm & selfPosBit) != PartyPositionMask.None)
                {
                    chosenIdx = v;
                    break;
                }
            }
            if (chosenIdx < 0)
            {
                chosenIdx = 0;
                var bestDistSq = Vector2.DistanceSquared(world.Player.PosXZ, targetPositions[0]);
                for (var v = 1; v < validCount; v++)
                {
                    var dSq = Vector2.DistanceSquared(world.Player.PosXZ, targetPositions[v]);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        chosenIdx = v;
                    }
                }
            }

            for (var v = 0; v < validCount; v++)
            {
                if (v == chosenIdx)
                    continue;
                ref readonly var other = ref _stacks[validIdx[v]];
                EmitLineAvoidHazard(sink, sourcePositions[v], targetPositions[v], other.TargetId, other.EndSec, world.NowSec, hintActionId);
            }
        }

        ref readonly var chosen = ref _stacks[validIdx[chosenIdx]];
        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.LineStack,
            OriginXZ = sourcePositions[chosenIdx],
            TargetXZ = targetPositions[chosenIdx],
            RadiusYalms = MathF.Max(1f, HalfWidthYalms),
            LengthYalms = LengthYalms,
            MinAlongYalms = 1.5f,
            TargetEntityId = chosen.TargetId,
            TargetPartyMask = allowedMask,
            Weight = 5f,
            StartSec = chosen.StartSec,
            EndSec = chosen.EndSec,
            IsMandatory = true
        });
    }

    private void EmitLineAvoidHazard(
        IMechanicSink sink,
        Vector2 sourcePos,
        Vector2 targetPos,
        ulong targetId,
        float endSec,
        float nowSec,
        uint hintActionId)
    {
        var facing = MechanicsMath.FacingBetween(sourcePos, targetPos);
        var startSec = MathF.Max(nowSec, endSec - SnapshotWindowSec);
        sink.SubmitHazard(HazardSpec.Rect(
            sourcePos,
            facing,
            LengthYalms,
            HalfWidthYalms,
            startSec,
            endSec,
            certainty: HazardCertainty.DeterministicStatic,
            ownerEntityId: targetId,
            id: hintActionId ^ unchecked((uint)targetId) ^ 0x4C53_0000u,
            dangerWeight: 2f,
            actionId: ResolveActionId));
    }
}
