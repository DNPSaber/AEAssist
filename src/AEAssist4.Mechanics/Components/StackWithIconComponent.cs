using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>头顶标点分摊（StackWithIcon）组件（零堆分配，支持最多 4 组并发分摊、多段连击、人数范围、禁止成员掩码与月环分摊）。</summary>
public sealed class StackWithIconComponent : EncounterComponent
{
    /// <summary>最大并发活跃分摊数量。</summary>
    public const int MaxStacks = 4;

    private struct StackEntry
    {
        public ulong TargetId;
        public float StartSec;
        public float EndSec;
        public int RemainingRepeats;
    }

    private readonly StackEntry[] _stacks = new StackEntry[MaxStacks];
    private int _count;
    private bool _singlePartyStack;

    /// <summary>构造头顶标点分摊组件。</summary>
    public StackWithIconComponent(
        EncounterModule module,
        uint iconId,
        uint resolveActionId,
        float radiusYalms,
        float durationSec = 5f,
        int repeatCount = 1,
        bool isDonutStack = false,
        float donutInnerRadiusYalms = 0f,
        int minSize = 0,
        int maxSize = int.MaxValue,
        PartyBitMask forbiddenPlayers = default)
        : base(module)
    {
        IconId = iconId;
        ResolveActionId = resolveActionId;
        RadiusYalms = MathF.Max(1f, radiusYalms);
        DurationSec = MathF.Max(0.5f, durationSec);
        RepeatCount = Math.Max(1, repeatCount);
        IsDonutStack = isDonutStack;
        DonutInnerRadiusYalms = MathF.Max(0f, donutInnerRadiusYalms);
        MinSize = Math.Max(0, minSize);
        MaxSize = maxSize > 0 ? maxSize : int.MaxValue;
        ForbiddenPlayers = forbiddenPlayers;
    }

