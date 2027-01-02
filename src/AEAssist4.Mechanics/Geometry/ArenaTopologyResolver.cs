namespace AEAssist4.Mechanics;

/// <summary>
/// 纯值类型拓扑解析结果：统一产出最终场地边界、可行走域、有效边界标记与确定性指纹（零堆分配）。
/// </summary>
public readonly struct ArenaTopologyResolution
{
    /// <summary>解析后的最终场地边界（应用修改器覆盖后的有效场地）。</summary>
    public ArenaBounds EffectiveArena { get; init; }

    /// <summary>解析后的组合可行走域。</summary>
    public WalkableDomain Domain { get; init; }

    /// <summary>涵盖场地、修改器、学习致死墙与动态地面拓扑的确定性 64 位指纹。</summary>
    public ulong ArenaFingerprint { get; init; }

    /// <summary>是否存在有效外边界约束。</summary>
    public bool HasEffectiveBoundary { get; init; }

    /// <summary>相比上一次解析结果是否发生拓扑变化。</summary>
    public bool Changed { get; init; }
}

/// <summary>
/// 场地拓扑统一解析状态机（纯函数内核 + 实例级变更跟踪，零堆分配）：
/// 汇总 <c>ScriptBaseArena</c>、<c>ArenaModifier</c>、<c>LearnedDeathwall</c>、<c>DynamicFloorGrid</c> 与 <c>RollingWalkablePatch</c>，
/// 输出权威 <see cref="WalkableDomain"/> 与确定性 <see cref="ArenaTopologyResolution.ArenaFingerprint"/>。
/// </summary>
public sealed class ArenaTopologyResolver
{
    private const ulong FnvOffsetBasis = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;
    private const int MaxCompositeDepth = 4;

    private ArenaBounds _scriptBaseArena = ArenaBounds.CreateUnbounded();
    private ArenaBounds _arenaModifier = ArenaBounds.CreateUnbounded();
    private bool _hasArenaModifier;
    private ArenaBounds _learnedDeathwall = ArenaBounds.CreateUnbounded();
    private DynamicFloorGrid? _floorGrid;
    private RollingWalkablePatch? _corridorPatch;
    private ulong _lastFingerprint;
    private bool _hasResolved;

    /// <summary>最近一次解析得到的 64 位确定性指纹。</summary>
    public ulong LastFingerprint => _lastFingerprint;

    /// <summary>是否已完成至少一次解析。</summary>
    public bool HasResolved => _hasResolved;

    /// <summary>清空全部输入与指纹缓存。</summary>
    public void Reset()
    {
        _scriptBaseArena = ArenaBounds.CreateUnbounded();
        _arenaModifier = ArenaBounds.CreateUnbounded();
        _hasArenaModifier = false;
        _learnedDeathwall = ArenaBounds.CreateUnbounded();
        _floorGrid = null;
        _corridorPatch = null;
        _lastFingerprint = 0UL;
        _hasResolved = false;
    }

    /// <summary>设置脚本基础场地边界。</summary>
    public void SetScriptBaseArena(in ArenaBounds bounds) => _scriptBaseArena = bounds;

    /// <summary>设置动态场地修改器（覆盖基础场地边界）。</summary>
    public void SetArenaModifier(in ArenaBounds bounds)
    {
        _arenaModifier = bounds;
        _hasArenaModifier = true;
    }

    /// <summary>清除动态场地修改器并回退至脚本基础场地。</summary>
    public void ClearArenaModifier()
    {
        _arenaModifier = ArenaBounds.CreateUnbounded();
        _hasArenaModifier = false;
    }

    /// <summary>设置在线学习的逻辑即死边界。</summary>
    public void SetLearnedDeathwall(in ArenaBounds bounds) => _learnedDeathwall = bounds;

    /// <summary>绑定或清空动态物理地面网格。</summary>
    public void SetDynamicFloorGrid(DynamicFloorGrid? floorGrid) => _floorGrid = floorGrid;

    /// <summary>绑定或清空走廊滚动局部可行走位图。</summary>
    public void SetRollingWalkablePatch(RollingWalkablePatch? corridorPatch) => _corridorPatch = corridorPatch;

    /// <summary>基于当前存储状态解析可行走域与确定性指纹。</summary>
    public ArenaTopologyResolution Resolve()
    {
        var effectiveArena = _hasArenaModifier && !_arenaModifier.IsUnbounded
            ? _arenaModifier
            : _scriptBaseArena;
        var domain = new WalkableDomain(effectiveArena, _corridorPatch, _floorGrid, _learnedDeathwall);
        var fingerprint = ComputeDomainFingerprint(in effectiveArena, in _learnedDeathwall, _floorGrid, _corridorPatch);
        var changed = !_hasResolved || fingerprint != _lastFingerprint;
        _lastFingerprint = fingerprint;
        _hasResolved = true;

        return new ArenaTopologyResolution
        {
            EffectiveArena = effectiveArena,
            Domain = domain,
            ArenaFingerprint = fingerprint,
            HasEffectiveBoundary = domain.HasEffectiveBoundary,
            Changed = changed
        };
    }

