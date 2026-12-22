using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>单个通用 AOE 实例描述。</summary>
public readonly struct AoeInstance
{
    /// <summary>稳定实例 ID。</summary>
    public uint Id { get; init; }
    /// <summary>几何形状。</summary>
    public HazardShape Shape { get; init; }
    /// <summary>原点（X, Z）。</summary>
    public Vector2 OriginXZ { get; init; }
    /// <summary>朝向弧度。</summary>
    public float FacingRad { get; init; }
    /// <summary>主尺寸。</summary>
    public float Param1 { get; init; }
    /// <summary>次尺寸。</summary>
    public float Param2 { get; init; }
    /// <summary>第三尺寸。</summary>
    public float Param3 { get; init; }
    /// <summary>生效起始时刻（秒）。</summary>
    public float StartSec { get; init; }
    /// <summary>结算过期时刻（秒）。</summary>
    public float ActivationSec { get; init; }
    /// <summary>归属实体 ID。</summary>
    public ulong OwnerEntityId { get; init; }
    /// <summary>归属确定性层级。</summary>
    public HazardCertainty Certainty { get; init; }
    /// <summary>受影响小队成员位掩码。</summary>
    public PartyBitMask TargetPartyMask { get; init; }
    /// <summary>危险权重。</summary>
    public float DangerWeight { get; init; }
    /// <summary>是否为穿尾连波。</summary>
    public bool IsTrailingWave { get; init; }
    /// <summary>ActionEffect 确认时刻（秒）。</summary>
    public float ActionEffectConfirmedAtSec { get; init; }

    /// <summary>转换为标准 <see cref="HazardSpec"/>。</summary>
    public HazardSpec ToHazardSpec() => new()
    {
        Id = Id, Shape = Shape, Certainty = Certainty, OriginXZ = OriginXZ, FacingRad = FacingRad,
        Param1 = Param1, Param2 = Param2, Param3 = Param3, OwnerEntityId = OwnerEntityId,
        TargetPartyMask = TargetPartyMask.IsEmpty ? PartyBitMask.All8 : TargetPartyMask,
        StartSec = StartSec, EndSec = ActivationSec,
        DangerWeight = DangerWeight > 0f ? DangerWeight : 1f,
        IsTrailingWave = IsTrailingWave, ActionEffectConfirmedAtSec = ActionEffectConfirmedAtSec
    };
}

/// <summary>通用 AOE 队列管理组件（预分配 32 槽，零堆分配）。</summary>
public class GenericAoes : EncounterComponent
{
    /// <summary>最大并发 AOE 数。</summary>
    public const int MaxAoes = 32;

    private readonly AoeInstance[] _aoes = new AoeInstance[MaxAoes];
    private int _count;

    /// <summary>构造通用 AOE 组件。</summary>
    public GenericAoes(EncounterModule module, uint watchedActionId = 0u) : base(module) => WatchedActionId = watchedActionId;

    /// <summary>关联动作 ID。</summary>
    public uint WatchedActionId { get; }
    /// <summary>当前活跃 AOE 数量。</summary>
    public int ActiveCount => _count;
    /// <summary>累计结算次数。</summary>
    public int NumCasts { get; protected set; }
    /// <summary>当前活跃 AOE 只读切片。</summary>
    public ReadOnlySpan<AoeInstance> ActiveAoes => _aoes.AsSpan(0, _count);

    /// <summary>追加活跃 AOE。</summary>
    public bool AddAoe(in AoeInstance instance)
    {
        if (_count >= MaxAoes) return false;
        _aoes[_count++] = instance;
        return true;
    }

    /// <summary>按施法者移除首个匹配 AOE。</summary>
    public bool RemoveFirstByOwner(ulong ownerEntityId)
    {
        for (var i = 0; i < _count; i++)
        {
            if (_aoes[i].OwnerEntityId != ownerEntityId) continue;
            RemoveAt(i);
            return true;
        }
        return false;
    }

