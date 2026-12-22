using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>引导远离人群（BaitAway）组件。</summary>
public sealed class BaitAway : EncounterComponent
{
    /// <summary>最大并发引导数。</summary>
    public const int MaxBaits = 8;

    private struct BaitEntry { public ulong SourceEntityId; public ulong TargetEntityId; public float ActivationSec; }
    private readonly BaitEntry[] _baits = new BaitEntry[MaxBaits];
    private int _count;

    /// <summary>构造引导远离组件。</summary>
    public BaitAway(EncounterModule module, HazardShape shape, float param1, float param2 = 0f,
        bool centerAtTarget = true, uint iconId = 0u, uint actionId = 0u, float defaultDelaySec = 5f) : base(module)
    {
        Shape = shape;
        Param1 = MathF.Max(0.5f, param1);
        Param2 = MathF.Max(0f, param2);
        CenterAtTarget = centerAtTarget;
        IconId = iconId;
        ActionId = actionId;
        DefaultDelaySec = MathF.Max(0.5f, defaultDelaySec);
    }

    /// <summary>形状。</summary>
    public HazardShape Shape { get; }
    /// <summary>主尺寸。</summary>
    public float Param1 { get; }
    /// <summary>次尺寸。</summary>
    public float Param2 { get; }
    /// <summary>是否以目标为中心。</summary>
    public bool CenterAtTarget { get; }
    /// <summary>头标 ID。</summary>
    public uint IconId { get; }
    /// <summary>动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>默认延时秒数。</summary>
    public float DefaultDelaySec { get; }

