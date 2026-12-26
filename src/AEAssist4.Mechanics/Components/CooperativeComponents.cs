using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>Boss 顺劈（Cleave）组件。</summary>
public sealed class Cleave : EncounterComponent
{
    private bool _activeCast;
    private float _castEndSec;
    private ulong _casterId;

    /// <summary>构造顺劈组件。</summary>
    public Cleave(EncounterModule module, uint actionId, HazardShape shape, float param1, float param2, bool activeOnlyDuringCast = true) : base(module)
    {
        ActionId = actionId; Shape = shape; Param1 = MathF.Max(1f, param1); Param2 = MathF.Max(0.1f, param2); ActiveOnlyDuringCast = activeOnlyDuringCast;
    }

    /// <summary>动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>形状。</summary>
    public HazardShape Shape { get; }
    /// <summary>主尺寸。</summary>
    public float Param1 { get; }
    /// <summary>次尺寸。</summary>
    public float Param2 { get; }
    /// <summary>是否仅在咏唱期激活。</summary>
    public bool ActiveOnlyDuringCast { get; }

    /// <inheritdoc />
    public override void Reset() { _activeCast = false; _casterId = 0UL; _castEndSec = 0f; }
    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId != 0u && cast.ActionId == ActionId) { _activeCast = true; _casterId = caster.EntityId; _castEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f; }
    }
    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId != 0u && cast.ActionId == ActionId && (_casterId == 0UL || caster.EntityId == _casterId))
        {
            _activeCast = false;
            _casterId = 0UL;
        }
    }
    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId != 0u && cast.ActionId == ActionId && (_casterId == 0UL || caster.EntityId == _casterId))
        {
            _activeCast = false;
            _casterId = 0UL;
        }
    }
    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec)
    {
        if (_activeCast && _casterId == actor.EntityId)
        {
            _activeCast = false;
            _casterId = 0UL;
        }
    }
    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
    {
        if (_activeCast && _casterId == actor.EntityId)
        {
            _activeCast = false;
            _casterId = 0UL;
        }
    }
    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (_activeCast && world.NowSec > _castEndSec + 0.15f)
        {
            _activeCast = false;
            _casterId = 0UL;
        }
    }
    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (ActiveOnlyDuringCast && !_activeCast) return;
        EncounterActor boss;
        if (_casterId != 0UL && world.TryFindActor(_casterId, out var found)) boss = found;
        else if (world.HasPrimaryBoss) boss = world.PrimaryBoss;
        else return;

        var targetId = boss.TargetId;
        var facing = targetId != 0UL && world.TryFindActor(targetId, out var target) ? MechanicsMath.FacingBetween(boss.PosXZ, target.PosXZ) : boss.FacingRad;
        var endSec = _activeCast ? _castEndSec : world.NowSec + 1.5f;
        var startSec = _activeCast ? MathF.Max(world.NowSec, endSec - 0.35f) : world.NowSec;
        if (targetId != world.Player.EntityId)
        {
            var id = ActionId != 0u ? ActionId : 6100u;
            sink.SubmitHazard(Shape switch
            {
                HazardShape.Rect => HazardSpec.Rect(boss.PosXZ, facing, Param1, Param2, startSec, endSec, ownerEntityId: boss.EntityId, id: id, actionId: ActionId),
                HazardShape.Circle => HazardSpec.Circle(world.TryFindActor(targetId, out var t) ? t.PosXZ : boss.PosXZ, Param1, startSec, endSec, ownerEntityId: boss.EntityId, id: id, actionId: ActionId),
                _ => HazardSpec.Cone(boss.PosXZ, facing, Param1, Param2, startSec, endSec, ownerEntityId: boss.EntityId, id: id, actionId: ActionId)
            });
        }
        else
        {
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.TankBuster, SourceEntityId = boss.EntityId, TargetEntityId = targetId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty,
                ActionOrStatusId = ActionId, TriggerAtSec = endSec, Severity = 4, HintCode = "cleave_tankbuster"
            });
        }
    }
}