    /// <summary>移除指定索引 AOE。</summary>
    protected void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_aoes, index + 1, _aoes, index, remaining);
        _aoes[--_count] = default;
    }

    /// <summary>清空全部活跃 AOE。</summary>
    public void ClearAoes()
    {
        Array.Clear(_aoes, 0, _count);
        _count = 0;
    }

    /// <inheritdoc />
    public override void Reset() { ClearAoes(); NumCasts = 0; }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (WatchedActionId != 0u && cast.ActionId == WatchedActionId) NumCasts++;
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_aoes[i].ActivationSec > 0f && world.NowSec > _aoes[i].ActivationSec + 0.15f)
                RemoveAt(i);
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < _count; i++)
            sink.SubmitHazard(_aoes[i].ToHazardSpec());
    }
}

/// <summary>标准咏唱型 AOE 组件。</summary>
public class StandardCastAoe : GenericAoes
{
    private readonly bool _useCastLocation;

    /// <summary>构造标准咏唱 AOE 组件。</summary>
    public StandardCastAoe(EncounterModule module, uint actionId, HazardShape shape, float param1,
        float param2 = 0f, float param3 = 0f, bool useCastLocation = false, int maxCasts = 16, float dangerWeight = 1f)
        : base(module, actionId)
    {
        ActionId = actionId;
        Shape = shape;
        Param1 = MathF.Max(0f, param1);
        Param2 = MathF.Max(0f, param2);
        Param3 = MathF.Max(0f, param3);
        _useCastLocation = useCastLocation;
        MaxCasts = Math.Clamp(maxCasts, 1, MaxAoes);
        DangerWeight = dangerWeight > 0f ? dangerWeight : 1f;
    }

    /// <summary>监听的技能 ID。</summary>
    public uint ActionId { get; }
    /// <summary>几何形状。</summary>
    public HazardShape Shape { get; }
    /// <summary>主尺寸。</summary>
    public float Param1 { get; }
    /// <summary>次尺寸。</summary>
    public float Param2 { get; }
    /// <summary>第三尺寸。</summary>
    public float Param3 { get; }
    /// <summary>最大并发数。</summary>
    public int MaxCasts { get; }
    /// <summary>危险权重。</summary>
    public float DangerWeight { get; }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId || ActiveCount >= MaxCasts) return;
        var origin = _useCastLocation && cast.LocationXZ.LengthSquared() > 1e-4f ? cast.LocationXZ : caster.PosXZ;
        AddAoe(new AoeInstance
        {
            Id = ActionId ^ unchecked((uint)caster.EntityId),
            Shape = Shape, OriginXZ = origin, FacingRad = cast.RotationRad,
            Param1 = Param1, Param2 = Param2, Param3 = Param3,
            StartSec = cast.StartSec > 0f ? cast.StartSec : nowSec,
            ActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f,
            OwnerEntityId = caster.EntityId,
            Certainty = HazardCertainty.DeterministicStatic,
            TargetPartyMask = PartyBitMask.All8,
            DangerWeight = DangerWeight
        });
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == ActionId && RemoveFirstByOwner(caster.EntityId))
            NumCasts++;
    }
}

/// <summary>以施法者自身为原点的咏唱 AOE 组件。</summary>
public sealed class SelfTargetedAoe : StandardCastAoe
{
    /// <summary>构造自身中心咏唱 AOE 组件。</summary>
    public SelfTargetedAoe(EncounterModule module, uint actionId, HazardShape shape, float param1,
        float param2 = 0f, float param3 = 0f, int maxCasts = 16, float dangerWeight = 1f)
        : base(module, actionId, shape, param1, param2, param3, useCastLocation: false, maxCasts, dangerWeight) { }
}

/// <summary>地面落点型咏唱 AOE 组件。</summary>
public sealed class LocationTargetedAoe : StandardCastAoe
{
    /// <summary>构造地面落点型咏唱 AOE 组件。</summary>
    public LocationTargetedAoe(EncounterModule module, uint actionId, float radiusYalms, int maxCasts = 16, float dangerWeight = 1f)
        : base(module, actionId, HazardShape.Circle, radiusYalms, 0f, 0f, useCastLocation: true, maxCasts, dangerWeight) { }
}

