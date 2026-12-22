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
}

/// <summary>
/// 踩塔（Towers）组件：
/// 修复 P0/P1：① 单塔读条结束仅移除该塔（不再调用 <see cref="ClearTowers"/> 误清其余塔）；
/// ② 多塔时只提交 <see cref="SlotAssignmentSpec"/>（绝不同时下发“最近塔全队挤塔”目标）。
/// </summary>
public sealed class Towers : EncounterComponent
{
    /// <summary>最大并发塔数。</summary>
    public const int MaxTowers = 16;

    private readonly TowerSpec[] _towers = new TowerSpec[MaxTowers];
    private int _count;

    /// <summary>构造踩塔机制组件。</summary>
    public Towers(EncounterModule module, uint actionId = 0u, float defaultRadiusYalms = 3f,
        int defaultMinSoakers = 1, int defaultMaxSoakers = 1, byte stageIndex = 0) : base(module)
    {
        ActionId = actionId;
        DefaultRadiusYalms = MathF.Max(0.5f, defaultRadiusYalms);
        DefaultMinSoakers = Math.Max(1, defaultMinSoakers);
        DefaultMaxSoakers = Math.Max(DefaultMinSoakers, defaultMaxSoakers);
        StageIndex = stageIndex;
    }

    /// <summary>关联动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>默认塔半径。</summary>
    public float DefaultRadiusYalms { get; }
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
        var pos = cast.LocationXZ.LengthSquared() > 1e-4f ? cast.LocationXZ : caster.PosXZ;
        AddTower(new TowerSpec
        {
            SourceEntityId = caster.EntityId,
            PosXZ = pos,
            RadiusYalms = DefaultRadiusYalms,
            MinSoakers = DefaultMinSoakers,
            MaxSoakers = DefaultMaxSoakers,
            StageIndex = StageIndex,
            ResolveAtSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f
        });
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (ActionId == 0u || cast.ActionId != ActionId) return;
        // 修复：单塔读条结束只移除该塔，绝不清空其他仍在读条的塔！
        var pos = cast.LocationXZ.LengthSquared() > 1e-4f ? cast.LocationXZ : caster.PosXZ;
        RemoveTower(caster.EntityId, pos);
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec > _towers[i].ResolveAtSec + 0.15f)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_count == 0) return;

        var selfSlot = world.PlayerSlot;
        var slots = default(SlotCandidateBuffer8);
        byte slotCount = 0;
        var allowedMask = PartyBitMask.All8;
        var earliestSec = float.MaxValue;
        var singleEligibleIdx = -1;

        for (var i = 0; i < _count; i++)
        {
            ref readonly var tower = ref _towers[i];
            if (selfSlot >= 0 && tower.ForbiddenSoakers.Has(selfSlot))
            {
                sink.SubmitHazard(HazardSpec.Circle(tower.PosXZ, tower.RadiusYalms, world.NowSec, tower.ResolveAtSec,
                    id: (uint)(7000 + i), dangerWeight: 5f));
                allowedMask = allowedMask.Without(selfSlot);
                continue;
            }

            if (slotCount == 0) singleEligibleIdx = i;
            if (tower.ResolveAtSec < earliestSec) earliestSec = tower.ResolveAtSec;

            if (slotCount < 8)
            {
                slots[slotCount] = new SlotCandidateSpec
                {
                    SlotIndex = slotCount,
                    AnchorXZ = tower.PosXZ,
                    CoreRadiusYalms = tower.RadiusYalms,
                    AllowedPositions = PartyPositionMask.All,
                    IsVitalSlot = true
                };
                slotCount++;
            }
        }

        if (slotCount == 0) return;

        // 修复：多塔仅提交槽位分配规约交由 CSP 求解；单塔才直接提交踩塔目标，绝不同时挤最近塔。
        if (slotCount == 1 && singleEligibleIdx >= 0)
        {
            ref readonly var chosen = ref _towers[singleEligibleIdx];
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = chosen.PosXZ,
                RadiusYalms = chosen.RadiusYalms,
                TargetPartyMask = allowedMask & ~chosen.ForbiddenSoakers,
                Weight = 7f,
                StartSec = world.NowSec,
                EndSec = chosen.ResolveAtSec,
                IsMandatory = true
            });
            return;
        }

        sink.SubmitSlotAssignment(new SlotAssignmentSpec
        {
            RuleId = ActionId != 0u ? ActionId : 7000u,
            StageIndex = StageIndex,
            Mode = SlotAssignmentMode.PriorityQueue,
            SlotCount = slotCount,
            Slots = slots,
            ResolveAtSec = earliestSec,
            AllowedPartyMask = allowedMask
        });
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_towers, index + 1, _towers, index, remaining);
        _towers[--_count] = default;
    }
}

