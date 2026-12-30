using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 咏唱点名分摊（StackWithCast）组件（零堆分配）：
/// 支持最多 4 组并发分摊、多段连击分摊、最小/最大人数、禁止分摊成员掩码及月环分摊。
/// </summary>
public sealed class StackWithCastComponent : EncounterComponent
{
    /// <summary>最大并发活跃分摊数量。</summary>
    public const int MaxStacks = 4;

    private struct StackEntry
    {
        public ulong CasterId;
        public ulong TargetId;
        public float StartSec;
        public float EndSec;
        public int RemainingRepeats;
    }

    private readonly StackEntry[] _stacks = new StackEntry[MaxStacks];
    private int _count;
    private bool _singlePartyStack;
    private PartyBitMask _dynamicForbiddenPlayers;

    /// <summary>构造咏唱点名分摊组件。</summary>
    public StackWithCastComponent(
        EncounterModule module,
        uint actionId,
        float radiusYalms,
        uint repeatActionId = 0u,
        int repeatCount = 1,
        bool isDonutStack = false,
        float donutInnerRadiusYalms = 0f,
        uint suppressHeadmarkerId = 0u,
        float defaultDurationSec = 5f,
        int minSize = 0,
        int maxSize = int.MaxValue,
        PartyBitMask forbiddenPlayers = default,
        PartyGroupingMode groupingMode = PartyGroupingMode.Auto,
        PartnerPairPreset partnerPreset = PartnerPairPreset.SupportMelee,
        uint forbiddenStatusId = 0u)
        : base(module)
    {
        ActionId = actionId;
        RadiusYalms = MathF.Max(1f, radiusYalms);
        RepeatActionId = repeatActionId;
        RepeatCount = Math.Max(1, repeatCount);
        IsDonutStack = isDonutStack;
        DonutInnerRadiusYalms = MathF.Max(0f, donutInnerRadiusYalms);
        SuppressHeadmarkerId = suppressHeadmarkerId;
        DefaultDurationSec = MathF.Max(0.5f, defaultDurationSec);
        MinSize = Math.Max(0, minSize);
        MaxSize = maxSize > 0 ? maxSize : int.MaxValue;
        ForbiddenPlayers = forbiddenPlayers;
        GroupingMode = groupingMode;
        PartnerPreset = partnerPreset;
        ForbiddenStatusId = forbiddenStatusId;
    }

