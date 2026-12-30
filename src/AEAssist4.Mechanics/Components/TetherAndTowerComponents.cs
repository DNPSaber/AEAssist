using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>单个踩塔圆盘规约。</summary>
public readonly struct TowerSpec
{
    /// <summary>来源施法者实体 ID（单塔读条结束时精准移除该塔）。</summary>
    public ulong SourceEntityId { get; init; }
    /// <summary>塔中心 XZ 坐标。</summary>
    public Vector2 PosXZ { get; init; }
    /// <summary>塔判定半径。</summary>
    public float RadiusYalms { get; init; }
    /// <summary>最小踩塔人数。</summary>
    public int MinSoakers { get; init; }
    /// <summary>最大踩塔人数。</summary>
    public int MaxSoakers { get; init; }
    /// <summary>禁止踩该塔的小队成员掩码。</summary>
    public PartyBitMask ForbiddenSoakers { get; init; }
    /// <summary>阶段波次索引。</summary>
    public byte StageIndex { get; init; }
    /// <summary>结算时刻（秒）。</summary>
    public float ResolveAtSec { get; init; }
    /// <summary>塔判定形状（默认 Circle，支持 Rect/Donut/Cone）。</summary>
    public HazardShape Shape { get; init; }
    /// <summary>次尺寸（月环内径/矩形半宽/扇形半角）。</summary>
    public float Param2 { get; init; }
    /// <summary>朝向弧度（矩形/扇形有效）。</summary>
    public float FacingRad { get; init; }
    /// <summary>当前已站在塔内的队友人数（用于 <c>prioritizeInsufficient</c> 排序）。</summary>
    public int CurrentSoakers { get; init; }
    /// <summary>允许踩该塔的职能位掩码（默认 None 继承组件设置或全体允许）。</summary>
    public PartyPositionMask AllowedPositions { get; init; }
}

/// <summary>
/// 踩塔（Towers）组件：
/// ① 单塔读条结束仅移除该塔（不再清空其余塔）；
/// ② 多塔时只提交 <see cref="SlotAssignmentSpec"/> 并按单塔记录 <see cref="SlotCandidateSpec.ForbiddenPartyMask"/>（绝不污染全局 AllowedPartyMask）；
/// ③ 使用显式 <see cref="ActorCastInfo.HasLocation"/> 以支持真实 (0, 0) 坐标。
/// </summary>
public sealed class Towers : EncounterComponent
{
    /// <summary>最大并发塔数。</summary>
    public const int MaxTowers = 16;

    private readonly TowerSpec[] _towers = new TowerSpec[MaxTowers];
    private int _count;

    /// <summary>构造踩塔机制组件。</summary>
    public Towers(
        EncounterModule module,
        uint actionId = 0u,
        float defaultRadiusYalms = 3f,
        int defaultMinSoakers = 1,
        int defaultMaxSoakers = 1,
        byte stageIndex = 0,
        HazardShape defaultShape = HazardShape.Circle,
        float defaultParam2 = 0f,
        bool prioritizeInsufficient = false,
        PartyPositionMask allowedPositions = PartyPositionMask.All,
        uint forbiddenStatusId = 0u)
        : base(module)
    {
        ActionId = actionId;
        DefaultRadiusYalms = MathF.Max(0.5f, defaultRadiusYalms);
        DefaultMinSoakers = Math.Max(1, defaultMinSoakers);
        DefaultMaxSoakers = Math.Max(DefaultMinSoakers, defaultMaxSoakers);
        StageIndex = stageIndex;
        DefaultShape = defaultShape;
        DefaultParam2 = MathF.Max(0f, defaultParam2);
        PrioritizeInsufficient = prioritizeInsufficient;
        AllowedPositions = allowedPositions == PartyPositionMask.None ? PartyPositionMask.All : allowedPositions;
        ForbiddenStatusId = forbiddenStatusId;
    }