    /// <inheritdoc />
    public override void Reset() { Array.Clear(_baits, 0, _count); _count = 0; }
    /// <inheritdoc />
    public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
    {
        if (IconId != 0u && iconId == IconId && _count < MaxBaits)
        {
            var tid = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (tid != 0UL) _baits[_count++] = new BaitEntry { SourceEntityId = actor.EntityId, TargetEntityId = tid, ActivationSec = nowSec + DefaultDelaySec };
        }
    }
    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId == 0u || cast.ActionId != ActionId) return;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_baits[i].TargetEntityId == cast.TargetEntityId || cast.TargetEntityId == 0UL) RemoveAt(i);
        }
    }
    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
            if (world.NowSec > _baits[i].ActivationSec + 0.15f) RemoveAt(i);
    }
    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var b = ref _baits[i];
            if (!world.TryFindActor(b.TargetEntityId, out var target)) continue;
            var isSelf = b.TargetEntityId == world.Player.EntityId;
            var cert = isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic;
            if (CenterAtTarget)
                sink.SubmitHazard(HazardSpec.Circle(target.PosXZ, Param1, world.NowSec, b.ActivationSec, cert, b.TargetEntityId, (uint)(6000 + i)));
            else
            {
                var srcPos = world.TryFindActor(b.SourceEntityId, out var src) ? src.PosXZ : (world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : Vector2.Zero);
                var facing = MechanicsMath.FacingBetween(srcPos, target.PosXZ);
                sink.SubmitHazard(Shape == HazardShape.Rect
                    ? HazardSpec.Rect(srcPos, facing, Param1, Param2 > 0f ? Param2 : 2f, world.NowSec, b.ActivationSec, certainty: cert, ownerEntityId: b.TargetEntityId, id: (uint)(6000 + i))
                    : HazardSpec.Cone(srcPos, facing, Param1, Param2 > 0f ? Param2 : MathF.PI / 6f, world.NowSec, b.ActivationSec, certainty: cert, ownerEntityId: b.TargetEntityId, id: (uint)(6000 + i)));
            }
            if (!isSelf)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StayOutside, TargetXZ = target.PosXZ, RadiusYalms = Param1 + 1f,
                    TargetEntityId = b.TargetEntityId, TargetPartyMask = PartyBitMask.All8,
                    Weight = 3f, StartSec = world.NowSec, EndSec = b.ActivationSec
                });
            }
        }
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_baits, index + 1, _baits, index, remaining);
        _baits[--_count] = default;
    }
}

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
        if (ActionId != 0u && cast.ActionId == ActionId) _activeCast = false;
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
        if (targetId != world.Player.EntityId)
        {
            var id = ActionId != 0u ? ActionId : 6100u;
            sink.SubmitHazard(Shape switch
            {
                HazardShape.Rect => HazardSpec.Rect(boss.PosXZ, facing, Param1, Param2, world.NowSec, endSec, ownerEntityId: boss.EntityId, id: id),
                HazardShape.Circle => HazardSpec.Circle(world.TryFindActor(targetId, out var t) ? t.PosXZ : boss.PosXZ, Param1, world.NowSec, endSec, ownerEntityId: boss.EntityId, id: id),
                _ => HazardSpec.Cone(boss.PosXZ, facing, Param1, Param2, world.NowSec, endSec, ownerEntityId: boss.EntityId, id: id)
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
    public override void Reset() => _active = false;
    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId != 0u && cast.ActionId == ActionId) { _active = true; _originXZ = caster.PosXZ; _startSec = nowSec; _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f; }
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
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active) return;
        for (var i = 0; i < world.Party.Length; i++)
        {
            var member = world.Party[i];
            if (member.IsDead || member.EntityId == world.Player.EntityId) continue;
            sink.SubmitHazard(HazardSpec.Cone(_originXZ, MechanicsMath.FacingBetween(_originXZ, member.PosXZ),
                RadiusYalms, HalfAngleRad, _startSec, _endSec, HazardCertainty.AllyOwnedDynamic, member.EntityId, (uint)(6200 + i)));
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

/// <summary>分摊实例描述。</summary>
public readonly struct StackInstance
{
    /// <summary>目标实体 ID。</summary>
    public ulong TargetEntityId { get; init; }
    /// <summary>分摊半径。</summary>
    public float RadiusYalms { get; init; }
    /// <summary>禁止参与掩码。</summary>
    public PartyBitMask ForbiddenMask { get; init; }
    /// <summary>结算时刻。</summary>
    public float ActivationSec { get; init; }
}

/// <summary>分散实例描述。</summary>
public readonly struct SpreadInstance
{
    /// <summary>目标实体 ID。</summary>
    public ulong TargetEntityId { get; init; }
    /// <summary>分散半径。</summary>
    public float RadiusYalms { get; init; }
    /// <summary>结算时刻。</summary>
    public float ActivationSec { get; init; }
}

/// <summary>通用分摊/分散组合核心组件。</summary>
public class StackSpreadGeneric : EncounterComponent
{
    /// <summary>最大并发条目数。</summary>
    public const int MaxEntries = 8;

    private readonly StackInstance[] _stacks = new StackInstance[MaxEntries];
    private readonly SpreadInstance[] _spreads = new SpreadInstance[MaxEntries];
    private int _stackCount;
    private int _spreadCount;

    /// <summary>构造通用分摊/分散组件。</summary>
    public StackSpreadGeneric(EncounterModule module) : base(module) { }

    /// <summary>当前分摊数。</summary>
    public int StackCount => _stackCount;
    /// <summary>当前分散数。</summary>
    public int SpreadCount => _spreadCount;

    /// <summary>添加分摊。</summary>
    public bool AddStack(in StackInstance stack)
    {
        if (_stackCount >= MaxEntries || stack.TargetEntityId == 0UL) return false;
        _stacks[_stackCount++] = stack;
        return true;
    }

    /// <summary>添加分散。</summary>
    public bool AddSpread(in SpreadInstance spread)
    {
        if (_spreadCount >= MaxEntries || spread.TargetEntityId == 0UL) return false;
        _spreads[_spreadCount++] = spread;
        return true;
    }

    /// <summary>按目标移除分摊。</summary>
    public void RemoveStackByTarget(ulong targetId)
    {
        for (var i = _stackCount - 1; i >= 0; i--)
            if (_stacks[i].TargetEntityId == targetId) RemoveStackAt(i);
    }

    /// <summary>按目标移除分散。</summary>
    public void RemoveSpreadByTarget(ulong targetId)
    {
        for (var i = _spreadCount - 1; i >= 0; i--)
            if (_spreads[i].TargetEntityId == targetId) RemoveSpreadAt(i);
    }

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_stacks, 0, _stackCount); Array.Clear(_spreads, 0, _spreadCount);
        _stackCount = 0; _spreadCount = 0;
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _stackCount - 1; i >= 0; i--)
            if (world.NowSec > _stacks[i].ActivationSec + 0.15f) RemoveStackAt(i);
        for (var i = _spreadCount - 1; i >= 0; i--)
            if (world.NowSec > _spreads[i].ActivationSec + 0.15f) RemoveSpreadAt(i);
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var selfSpread = false;
        var spreadMask = PartyBitMask.Empty;
        var earliestSpreadSec = float.MaxValue;
        var spreadRadius = 0f;

        for (var i = 0; i < _spreadCount; i++)
        {
            ref readonly var sp = ref _spreads[i];
            if (sp.TargetEntityId == world.Player.EntityId) selfSpread = true;
            if (world.TryFindPartySlot(sp.TargetEntityId, out var slot)) spreadMask = spreadMask.With(slot);
            if (sp.ActivationSec < earliestSpreadSec) { earliestSpreadSec = sp.ActivationSec; spreadRadius = sp.RadiusYalms; }
            if (sp.TargetEntityId != world.Player.EntityId && world.TryFindActor(sp.TargetEntityId, out var actor))
                sink.SubmitHazard(HazardSpec.Circle(actor.PosXZ, sp.RadiusYalms, world.NowSec, sp.ActivationSec, HazardCertainty.AllyOwnedDynamic, sp.TargetEntityId, (uint)(6400 + i)));
        }
        if (_spreadCount > 0)
            sink.SubmitDebuffWave(new DebuffWaveSpec { WaveId = 6400u, AffectedPartyMask = spreadMask, RadiusYalms = spreadRadius, ResolveAtSec = earliestSpreadSec, RequiresSpread = true });

        var selfSlot = world.PlayerSlot;
        for (var i = 0; i < _stackCount; i++)
        {
            ref readonly var st = ref _stacks[i];
            if (!world.TryFindActor(st.TargetEntityId, out var target)) continue;
            var forbidden = selfSpread || (selfSlot >= 0 && st.ForbiddenMask.Has(selfSlot));
            if (forbidden && st.TargetEntityId != world.Player.EntityId)
                sink.SubmitHazard(HazardSpec.Circle(target.PosXZ, st.RadiusYalms, world.NowSec, st.ActivationSec, HazardCertainty.AllyOwnedDynamic, st.TargetEntityId, (uint)(6500 + i)));
            else
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly, TargetXZ = target.PosXZ, RadiusYalms = st.RadiusYalms,
                    TargetEntityId = st.TargetEntityId, TargetPartyMask = PartyBitMask.All8 & ~st.ForbiddenMask,
                    Weight = 5f, StartSec = world.NowSec, EndSec = st.ActivationSec, IsMandatory = true
                });
        }
    }

    private void RemoveStackAt(int index)
    {
        var remaining = _stackCount - index - 1;
        if (remaining > 0) Array.Copy(_stacks, index + 1, _stacks, index, remaining);
        _stacks[--_stackCount] = default;
    }

    private void RemoveSpreadAt(int index)
    {
        var remaining = _spreadCount - index - 1;
        if (remaining > 0) Array.Copy(_spreads, index + 1, _spreads, index, remaining);
        _spreads[--_spreadCount] = default;
    }
}