    /// <summary>初始分摊动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>分摊半径。</summary>
    public float RadiusYalms { get; }
    /// <summary>后续重复命中动作 ID（0 表示单段分摊）。</summary>
    public uint RepeatActionId { get; }
    /// <summary>总命中次数。</summary>
    public int RepeatCount { get; }
    /// <summary>是否为月环分摊。</summary>
    public bool IsDonutStack { get; }
    /// <summary>月环分摊内半径。</summary>
    public float DonutInnerRadiusYalms { get; }
    /// <summary>须抑制的关联头顶标点 ID。</summary>
    public uint SuppressHeadmarkerId { get; }
    /// <summary>默认持续秒数。</summary>
    public float DefaultDurationSec { get; }
    /// <summary>最小分摊人数。</summary>
    public int MinSize { get; }
    /// <summary>最大分摊人数。</summary>
    public int MaxSize { get; }
    /// <summary>禁止参与分摊的队员位掩码。</summary>
    public PartyBitMask ForbiddenPlayers { get; }
    /// <summary>并发分摊分组模式。</summary>
    public PartyGroupingMode GroupingMode { get; }
    /// <summary>4×2 搭档配对预设。</summary>
    public PartnerPairPreset PartnerPreset { get; }
    /// <summary>持有该状态时自动禁止参与分摊（0 表示不启用）。</summary>
    public uint ForbiddenStatusId { get; }
    /// <summary>动态覆盖禁止分摊的队员掩码（与构造期 <see cref="ForbiddenPlayers"/> 取并集）。</summary>
    public void SetForbiddenPlayers(PartyBitMask mask) => _dynamicForbiddenPlayers = mask;
    /// <summary>动态追加单个禁止分摊队员槽位（0..7）。</summary>
    public void AddForbiddenPlayer(int partySlot) { if ((uint)partySlot < 8u) _dynamicForbiddenPlayers |= PartyBitMask.FromSlot(partySlot); }
    /// <summary>清空动态禁止分摊掩码。</summary>
    public void ClearDynamicForbiddenPlayers() => _dynamicForbiddenPlayers = PartyBitMask.Empty;
    /// <summary>当前活跃分摊数量。</summary>
    public int ActiveCount => _count;
    /// <summary>首个活跃分摊的剩余待结算段数。</summary>
    public int RemainingRepeats => _count > 0 ? _stacks[0].RemainingRepeats : 0;
    /// <summary>当前是否活跃。</summary>
    public bool IsStackActive => _count > 0;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_stacks, 0, _count);
        _count = 0;
        _singlePartyStack = false;
        _dynamicForbiddenPlayers = PartyBitMask.Empty;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
        if (RepeatActionId != 0u)
            sink.RegisterOwnedActionId(RepeatActionId);
        if (SuppressHeadmarkerId != 0u)
            sink.RegisterOwnedHeadmarkerId(SuppressHeadmarkerId);
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId)
            return;
        var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
        var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec;

        for (var i = 0; i < _count; i++)
        {
            if (_stacks[i].CasterId == caster.EntityId && _stacks[i].TargetId == targetId)
            {
                _stacks[i].StartSec = nowSec;
                _stacks[i].EndSec = endSec;
                _stacks[i].RemainingRepeats = RepeatCount;
                return;
            }
        }
        if (_count >= MaxStacks)
            return;
        // A remaining group marker must not become a solo stack as the others resolve.
        _singlePartyStack = _count == 0 && !IsDonutStack && RepeatCount == 1
            && MinSize == 0 && MaxSize == int.MaxValue
            && ForbiddenPlayers.IsEmpty && _dynamicForbiddenPlayers.IsEmpty && ForbiddenStatusId == 0u;
        _stacks[_count++] = new StackEntry
        {
            CasterId = caster.EntityId,
            TargetId = targetId,
            StartSec = nowSec,
            EndSec = endSec,
            RemainingRepeats = RepeatCount
        };
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId)
            return;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_stacks[i].RemainingRepeats == RepeatCount && (_stacks[i].CasterId == 0UL || _stacks[i].CasterId == caster.EntityId))
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByActor(actor.EntityId);

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByActor(actor.EntityId);

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_count == 0)
            return;
        if (cast.ActionId != ActionId && (RepeatActionId == 0u || cast.ActionId != RepeatActionId))
            return;

        for (var i = _count - 1; i >= 0; i--)
        {
            var matchCaster = _stacks[i].CasterId != 0UL && _stacks[i].CasterId == caster.EntityId;
            var matchTarget = cast.TargetEntityId != 0UL && _stacks[i].TargetId == cast.TargetEntityId;
            if (!matchCaster && !matchTarget && _count > 1)
                continue;

            _stacks[i].RemainingRepeats--;
            if (_stacks[i].RemainingRepeats <= 0)
                RemoveAt(i);
            else
                _stacks[i].EndSec = nowSec + 2.3f;
            return;
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _stacks[i].EndSec + 1.0f)
                RemoveAt(i);
        }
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

        Span<int> validIndices = stackalloc int[MaxStacks];
        Span<ulong> stackTargetIds = stackalloc ulong[MaxStacks];
        Span<Vector2> stackTargetPos = stackalloc Vector2[MaxStacks];
        Span<PartyPosition> carrierPositions = stackalloc PartyPosition[MaxStacks];
        var validCount = 0;
        var selfValidIdx = -1;

        for (var i = 0; i < _count; i++)
        {
            ref readonly var s = ref _stacks[i];
            if (s.TargetId == 0UL)
                continue;

            var isSelf = s.TargetId == selfId;
            Vector2 pos;
            PartyPosition carrierPos;
            if (isSelf)
            {
                if (world.Player.IsDead)
                    continue;
                pos = world.Player.PosXZ;
                carrierPos = world.Player.PartyPosition;
            }
            else if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
            {
                continue;
            }
            else
            {
                pos = target.PosXZ;
                carrierPos = target.PartyPosition;
            }

            if (isSelf)
                selfValidIdx = validCount;
            validIndices[validCount] = i;
            stackTargetIds[validCount] = s.TargetId;
            stackTargetPos[validCount] = pos;
            carrierPositions[validCount] = carrierPos;
            validCount++;
        }

        if (validCount == 0)
            return;

        // 自身被点名时先发射自身 PersonalDamage 提示，确保 ActiveStackGoalTargetId 锁定为本地玩家以抑制自身头标误判。
        if (selfValidIdx >= 0)
        {
            ref readonly var selfEntry = ref _stacks[validIndices[selfValidIdx]];
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.PersonalDamage,
                TargetEntityId = selfEntry.TargetId,
                TargetPartyMask = allowedMask,
                ActionOrStatusId = ActionId,
                TriggerAtSec = MathF.Max(world.NowSec, selfEntry.EndSec),
                Severity = 3,
                HintCode = "stack_soak"
            });
        }

        for (var v = 0; v < validCount; v++)
        {
            if (v == selfValidIdx)
                continue;
            ref readonly var s = ref _stacks[validIndices[v]];
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.PersonalDamage,
                TargetEntityId = s.TargetId,
                TargetPartyMask = allowedMask,
                ActionOrStatusId = ActionId,
                TriggerAtSec = MathF.Max(world.NowSec, s.EndSec),
                Severity = 3,
                HintCode = "stack_soak"
            });
        }

        if (selfValidIdx >= 0)
        {
            Span<Vector2> otherCenters = stackalloc Vector2[MaxStacks];
            var otherCount = 0;
            for (var v = 0; v < validCount; v++)
            {
                if (v == selfValidIdx)
                    continue;
                ref readonly var other = ref _stacks[validIndices[v]];
                var otherPos = stackTargetPos[v];
                otherCenters[otherCount++] = otherPos;

                // 并发多分摊时，另一组点名者对本机是不可叠炸的排斥禁区，绝不可触发 StackOnAlly 叠分摊。
                var hazStart = MathF.Max(world.NowSec, other.EndSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(
                    otherPos, RadiusYalms, hazStart, other.EndSec,
                    HazardCertainty.DeterministicStatic, other.TargetId, ActionId ^ unchecked((uint)other.TargetId), dangerWeight: 2f, actionId: ActionId));
            }

            if (!selfForbidden)
            {
                ref readonly var selfEntry = ref _stacks[validIndices[selfValidIdx]];
                var selfAllowedGroup = PartyGroupHelper.TryResolveCarrierGroupMask(
                    GroupingMode, carrierPositions[..validCount], selfValidIdx, out var selfGm, PartnerPreset)
                    ? selfGm
                    : PartyPositionMask.All;
                if (StackGatherHelper.TryResolveSelfGatherTarget(
                        in world,
                        RadiusYalms,
                        effectiveForbidden,
                        stackTargetIds[..validCount],
                        out var gatherCenter,
                        out var gatherRadius,
                        IsDonutStack,
                        DonutInnerRadiusYalms,
                        otherCenters[..otherCount],
                        allowedPositions: selfAllowedGroup))
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = gatherCenter,
                        RadiusYalms = gatherRadius,
                        TargetEntityId = 0UL,
                        TargetPartyMask = allowedMask,
                        Weight = 5f,
                        StartSec = selfEntry.StartSec,
                        EndSec = selfEntry.EndSec,
                        IsMandatory = true
                    });
                }
            }
            return;
        }

        if (selfForbidden)
        {
            for (var v = 0; v < validCount; v++)
            {
                ref readonly var s = ref _stacks[validIndices[v]];
                var hazStart = MathF.Max(world.NowSec, s.EndSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(
                    stackTargetPos[v], RadiusYalms, hazStart, s.EndSec,
                    HazardCertainty.DeterministicStatic, s.TargetId, ActionId ^ unchecked((uint)s.TargetId), dangerWeight: 2f, actionId: ActionId));
            }
            return;
        }

        var goalRadius = MathF.Max(1f, RadiusYalms * 0.8f);
        if (IsDonutStack && DonutInnerRadiusYalms > 0.5f)
        {
            for (var v = 0; v < validCount; v++)
            {
                ref readonly var s = ref _stacks[validIndices[v]];
                var donutStartSec = MathF.Max(world.NowSec, s.EndSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Donut(
                    stackTargetPos[v], DonutInnerRadiusYalms, MathF.Max(DonutInnerRadiusYalms + 1f, RadiusYalms),
                    donutStartSec, s.EndSec, HazardCertainty.DeterministicStatic, s.TargetId, ActionId ^ unchecked((uint)s.TargetId), dangerWeight: 2f, actionId: ActionId));
            }
            goalRadius = MathF.Max(1f, DonutInnerRadiusYalms - 0.5f);
        }

        if (validCount == 1)
        {
            ref readonly var s = ref _stacks[validIndices[0]];
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = stackTargetPos[0],
                RadiusYalms = goalRadius,
                TargetEntityId = s.TargetId,
                IsPartyStack = _singlePartyStack && s.EndSec > world.NowSec && world.TryFindPartySlot(s.TargetId, out _),
                TargetPartyMask = allowedMask,
                Weight = 5f,
                StartSec = s.StartSec,
                EndSec = s.EndSec,
                IsMandatory = true
            });
            return;
        }

        // 2+ 并发分摊且本机未被点名：统一走零分配 SlotAssignmentSpec，避免循环覆盖 SubmitGoal 抖动。
        var slots = default(SlotCandidateBuffer8);
        var slotAllowed = allowedMask;
        var earliestEndSec = float.PositiveInfinity;
        var selfPosBit = world.Player.PartyPosition != PartyPosition.None
            ? world.Player.PartyPosition.ToMask()
            : PartyPositionMask.None;
        var myCarrierIdx = -1;
        var hasGrouping = false;
        var rawMinSoak = MinSize > 0 ? Math.Clamp(MinSize, 1, 8) : 0;
        var rawMaxSoak = MaxSize > 0 && MaxSize <= 8 ? MaxSize : 0;

        for (var v = 0; v < validCount; v++)
        {
            ref readonly var s = ref _stacks[validIndices[v]];
            if (s.EndSec < earliestEndSec)
                earliestEndSec = s.EndSec;
            var carrierExcluded = world.TryFindPartySlot(s.TargetId, out var carrierSlot) && carrierSlot != selfSlot;
            if (carrierExcluded)
                slotAllowed = slotAllowed.Without(carrierSlot);
            var minSoakByte = rawMinSoak > 0
                ? (byte)(carrierExcluded ? Math.Clamp(rawMinSoak - 1, 1, 8) : rawMinSoak)
                : (byte)0;
            var maxSoakByte = rawMaxSoak > 0
                ? (byte)(carrierExcluded ? Math.Clamp(rawMaxSoak - 1, 1, 8) : rawMaxSoak)
                : (byte)0;

            var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                GroupingMode, carrierPositions[..validCount], v, out var groupMask, PartnerPreset);
            if (resolved)
            {
                hasGrouping = true;
                if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                    myCarrierIdx = v;
            }

            slots[v] = new SlotCandidateSpec
            {
                SlotIndex = (byte)v,
                AnchorXZ = stackTargetPos[v],
                CoreRadiusYalms = goalRadius,
                AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                ForbiddenPartyMask = effectiveForbidden,
                IsVitalSlot = true,
                MinSoakers = minSoakByte,
                MaxSoakers = maxSoakByte
            };
        }

        if (!hasGrouping || myCarrierIdx < 0)
        {
            myCarrierIdx = PartyGroupHelper.ResolveFallbackCarrierIndex(
                GroupingMode,
                carrierPositions[..validCount],
                stackTargetPos[..validCount],
                world.Player.PartyPosition,
                world.Player.PosXZ,
                PartnerPreset);
        }

        if (myCarrierIdx >= 0)
        {
            for (var v = 0; v < validCount; v++)
            {
                if (v == myCarrierIdx)
                    continue;
                if (!hasGrouping && selfSlot >= 0)
                {
                    slots[v] = slots[v] with
                    {
                        ForbiddenPartyMask = slots[v].ForbiddenPartyMask | PartyBitMask.FromSlot(selfSlot)
                    };
                }
                ref readonly var opp = ref _stacks[validIndices[v]];
                var oppStart = MathF.Max(world.NowSec, opp.EndSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(
                    stackTargetPos[v], RadiusYalms, oppStart, opp.EndSec,
                    HazardCertainty.DeterministicStatic, opp.TargetId, ActionId ^ unchecked((uint)opp.TargetId), dangerWeight: 2f, actionId: ActionId));
            }
        }

        sink.SubmitSlotAssignment(new SlotAssignmentSpec
        {
            RuleId = ActionId != 0u ? ActionId : 6500u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.RoleBalancedPairStack,
            SlotCount = (byte)validCount,
            Slots = slots,
            ResolveAtSec = earliestEndSec,
            AllowedPartyMask = slotAllowed
        });
    }

    private void RemoveByActor(ulong actorId)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if ((_stacks[i].CasterId != 0UL && _stacks[i].CasterId == actorId) || _stacks[i].TargetId == actorId)
                RemoveAt(i);
        }
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_stacks, index + 1, _stacks, index, remaining);
        _stacks[--_count] = default;
    }
}
