using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>可破坏场地挖空洞配置项（如 D121 十三块岩石的 MapEffect 索引映射）。</summary>
public readonly struct ArenaObstacleCutoutDef
{
    /// <summary>对应 MapEffect 索引（255 表示不按 MapEffect 移除）。</summary>
    public byte MapEffectIndex { get; init; }
    /// <summary>触发移除的 MapEffect 状态字（0 表示任意状态变化即移除）。</summary>
    public uint RemoveState { get; init; }
    /// <summary>挖空洞几何定义。</summary>
    public ArenaCutout Cutout { get; init; }

    /// <summary>构造可破坏圆形岩石挖空洞。</summary>
    public static ArenaObstacleCutoutDef Rock(byte mapEffectIndex, Vector2 centerXZ, float radiusYalms, uint removeState = 0x00020001u) =>
        new() { MapEffectIndex = mapEffectIndex, RemoveState = removeState, Cutout = ArenaCutout.Circle(centerXZ, radiusYalms) };
}

/// <summary>
/// 动态场地障碍物追踪组件（零堆分配）：追踪可破坏岩石/柱子实体生命周期与 MapEffect 挖空洞移除，
/// 实时生成多洞 <see cref="ArenaBoundsSpec"/> 并同步至所属 <see cref="EncounterModule"/>。
/// </summary>
public sealed class ArenaObstacleTracker : EncounterComponent
{
    /// <summary>最大追踪障碍物挖空洞数。</summary>
    public const int MaxCutouts = ArenaBoundsSpec.MaxCutouts;

    /// <summary>默认声明式场地修改器 ID。</summary>
    public const ushort DefaultArenaModifierId = 0x7001;

    /// <summary>默认声明式场地修改器折叠优先级。</summary>
    public const short DefaultArenaModifierPriority = 15;

    private readonly ArenaBoundsSpec _baseOuterBounds;
    private readonly uint[] _obstacleDataIds;
    private readonly ArenaObstacleCutoutDef[] _cutoutDefs;
    private readonly bool[] _cutoutActive;
    private readonly ulong[] _aliveActorIds = new ulong[MaxCutouts];
    private readonly ushort _modifierId;
    private readonly short _modifierPriority;
    private int _aliveActorCount;
    private bool _boundsDirty = true;
    private ArenaBoundsSpec _cachedBounds;

    /// <summary>构造动态场地障碍物追踪组件。</summary>
    public ArenaObstacleTracker(
        EncounterModule module,
        ArenaBoundsSpec baseOuterBounds,
        uint[] obstacleDataIds,
        ArenaObstacleCutoutDef[]? cutoutDefs = null,
        ushort modifierId = DefaultArenaModifierId,
        short modifierPriority = DefaultArenaModifierPriority)
        : base(module)
    {
        _baseOuterBounds = baseOuterBounds;
        _obstacleDataIds = obstacleDataIds ?? [];
        _modifierId = modifierId;
        _modifierPriority = modifierPriority;
        var len = Math.Min(cutoutDefs?.Length ?? 0, MaxCutouts);
        _cutoutDefs = new ArenaObstacleCutoutDef[len];
        _cutoutActive = new bool[len];
        for (var i = 0; i < len; i++)
        {
            _cutoutDefs[i] = cutoutDefs![i];
            _cutoutActive[i] = true;
        }
        _cachedBounds = baseOuterBounds;
    }

    /// <summary>当前仍存活的挖空洞数量。</summary>
    public int ActiveCutoutCount
    {
        get
        {
            var c = 0;
            for (var i = 0; i < _cutoutActive.Length; i++)
            {
                if (_cutoutActive[i])
                    c++;
            }
            return c;
        }
    }

    /// <summary>当前已追踪存活实体数。</summary>
    public int AliveActorCount => _aliveActorCount;

    /// <summary>当前带所有活跃挖空洞的场地边界规约。</summary>
    public ArenaBoundsSpec CurrentBounds => RebuildBoundsIfDirty();

    /// <inheritdoc />
    public override void OnActivated()
    {
        _boundsDirty = true;
        ApplyBoundsToModule();
    }