    /// <summary>一次性无状态解析指定输入的场地拓扑与指纹（零堆分配）。</summary>
    public ArenaTopologyResolution Resolve(
        in ArenaBounds scriptBaseArena,
        bool hasArenaModifier,
        in ArenaBounds arenaModifier,
        in ArenaBounds learnedDeathwall,
        DynamicFloorGrid? floorGrid = null,
        RollingWalkablePatch? corridorPatch = null)
    {
        _scriptBaseArena = scriptBaseArena;
        _hasArenaModifier = hasArenaModifier;
        _arenaModifier = hasArenaModifier ? arenaModifier : ArenaBounds.CreateUnbounded();
        _learnedDeathwall = learnedDeathwall;
        _floorGrid = floorGrid;
        _corridorPatch = corridorPatch;
        return Resolve();
    }

    /// <summary>计算单个场地边界的确定性 FNV-1a 64 位指纹（含凸多边形顶点、组合空洞与复杂多边形拓扑）。</summary>
    public static ulong ComputeArenaFingerprint(in ArenaBounds arena) =>
        MixArenaFingerprint(FnvOffsetBasis, in arena, depth: 0);

    /// <summary>计算场地边界、学习致死墙、动态地面网格与走廊补丁的联合 64 位指纹。</summary>
    public static ulong ComputeDomainFingerprint(
        in ArenaBounds arena,
        in ArenaBounds learnedDeathwall,
        DynamicFloorGrid? floorGrid = null,
        RollingWalkablePatch? corridorPatch = null)
    {
        var hash = MixArenaFingerprint(FnvOffsetBasis, in arena, depth: 0);
        hash = MixArenaFingerprint(hash, in learnedDeathwall, depth: 0);
        if (floorGrid is { HasData: true })
        {
            hash = MixFnv64(hash, 1UL);
            hash = MixFnv64(hash, (ulong)floorGrid.TopologyVersion);
            hash = MixFnv64(hash, floorGrid.TopologyHash);
        }
        else
        {
            hash = MixFnv64(hash, 0UL);
        }

        if (corridorPatch is { HasAnchor: true })
        {
            hash = MixFnv64(hash, 1UL);
            hash = MixFnv64(hash, unchecked((ulong)corridorPatch.Version));
        }
        else
        {
            hash = MixFnv64(hash, 0UL);
        }

        return hash;
    }

    /// <summary>计算用于雷达裁切缓存的场地边界（及可选学习致死墙）联合指纹。</summary>
    public static ulong ComputeClipFingerprint(in ArenaBounds arena, in ArenaBounds learnedDeathwall)
    {
        var hash = MixArenaFingerprint(FnvOffsetBasis, in arena, depth: 0);
        return MixArenaFingerprint(hash, in learnedDeathwall, depth: 0);
    }

    private static ulong MixArenaFingerprint(ulong hash, in ArenaBounds arena, int depth)
    {
        hash = MixFnv64(hash, (ulong)arena.Kind);
        hash = MixQuantizedFloat(hash, arena.Center.X);
        hash = MixQuantizedFloat(hash, arena.Center.Y);
        hash = MixQuantizedFloat(hash, arena.Param1);
        hash = MixQuantizedFloat(hash, arena.Param2);
        hash = MixQuantizedFloat(hash, arena.RotationRadians);

        if (arena.Kind == ArenaBoundsKind.ConvexPolygon)
        {
            var verts = arena.Vertices;
            hash = MixFnv64(hash, (ulong)verts.Length);
            for (var i = 0; i < verts.Length; i++)
            {
                hash = MixQuantizedFloat(hash, verts[i].X);
                hash = MixQuantizedFloat(hash, verts[i].Y);
            }
        }
        else if (arena.Kind == ArenaBoundsKind.Composite && depth < MaxCompositeDepth)
        {
            var holes = arena.Holes;
            hash = MixFnv64(hash, (ulong)holes.Length);
            for (var i = 0; i < holes.Length; i++)
            {
                var child = holes[i];
                hash = MixArenaFingerprint(hash, in child, depth + 1);
            }
        }
        else if (arena.Kind == ArenaBoundsKind.ComplexPolygon && arena.ComplexPolygon is { } complex)
        {
            hash = MixFnv64(hash, (ulong)complex.PartCount);
            hash = MixQuantizedFloat(hash, complex.Min.X);
            hash = MixQuantizedFloat(hash, complex.Min.Y);
            hash = MixQuantizedFloat(hash, complex.Max.X);
            hash = MixQuantizedFloat(hash, complex.Max.Y);
            for (var p = 0; p < complex.PartCount; p++)
            {
                var ring = complex.GetPartVertices(p, out var isHole);
                hash = MixFnv64(hash, isHole ? 1UL : 0UL);
                hash = MixFnv64(hash, (ulong)ring.Length);
                for (var i = 0; i < ring.Length; i++)
                {
                    hash = MixQuantizedFloat(hash, ring[i].X);
                    hash = MixQuantizedFloat(hash, ring[i].Y);
                }
            }
        }

        return hash;
    }

    private static ulong MixQuantizedFloat(ulong hash, float value)
    {
        var quantized = float.IsFinite(value)
            ? (long)MathF.Round(value * 100f)
            : long.MinValue;
        return MixFnv64(hash, unchecked((ulong)quantized));
    }

    private static ulong MixFnv64(ulong hash, ulong value) =>
        (hash ^ value) * FnvPrime;
}