/// <summary>通用连线（Tethers）组件。</summary>
public sealed class Tethers : EncounterComponent
{
    /// <summary>最大并发连线槽位数。</summary>
    public const int MaxTethers = 16;

    private struct TetherEntry
    {
        public ulong SourceEntityId;
        public ulong TargetEntityId;
        public float CreatedAtSec;
    }

    private readonly TetherEntry[] _entries = new TetherEntry[MaxTethers];
    private int _count;

    /// <summary>构造连线机制组件。</summary>
    public Tethers(EncounterModule module, uint tetherId, float minStretchDistanceYalms = 0f,
        float maxDistanceYalms = 0f, float durationSec = 10f) : base(module)
    {
        TetherId = tetherId;
        MinStretchDistanceYalms = MathF.Max(0f, minStretchDistanceYalms);
        MaxDistanceYalms = MathF.Max(0f, maxDistanceYalms);
        DurationSec = MathF.Max(1f, durationSec);
    }

    /// <summary>连线 ID。</summary>
    public uint TetherId { get; }
    /// <summary>最小安全距离。</summary>
    public float MinStretchDistanceYalms { get; }
    /// <summary>最大允许距离。</summary>
    public float MaxDistanceYalms { get; }
    /// <summary>超时秒数。</summary>
    public float DurationSec { get; }
    /// <summary>当前活跃连线数。</summary>
    public int ActiveTetherCount => _count;

    /// <inheritdoc />
    public override void Reset() { Array.Clear(_entries, 0, _count); _count = 0; }

    /// <inheritdoc />
    public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (tether.TetherId != TetherId || _count >= MaxTethers) return;
        for (var i = 0; i < _count; i++)
        {
            if (_entries[i].SourceEntityId == source.EntityId)
            {
                _entries[i].TargetEntityId = tether.TargetEntityId;
                _entries[i].CreatedAtSec = nowSec;
                return;
            }
        }
        _entries[_count++] = new TetherEntry { SourceEntityId = source.EntityId, TargetEntityId = tether.TargetEntityId, CreatedAtSec = nowSec };
    }

    /// <inheritdoc />
    public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (tether.TetherId != 0u && tether.TetherId != TetherId) return;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_entries[i].SourceEntityId != source.EntityId) continue;
            var remaining = _count - i - 1;
            if (remaining > 0) Array.Copy(_entries, i + 1, _entries, i, remaining);
            _entries[--_count] = default;
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var e = ref _entries[i];
            if (!world.TryFindActor(e.SourceEntityId, out var src) || !world.TryFindActor(e.TargetEntityId, out var dst))
                continue;
            sink.SubmitRadarMarker(new RadarMarkerSpec { Id = (uint)(7100 + i), Kind = RadarMarkerKind.LineLink, PosXZ = src.PosXZ, SecondaryXZ = dst.PosXZ, Label = "TETHER" });
            var selfId = world.Player.EntityId;
            if (selfId != e.SourceEntityId && selfId != e.TargetEntityId) continue;
            var partner = selfId == e.SourceEntityId ? dst : src;
            if (MinStretchDistanceYalms > 0f || MaxDistanceYalms > 0f)
            {
                sink.SubmitCoupledBand(new CoupledBandSpec
                {
                    RuleId = 7100u ^ TetherId, Kind = CoupledBandKind.PairDistanceBand,
                    PartnerEntityId = partner.EntityId, AnchorXZ = partner.PosXZ,
                    MinDistanceYalms = MinStretchDistanceYalms, MaxDistanceYalms = MaxDistanceYalms,
                    StartSec = e.CreatedAtSec, EndSec = e.CreatedAtSec + DurationSec, Weight = 6f
                });
            }
        }
    }
}

