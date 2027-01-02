using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 预分配的场地几何裁切复用工作区（实例级持有，热路径零堆分配，禁止静态可变共享）。
/// </summary>
public sealed class ArenaClipWorkspace
{
    /// <summary>单个工作区缓冲可容纳的最大多边形顶点数。</summary>
    public const int MaxPolygonVertices = 128;

    private const int InitialStackFrames = 512;
    private const int InitialStackVertices = 8192;
    private const int InitialHoleAabbCapacity = 64;
    internal const int MaxCoveredPolygons = 256;
    private const int InitialCoveredVertices = 6144;
    private const int InitialUnionStackFrames = 256;
    private const int InitialUnionStackVertices = 4096;

    internal readonly Vector2[] UnitCircle64;
    internal readonly Vector2[] UnitCircleHazard;
    internal readonly Vector2[] UnitCircle32;

    internal readonly Vector2[] TempA = new Vector2[MaxPolygonVertices];
    internal readonly Vector2[] TempB = new Vector2[MaxPolygonVertices];
    internal readonly Vector2[] TempC = new Vector2[MaxPolygonVertices];
    internal readonly Vector2[] Subject = new Vector2[MaxPolygonVertices];
    internal readonly Vector2[] ClipPoly = new Vector2[MaxPolygonVertices];
    internal readonly Vector2[] ActivePoly = new Vector2[MaxPolygonVertices];
    internal readonly Vector2[] RemA = new Vector2[MaxPolygonVertices];
    internal readonly Vector2[] RemB = new Vector2[MaxPolygonVertices];
    internal readonly Vector2[] CutOut = new Vector2[MaxPolygonVertices];

    // 危险区增量并集专用缓冲与栈，与场地孔洞栈隔离以支持在 ClipHazard 回调内安全重入。
    internal readonly Vector2[] UnionActivePoly = new Vector2[MaxPolygonVertices];
    internal readonly Vector2[] UnionRemA = new Vector2[MaxPolygonVertices];
    internal readonly Vector2[] UnionRemB = new Vector2[MaxPolygonVertices];
    internal readonly Vector2[] UnionCutOut = new Vector2[MaxPolygonVertices];

    internal readonly Vector2[] RingOuter = new Vector2[ArenaShapeClipper.HazardCircleSegments + 1];
    internal readonly Vector2[] RingInner = new Vector2[ArenaShapeClipper.HazardCircleSegments + 1];

    internal Vector2[] HoleAabbMin = new Vector2[InitialHoleAabbCapacity];
    internal Vector2[] HoleAabbMax = new Vector2[InitialHoleAabbCapacity];

    private Vector2[] _stackVerts = new Vector2[InitialStackVertices];
    private int[] _stackOffsets = new int[InitialStackFrames];
    private int[] _stackCounts = new int[InitialStackFrames];
    private int[] _stackNextHole = new int[InitialStackFrames];
    private int _stackCount;
    private int _stackVertCount;

    private Vector2[] _covVerts = new Vector2[InitialCoveredVertices];
    private readonly int[] _covOffsets = new int[MaxCoveredPolygons];
    private readonly int[] _covCounts = new int[MaxCoveredPolygons];
    private readonly int[] _covGroupIds = new int[MaxCoveredPolygons];
    private readonly uint[] _covColors = new uint[MaxCoveredPolygons];
    internal readonly Vector2[] CoveredMin = new Vector2[MaxCoveredPolygons];
    internal readonly Vector2[] CoveredMax = new Vector2[MaxCoveredPolygons];
    internal int CoveredCount;
    private int _covVertCount;

    private Vector2[] _unionStackVerts = new Vector2[InitialUnionStackVertices];
    private int[] _unionStackOffsets = new int[InitialUnionStackFrames];
    private int[] _unionStackCounts = new int[InitialUnionStackFrames];
    private int[] _unionStackNextCov = new int[InitialUnionStackFrames];
    private int _unionStackCount;
    private int _unionStackVertCount;

    /// <summary>初始化固定容量裁切工作区并预计算 CCW 单位圆顶点表。</summary>
    public ArenaClipWorkspace()
    {
        UnitCircle64 = BuildUnitCircle(ArenaShapeClipper.ArenaCircleSegments);
        UnitCircleHazard = BuildUnitCircle(ArenaShapeClipper.HazardCircleSegments);
        UnitCircle32 = BuildUnitCircle(ArenaShapeClipper.HoleCircleSegments);
    }

    /// <summary>清空本帧已覆盖危险区凸片池。</summary>
    public void ResetCovered()
    {
        CoveredCount = 0;
        _covVertCount = 0;
    }

    internal void ResetUnionStack()
    {
        _unionStackCount = 0;
        _unionStackVertCount = 0;
    }

    internal int GetCoveredGroupId(int index) => _covGroupIds[index];

    internal uint GetCoveredColor(int index) => _covColors[index];

    internal ReadOnlySpan<Vector2> GetCoveredPolygon(int index)
        => _covVerts.AsSpan(_covOffsets[index], _covCounts[index]);

