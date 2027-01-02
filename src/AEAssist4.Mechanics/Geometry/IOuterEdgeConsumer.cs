using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>危险区合并后真实外轮廓边界线段的零堆分配消费接口（用于外沿抗锯齿羽化）。</summary>
public interface IOuterEdgeConsumer
{
    /// <summary>接收一段按世界 CCW 绕序排列的真实外轮廓线段及其填充颜色（右侧法线指向多边形外侧）。</summary>
    void AcceptOuterEdge(Vector2 worldStart, Vector2 worldEnd, uint color);
}