/// <summary>持久地面毒池/火圈（Voidzone）组件（修复零向量回退至 caster.PosXZ）。</summary>
public sealed class Voidzone : EncounterComponent
{
    /// <summary>最大追踪地面危险区数量。</summary>
    public const int MaxZones = 32;

    private struct ZoneEntry
    {
        public ulong EntityId;
        public Vector2 OriginXZ;
        public float StartSec;
        public float EndSec;
    }

    private readonly ZoneEntry[] _zones = new ZoneEntry[MaxZones];
    private int _count;

    /// <summary>构造持久地面危险区组件。</summary>
    public Voidzone(EncounterModule module, float radiusYalms, uint entityDataId = 0u,
        uint dropActionId = 0u, float dropDurationSec = 30f, float dangerWeight = 1.5f)
        : base(module)
    {
        RadiusYalms = MathF.Max(0.1f, radiusYalms);
        EntityDataId = entityDataId;
        DropActionId = dropActionId;
        DropDurationSec = MathF.Max(0.5f, dropDurationSec);
        DangerWeight = dangerWeight > 0f ? dangerWeight : 1.5f;
    }

    /// <summary>毒池半径。</summary>
    public float RadiusYalms { get; }
    /// <summary>追踪实体 DataId。</summary>
    public uint EntityDataId { get; }
    /// <summary>落下技能 ActionId。</summary>
    public uint DropActionId { get; }
    /// <summary>技能落下持续秒数。</summary>
    public float DropDurationSec { get; }
    /// <summary>危险权重。</summary>
    public float DangerWeight { get; }
    /// <summary>当前活跃毒池数。</summary>
    public int ZoneCount => _count;

    /// <inheritdoc />
    public override void Reset() { Array.Clear(_zones, 0, _count); _count = 0; }

    /// <inheritdoc />
    public override void OnActorCreated(in EncounterActor actor, float nowSec)
    {
        if (EntityDataId != 0u && actor.DataId == EntityDataId)
            UpsertEntityZone(actor.EntityId, actor.PosXZ, nowSec, nowSec + 3600f);
    }

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
    {
        if (EntityDataId != 0u && actor.DataId == EntityDataId)
            RemoveByEntity(actor.EntityId);
    }

    /// <inheritdoc />
    public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec)
    {
        if (EntityDataId == 0u || actor.DataId != EntityDataId) return;
        if (state == 0x0004) RemoveByEntity(actor.EntityId);
        else UpsertEntityZone(actor.EntityId, actor.PosXZ, nowSec, nowSec + 3600f);
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (DropActionId == 0u || cast.ActionId != DropActionId || _count >= MaxZones) return;
        // 修复 P1：cast.LocationXZ 为零向量时回退至施法者实时坐标 caster.PosXZ。
        var origin = cast.LocationXZ.LengthSquared() > 1e-4f ? cast.LocationXZ : caster.PosXZ;
        _zones[_count++] = new ZoneEntry { EntityId = 0UL, OriginXZ = origin, StartSec = nowSec, EndSec = nowSec + DropDurationSec };
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec >= _zones[i].EndSec)
                RemoveAt(i);
            else if (_zones[i].EntityId != 0UL && world.TryFindActor(_zones[i].EntityId, out var actor))
                _zones[i].OriginXZ = actor.PosXZ;
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var z = ref _zones[i];
            sink.SubmitHazard(HazardSpec.Circle(z.OriginXZ, RadiusYalms, z.StartSec, z.EndSec,
                HazardCertainty.DeterministicStatic, z.EntityId, EntityDataId ^ (uint)i, DangerWeight));
        }
    }

    private void UpsertEntityZone(ulong entityId, Vector2 posXZ, float startSec, float endSec)
    {
        for (var i = 0; i < _count; i++)
        {
            if (_zones[i].EntityId == entityId)
            {
                _zones[i].OriginXZ = posXZ;
                return;
            }
        }
        if (_count < MaxZones)
            _zones[_count++] = new ZoneEntry { EntityId = entityId, OriginXZ = posXZ, StartSec = startSec, EndSec = endSec };
    }

    private void RemoveByEntity(ulong entityId)
    {
        for (var i = _count - 1; i >= 0; i--)
            if (_zones[i].EntityId == entityId) RemoveAt(i);
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_zones, index + 1, _zones, index, remaining);
        _zones[--_count] = default;
    }
}