    /// <summary>关联动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>默认塔半径或主尺寸。</summary>
    public float DefaultRadiusYalms { get; }
    /// <summary>默认塔形状。</summary>
    public HazardShape DefaultShape { get; }
    /// <summary>默认次尺寸（月环内径/矩形半宽/扇形半角）。</summary>
    public float DefaultParam2 { get; }
    /// <summary>是否优先引导至当前人数不足的塔。</summary>
    public bool PrioritizeInsufficient { get; }
    /// <summary>默认允许踩塔的职能位掩码。</summary>
    public PartyPositionMask AllowedPositions { get; }
    /// <summary>持有该状态时自动禁止踩塔（0 表示不启用）。</summary>
    public uint ForbiddenStatusId { get; }
    /// <summary>默认最小人数。</summary>
    public int DefaultMinSoakers { get; }
    /// <summary>默认最大人数。</summary>
    public int DefaultMaxSoakers { get; }
    /// <summary>阶段波次索引。</summary>
    public byte StageIndex { get; }
    /// <summary>当前活跃塔数。</summary>
    public int TowerCount => _count;

    /// <summary>添加一座塔。</summary>
    public bool AddTower(in TowerSpec tower)
    {
        if (_count >= MaxTowers) return false;
        _towers[_count++] = tower;
        return true;
    }

