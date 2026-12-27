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
        PartyBitMask forbiddenPlayers = default)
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

        var selfSlot = world.PlayerSlot;
        var selfForbidden = selfSlot >= 0 && ForbiddenPlayers.Has(selfSlot);
        var allowedMask = PartyBitMask.All8 & ~ForbiddenPlayers;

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
                ActionOrStatusId = ActionId,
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
                    HazardCertainty.DeterministicStatic, s.TargetId, ActionId ^ unchecked((uint)s.TargetId), dangerWeight: 2f, actionId: ActionId));
                continue;
            }

            var goalRadius = MathF.Max(1f, RadiusYalms * 0.8f);
            if (IsDonutStack && DonutInnerRadiusYalms > 0.5f)
            {
                var donutStartSec = MathF.Max(world.NowSec, s.EndSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Donut(
                    target.PosXZ, DonutInnerRadiusYalms, MathF.Max(DonutInnerRadiusYalms + 1f, RadiusYalms),
                    donutStartSec, s.EndSec, HazardCertainty.DeterministicStatic, s.TargetId, ActionId ^ unchecked((uint)s.TargetId), dangerWeight: 2f, actionId: ActionId));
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