    /// <inheritdoc />
    public override void Reset()
    {
        for (var i = 0; i < _cutoutActive.Length; i++)
            _cutoutActive[i] = true;
        Array.Clear(_aliveActorIds, 0, _aliveActorCount);
        _aliveActorCount = 0;
        _boundsDirty = true;
        ApplyBoundsToModule();
    }

    /// <inheritdoc />
    public override void OnActorCreated(in EncounterActor actor, float nowSec)
    {
        if (!MatchesDataId(actor.DataId) || actor.IsDead)
            return;
        for (var i = 0; i < _aliveActorCount; i++)
        {
            if (_aliveActorIds[i] == actor.EntityId)
                return;
        }
        if (_aliveActorCount < MaxCutouts)
            _aliveActorIds[_aliveActorCount++] = actor.EntityId;
    }

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) =>
        RemoveAliveActor(actor.EntityId);

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) =>
        RemoveAliveActor(actor.EntityId);

    /// <inheritdoc />
    public override void OnMapEffect(in MapEffectEvent mapEffect)
    {
        var changed = false;
        for (var i = 0; i < _cutoutDefs.Length; i++)
        {
            if (!_cutoutActive[i])
                continue;
            ref readonly var def = ref _cutoutDefs[i];
            if (def.MapEffectIndex == 255 || def.MapEffectIndex != mapEffect.Index)
                continue;
            if (def.RemoveState != 0u && mapEffect.State != def.RemoveState)
                continue;

            _cutoutActive[i] = false;
            changed = true;
        }
        if (changed)
            _boundsDirty = true;
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (_boundsDirty)
            ApplyBoundsToModule();
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_boundsDirty)
            ApplyBoundsToModule();
        var current = Module.CurrentBounds;
        sink.SetArenaBounds(in current);
    }

    private void ApplyBoundsToModule()
    {
        var bounds = RebuildBoundsIfDirty();
        var defaultBounds = Module.DefaultBounds;
        if (ActiveCutoutCount > 0 || !BoundsHeaderEqual(in bounds, in defaultBounds))
            Module.SetArenaModifier(_modifierId, _modifierPriority, ArenaModifierOp.ReplaceOuter, in bounds);
        else
            Module.ClearArenaModifier(_modifierId);
    }

    private static bool BoundsHeaderEqual(in ArenaBoundsSpec a, in ArenaBoundsSpec b) =>
        a.Shape == b.Shape
        && a.CenterXZ == b.CenterXZ
        && a.HalfWidthOrRadius == b.HalfWidthOrRadius
        && a.HalfLength == b.HalfLength
        && a.RotationRad == b.RotationRad
        && a.CutoutCount == b.CutoutCount
        && a.VertexCount == b.VertexCount
        && a.CutoutRadiusOrHalfWidth == b.CutoutRadiusOrHalfWidth
        && a.CutoutHalfLength == b.CutoutHalfLength
        && a.CutoutCenterXZ == b.CutoutCenterXZ;

    private ArenaBoundsSpec RebuildBoundsIfDirty()
    {
        if (!_boundsDirty)
            return _cachedBounds;

        Span<ArenaCutout> active = stackalloc ArenaCutout[MaxCutouts];
        var count = 0;
        for (var i = 0; i < _cutoutDefs.Length && count < MaxCutouts; i++)
        {
            if (_cutoutActive[i])
                active[count++] = _cutoutDefs[i].Cutout;
        }

        _cachedBounds = _baseOuterBounds.WithCutouts(active[..count]);
        _boundsDirty = false;
        return _cachedBounds;
    }

    private bool MatchesDataId(uint dataId)
    {
        if (dataId == 0u)
            return false;
        for (var i = 0; i < _obstacleDataIds.Length; i++)
        {
            if (_obstacleDataIds[i] == dataId)
                return true;
        }
        return false;
    }

    private void RemoveAliveActor(ulong entityId)
    {
        for (var i = _aliveActorCount - 1; i >= 0; i--)
        {
            if (_aliveActorIds[i] != entityId)
                continue;
            var rem = _aliveActorCount - i - 1;
            if (rem > 0)
                Array.Copy(_aliveActorIds, i + 1, _aliveActorIds, i, rem);
            _aliveActorIds[--_aliveActorCount] = 0UL;
        }
    }
}