    /// <summary>仅移除匹配施法者或坐标的单个塔。</summary>
    public bool RemoveTower(ulong sourceEntityId, Vector2 posXZ)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            var matchByEntity = sourceEntityId != 0UL && _towers[i].SourceEntityId == sourceEntityId;
            var matchByPos = _towers[i].SourceEntityId == 0UL && Vector2.DistanceSquared(_towers[i].PosXZ, posXZ) <= 0.25f;
            if (!matchByEntity && !matchByPos) continue;
            RemoveAt(i);
            return true;
        }
        return false;
    }

    /// <summary>清空全部活跃塔。</summary>
    public void ClearTowers() { Array.Clear(_towers, 0, _count); _count = 0; }

    /// <inheritdoc />
    public override void Reset() => ClearTowers();

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId == 0u || cast.ActionId != ActionId) return;
        var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        var resolveAtSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
        var spec = new TowerSpec
        {
            SourceEntityId = caster.EntityId,
            PosXZ = pos,
            RadiusYalms = DefaultRadiusYalms,
            MinSoakers = DefaultMinSoakers,
            MaxSoakers = DefaultMaxSoakers,
            StageIndex = StageIndex,
            ResolveAtSec = resolveAtSec,
            Shape = DefaultShape,
            Param2 = DefaultParam2,
            FacingRad = cast.RotationRad,
            AllowedPositions = AllowedPositions
        };
        if (caster.EntityId != 0UL)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_towers[i].SourceEntityId == caster.EntityId
                    && Vector2.DistanceSquared(_towers[i].PosXZ, pos) <= 0.25f)
                {
                    _towers[i] = spec;
                    return;
                }
            }
        }
        AddTower(in spec);
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId == 0u || cast.ActionId != ActionId) return;
        var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        RemoveTower(caster.EntityId, pos);
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId == 0u || cast.ActionId != ActionId) return;
        var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        RemoveTower(caster.EntityId, pos);
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveBySourceEntity(actor.EntityId);

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveBySourceEntity(actor.EntityId);

    private void RemoveBySourceEntity(ulong sourceEntityId)
    {
        if (sourceEntityId == 0UL)
            return;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_towers[i].SourceEntityId == sourceEntityId)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _towers[i].ResolveAtSec + 0.15f)
                RemoveAt(i);
        }

        if (!PrioritizeInsufficient || _count == 0 || world.Party.Length == 0)
            return;

        var statusForbidden = ResolveStatusForbiddenMask(in world);
        for (var i = 0; i < _count; i++)
        {
            ref readonly var tower = ref _towers[i];
            var effectiveAllowedPos = tower.AllowedPositions != PartyPositionMask.None ? tower.AllowedPositions : AllowedPositions;
            var effectiveForbidden = tower.ForbiddenSoakers | statusForbidden;
            var liveSoakers = 0;
            for (var p = 0; p < world.Party.Length; p++)
            {
                ref readonly var member = ref world.Party[p];
                if (member.IsDead || member.EntityId == 0UL || member.EntityId == world.Player.EntityId)
                    continue;
                var slot = member.PartySlot >= 0 ? member.PartySlot : p;
                if ((uint)slot < 8u && effectiveForbidden.Has(slot))
                    continue;
                if (effectiveAllowedPos != PartyPositionMask.All
                    && member.PartyPosition != PartyPosition.None
                    && (effectiveAllowedPos & member.PartyPosition.ToMask()) == PartyPositionMask.None)
                {
                    continue;
                }
                if (IsPointInsideTower(in tower, member.PosXZ))
                    liveSoakers++;
            }
            _towers[i] = tower with { CurrentSoakers = liveSoakers };
        }
    }

    private PartyBitMask ResolveStatusForbiddenMask(in EncounterWorldView world)
    {
        var mask = PartyBitMask.Empty;
        if (ForbiddenStatusId == 0u)
            return mask;
        for (var i = 0; i < world.Party.Length; i++)
        {
            ref readonly var m = ref world.Party[i];
            var slot = m.PartySlot >= 0 ? m.PartySlot : i;
            if ((uint)slot < 8u && m.EntityId != 0UL && world.HasStatus(m.EntityId, ForbiddenStatusId))
                mask |= PartyBitMask.FromSlot(slot);
        }
        if (world.PlayerSlot >= 0 && world.Player.EntityId != 0UL && world.HasStatus(world.Player.EntityId, ForbiddenStatusId))
            mask |= PartyBitMask.FromSlot(world.PlayerSlot);
        return mask;
    }

    private static bool IsPointInsideTower(in TowerSpec tower, Vector2 posXZ)
    {
        var delta = posXZ - tower.PosXZ;
        var distSq = delta.LengthSquared();
        var r = MathF.Max(0.5f, tower.RadiusYalms);
        switch (tower.Shape)
        {
            case HazardShape.Donut:
            {
                var inner = MathF.Max(0f, tower.Param2);
                return distSq <= r * r && distSq >= inner * inner;
            }
            case HazardShape.Rect:
            {
                var fwd = MechanicsMath.DirectionFromFacing(tower.FacingRad);
                var right = new Vector2(-fwd.Y, fwd.X);
                var along = Vector2.Dot(delta, fwd);
                var lateral = MathF.Abs(Vector2.Dot(delta, right));
                var halfW = tower.Param2 > 0.1f ? tower.Param2 : r;
                return along >= -0.25f && along <= r && lateral <= halfW;
            }
            case HazardShape.Cone:
            {
                if (distSq > r * r) return false;
                if (distSq <= 1e-6f) return true;
                var ang = MechanicsMath.FacingFromDirection(delta);
                var halfAngle = tower.Param2 > 0.01f ? tower.Param2 : MathF.PI * 0.25f;
                return MathF.Abs(MechanicsMath.AngleDelta(tower.FacingRad, ang)) <= halfAngle;
            }
            default:
                return distSq <= r * r;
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
        if (_count == 0) return;

        var selfSlot = world.PlayerSlot;
        var selfPosBit = world.Player.PartyPosition != PartyPosition.None
            ? world.Player.PartyPosition.ToMask()
            : PartyPositionMask.None;
        var statusForbidden = ResolveStatusForbiddenMask(in world);
        var slots = default(SlotCandidateBuffer16);
        byte slotCount = 0;
        var earliestSec = float.MaxValue;
        var singleEligibleIdx = -1;
        var selfEligibleCount = 0;
        var singleSoakers = !PrioritizeInsufficient && _count <= MaxTowers;

        for (var i = 0; i < _count; i++)
        {
            ref readonly var tower = ref _towers[i];
            var effectiveAllowedPos = tower.AllowedPositions != PartyPositionMask.None ? tower.AllowedPositions : AllowedPositions;
            var effectiveForbidden = tower.ForbiddenSoakers | statusForbidden;
            singleSoakers &= tower is { Shape: HazardShape.Circle, MinSoakers: 1, MaxSoakers: 1, CurrentSoakers: 0 }
                && effectiveAllowedPos != PartyPositionMask.None
                && tower.RadiusYalms > 0f && float.IsFinite(tower.RadiusYalms)
                && tower.ResolveAtSec > 0f && MathF.Abs(tower.ResolveAtSec - _towers[0].ResolveAtSec) <= 0.15f;
            var selfPosDisallowed = effectiveAllowedPos != PartyPositionMask.All
                && selfPosBit != PartyPositionMask.None
                && (effectiveAllowedPos & selfPosBit) == PartyPositionMask.None;
            var selfForbidden = (selfSlot >= 0 && effectiveForbidden.Has(selfSlot)) || selfPosDisallowed;
            if (selfForbidden)
            {
                var hazardId = tower.SourceEntityId != 0UL
                    ? 7000u ^ unchecked((uint)tower.SourceEntityId)
                    : (uint)(7000 + i);
                var startSec = MathF.Max(world.NowSec, tower.ResolveAtSec - 0.35f);
                var towerSpec = tower.Shape switch
                {
                    HazardShape.Rect => HazardSpec.Rect(tower.PosXZ, tower.FacingRad, tower.RadiusYalms, tower.Param2, startSec, tower.ResolveAtSec, id: hazardId, dangerWeight: 5f, actionId: ActionId),
                    HazardShape.Donut => HazardSpec.Donut(tower.PosXZ, tower.Param2, tower.RadiusYalms, startSec, tower.ResolveAtSec, id: hazardId, dangerWeight: 5f, actionId: ActionId),
                    HazardShape.Cone => HazardSpec.Cone(tower.PosXZ, tower.FacingRad, tower.RadiusYalms, tower.Param2, startSec, tower.ResolveAtSec, id: hazardId, dangerWeight: 5f, actionId: ActionId),
                    _ => HazardSpec.Circle(tower.PosXZ, tower.RadiusYalms, startSec, tower.ResolveAtSec, id: hazardId, dangerWeight: 5f, actionId: ActionId)
                };
                sink.SubmitHazard(in towerSpec);
            }
            else
            {
                if (singleEligibleIdx < 0)
                    singleEligibleIdx = i;
                else if (PrioritizeInsufficient)
                {
                    var curShort = Math.Max(0, _towers[singleEligibleIdx].MinSoakers - _towers[singleEligibleIdx].CurrentSoakers);
                    var candShort = Math.Max(0, tower.MinSoakers - tower.CurrentSoakers);
                    if (candShort > curShort)
                        singleEligibleIdx = i;
                }
                selfEligibleCount++;
            }

            if (tower.ResolveAtSec < earliestSec) earliestSec = tower.ResolveAtSec;

            // MECH-011：每个塔独立携带 ForbiddenPartyMask 与 AllowedPositions，支持最多 16 槽。
            if (slotCount < MaxTowers)
            {
                var coreR = tower.Shape == HazardShape.Rect && tower.Param2 > 0.5f
                    ? MathF.Min(tower.RadiusYalms, tower.Param2)
                    : tower.RadiusYalms;
                var shortfall = Math.Max(0, tower.MinSoakers - tower.CurrentSoakers);
                slots[slotCount] = new SlotCandidateSpec
                {
                    SlotIndex = slotCount,
                    AnchorXZ = tower.PosXZ,
                    CoreRadiusYalms = coreR,
                    AllowedPositions = effectiveAllowedPos,
                    ForbiddenPartyMask = effectiveForbidden,
                    IsVitalSlot = !PrioritizeInsufficient || shortfall > 0,
                    MinSoakers = (byte)Math.Clamp(tower.MinSoakers, 1, 8),
                    MaxSoakers = (byte)Math.Clamp(Math.Max(tower.MinSoakers, tower.MaxSoakers), 1, 8)
                };
                slotCount++;
            }
        }

        if (slotCount == 0) return;

        if (slotCount == 1 && selfEligibleCount == 1 && singleEligibleIdx >= 0)
        {
            ref readonly var chosen = ref _towers[singleEligibleIdx];
            var soakRadius = chosen.Shape == HazardShape.Rect && chosen.Param2 > 0.5f
                ? MathF.Min(chosen.RadiusYalms, chosen.Param2)
                : chosen.RadiusYalms;
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = chosen.PosXZ,
                RadiusYalms = soakRadius,
                TargetPartyMask = PartyBitMask.All8 & ~(chosen.ForbiddenSoakers | statusForbidden),
                Weight = 7f,
                StartSec = world.NowSec,
                EndSec = chosen.ResolveAtSec,
                IsMandatory = true
            });
            return;
        }

        if (PrioritizeInsufficient && selfEligibleCount > 0 && singleEligibleIdx >= 0)
        {
            var curShort = Math.Max(0, _towers[singleEligibleIdx].MinSoakers - _towers[singleEligibleIdx].CurrentSoakers);
            if (curShort > 0)
            {
                // 若存在明确人数不足塔，将其移至槽位 0 以确保优先级队列首选。
                for (var s = 1; s < slotCount; s++)
                {
                    if (Vector2.DistanceSquared(slots[s].AnchorXZ, _towers[singleEligibleIdx].PosXZ) < 0.01f)
                    {
                        (slots[0], slots[s]) = (slots[s], slots[0]);
                        slots[0] = slots[0] with { SlotIndex = 0 };
                        slots[s] = slots[s] with { SlotIndex = (byte)s };
                        break;
                    }
                }
            }
        }

        // 仅当本机被所有活跃塔禁止时，才从全局 AllowedPartyMask 剔除本机。
        var globalAllowed = PartyBitMask.All8;
        if (selfSlot >= 0 && selfEligibleCount == 0)
            globalAllowed = globalAllowed.Without(selfSlot);

        sink.SubmitSlotAssignment(new SlotAssignmentSpec
        {
            RuleId = ActionId != 0u ? ActionId : 7000u,
            StageIndex = StageIndex,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = slotCount,
            Slots = slots,
            ResolveAtSec = earliestSec,
            AllowedPartyMask = globalAllowed,
            IsSingleSoakerTowerSet = singleSoakers
        });
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_towers, index + 1, _towers, index, remaining);
        _towers[--_count] = default;
    }
}

