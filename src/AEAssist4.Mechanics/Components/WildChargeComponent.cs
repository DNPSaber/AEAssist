using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>狂野冲锋直线分摊中单个玩家的角色定位。</summary>
public enum WildChargePlayerRole : byte
{
    /// <summary>忽略该冲锋。</summary>
    Ignore = 0,
    /// <summary>冲锋被点名目标（需站定或承伤首位）。</summary>
    Target = 1,
    /// <summary>冲锋被点名目标（不得站在首位，须由队友挡在前方）。</summary>
    TargetNotFirst = 2,
    /// <summary>参与直线分摊。</summary>
    Share = 3,
    /// <summary>参与直线分摊但不得站在首位。</summary>
    ShareNotFirst = 4,
    /// <summary>完全躲避该冲锋直线矩形。</summary>
    Avoid = 5
}

/// <summary>狂野冲锋直线分摊（WildChargeComponent）组件（零堆分配，支持 6 态角色分配、最多 4 并发冲锋与 Avoid 危险发射）。</summary>
public sealed class WildChargeComponent : EncounterComponent
{
    /// <summary>最大并发冲锋数量。</summary>
    public const int MaxCharges = 4;

    private struct ChargeEntry
    {
        public ulong SourceId;
        public ulong TargetId;
        public float StartSec;
        public float EndSec;
    }

    private readonly ChargeEntry[] _charges = new ChargeEntry[MaxCharges];
    private readonly WildChargePlayerRole[] _slotRoles = new WildChargePlayerRole[8];
    private int _count;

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
        for (var i = 0; i < _slotRoles.Length; i++)
            _slotRoles[i] = WildChargePlayerRole.Share;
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
    /// <summary>当前活跃冲锋数量。</summary>
    public int ActiveChargeCount => _count;

    /// <summary>设置指定小队槽位（0..7）在狂野冲锋中的角色。</summary>
    public void SetPlayerRole(int partySlot, WildChargePlayerRole role)
    {
        if ((uint)partySlot < (uint)_slotRoles.Length)
            _slotRoles[partySlot] = role;
    }

    /// <summary>查询指定小队槽位（0..7）在狂野冲锋中的角色。</summary>
    public WildChargePlayerRole GetPlayerRole(int partySlot) =>
        (uint)partySlot < (uint)_slotRoles.Length ? _slotRoles[partySlot] : WildChargePlayerRole.Ignore;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_charges, 0, _count);
        _count = 0;
        for (var i = 0; i < _slotRoles.Length; i++)
            _slotRoles[i] = WildChargePlayerRole.Share;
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
        var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
        var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec;
        UpsertCharge(caster.EntityId, targetId, nowSec, endSec);
    }

    /// <inheritdoc />
    public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
    {
        if (IconId == 0u || iconId != IconId || targetEntityId == 0UL)
            return;
        var isPartyLike = !actor.IsHostile
            && (actor.PartySlot >= 0
                || actor.IsPlayer
                || actor.IsNpcBuddy
                || actor.Category == CombatEntityCategory.PartyMember);
        var sourceId = actor.EntityId == targetEntityId || isPartyLike ? 0UL : actor.EntityId;
        UpsertCharge(sourceId, targetEntityId, nowSec, nowSec + DefaultDurationSec);
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_count == 0 || ActionId == 0u || cast.ActionId != ActionId)
            return;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_charges[i].SourceId == caster.EntityId || _charges[i].TargetId == cast.TargetEntityId || _count == 1)
            {
                RemoveAt(i);
                return;
            }
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _charges[i].EndSec + 0.25f)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var selfSlot = world.PlayerSlot;
        var selfRole = ResolveEffectiveSelfRole(in world, selfSlot);

        for (var i = 0; i < _count; i++)
        {
            ref readonly var ch = ref _charges[i];
            if (ch.TargetId == 0UL || !world.TryFindActor(ch.TargetId, out var target))
                continue;
            var srcPos = ch.SourceId != 0UL && ch.SourceId != ch.TargetId && world.TryFindActor(ch.SourceId, out var src)
                ? src.PosXZ
                : (world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : target.PosXZ);

            var dir = MechanicsMath.NormalizeOrDefault(target.PosXZ - srcPos, new Vector2(0f, 1f));
            var dist = Vector2.Distance(srcPos, target.PosXZ);
            var isTargetSelf = ch.TargetId == world.Player.EntityId;
            var effectiveRole = isTargetSelf && selfRole == WildChargePlayerRole.Share
                ? WildChargePlayerRole.Target
                : selfRole;

            if (effectiveRole == WildChargePlayerRole.Ignore)
                continue;

            if (effectiveRole == WildChargePlayerRole.Avoid)
            {
                var facing = MechanicsMath.FacingFromDirection(dir);
                var startSec = MathF.Max(world.NowSec, ch.EndSec - 0.35f);
                var hzId = (ActionId != 0u ? ActionId : IconId) ^ unchecked((uint)ch.TargetId) ^ (uint)(i * 131);
                sink.SubmitHazard(HazardSpec.Rect(
                    srcPos, facing, LengthYalms, HalfWidthYalms, startSec, ch.EndSec,
                    certainty: HazardCertainty.DeterministicStatic, ownerEntityId: ch.TargetId, id: hzId, dangerWeight: 4f, actionId: ActionId));
                continue;
            }

            Vector2 goalPos;
            if (effectiveRole is WildChargePlayerRole.TargetNotFirst or WildChargePlayerRole.ShareNotFirst)
            {
                goalPos = target.PosXZ + (dir * 2.5f);
            }
            else if (world.Player.Role == JobRole.Tank)
            {
                goalPos = Inverse ? target.PosXZ + (dir * 2.5f) : srcPos + (dir * MathF.Max(2f, dist * 0.4f));
            }
            else
            {
                goalPos = Inverse ? srcPos + (dir * MathF.Max(2f, dist * 0.6f)) : target.PosXZ + (dir * 2.5f);
            }

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = goalPos,
                RadiusYalms = MathF.Max(1f, HalfWidthYalms * 0.7f),
                Weight = 5f,
                StartSec = ch.StartSec,
                EndSec = ch.EndSec,
                DeadbandYalms = 1.0f,
                IsMandatory = true
            });
        }
    }

    private WildChargePlayerRole ResolveEffectiveSelfRole(in EncounterWorldView world, int selfSlot) =>
        (uint)selfSlot < (uint)_slotRoles.Length ? _slotRoles[selfSlot] : WildChargePlayerRole.Share;

    private void UpsertCharge(ulong sourceId, ulong targetId, float startSec, float endSec)
    {
        for (var i = 0; i < _count; i++)
        {
            if (_charges[i].SourceId == sourceId && _charges[i].TargetId == targetId)
            {
                _charges[i].StartSec = startSec;
                _charges[i].EndSec = endSec;
                return;
            }
        }
        if (_count >= MaxCharges)
            return;
        _charges[_count++] = new ChargeEntry
        {
            SourceId = sourceId,
            TargetId = targetId,
            StartSec = startSec,
            EndSec = endSec
        };
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_charges, index + 1, _charges, index, remaining);
        _charges[--_count] = default;
    }
}