/// <summary>玩家锁链拉断（Chains）组件。</summary>
public sealed class Chains : EncounterComponent
{
    /// <summary>最大锁链数。</summary>
    public const int MaxChains = 8;

    private struct ChainEntry
    {
        public ulong SourceEntityId;
        public ulong TargetEntityId;
        public float CreatedAtSec;
    }

    private readonly ChainEntry[] _chains = new ChainEntry[MaxChains];
    private int _count;

    /// <summary>构造锁链拉断组件。</summary>
    public Chains(EncounterModule module, uint tetherId, float breakDistanceYalms = 20f, float durationSec = 8f) : base(module)
    {
        TetherId = tetherId;
        BreakDistanceYalms = MathF.Max(2f, breakDistanceYalms);
        DurationSec = MathF.Max(1f, durationSec);
    }

    /// <summary>锁链连线 ID。</summary>
    public uint TetherId { get; }
    /// <summary>拉断距离。</summary>
    public float BreakDistanceYalms { get; }
    /// <summary>持续秒数。</summary>
    public float DurationSec { get; }

    /// <inheritdoc />
    public override void Reset() { Array.Clear(_chains, 0, _count); _count = 0; }

    /// <inheritdoc />
    public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (tether.TetherId == TetherId && _count < MaxChains)
            _chains[_count++] = new ChainEntry { SourceEntityId = source.EntityId, TargetEntityId = tether.TargetEntityId, CreatedAtSec = nowSec };
    }

    /// <inheritdoc />
    public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        if (tether.TetherId != 0u && tether.TetherId != TetherId) return;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_chains[i].SourceEntityId != source.EntityId) continue;
            var remaining = _count - i - 1;
            if (remaining > 0) Array.Copy(_chains, i + 1, _chains, i, remaining);
            _chains[--_count] = default;
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var selfId = world.Player.EntityId;
        for (var i = 0; i < _count; i++)
        {
            ref readonly var c = ref _chains[i];
            if (!world.TryFindActor(c.SourceEntityId, out var src) || !world.TryFindActor(c.TargetEntityId, out var dst))
                continue;
            sink.SubmitRadarMarker(new RadarMarkerSpec { Id = (uint)(7200 + i), Kind = RadarMarkerKind.LineLink, PosXZ = src.PosXZ, SecondaryXZ = dst.PosXZ, Label = "CHAIN" });
            if (selfId != c.SourceEntityId && selfId != c.TargetEntityId) continue;
            var partner = selfId == c.SourceEntityId ? dst : src;
            sink.SubmitCoupledBand(new CoupledBandSpec
            {
                RuleId = 7200u ^ TetherId, Kind = CoupledBandKind.PairDistanceBand,
                PartnerEntityId = partner.EntityId, AnchorXZ = partner.PosXZ,
                MinDistanceYalms = BreakDistanceYalms, StartSec = c.CreatedAtSec,
                EndSec = c.CreatedAtSec + DurationSec, Weight = 8f
            });
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StayOutside, TargetXZ = partner.PosXZ, RadiusYalms = BreakDistanceYalms,
                TargetEntityId = partner.EntityId,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 8f, StartSec = c.CreatedAtSec, EndSec = c.CreatedAtSec + DurationSec, IsMandatory = true
            });
        }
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
        if (VulnStatusId != 0u && status.StatusId == VulnStatusId && status.Stacks >= MinVulnStacks)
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
