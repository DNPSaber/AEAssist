using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace AEAssist4.Mechanics;

/// <summary>单个地砖机关格的静态几何与 MapEffect 索引定义（纯值类型）。</summary>
public readonly struct TileGridCellDef(
    byte mapEffectIndex,
    Vector2 centerXZ,
    float halfWidth,
    float halfHeight,
    float rotationRad = 0f)
{
    /// <summary>对应的 MapEffect 槽位索引。</summary>
    public byte MapEffectIndex { get; init; } = mapEffectIndex;
    /// <summary>地砖中心世界 XZ 坐标。</summary>
    public Vector2 CenterXZ { get; init; } = centerXZ;
    /// <summary>地砖半宽（沿局部 X 轴，yalms）。</summary>
    public float HalfWidth { get; init; } = MathF.Max(0f, halfWidth);
    /// <summary>地砖半高/半长（沿局部 Z 轴，yalms）。</summary>
    public float HalfHeight { get; init; } = MathF.Max(0f, halfHeight);
    /// <summary>地砖旋转弧度（0 表示轴对齐）。</summary>
    public float RotationRad { get; init; } = rotationRad;
}

/// <summary>定长 32 格地砖定义内联缓冲（零堆分配）。</summary>
[InlineArray(32)]
public struct TileGridCellDefBuffer32
{
    private TileGridCellDef _element0;
}

