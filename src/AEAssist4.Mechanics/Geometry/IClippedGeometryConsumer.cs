using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>接收经场地裁切后的世界坐标凸多边形填充片与轮廓线段的零分配回调接口。</summary>
public interface IClippedGeometryConsumer
{
    /// <summary>接收一个位于场地内部的世界坐标 CCW 凸多边形（顶点数不少于 3）。</summary>
    void AcceptConvexFill(ReadOnlySpan<Vector2> worldPolygon);

    /// <summary>接收一条位于场地内部的世界坐标轮廓线段。</summary>
    void AcceptStrokeSegment(Vector2 worldStart, Vector2 worldEnd);
}