/// <summary>玩家锁链拉断（Chains）组件（支持去重与超时清理）。</summary>
public sealed class Chains : EncounterComponent
{
    /// <summary>最大锁链数。</summary>
    public const int MaxChains = 8;

    private struct ChainEntry
    {
        public ulong SourceEntityId;
        public ulong TargetEntityId;
        public float CreatedAtSec;
        public float EndSec;
        public float InitialDistanceYalms;
        public bool HasInitialDistance;
        public bool IsUntethered;
    }

    private readonly ChainEntry[] _chains = new ChainEntry[MaxChains];
    private int _count;

    /// <summary>构造锁链拉断组件。</summary>
    public Chains(
        EncounterModule module,
        uint tetherId,
        float breakDistanceYalms = 20f,
        float durationSec = 15f,
        uint actionId = 0u,
        float relativeBreakDeltaYalms = 0f,
        bool useRelativeBreakDistance = false,
        float untetherGraceSec = 0f) : base(module)
    {
        TetherId = tetherId;
        BreakDistanceYalms = MathF.Max(2f, breakDistanceYalms);
        DurationSec = MathF.Max(1f, durationSec);
        ActionId = actionId;
        RelativeBreakDeltaYalms = MathF.Max(0f, relativeBreakDeltaYalms);
        UseRelativeBreakDistance = useRelativeBreakDistance;
        UntetherGraceSec = MathF.Max(0f, untetherGraceSec);
    }