/// <summary>通用地砖塌陷/恢复机制配置规约（纯值类型，最多支持 32 格）。</summary>
public readonly struct TileGridMapEffectConfig
{
    /// <summary>最大支持地砖格数。</summary>
    public const int MaxCells = 32;

    /// <summary>原始基础场地边界。</summary>
    public ArenaBoundsSpec BaseBounds { get; init; }
    /// <summary>定长 32 格地砖定义缓冲。</summary>
    public TileGridCellDefBuffer32 Cells { get; init; }
    /// <summary>有效地砖格数量（0..32）。</summary>
    public byte CellCount { get; init; }
    /// <summary>触发塌陷预告的 MapEffect 状态字集合。</summary>
    public ImmutableArray<uint> WarnStates { get; init; }
    /// <summary>塌陷预告持续秒数（供预告危险原语生成）。</summary>
    public float WarnLeadTimeSec { get; init; }
    /// <summary>触发地砖塌陷/破坏的 MapEffect 状态字集合。</summary>
    public ImmutableArray<uint> BrokenStates { get; init; }
    /// <summary>触发单格地砖修复/恢复的 MapEffect 状态字集合。</summary>
    public ImmutableArray<uint> RestoreStates { get; init; }
    /// <summary>施法完成时全量修复全部地砖的 ActionId（0 表示禁用）。</summary>
    public uint ResetAllOnCastFinishedActionId { get; init; }
    /// <summary>是否在洞数 &lt;= 16 时将已破坏格写入场地差集挖空洞。</summary>
    public bool ApplyBrokenAsCutouts { get; init; }
    /// <summary>是否额外将已破坏格作为矩形禁区 Voidzone 发射（超 16 洞时自动开启降级）。</summary>
    public bool EmitBrokenAsVoidzone { get; init; }
    /// <summary>是否将预告中的地砖发射为限时矩形危险原语。</summary>
    public bool EmitWarnAsHazard { get; init; }
    /// <summary>关联的危险技能 ActionId（0 表示未绑定）。</summary>
    public uint HazardActionId { get; init; }
    /// <summary>组件生命周期（默认模块级常驻）。</summary>
    public ComponentLifetime Lifetime { get; init; }

    /// <summary>创建规则行列地砖网格配置（如 M1S 4×4 地板）。</summary>
    public static TileGridMapEffectConfig CreateRegularGrid(
        ArenaBoundsSpec baseBounds,
        Vector2 originCenterXZ,
        int cols,
        int rows,
        float cellWidth,
        float cellHeight,
        byte startMapEffectIndex,
        ReadOnlySpan<uint> brokenStates,
        ReadOnlySpan<uint> warnStates = default,
        ReadOnlySpan<uint> restoreStates = default,
        float warnLeadTimeSec = 3.0f,
        uint resetAllOnCastFinishedActionId = 0u,
        bool applyBrokenAsCutouts = true,
        bool emitBrokenAsVoidzone = false,
        bool emitWarnAsHazard = true,
        uint hazardActionId = 0u,
        ComponentLifetime lifetime = ComponentLifetime.ModulePersistent)
    {
        if (cols <= 0)
            throw new ArgumentOutOfRangeException(nameof(cols));
        if (rows <= 0)
            throw new ArgumentOutOfRangeException(nameof(rows));
        var total = cols * rows;
        if (total > MaxCells)
            throw new ArgumentOutOfRangeException(nameof(rows), "Grid cell count exceeds MaxCells (32).");

        var buffer = default(TileGridCellDefBuffer32);
        var halfW = MathF.Max(0f, cellWidth) * 0.5f;
        var halfH = MathF.Max(0f, cellHeight) * 0.5f;
        var totalW = cols * cellWidth;
        var totalH = rows * cellHeight;
        var idx = 0;
        for (var r = 0; r < rows; r++)
        {
            var cz = originCenterXZ.Y - (totalH * 0.5f) + ((r + 0.5f) * cellHeight);
            for (var c = 0; c < cols; c++)
            {
                var cx = originCenterXZ.X - (totalW * 0.5f) + ((c + 0.5f) * cellWidth);
                buffer[idx] = new TileGridCellDef((byte)(startMapEffectIndex + idx), new Vector2(cx, cz), halfW, halfH);
                idx++;
            }
        }

        return new TileGridMapEffectConfig
        {
            BaseBounds = baseBounds,
            Cells = buffer,
            CellCount = (byte)total,
            WarnStates = CopyStates(warnStates),
            WarnLeadTimeSec = MathF.Max(0.1f, warnLeadTimeSec),
            BrokenStates = CopyStates(brokenStates),
            RestoreStates = CopyStates(restoreStates),
            ResetAllOnCastFinishedActionId = resetAllOnCastFinishedActionId,
            ApplyBrokenAsCutouts = applyBrokenAsCutouts,
            EmitBrokenAsVoidzone = emitBrokenAsVoidzone,
            EmitWarnAsHazard = emitWarnAsHazard,
            HazardActionId = hazardActionId,
            Lifetime = lifetime
        };
    }

    /// <summary>创建自定义不规则地砖布局配置（如 Ch01 28 格地板）。</summary>
    public static TileGridMapEffectConfig CreateCustomCells(
        ArenaBoundsSpec baseBounds,
        ReadOnlySpan<TileGridCellDef> cells,
        ReadOnlySpan<uint> brokenStates,
        ReadOnlySpan<uint> warnStates = default,
        ReadOnlySpan<uint> restoreStates = default,
        float warnLeadTimeSec = 3.0f,
        uint resetAllOnCastFinishedActionId = 0u,
        bool applyBrokenAsCutouts = true,
        bool emitBrokenAsVoidzone = false,
        bool emitWarnAsHazard = true,
        uint hazardActionId = 0u,
        ComponentLifetime lifetime = ComponentLifetime.ModulePersistent)
    {
        if (cells.Length > MaxCells)
            throw new ArgumentOutOfRangeException(nameof(cells), "Custom cell count exceeds MaxCells (32).");

        var buffer = default(TileGridCellDefBuffer32);
        for (var i = 0; i < cells.Length; i++)
            buffer[i] = cells[i];

        return new TileGridMapEffectConfig
        {
            BaseBounds = baseBounds,
            Cells = buffer,
            CellCount = (byte)cells.Length,
            WarnStates = CopyStates(warnStates),
            WarnLeadTimeSec = MathF.Max(0.1f, warnLeadTimeSec),
            BrokenStates = CopyStates(brokenStates),
            RestoreStates = CopyStates(restoreStates),
            ResetAllOnCastFinishedActionId = resetAllOnCastFinishedActionId,
            ApplyBrokenAsCutouts = applyBrokenAsCutouts,
            EmitBrokenAsVoidzone = emitBrokenAsVoidzone,
            EmitWarnAsHazard = emitWarnAsHazard,
            HazardActionId = hazardActionId,
            Lifetime = lifetime
        };
    }

    private static ImmutableArray<uint> CopyStates(ReadOnlySpan<uint> states)
    {
        if (states.IsEmpty)
            return ImmutableArray<uint>.Empty;
        var builder = ImmutableArray.CreateBuilder<uint>(states.Length);
        for (var i = 0; i < states.Length; i++)
            builder.Add(states[i]);
        return builder.MoveToImmutable();
    }
}

