using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>Boss 顺劈（Cleave）组件（支持最多 4 施法者、多 OID 过滤、目标原点及自动攻击常驻顺劈）。</summary>
public sealed class Cleave : EncounterComponent
{
    /// <summary>最大并发追踪施法者数量。</summary>
    public const int MaxCasters = 4;

    /// <summary>自动攻击常驻顺劈的虚拟持续视界（秒）；与 Voidzone 对齐，防止 SIPP/Aftermath 误判顺劈将在短时内消失而原地等待。</summary>
    internal const float PersistentCleaveDurationSec = 3600f;

    private struct CasterEntry
    {
        public ulong CasterId;
        public float CastEndSec;
    }

    private readonly CasterEntry[] _casters = new CasterEntry[MaxCasters];
    private int _casterCount;
    private readonly uint[] _enemyOids;

    /// <summary>构造顺劈组件。</summary>
    public Cleave(
        EncounterModule module,
        uint actionId,
        HazardShape shape,
        float param1,
        float param2,
        bool activeOnlyDuringCast = true,
        uint[]? enemyOids = null,
        bool originAtTarget = false,
        bool activeWhileCasting = true)
        : base(module)
    {
        ActionId = actionId;
        Shape = shape;
        Param1 = MathF.Max(1f, param1);
        Param2 = MathF.Max(0.1f, param2);
        ActiveOnlyDuringCast = activeOnlyDuringCast;
        _enemyOids = enemyOids ?? [];
        OriginAtTarget = originAtTarget;
        ActiveWhileCasting = activeWhileCasting;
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
    /// <summary>原点是否位于目标脚下。</summary>
    public bool OriginAtTarget { get; }
    /// <summary>非咏唱常驻模式下，敌人咏唱时是否仍保持顺劈激活。</summary>
    public bool ActiveWhileCasting { get; }
    /// <summary>当前活跃施法者数量。</summary>
    public int ActiveCasterCount => _casterCount;

    /// <summary>是否启用顺劈发射；默认 true，副本脚本可在已知无顺劈的机制窗口临时关闭（Reset 时恢复为 true）。</summary>
    public bool Enabled { get; set; } = true;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_casters, 0, _casterCount);
        _casterCount = 0;
        Enabled = true;
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId == 0u || cast.ActionId != ActionId || !MatchesEnemyOid(caster.DataId))
            return;
        var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
        for (var i = 0; i < _casterCount; i++)
        {
            if (_casters[i].CasterId == caster.EntityId)
            {
                _casters[i].CastEndSec = endSec;
                return;
            }
        }
        if (_casterCount < MaxCasters)
            _casters[_casterCount++] = new CasterEntry { CasterId = caster.EntityId, CastEndSec = endSec };
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId != 0u && cast.ActionId == ActionId)
            RemoveCaster(caster.EntityId);
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId != 0u && cast.ActionId == ActionId)
            RemoveCaster(caster.EntityId);
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveCaster(actor.EntityId);

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveCaster(actor.EntityId);

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _casterCount - 1; i >= 0; i--)
        {
            if (world.NowSec > _casters[i].CastEndSec + 0.15f)
                RemoveAt(i);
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
        if (!Enabled)
            return;

        if (ActiveOnlyDuringCast)
        {
            for (var i = 0; i < _casterCount; i++)
            {
                ref readonly var entry = ref _casters[i];
                if (!world.TryFindActor(entry.CasterId, out var caster) || caster.IsDead)
                    continue;
                EmitForBoss(in world, sink, in caster, MathF.Max(world.NowSec, entry.CastEndSec - 0.35f), entry.CastEndSec, fromActiveCast: true);
            }
            return;
        }

        // 自动攻击顺劈模式：遍历匹配 OID（或主 Boss）且有仇恨目标、满足咏唱门控的存活敌对单位。
        // StartSec 遵循持续障碍约定取 nowSec（SIPP/路径段/实时护栏/Wave 0 全程按实时顺劈避障，绝不横穿）；
        // IsContinuousAvoidance 标记仅向求解器说明其无单次离散快照死线，避免 alreadyMissedSnapshot 误判与炮台站桩。
        var persistentStartSec = world.NowSec;
        var persistentEndSec = persistentStartSec + PersistentCleaveDurationSec;
        var emittedAny = false;
        if (_enemyOids.Length > 0)
        {
            var matched = 0;
            for (var i = 0; i < world.Actors.Length && matched < MaxCasters; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.IsDead || !actor.IsHostile || actor.TargetId == 0UL || !MatchesEnemyOid(actor.DataId))
                    continue;
                if (!ActiveWhileCasting && actor.IsCasting)
                    continue;
                EmitForBoss(in world, sink, in actor, persistentStartSec, persistentEndSec, fromActiveCast: false);
                matched++;
                emittedAny = true;
            }
        }
        else if (world.HasPrimaryBoss
            && !world.PrimaryBoss.IsDead
            && world.PrimaryBoss.TargetId != 0UL
            && (ActiveWhileCasting || !world.PrimaryBoss.IsCasting))
        {
            var primary = world.PrimaryBoss;
            EmitForBoss(in world, sink, in primary, persistentStartSec, persistentEndSec, fromActiveCast: false);
            emittedAny = true;
        }

        if (!emittedAny && _casterCount > 0 && world.TryFindActor(_casters[0].CasterId, out var fallback) && !fallback.IsDead)
            EmitForBoss(in world, sink, in fallback, MathF.Max(world.NowSec, _casters[0].CastEndSec - 0.35f), _casters[0].CastEndSec, fromActiveCast: true);
    }

    private void EmitForBoss(in EncounterWorldView world, IMechanicSink sink, in EncounterActor boss, float startSec, float endSec, bool fromActiveCast)
    {
        var targetId = boss.TargetId;
        if (!fromActiveCast && targetId == 0UL)
            return;

        EncounterActor resolvedTarget = default;
        var hasTarget = targetId != 0UL && world.TryFindActor(targetId, out resolvedTarget);
        var origin = OriginAtTarget && hasTarget ? resolvedTarget.PosXZ : boss.PosXZ;
        var facing = hasTarget ? MechanicsMath.FacingBetween(boss.PosXZ, resolvedTarget.PosXZ) : boss.FacingRad;

        if (targetId != world.Player.EntityId)
        {
            var id = (ActionId != 0u ? ActionId : 6100u) ^ unchecked((uint)boss.EntityId);
            var spec = Shape switch
            {
                HazardShape.Rect => HazardSpec.Rect(origin, facing, Param1, Param2, startSec, endSec, ownerEntityId: boss.EntityId, id: id, actionId: ActionId),
                HazardShape.Circle => HazardSpec.Circle(origin, Param1, startSec, endSec, ownerEntityId: boss.EntityId, id: id, actionId: ActionId),
                _ => HazardSpec.Cone(origin, facing, Param1, Param2, startSec, endSec, ownerEntityId: boss.EntityId, id: id, actionId: ActionId)
            };
            if (!fromActiveCast)
                spec = spec with { IsContinuousAvoidance = true };
            sink.SubmitHazard(spec);
        }
        else if (fromActiveCast)
        {
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.TankBuster,
                SourceEntityId = boss.EntityId,
                TargetEntityId = targetId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty,
                ActionOrStatusId = ActionId,
                TriggerAtSec = endSec,
                Severity = 4,
                HintCode = "cleave_tankbuster"
            });
        }
    }

    private bool MatchesEnemyOid(uint dataId)
    {
        if (_enemyOids.Length == 0)
            return true;
        for (var i = 0; i < _enemyOids.Length; i++)
        {
            if (_enemyOids[i] == dataId)
                return true;
        }
        return false;
    }

    private void RemoveCaster(ulong casterId)
    {
        for (var i = _casterCount - 1; i >= 0; i--)
        {
            if (_casters[i].CasterId == casterId || casterId == 0UL)
                RemoveAt(i);
        }
    }

    private void RemoveAt(int index)
    {
        var remaining = _casterCount - index - 1;
        if (remaining > 0) Array.Copy(_casters, index + 1, _casters, index, remaining);
        _casters[--_casterCount] = default;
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
            var pos = (PartyPosition)(i + 1);
            var dir = PartyGroupHelper.GetStandardClockDirectionXZ(pos);
            slots[i] = new SlotCandidateSpec
            {
                SlotIndex = (byte)i,
                AnchorXZ = _originXZ + (dir * ClockSpotRadiusYalms),
                CoreRadiusYalms = 1.5f, PreferredPosition = pos, AllowedPositions = PartyPositionMask.All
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