    /// <summary>锁链连线 ID。</summary>
    public uint TetherId { get; }
    /// <summary>拉断距离。</summary>
    public float BreakDistanceYalms { get; }
    /// <summary>持续秒数。</summary>
    public float DurationSec { get; }
    /// <summary>关联伤害技能 ActionId（可选，用于归属注册）。</summary>
    public uint ActionId { get; }
    /// <summary>相对初始连线间距的最小拉断增量（yalms）。</summary>
    public float RelativeBreakDeltaYalms { get; }
    /// <summary>是否始终按初始间距 + <see cref="RelativeBreakDeltaYalms"/> 计算拉断距离。</summary>
    public bool UseRelativeBreakDistance { get; }
    /// <summary>断线后保留活跃锁链提示的可选宽限窗秒数（0 表示断线立即清除）。</summary>
    public float UntetherGraceSec { get; }

    /// <inheritdoc />
    public override void Reset() { Array.Clear(_chains, 0, _count); _count = 0; }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (TetherId != 0u)
            sink.RegisterOwnedTetherId(TetherId);
        if (ActionId != 0u)
            sink.RegisterOwnedActionId(ActionId);
    }

    /// <inheritdoc />
    public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (tether.TetherId != TetherId) return;
        for (var i = 0; i < _count; i++)
        {
            if (_chains[i].SourceEntityId == source.EntityId && _chains[i].TargetEntityId == tether.TargetEntityId)
            {
                _chains[i].CreatedAtSec = nowSec;
                _chains[i].EndSec = nowSec + DurationSec;
                _chains[i].InitialDistanceYalms = 0f;
                _chains[i].HasInitialDistance = false;
                _chains[i].IsUntethered = false;
                return;
            }
        }
        if (_count < MaxChains)
            _chains[_count++] = new ChainEntry { SourceEntityId = source.EntityId, TargetEntityId = tether.TargetEntityId, CreatedAtSec = nowSec, EndSec = nowSec + DurationSec };
    }

    /// <inheritdoc />
    public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (tether.TetherId != 0u && tether.TetherId != TetherId) return;
        for (var i = _count - 1; i >= 0; i--)
        {
            var directMatch = _chains[i].SourceEntityId == source.EntityId
                && (tether.TargetEntityId == 0UL || _chains[i].TargetEntityId == tether.TargetEntityId);
            var reverseMatch = _chains[i].TargetEntityId == source.EntityId
                && (tether.TargetEntityId == 0UL || _chains[i].SourceEntityId == tether.TargetEntityId);
            if (!directMatch && !reverseMatch) continue;
            if (UntetherGraceSec > 0f)
            {
                var lingerEnd = nowSec + UntetherGraceSec;
                if (!_chains[i].IsUntethered || lingerEnd < _chains[i].EndSec)
                    _chains[i].EndSec = MathF.Min(_chains[i].CreatedAtSec + DurationSec, lingerEnd);
                _chains[i].IsUntethered = true;
                continue;
            }
            RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _chains[i].EndSec)
            {
                RemoveAt(i);
                continue;
            }

            CaptureInitialDistance(ref _chains[i], in world);
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var selfId = world.Player.EntityId;
        for (var i = 0; i < _count; i++)
        {
            ref var c = ref _chains[i];
            if (!world.TryFindActor(c.SourceEntityId, out var src) || src.IsDead
                || !world.TryFindActor(c.TargetEntityId, out var dst) || dst.IsDead)
                continue;
            if (!c.HasInitialDistance)
            {
                c.InitialDistanceYalms = Vector2.Distance(src.PosXZ, dst.PosXZ);
                c.HasInitialDistance = true;
            }

            sink.SubmitRadarMarker(new RadarMarkerSpec { Id = (uint)(7200 + i), Kind = RadarMarkerKind.LineLink, PosXZ = src.PosXZ, SecondaryXZ = dst.PosXZ, Label = "CHAIN" });
            if (selfId != c.SourceEntityId && selfId != c.TargetEntityId) continue;
            var partner = selfId == c.SourceEntityId ? dst : src;
            var arenaSpec = world.Arena;
            var breakDistance = TetherComponent.ClampDistanceToArenaExtent(ResolveBreakDistance(in c), partner.PosXZ, in arenaSpec);
            sink.SubmitCoupledBand(new CoupledBandSpec
            {
                RuleId = 7200u ^ TetherId, Kind = CoupledBandKind.PairDistanceBand,
                PartnerEntityId = partner.EntityId, AnchorXZ = partner.PosXZ,
                MinDistanceYalms = breakDistance, StartSec = c.CreatedAtSec,
                EndSec = c.EndSec, Weight = 8f
            });
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StayOutside, TargetXZ = partner.PosXZ, RadiusYalms = breakDistance,
                TargetEntityId = partner.EntityId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 8f, StartSec = c.CreatedAtSec, EndSec = c.EndSec, IsMandatory = true
            });
        }
    }

    private static void CaptureInitialDistance(ref ChainEntry entry, in EncounterWorldView world)
    {
        if (entry.HasInitialDistance)
            return;
        if (world.TryFindActor(entry.SourceEntityId, out var src) && world.TryFindActor(entry.TargetEntityId, out var dst))
        {
            entry.InitialDistanceYalms = Vector2.Distance(src.PosXZ, dst.PosXZ);
            entry.HasInitialDistance = true;
        }
    }

    private float ResolveBreakDistance(in ChainEntry entry)
    {
        if (!entry.HasInitialDistance)
            return BreakDistanceYalms;
        if (UseRelativeBreakDistance)
            return MathF.Max(2f, entry.InitialDistanceYalms + RelativeBreakDeltaYalms);
        // 默认关闭相对增量；显式启用时取连续最大值，消除在 Initial == BreakDistanceYalms 处的阶跃跳变。
        if (RelativeBreakDeltaYalms > 0f)
            return MathF.Max(BreakDistanceYalms, entry.InitialDistanceYalms + RelativeBreakDeltaYalms);
        return BreakDistanceYalms;
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_chains, index + 1, _chains, index, remaining);
        _chains[--_count] = default;
    }
}