/// <summary>
/// 通用 MapEffect 地砖塌陷/预告/修复组件（零堆分配）：
/// 破洞数 &lt;= 16 时输出 <see cref="ArenaBoundsSpec.CustomMultiDiff"/> 差集场地，超 16 洞自动保留外框并降级为矩形 Voidzone 危险区。
/// </summary>
public sealed class TileGridMapEffectComponent : EncounterComponent
{
    private const uint VoidzoneIdBase = 0x7100_0000u;
    private const uint WarnIdBase = 0x7100_1000u;
    private const ushort TileGridArenaModifierId = 0x7002;
    private const short TileGridArenaModifierPriority = 18;
    /// <summary>持久破洞格降级 Voidzone 的虚拟持续视界（秒）；与 Voidzone 对齐，防止 SIPP/Aftermath 误判破洞即将恢复而原地等待。</summary>
    internal const float PersistentBrokenTileDurationSec = 3600f;

    private readonly TileGridMapEffectConfig _config;
    private readonly float[] _warnUntilSec = new float[TileGridMapEffectConfig.MaxCells];
    private readonly bool[] _isBroken = new bool[TileGridMapEffectConfig.MaxCells];
    private int _brokenCount;
    private bool _boundsDirty;
    private bool _ownsActiveBounds;
    private bool _emitRestoreBoundsOnce;

    /// <summary>构造地砖 MapEffect 管理组件。</summary>
    public TileGridMapEffectComponent(EncounterModule module, in TileGridMapEffectConfig config)
        : base(module)
    {
        _config = config;
    }

    /// <inheritdoc />
    public override ComponentLifetime Lifetime => _config.Lifetime;
    /// <summary>关联配置规约。</summary>
    public TileGridMapEffectConfig Config => _config;
    /// <summary>受管地砖总数。</summary>
    public int CellCount => Math.Min((int)_config.CellCount, TileGridMapEffectConfig.MaxCells);
    /// <summary>当前已破坏地砖数。</summary>
    public int BrokenCount => _brokenCount;

    /// <summary>查询指定下标地砖是否处于破坏态。</summary>
    public bool IsCellBroken(int cellIndex) =>
        (uint)cellIndex < (uint)CellCount && _isBroken[cellIndex];

