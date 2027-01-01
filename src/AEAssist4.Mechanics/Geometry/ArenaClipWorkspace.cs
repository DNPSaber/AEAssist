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

    internal readonly Vector2[] UnitCircle64;
    internal readonly Vector2[] UnitCircle36;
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

    /// <summary>初始化固定容量裁切工作区并预计算 CCW 单位圆顶点表。</summary>
    public ArenaClipWorkspace()
    {
        UnitCircle64 = BuildUnitCircle(ArenaShapeClipper.ArenaCircleSegments);
        UnitCircle36 = BuildUnitCircle(ArenaShapeClipper.HazardCircleSegments);
        UnitCircle32 = BuildUnitCircle(ArenaShapeClipper.HoleCircleSegments);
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