/// <summary>坦克换仇（TankSwap）组件。</summary>
public sealed class TankSwap : EncounterComponent
{
    private bool _swapRequired;
    private ulong _sourceEntityId;
    private ulong _currentTankEntityId;
    private float _triggerAtSec;

    /// <summary>构造坦克换仇组件。</summary>
    public TankSwap(EncounterModule module, uint tankbusterActionId = 0u, uint vulnStatusId = 0u, byte minVulnStacks = 1) : base(module)
    {
        TankbusterActionId = tankbusterActionId;
        VulnStatusId = vulnStatusId;
        MinVulnStacks = Math.Max((byte)1, minVulnStacks);
    }

    /// <summary>死刑动作 ID。</summary>
    public uint TankbusterActionId { get; }
    /// <summary>易伤状态 ID。</summary>
    public uint VulnStatusId { get; }
    /// <summary>触发换仇最小易伤层数。</summary>
    public byte MinVulnStacks { get; }

    /// <inheritdoc />
    public override void Reset() { _swapRequired = false; _sourceEntityId = 0UL; _currentTankEntityId = 0UL; }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (TankbusterActionId == 0u || cast.ActionId != TankbusterActionId) return;
        _swapRequired = true;
        _sourceEntityId = caster.EntityId;
        _currentTankEntityId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.TargetId;
        _triggerAtSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
    }

    /// <inheritdoc />
    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (VulnStatusId != 0u && status.StatusId == VulnStatusId && status.Stacks >= MinVulnStacks && actor.Role == JobRole.Tank)
        {
            _swapRequired = true;
            _currentTankEntityId = actor.EntityId;
            _triggerAtSec = nowSec;
        }
    }

    /// <inheritdoc />
    public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        if (VulnStatusId != 0u && status.StatusId == VulnStatusId && actor.EntityId == _currentTankEntityId)
            _swapRequired = false;
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (_swapRequired && world.HasPrimaryBoss && _currentTankEntityId != 0UL &&
            world.PrimaryBoss.TargetId != 0UL && world.PrimaryBoss.TargetId != _currentTankEntityId)
            _swapRequired = false;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (TankbusterActionId != 0u)
            sink.RegisterOwnedActionId(TankbusterActionId);
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_swapRequired || world.Player.Role != JobRole.Tank) return;
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.TankSwap, SourceEntityId = _sourceEntityId, TargetEntityId = _currentTankEntityId,
            ActionOrStatusId = TankbusterActionId != 0u ? TankbusterActionId : VulnStatusId,
            TriggerAtSec = _triggerAtSec, Severity = 5, HintCode = "tank_swap"
        });
    }
}