    /// <summary>头顶标点 ID。</summary>
    public uint IconId { get; }
    /// <summary>结算动作 ID。</summary>
    public uint ResolveActionId { get; }
    /// <summary>分摊半径。</summary>
    public float RadiusYalms { get; }
    /// <summary>持续秒数。</summary>
    public float DurationSec { get; }
    /// <summary>重复命中次数。</summary>
    public int RepeatCount { get; }
    /// <summary>是否为月环分摊。</summary>
    public bool IsDonutStack { get; }
    /// <summary>月环分摊内半径。</summary>
    public float DonutInnerRadiusYalms { get; }
    /// <summary>最小分摊人数。</summary>
    public int MinSize { get; }
    /// <summary>最大分摊人数。</summary>
    public int MaxSize { get; }
    /// <summary>禁止参与分摊的队员位掩码。</summary>
    public PartyBitMask ForbiddenPlayers { get; }
    /// <summary>当前活跃分摊数量。</summary>
    public int ActiveCount => _count;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_stacks, 0, _count);
        _count = 0;
        _singlePartyStack = false;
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
        if (iconId != IconId || targetEntityId == 0UL)
            return;

        for (var i = 0; i < _count; i++)
        {
            if (_stacks[i].TargetId == targetEntityId)
            {
                _stacks[i].StartSec = nowSec;
                _stacks[i].EndSec = nowSec + DurationSec;
                _stacks[i].RemainingRepeats = RepeatCount;
                return;
            }
        }
        if (_count >= MaxStacks)
            return;
        // A remaining group marker must not become a solo stack as the others resolve.
        _singlePartyStack = _count == 0 && !IsDonutStack && RepeatCount == 1
            && MinSize == 0 && MaxSize == int.MaxValue && ForbiddenPlayers.IsEmpty;
        _stacks[_count++] = new StackEntry
        {
            TargetId = targetEntityId,
            StartSec = nowSec,
            EndSec = nowSec + DurationSec,
            RemainingRepeats = RepeatCount
        };
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_count == 0 || ResolveActionId == 0u || cast.ActionId != ResolveActionId)
            return;

        for (var i = _count - 1; i >= 0; i--)
        {
            if (cast.TargetEntityId != 0UL && _stacks[i].TargetId != cast.TargetEntityId && _count > 1)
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
        var selfForbidden = selfSlot >= 0 && ForbiddenPlayers.Has(selfSlot);
        var allowedMask = PartyBitMask.All8 & ~ForbiddenPlayers;
        var hintId = ResolveActionId != 0u ? ResolveActionId : IconId;

        Span<int> validIndices = stackalloc int[MaxStacks];
        Span<ulong> stackTargetIds = stackalloc ulong[MaxStacks];
        Span<Vector2> stackTargetPos = stackalloc Vector2[MaxStacks];
        var validCount = 0;
        var selfValidIdx = -1;

        for (var i = 0; i < _count; i++)
        {
            ref readonly var s = ref _stacks[i];
            if (s.TargetId == 0UL)
                continue;

            var isSelf = s.TargetId == selfId;
            Vector2 pos;
            if (isSelf)
            {
                if (world.Player.IsDead)
                    continue;
                pos = world.Player.PosXZ;
            }
            else if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
            {
                continue;
            }
            else
            {
                pos = target.PosXZ;
            }

            if (isSelf)
                selfValidIdx = validCount;
            validIndices[validCount] = i;
            stackTargetIds[validCount] = s.TargetId;
            stackTargetPos[validCount] = pos;
            validCount++;
        }

        if (validCount == 0)
            return;

        if (selfValidIdx >= 0)
        {
            ref readonly var selfEntry = ref _stacks[validIndices[selfValidIdx]];
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.PersonalDamage,
                TargetEntityId = selfEntry.TargetId,
                TargetPartyMask = allowedMask,
                ActionOrStatusId = hintId,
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
                ActionOrStatusId = hintId,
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

                var hazStart = MathF.Max(world.NowSec, other.EndSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(
                    otherPos, RadiusYalms, hazStart, other.EndSec,
                    HazardCertainty.DeterministicStatic, other.TargetId, hintId ^ unchecked((uint)other.TargetId), dangerWeight: 2f, actionId: ResolveActionId));
            }

            if (!selfForbidden)
            {
                ref readonly var selfEntry = ref _stacks[validIndices[selfValidIdx]];
                if (StackGatherHelper.TryResolveSelfGatherTarget(
                        in world,
                        RadiusYalms,
                        ForbiddenPlayers,
                        stackTargetIds[..validCount],
                        out var gatherCenter,
                        out var gatherRadius,
                        IsDonutStack,
                        DonutInnerRadiusYalms,
                        otherCenters[..otherCount]))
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
                    HazardCertainty.DeterministicStatic, s.TargetId, hintId ^ unchecked((uint)s.TargetId), dangerWeight: 2f, actionId: ResolveActionId));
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
                    donutStartSec, s.EndSec, HazardCertainty.DeterministicStatic, s.TargetId, hintId ^ unchecked((uint)s.TargetId), dangerWeight: 2f, actionId: ResolveActionId));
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

        var slots = default(SlotCandidateBuffer8);
        var slotAllowed = allowedMask;
        var earliestEndSec = float.PositiveInfinity;

        var lpMask0 = PartyPositionMask.None;
        var lpMask1 = PartyPositionMask.None;
        if (validCount == 2)
        {
            if (world.TryFindActor(stackTargetIds[0], out var carrier0))
                lpMask0 = ResolveLightPartyMask(carrier0.PartyPosition);
            if (world.TryFindActor(stackTargetIds[1], out var carrier1))
                lpMask1 = ResolveLightPartyMask(carrier1.PartyPosition);
        }
        var hasOppositeLightParties = validCount == 2
            && lpMask0 != PartyPositionMask.None
            && lpMask1 != PartyPositionMask.None
            && lpMask0 != lpMask1;

        for (var v = 0; v < validCount; v++)
        {
            ref readonly var s = ref _stacks[validIndices[v]];
            if (s.EndSec < earliestEndSec)
                earliestEndSec = s.EndSec;
            if (world.TryFindPartySlot(s.TargetId, out var carrierSlot) && carrierSlot != selfSlot)
                slotAllowed = slotAllowed.Without(carrierSlot);

            slots[v] = new SlotCandidateSpec
            {
                SlotIndex = (byte)v,
                AnchorXZ = stackTargetPos[v],
                CoreRadiusYalms = goalRadius,
                AllowedPositions = hasOppositeLightParties ? (v == 0 ? lpMask0 : lpMask1) : PartyPositionMask.All,
                ForbiddenPartyMask = ForbiddenPlayers,
                IsVitalSlot = true
            };
        }

        if (hasOppositeLightParties)
        {
            var selfLpMask = ResolveLightPartyMask(world.Player.PartyPosition);
            if (selfLpMask != PartyPositionMask.None)
            {
                var oppIdx = lpMask0 == selfLpMask ? 1 : 0;
                ref readonly var opp = ref _stacks[validIndices[oppIdx]];
                var oppStart = MathF.Max(world.NowSec, opp.EndSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(
                    stackTargetPos[oppIdx], RadiusYalms, oppStart, opp.EndSec,
                    HazardCertainty.DeterministicStatic, opp.TargetId, hintId ^ unchecked((uint)opp.TargetId), dangerWeight: 2f, actionId: ResolveActionId));
            }
        }

        sink.SubmitSlotAssignment(new SlotAssignmentSpec
        {
            RuleId = hintId != 0u ? hintId : 6501u,
            StageIndex = 0,
            Mode = SlotAssignmentMode.RoleBalancedPairStack,
            SlotCount = (byte)validCount,
            Slots = slots,
            ResolveAtSec = earliestEndSec,
            AllowedPartyMask = slotAllowed
        });
    }

    private static PartyPositionMask ResolveLightPartyMask(PartyPosition pos)
    {
        if (pos == PartyPosition.None)
            return PartyPositionMask.None;
        var bit = pos.ToMask();
        if ((ChoreographyParsing.Group1Mask & bit) != PartyPositionMask.None)
            return ChoreographyParsing.Group1Mask;
        if ((ChoreographyParsing.Group2Mask & bit) != PartyPositionMask.None)
            return ChoreographyParsing.Group2Mask;
        return PartyPositionMask.None;
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_stacks, index + 1, _stacks, index, remaining);
        _stacks[--_count] = default;
    }
}
