using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>双坦分摊死刑（SharedTankbuster）组件（零堆分配）：非坦克远离，副坦靠近主坦分摊。</summary>
public sealed class SharedTankbusterComponent : EncounterComponent
{
    private const float SnapshotWindowSec = 0.35f;

    private bool _active;
    private ulong _sourceId;
    private ulong _targetId;
    private float _startSec;
    private float _endSec;

    /// <summary>构造双坦分摊死刑组件。</summary>
    public SharedTankbusterComponent(
        EncounterModule module,
        float radiusYalms,
        uint actionId = 0u,
        uint iconId = 0u,
        float defaultDurationSec = 5f,
        HazardShape shape = HazardShape.Circle,
        float param2 = 0f,
        bool originAtTarget = true)
        : base(module)
    {
        RadiusYalms = MathF.Max(1f, radiusYalms);
        Param2 = MathF.Max(0f, param2);
        Shape = shape;
        OriginAtTarget = originAtTarget;
        ActionId = actionId;
        IconId = iconId;
        DefaultDurationSec = MathF.Max(0.5f, defaultDurationSec);
    }

    /// <summary>分摊死刑半径或主尺寸。</summary>
    public float RadiusYalms { get; }
    /// <summary>次尺寸（扇形半角/矩形半宽）。</summary>
    public float Param2 { get; }
    /// <summary>分摊死刑形状（支持 Circle/Cone/Rect）。</summary>
    public HazardShape Shape { get; }
    /// <summary>原点是否位于被点名坦克脚下（false 时从 Boss 指向坦克）。</summary>
    public bool OriginAtTarget { get; }
    /// <summary>触发动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>触发头顶标点 ID。</summary>
    public uint IconId { get; }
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
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId != 0u && cast.ActionId == ActionId)
            _active = false;
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId != 0u && cast.ActionId == ActionId)
            _active = false;
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_active && ActionId != 0u && cast.ActionId == ActionId)
            _active = false;
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec)
    {
        if (_active && (_sourceId == actor.EntityId || _targetId == actor.EntityId))
            _active = false;
    }

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
    {
        if (_active && (_sourceId == actor.EntityId || _targetId == actor.EntityId))
            _active = false;
    }

    /// <inheritdoc />
    public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
    {
        if (IconId == 0u || iconId != IconId || targetEntityId == 0UL)
            return;
        _active = true;
        // Headmarker 的 actor 常为被点名坦克自身，绝不把被点名队员记为死刑施法者。
        _sourceId = actor.EntityId == targetEntityId || IsPartyLikeActor(in actor) ? 0UL : actor.EntityId;
        _targetId = targetEntityId;
        _startSec = nowSec;
        _endSec = nowSec + DefaultDurationSec;
    }

    private static bool IsPartyLikeActor(in EncounterActor actor) =>
        !actor.IsHostile
        && (actor.PartySlot >= 0
            || actor.IsPlayer
            || actor.IsNpcBuddy
            || actor.Category == CombatEntityCategory.PartyMember);

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (!_active)
            return;
        if (world.NowSec > _endSec + 0.15f)
        {
            _active = false;
            return;
        }
        if (_sourceId == 0UL && world.HasPrimaryBoss && world.PrimaryBoss.IsAlive && world.PrimaryBoss.EntityId != _targetId)
            _sourceId = world.PrimaryBoss.EntityId;
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active || _targetId == 0UL || !world.TryFindActor(_targetId, out var target) || target.IsDead)
            return;

        var tbMask = world.TryFindPartySlot(_targetId, out var tbSlot) ? PartyBitMask.FromSlot(tbSlot) : PartyBitMask.Empty;
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.TankBuster,
            SourceEntityId = _sourceId,
            TargetEntityId = _targetId,
            TargetPartyMask = tbMask,
            ActionOrStatusId = ActionId != 0u ? ActionId : IconId,
            TriggerAtSec = _endSec,
            Severity = 5,
            HintCode = "shared_tankbuster"
        });

        if (world.Player.Role == JobRole.Tank)
        {
            if (world.Player.EntityId != _targetId)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = target.PosXZ,
                    RadiusYalms = MathF.Max(1f, Shape == HazardShape.Circle ? RadiusYalms * 0.8f : MathF.Max(1.5f, Param2 * 0.8f)),
                    TargetEntityId = _targetId,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 6f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }
        else
        {
            var startSec = MathF.Max(world.NowSec, _endSec - SnapshotWindowSec);
            var hzId = ActionId != 0u ? ActionId : IconId;
            if (Shape != HazardShape.Circle && !OriginAtTarget)
            {
                EncounterActor src;
                if (_sourceId != 0UL && world.TryFindActor(_sourceId, out var foundSrc) && foundSrc.IsAlive)
                    src = foundSrc;
                else if (world.HasPrimaryBoss && world.PrimaryBoss.IsAlive)
                    src = world.PrimaryBoss;
                else
                    return;

                var facing = MechanicsMath.FacingBetween(src.PosXZ, target.PosXZ);
                var spec = Shape == HazardShape.Rect
                    ? HazardSpec.Rect(src.PosXZ, facing, RadiusYalms, Param2, startSec, _endSec, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: _targetId, id: hzId, dangerWeight: 4f, actionId: ActionId)
                    : HazardSpec.Cone(src.PosXZ, facing, RadiusYalms, Param2, startSec, _endSec, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: _targetId, id: hzId, dangerWeight: 4f, actionId: ActionId);
                sink.SubmitHazard(in spec);
            }
            else
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    target.PosXZ, RadiusYalms, startSec, _endSec,
                    HazardCertainty.DeterministicStatic, _targetId, hzId, dangerWeight: 4f, actionId: ActionId));
            }
        }
    }
}
