using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>狂野冲锋直线分摊（WildChargeComponent）组件（零堆分配，支持坦克顶前与反向分摊）。</summary>
public sealed class WildChargeComponent : EncounterComponent
{
    private bool _active;
    private ulong _sourceId;
    private ulong _targetId;
    private float _startSec;
    private float _endSec;

    /// <summary>构造直线冲锋分摊组件。</summary>
    public WildChargeComponent(
        EncounterModule module,
        uint actionId,
        float halfWidthYalms,
        float lengthYalms = 50f,
        uint iconId = 0u,
        bool inverse = false,
        float defaultDurationSec = 5f)
        : base(module)
    {
        ActionId = actionId;
        IconId = iconId;
        HalfWidthYalms = MathF.Max(1f, halfWidthYalms);
        LengthYalms = MathF.Max(5f, lengthYalms);
        Inverse = inverse;
        DefaultDurationSec = MathF.Max(0.5f, defaultDurationSec);
    }

    /// <summary>触发动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>可选头顶标点 ID。</summary>
    public uint IconId { get; }
    /// <summary>冲锋半宽。</summary>
    public float HalfWidthYalms { get; }
    /// <summary>冲锋长度。</summary>
    public float LengthYalms { get; }
    /// <summary>是否为反向冲锋（坦克站目标后方）。</summary>
    public bool Inverse { get; }
    /// <summary>默认持续秒数。</summary>
    public float DefaultDurationSec { get; }

    /// <inheritdoc />
    public override void Reset()
    {
        _active = false;
        _sourceId = 0UL;
        _targetId = 0UL;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
        if (IconId != 0u)
            sink.RegisterOwnedHeadmarkerId(IconId);
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId == 0u || cast.ActionId != ActionId)
            return;
        _active = true;
        _sourceId = caster.EntityId;
        _targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
        _startSec = nowSec;
        _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec;
    }

    /// <inheritdoc />
    public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
    {
        if (IconId == 0u || iconId != IconId || targetEntityId == 0UL)
            return;
        _active = true;
        // Headmarker 事件的 ActorObjectId 常是被点名队员而非 Boss，置 0 交由 Emit 回退 PrimaryBoss。
        var isPartyLike = !actor.IsHostile
            && (actor.PartySlot >= 0
                || actor.IsPlayer
                || actor.IsNpcBuddy
                || actor.Category == CombatEntityCategory.PartyMember);
        _sourceId = actor.EntityId == targetEntityId || isPartyLike ? 0UL : actor.EntityId;
        _targetId = targetEntityId;
        _startSec = nowSec;
        _endSec = nowSec + DefaultDurationSec;
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_active && ActionId != 0u && cast.ActionId == ActionId)
            _active = false;
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (_active && world.NowSec > _endSec + 0.25f)
            _active = false;
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active || _targetId == 0UL || !world.TryFindActor(_targetId, out var target))
            return;
        var srcPos = _sourceId != 0UL && _sourceId != _targetId && world.TryFindActor(_sourceId, out var src)
            ? src.PosXZ
            : (world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : target.PosXZ);

        var dir = MechanicsMath.NormalizeOrDefault(target.PosXZ - srcPos, new Vector2(0f, 1f));
        var dist = Vector2.Distance(srcPos, target.PosXZ);
        var isTank = world.Player.Role == JobRole.Tank;
        var goalPos = isTank
            ? (Inverse ? target.PosXZ + (dir * 2.5f) : srcPos + (dir * MathF.Max(2f, dist * 0.4f)))
            : (Inverse ? srcPos + (dir * MathF.Max(2f, dist * 0.6f)) : target.PosXZ + (dir * 2.5f));

        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.PointAnchor,
            TargetXZ = goalPos,
            RadiusYalms = MathF.Max(1f, HalfWidthYalms * 0.7f),
            Weight = 5f,
            StartSec = _startSec,
            EndSec = _endSec,
            DeadbandYalms = 1.0f,
            IsMandatory = true
        });
    }
}