    /// <summary>查询指定下标地砖在给定时刻是否处于预告态。</summary>
    public bool IsCellWarning(int cellIndex, float nowSec) =>
        (uint)cellIndex < (uint)CellCount && !_isBroken[cellIndex] && _warnUntilSec[cellIndex] > nowSec;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_warnUntilSec);
        Array.Clear(_isBroken);
        _brokenCount = 0;
        _boundsDirty = false;
        _ownsActiveBounds = false;
        _emitRestoreBoundsOnce = false;
        ResetOrClearArenaModifier();
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (_config.HazardActionId != 0u)
            sink.RegisterOwnedActionId(_config.HazardActionId);
        if (_config.ResetAllOnCastFinishedActionId != 0u)
            sink.RegisterOwnedActionId(_config.ResetAllOnCastFinishedActionId);
    }

    /// <inheritdoc />
    public override void OnMapEffect(in MapEffectEvent mapEffect)
    {
        var count = CellCount;
        var cells = _config.Cells;
        var isBrokenState = ContainsState(_config.BrokenStates, mapEffect.State);
        var isRestoreState = !isBrokenState && ContainsState(_config.RestoreStates, mapEffect.State);
        var isWarnState = !isBrokenState && !isRestoreState && ContainsState(_config.WarnStates, mapEffect.State);
        if (!isBrokenState && !isRestoreState && !isWarnState)
            return;

        for (var i = 0; i < count; i++)
        {
            if (cells[i].MapEffectIndex != mapEffect.Index)
                continue;

            if (isBrokenState)
            {
                if (!_isBroken[i])
                {
                    _isBroken[i] = true;
                    _brokenCount++;
                    _boundsDirty = true;
                }
                _warnUntilSec[i] = 0f;
            }
            else if (isRestoreState)
            {
                if (_isBroken[i])
                {
                    _isBroken[i] = false;
                    _brokenCount--;
                    _boundsDirty = true;
                }
                _warnUntilSec[i] = 0f;
            }
            else
            {
                _warnUntilSec[i] = mapEffect.ObservedAtSec + MathF.Max(0.1f, _config.WarnLeadTimeSec);
            }
        }
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (_config.ResetAllOnCastFinishedActionId == 0u || cast.ActionId != _config.ResetAllOnCastFinishedActionId)
            return;

        Array.Clear(_warnUntilSec);
        Array.Clear(_isBroken);
        _brokenCount = 0;
        _boundsDirty = true;
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        var count = CellCount;
        for (var i = 0; i < count; i++)
        {
            if (_warnUntilSec[i] > 0f && world.NowSec >= _warnUntilSec[i])
                _warnUntilSec[i] = 0f;
        }

        if (_boundsDirty)
            ApplyCurrentBounds();
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (_boundsDirty)
            ApplyCurrentBounds();

        if (_config.ApplyBrokenAsCutouts && (_ownsActiveBounds || _emitRestoreBoundsOnce))
        {
            sink.SetArenaBounds(Module.CurrentBounds);
            _emitRestoreBoundsOnce = false;
        }

        var count = CellCount;
        var cells = _config.Cells;
        var overflowToVoidzone = _brokenCount > ArenaBoundsSpec.MaxCutouts;
        var emitBrokenHazards = _config.EmitBrokenAsVoidzone || !_config.ApplyBrokenAsCutouts || overflowToVoidzone;

        for (var i = 0; i < count; i++)
        {
            var cell = cells[i];
            if (_isBroken[i])
            {
                if (!emitBrokenHazards)
                    continue;
                sink.SubmitHazard(HazardSpec.Rect(
                    originXZ: cell.CenterXZ,
                    facingRad: cell.RotationRad,
                    lengthYalms: cell.HalfHeight,
                    halfWidthYalms: cell.HalfWidth,
                    startSec: world.NowSec,
                    endSec: world.NowSec + PersistentBrokenTileDurationSec,
                    backLengthYalms: cell.HalfHeight,
                    id: VoidzoneIdBase + (uint)i,
                    dangerWeight: 5.0f,
                    actionId: _config.HazardActionId) with { BlocksKnockbackTransit = true });
            }
            else if (_config.EmitWarnAsHazard && _warnUntilSec[i] > world.NowSec)
            {
                var warnStartSec = MathF.Max(world.NowSec, _warnUntilSec[i] - 0.35f);
                sink.SubmitHazard(HazardSpec.Rect(
                    originXZ: cell.CenterXZ,
                    facingRad: cell.RotationRad,
                    lengthYalms: cell.HalfHeight,
                    halfWidthYalms: cell.HalfWidth,
                    startSec: warnStartSec,
                    endSec: _warnUntilSec[i],
                    backLengthYalms: cell.HalfHeight,
                    id: WarnIdBase + (uint)i,
                    dangerWeight: 1.5f,
                    actionId: _config.HazardActionId));
            }
        }
    }

    private void ApplyCurrentBounds()
    {
        _boundsDirty = false;
        if (!_config.ApplyBrokenAsCutouts || _brokenCount <= 0 || _brokenCount > ArenaBoundsSpec.MaxCutouts)
        {
            if (_ownsActiveBounds)
            {
                _ownsActiveBounds = false;
                _emitRestoreBoundsOnce = true;
            }
            ResetOrClearArenaModifier();
            return;
        }

        Span<ArenaCutout> cutouts = stackalloc ArenaCutout[ArenaBoundsSpec.MaxCutouts];
        var k = 0;

        // 保留基础场地既有挖空洞（单洞或 CutoutBuffer16 多洞），避免覆写丢失。
        if (_config.BaseBounds.Shape == ArenaShape.CustomDiff)
        {
            if (_config.BaseBounds.CutoutCount > 0)
            {
                var baseBuf = _config.BaseBounds.Cutouts;
                var baseCount = Math.Min(_config.BaseBounds.CutoutCount, (byte)ArenaBoundsSpec.MaxCutouts);
                for (var b = 0; b < baseCount && k < cutouts.Length; b++)
                    cutouts[k++] = baseBuf[b];
            }
            else if (_config.BaseBounds.CutoutRadiusOrHalfWidth > 0f && k < cutouts.Length)
            {
                cutouts[k++] = _config.BaseBounds.CutoutHalfLength > 0f
                    ? ArenaCutout.Rect(_config.BaseBounds.CutoutCenterXZ, _config.BaseBounds.CutoutRadiusOrHalfWidth, _config.BaseBounds.CutoutHalfLength)
                    : ArenaCutout.Circle(_config.BaseBounds.CutoutCenterXZ, _config.BaseBounds.CutoutRadiusOrHalfWidth);
            }
        }

        var cells = _config.Cells;
        var count = CellCount;
        for (var i = 0; i < count && k < cutouts.Length; i++)
        {
            if (!_isBroken[i])
                continue;
            var cell = cells[i];
            cutouts[k++] = ArenaCutout.Rect(cell.CenterXZ, cell.HalfWidth, cell.HalfHeight, cell.RotationRad);
        }

        var nextBounds = _config.BaseBounds.Shape == ArenaShape.ConvexPolygon
            ? _config.BaseBounds.WithCutouts(cutouts[..k])
            : ArenaBoundsSpec.CustomMultiDiff(
                _config.BaseBounds.CenterXZ,
                _config.BaseBounds.HalfWidthOrRadius,
                _config.BaseBounds.Shape == ArenaShape.Circle ? 0f : _config.BaseBounds.HalfLength,
                cutouts[..k],
                _config.BaseBounds.RotationRad,
                _config.BaseBounds.PlayerEdgeInsetYalms);

        _ownsActiveBounds = true;
        _emitRestoreBoundsOnce = false;
        Module.SetArenaModifier(TileGridArenaModifierId, TileGridArenaModifierPriority, ArenaModifierOp.ReplaceOuter, in nextBounds);
    }

    private void ResetOrClearArenaModifier()
    {
        var baseBounds = _config.BaseBounds;
        var defaultBounds = Module.DefaultBounds;
        if (BoundsHeaderEqual(in baseBounds, in defaultBounds))
            Module.ClearArenaModifier(TileGridArenaModifierId);
        else
            Module.SetArenaModifier(TileGridArenaModifierId, TileGridArenaModifierPriority, ArenaModifierOp.ReplaceOuter, in baseBounds);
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

    private static bool ContainsState(ImmutableArray<uint> states, uint value)
    {
        if (states.IsDefaultOrEmpty)
            return false;
        for (var i = 0; i < states.Length; i++)
        {
            if (states[i] == value)
                return true;
        }
        return false;
    }
}
