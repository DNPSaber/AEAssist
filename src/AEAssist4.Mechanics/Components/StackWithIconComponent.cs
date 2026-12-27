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

        var selfSlot = world.PlayerSlot;
        var selfForbidden = selfSlot >= 0 && ForbiddenPlayers.Has(selfSlot);
        var allowedMask = PartyBitMask.All8 & ~ForbiddenPlayers;
        var hintId = ResolveActionId != 0u ? ResolveActionId : IconId;

        for (var i = 0; i < _count; i++)
        {
            ref readonly var s = ref _stacks[i];
            if (s.TargetId == 0UL)
                continue;

            var isSelfTarget = s.TargetId == world.Player.EntityId;
            EncounterActor target = default;
            if (isSelfTarget)
            {
                if (world.Player.IsDead)
                    continue;
            }
            else if (!world.TryFindActor(s.TargetId, out target) || target.IsDead)
            {
                continue;
            }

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

            if (isSelfTarget)
                continue;

            if (selfForbidden)
            {
                var hazStart = MathF.Max(world.NowSec, s.EndSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(
                    target.PosXZ, RadiusYalms, hazStart, s.EndSec,
                    HazardCertainty.DeterministicStatic, s.TargetId, hintId ^ unchecked((uint)s.TargetId), dangerWeight: 2f, actionId: ResolveActionId));
                continue;
            }

            var goalRadius = MathF.Max(1f, RadiusYalms * 0.8f);
            if (IsDonutStack && DonutInnerRadiusYalms > 0.5f)
            {
                var donutStartSec = MathF.Max(world.NowSec, s.EndSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Donut(
                    target.PosXZ, DonutInnerRadiusYalms, MathF.Max(DonutInnerRadiusYalms + 1f, RadiusYalms),
                    donutStartSec, s.EndSec, HazardCertainty.DeterministicStatic, s.TargetId, hintId ^ unchecked((uint)s.TargetId), dangerWeight: 2f, actionId: ResolveActionId));
                goalRadius = MathF.Max(1f, DonutInnerRadiusYalms - 0.5f);
            }

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = target.PosXZ,
                RadiusYalms = goalRadius,
                TargetEntityId = s.TargetId,
                TargetPartyMask = allowedMask,
                Weight = 5f,
                StartSec = s.StartSec,
                EndSec = s.EndSec,
                IsMandatory = true
            });
        }
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_stacks, index + 1, _stacks, index, remaining);
        _stacks[--_count] = default;
    }
}