/// <summary>按技能咏唱目标注册分摊的组件。</summary>
public sealed class StackWithCastTargets : StackSpreadGeneric
{
    /// <summary>构造咏唱目标分摊组件。</summary>
    public StackWithCastTargets(EncounterModule module, uint actionId, float radiusYalms) : base(module)
    {
        ActionId = actionId; RadiusYalms = MathF.Max(1f, radiusYalms);
    }

    /// <summary>动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>分摊半径。</summary>
    public float RadiusYalms { get; }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == ActionId && cast.TargetEntityId != 0UL)
            AddStack(new StackInstance { TargetEntityId = cast.TargetEntityId, RadiusYalms = RadiusYalms, ActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f });
    }
    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == ActionId) RemoveStackByTarget(cast.TargetEntityId);
    }
}

/// <summary>按技能咏唱目标注册分散的组件。</summary>
public sealed class SpreadFromCastTargets : StackSpreadGeneric
{
    /// <summary>构造咏唱目标分散组件。</summary>
    public SpreadFromCastTargets(EncounterModule module, uint actionId, float radiusYalms) : base(module)
    {
        ActionId = actionId; RadiusYalms = MathF.Max(1f, radiusYalms);
    }

    /// <summary>动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>分散半径。</summary>
    public float RadiusYalms { get; }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == ActionId && cast.TargetEntityId != 0UL)
            AddSpread(new SpreadInstance { TargetEntityId = cast.TargetEntityId, RadiusYalms = RadiusYalms, ActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f });
    }
    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == ActionId) RemoveSpreadByTarget(cast.TargetEntityId);
    }
}
