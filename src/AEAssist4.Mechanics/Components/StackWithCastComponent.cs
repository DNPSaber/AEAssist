namespace AEAssist4.Mechanics;

/// <summary>
/// 咏唱点名分摊（StackWithCast）组件（零堆分配）：
/// 支持多段连击分摊（如 D122 <c>ThunderIII</c> 45353/45354，按 EventCast 次数清除）及月环分摊。
/// </summary>
public sealed class StackWithCastComponent : EncounterComponent
{
    private bool _active;
    private ulong _casterId;
    private ulong _targetId;
    private float _startSec;
    private float _endSec;
    private int _remainingRepeats;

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
        float defaultDurationSec = 5f)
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
    /// <summary>剩余待结算段数。</summary>
    public int RemainingRepeats => _remainingRepeats;
    /// <summary>当前是否活跃。</summary>
    public bool IsStackActive => _active;

    /// <inheritdoc />
    public override void Reset()
    {
        _active = false;
        _casterId = 0UL;
        _targetId = 0UL;
        _remainingRepeats = 0;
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
        _active = true;
        _casterId = caster.EntityId;
        _targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
        _startSec = nowSec;
        _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec;
        _remainingRepeats = RepeatCount;
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_active
            && cast.ActionId == ActionId
            && _remainingRepeats == RepeatCount
            && (_casterId == 0UL || caster.EntityId == _casterId))
        {
            _active = false;
            _casterId = 0UL;
            _targetId = 0UL;
        }
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec)
    {
        if (_active && ((_casterId != 0UL && _casterId == actor.EntityId) || _targetId == actor.EntityId))
        {
            _active = false;
            _casterId = 0UL;
            _targetId = 0UL;
        }
    }

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
    {
        if (_active && ((_casterId != 0UL && _casterId == actor.EntityId) || _targetId == actor.EntityId))
        {
            _active = false;
            _casterId = 0UL;
            _targetId = 0UL;
        }
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (!_active)
            return;
        if (cast.ActionId == ActionId || (RepeatActionId != 0u && cast.ActionId == RepeatActionId))
        {
            _remainingRepeats--;
            if (_remainingRepeats <= 0)
            {
                _active = false;
                _targetId = 0UL;
            }
            else
            {
                _endSec = nowSec + 2.3f;
            }
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (_active && world.NowSec > _endSec + 1.0f)
            _active = false;
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active || _targetId == 0UL)
            return;
        var isSelfTarget = _targetId == world.Player.EntityId;
        EncounterActor target = default;
        if (isSelfTarget)
        {
            if (world.Player.IsDead)
                return;
        }
        else if (!world.TryFindActor(_targetId, out target) || target.IsDead)
        {
            return;
        }

        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.PersonalDamage,
            TargetEntityId = _targetId,
            TargetPartyMask = PartyBitMask.All8,
            ActionOrStatusId = ActionId,
            TriggerAtSec = MathF.Max(world.NowSec, _endSec),
            Severity = 3,
            HintCode = "stack_soak"
        });

        if (isSelfTarget)
            return;

        var goalRadius = MathF.Max(1f, RadiusYalms * 0.8f);
        if (IsDonutStack && DonutInnerRadiusYalms > 0.5f)
        {
            var donutStartSec = MathF.Max(world.NowSec, _endSec - 0.35f);
            sink.SubmitHazard(HazardSpec.Donut(
                target.PosXZ, DonutInnerRadiusYalms, MathF.Max(DonutInnerRadiusYalms + 1f, RadiusYalms),
                donutStartSec, _endSec, HazardCertainty.DeterministicStatic, _targetId, ActionId, dangerWeight: 2f, actionId: ActionId));
            goalRadius = MathF.Max(1f, DonutInnerRadiusYalms - 0.5f);
        }

        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.StackOnAlly,
            TargetXZ = target.PosXZ,
            RadiusYalms = goalRadius,
            TargetEntityId = _targetId,
            TargetPartyMask = PartyBitMask.All8,
            Weight = 5f,
            StartSec = _startSec,
            EndSec = _endSec,
            IsMandatory = true
        });
    }
}
