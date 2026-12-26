namespace AEAssist4.Mechanics;

/// <summary>头顶标点分摊（StackWithIcon）组件（零堆分配，支持多段连击与月环分摊）。</summary>
public sealed class StackWithIconComponent : EncounterComponent
{
    private bool _active;
    private ulong _targetId;
    private float _startSec;
    private float _endSec;
    private int _remainingRepeats;

    /// <summary>构造头顶标点分摊组件。</summary>
    public StackWithIconComponent(
        EncounterModule module,
        uint iconId,
        uint resolveActionId,
        float radiusYalms,
        float durationSec = 5f,
        int repeatCount = 1,
        bool isDonutStack = false,
        float donutInnerRadiusYalms = 0f)
        : base(module)
    {
        IconId = iconId;
        ResolveActionId = resolveActionId;
        RadiusYalms = MathF.Max(1f, radiusYalms);
        DurationSec = MathF.Max(0.5f, durationSec);
        RepeatCount = Math.Max(1, repeatCount);
        IsDonutStack = isDonutStack;
        DonutInnerRadiusYalms = MathF.Max(0f, donutInnerRadiusYalms);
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

    /// <inheritdoc />
    public override void Reset()
    {
        _active = false;
        _targetId = 0UL;
        _remainingRepeats = 0;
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
        _active = true;
        _targetId = targetEntityId;
        _startSec = nowSec;
        _endSec = nowSec + DurationSec;
        _remainingRepeats = RepeatCount;
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (!_active || ResolveActionId == 0u || cast.ActionId != ResolveActionId)
            return;
        _remainingRepeats--;
        if (_remainingRepeats <= 0)
            _active = false;
        else
            _endSec = nowSec + 2.3f;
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
            ActionOrStatusId = ResolveActionId != 0u ? ResolveActionId : IconId,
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
                donutStartSec, _endSec, HazardCertainty.DeterministicStatic, _targetId, IconId, dangerWeight: 2f, actionId: ResolveActionId));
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