    internal void TryAddCovered(ReadOnlySpan<Vector2> poly, Vector2 min, Vector2 max, int groupId, uint color = 0u)
    {
        if (CoveredCount >= MaxCoveredPolygons || poly.Length < 3)
            return;

        var len = Math.Min(poly.Length, MaxPolygonVertices);
        if (_covVertCount + len > _covVerts.Length)
        {
            var newCap = _covVerts.Length;
            while (newCap < _covVertCount + len)
                newCap *= 2;
            Array.Resize(ref _covVerts, newCap);
        }

        poly[..len].CopyTo(_covVerts.AsSpan(_covVertCount, len));
        _covOffsets[CoveredCount] = _covVertCount;
        _covCounts[CoveredCount] = len;
        _covGroupIds[CoveredCount] = groupId;
        _covColors[CoveredCount] = color;
        CoveredMin[CoveredCount] = min;
        CoveredMax[CoveredCount] = max;
        CoveredCount++;
        _covVertCount += len;
    }

    internal void PushUnionStack(ReadOnlySpan<Vector2> poly, int nextCovIndex)
    {
        if (poly.Length < 3)
            return;

        var len = Math.Min(poly.Length, MaxPolygonVertices);
        if (_unionStackCount >= _unionStackOffsets.Length)
        {
            var newFrames = _unionStackOffsets.Length * 2;
            Array.Resize(ref _unionStackOffsets, newFrames);
            Array.Resize(ref _unionStackCounts, newFrames);
            Array.Resize(ref _unionStackNextCov, newFrames);
        }

        if (_unionStackVertCount + len > _unionStackVerts.Length)
        {
            var newCap = _unionStackVerts.Length;
            while (newCap < _unionStackVertCount + len)
                newCap *= 2;
            Array.Resize(ref _unionStackVerts, newCap);
        }

        poly[..len].CopyTo(_unionStackVerts.AsSpan(_unionStackVertCount, len));
        _unionStackOffsets[_unionStackCount] = _unionStackVertCount;
        _unionStackCounts[_unionStackCount] = len;
        _unionStackNextCov[_unionStackCount] = nextCovIndex;
        _unionStackCount++;
        _unionStackVertCount += len;
    }

    internal bool TryPopUnionStack(Vector2[] dst, out int count, out int nextCovIndex)
    {
        if (_unionStackCount == 0)
        {
            count = 0;
            nextCovIndex = 0;
            return false;
        }

        _unionStackCount--;
        var offset = _unionStackOffsets[_unionStackCount];
        count = _unionStackCounts[_unionStackCount];
        nextCovIndex = _unionStackNextCov[_unionStackCount];
        _unionStackVerts.AsSpan(offset, count).CopyTo(dst);
        _unionStackVertCount = offset;
        return true;
    }

    internal void ResetStack()
    {
        _stackCount = 0;
        _stackVertCount = 0;
    }

    internal void EnsureHoleAabbCapacity(int count)
    {
        if (count <= HoleAabbMin.Length)
            return;

        var newCap = HoleAabbMin.Length;
        while (newCap < count)
            newCap *= 2;
        Array.Resize(ref HoleAabbMin, newCap);
        Array.Resize(ref HoleAabbMax, newCap);
    }

    internal void PushStack(ReadOnlySpan<Vector2> poly, int nextHoleIndex)
    {
        if (poly.Length < 3)
            return;

        var len = Math.Min(poly.Length, MaxPolygonVertices);
        if (_stackCount >= _stackOffsets.Length)
        {
            var newFrames = _stackOffsets.Length * 2;
            Array.Resize(ref _stackOffsets, newFrames);
            Array.Resize(ref _stackCounts, newFrames);
            Array.Resize(ref _stackNextHole, newFrames);
        }

        if (_stackVertCount + len > _stackVerts.Length)
        {
            var newCap = _stackVerts.Length;
            while (newCap < _stackVertCount + len)
                newCap *= 2;
            Array.Resize(ref _stackVerts, newCap);
        }

        poly[..len].CopyTo(_stackVerts.AsSpan(_stackVertCount, len));
        _stackOffsets[_stackCount] = _stackVertCount;
        _stackCounts[_stackCount] = len;
        _stackNextHole[_stackCount] = nextHoleIndex;
        _stackCount++;
        _stackVertCount += len;
    }

    internal bool TryPopStack(Vector2[] dst, out int count, out int nextHoleIndex)
    {
        if (_stackCount == 0)
        {
            count = 0;
            nextHoleIndex = 0;
            return false;
        }

        _stackCount--;
        var offset = _stackOffsets[_stackCount];
        count = _stackCounts[_stackCount];
        nextHoleIndex = _stackNextHole[_stackCount];
        _stackVerts.AsSpan(offset, count).CopyTo(dst);
        _stackVertCount = offset;
        return true;
    }

    private static Vector2[] BuildUnitCircle(int segments)
    {
        var table = new Vector2[segments];
        var step = MathF.Tau / segments;
        for (var i = 0; i < segments; i++)
        {
            var (sin, cos) = MathF.SinCos(i * step);
            table[i] = new Vector2(cos, sin);
        }
        return table;
    }
}