/// <summary>八方扇形引导（Protean）组件。</summary>
public sealed class Protean : EncounterComponent
{
    private bool _active;
    private ulong _casterId;
    private Vector2 _originXZ;
    private float _startSec;
    private float _endSec;

    /// <summary>构造八方引导组件。</summary>
    public Protean(EncounterModule module, uint actionId, float radiusYalms, float halfAngleRad, float clockSpotRadiusYalms = 6f, byte stageIndex = 0) : base(module)
    {
        ActionId = actionId; RadiusYalms = MathF.Max(1f, radiusYalms); HalfAngleRad = Math.Clamp(halfAngleRad, 0.05f, MathF.PI / 2f);
        ClockSpotRadiusYalms = MathF.Max(1f, clockSpotRadiusYalms); StageIndex = stageIndex;
    }

    /// <summary>触发动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>扇形半径。</summary>
    public float RadiusYalms { get; }
    /// <summary>扇形半角弧度。</summary>
    public float HalfAngleRad { get; }
    /// <summary>时钟点站位半径。</summary>
    public float ClockSpotRadiusYalms { get; }
    /// <summary>阶段波次索引。</summary>
    public byte StageIndex { get; }

    /// <inheritdoc />
    public override void Reset() { _active = false; _casterId = 0UL; }
    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId != 0u && cast.ActionId == ActionId) { _active = true; _casterId = caster.EntityId; _originXZ = caster.PosXZ; _startSec = nowSec; _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f; }
    }
    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_active && ActionId != 0u && cast.ActionId == ActionId && (_casterId == 0UL || caster.EntityId == _casterId))
        {
            _active = false;
            _casterId = 0UL;
        }
    }
    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec)
    {
        if (_active && _casterId == actor.EntityId) { _active = false; _casterId = 0UL; }
    }
    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
    {
        if (_active && _casterId == actor.EntityId) { _active = false; _casterId = 0UL; }
    }
    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId != 0u && cast.ActionId == ActionId) _active = false;
    }
    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (_active && world.NowSec > _endSec + 0.1f) _active = false;
    }
    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active) return;
        var startSec = MathF.Max(world.NowSec, _endSec - 0.35f);
        for (var i = 0; i < world.Party.Length; i++)
        {
            var member = world.Party[i];
            if (member.IsDead || member.EntityId == world.Player.EntityId) continue;
            var stableId = 6200u ^ unchecked((uint)member.EntityId) ^ unchecked((uint)(member.EntityId >> 32));
            sink.SubmitHazard(HazardSpec.Cone(_originXZ, MechanicsMath.FacingBetween(_originXZ, member.PosXZ),
                RadiusYalms, HalfAngleRad, startSec, _endSec, HazardCertainty.DeterministicStatic, member.EntityId, stableId, actionId: ActionId));
        }
        var slotCount = Math.Min(world.Party.Length, 8);
        if (slotCount <= 0) return;
        var slots = default(SlotCandidateBuffer8);
        for (var i = 0; i < slotCount; i++)
        {
            slots[i] = new SlotCandidateSpec
            {
                SlotIndex = (byte)i,
                AnchorXZ = _originXZ + (MechanicsMath.DirectionFromFacing((MechanicsMath.TwoPi / slotCount) * i) * ClockSpotRadiusYalms),
                CoreRadiusYalms = 1.5f, PreferredPosition = (PartyPosition)(i + 1), AllowedPositions = PartyPositionMask.All
            };
        }
        sink.SubmitSlotAssignment(new SlotAssignmentSpec
        {
            RuleId = ActionId != 0u ? ActionId : 6200u, StageIndex = StageIndex,
            Mode = SlotAssignmentMode.PriorityQueue, SlotCount = (byte)slotCount, Slots = slots,
            ResolveAtSec = _endSec, AllowedPartyMask = PartyBitMask.All8
        });
    }
}