/// <summary>技能释放计数组件。</summary>
public sealed class CastCounter : EncounterComponent
{
    private readonly uint _actionId;
    private readonly bool _countOnCastFinish;

    /// <summary>构造技能计数器。</summary>
    public CastCounter(EncounterModule module, uint actionId, bool countOnCastFinish = false) : base(module)
    {
        _actionId = actionId;
        _countOnCastFinish = countOnCastFinish;
    }

    /// <summary>监听动作 ID。</summary>
    public uint ActionId => _actionId;
    /// <summary>累计次数。</summary>
    public int NumCasts { get; private set; }
    /// <summary>最近触发时刻。</summary>
    public float LastCastSec { get; private set; }

    /// <inheritdoc />
    public override void Reset() { NumCasts = 0; LastCastSec = 0f; }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (!_countOnCastFinish && cast.ActionId == _actionId) { NumCasts++; LastCastSec = nowSec; }
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_countOnCastFinish && cast.ActionId == _actionId) { NumCasts++; LastCastSec = nowSec; }
    }
}

/// <summary>咏唱提示组件。</summary>
public sealed class CastHint : EncounterComponent
{
    private ulong _casterEntityId;
    private uint _casterDataId;
    private ulong _targetEntityId;
    private float _castEndSec;
    private bool _isInterruptible;
    private bool _isActiveCast;

    /// <summary>构造咏唱提示组件。</summary>
    public CastHint(EncounterModule module, uint actionId, CombatHintKind hintKind = CombatHintKind.Raidwide,
        string hintCode = "cast_hint", byte severity = 3, bool submitInterruptTarget = false) : base(module)
    {
        ActionId = actionId;
        HintKind = hintKind;
        HintCode = hintCode ?? "cast_hint";
        Severity = severity;
        SubmitInterruptTarget = submitInterruptTarget;
    }

    /// <summary>监听动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>提示类型。</summary>
    public CombatHintKind HintKind { get; }
    /// <summary>ASCII 提示编码。</summary>
    public string HintCode { get; }
    /// <summary>严重度。</summary>
    public byte Severity { get; }
    /// <summary>是否提交打断优先目标。</summary>
    public bool SubmitInterruptTarget { get; }

    /// <inheritdoc />
    public override void Reset() { _isActiveCast = false; _casterEntityId = 0UL; _casterDataId = 0u; _targetEntityId = 0UL; _castEndSec = 0f; _isInterruptible = false; }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId) return;
        _isActiveCast = true;
        _casterEntityId = caster.EntityId;
        _casterDataId = caster.DataId;
        _targetEntityId = cast.TargetEntityId;
        _castEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
        _isInterruptible = cast.IsInterruptible || caster.IsCastInterruptible;
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == ActionId && caster.EntityId == _casterEntityId) _isActiveCast = false;
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_isActiveCast) return;
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = HintKind, SourceEntityId = _casterEntityId, TargetEntityId = _targetEntityId,
            TargetPartyMask = PartyBitMask.All8, ActionOrStatusId = ActionId, TriggerAtSec = _castEndSec,
            Severity = Severity, HintCode = HintCode
        });
        if (SubmitInterruptTarget && _isInterruptible && _casterEntityId != 0UL)
        {
            sink.SubmitPriorityTarget(new PriorityTargetSpec
            {
                EntityId = _casterEntityId, DataId = _casterDataId,
                Kind = PriorityTargetKind.Interrupt, Priority = 100, ReasonCode = HintCode
            });
        }
    }
}
