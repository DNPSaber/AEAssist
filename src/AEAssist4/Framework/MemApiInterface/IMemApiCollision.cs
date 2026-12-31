using System.Numerics;

namespace AEAssist4.Framework.MemApi;

/// <summary>世界物理碰撞射线命中结果（世界坐标、单位法线、命中距离与材质掩码）。</summary>
public readonly record struct CollisionRaycastHit(Vector3 Point, Vector3 Normal, float Distance, ulong MaterialFlags);

/// <summary>封装世界物理背景碰撞（BGCollision）射线探测的 MemApi 接口，仅主框架线程只读查询。</summary>
public interface IMemApiCollision
{
    /// <summary>物理碰撞模块当前是否可用（未销毁、未退出且场景加载完成）；不可读或脱离游戏进程时返回 false。</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// 发射单条世界几何射线。模块不可用、输入含非有限值、方向为零向量、<paramref name="maxDistance"/> 非正或未命中时返回 false 且 <paramref name="hit"/> 为 default。
    /// </summary>
    bool TryRaycast(Vector3 origin, Vector3 direction, float maxDistance, out CollisionRaycastHit hit);

    /// <summary>
    /// 从目标 XZ 上方 <paramref name="probeUpYalms"/> 处垂直向下探测地面，并校验法线坡度与垂直高度窗（防止破洞误打到下方装饰贴图）。
    /// 模块不可用、输入非法、未命中、坡度过陡或高度超出窗口时返回 false 且 <paramref name="hit"/> 为 default。
    /// </summary>
    bool TryProbeFloor(
        Vector2 worldXZ,
        float referenceY,
        out CollisionRaycastHit hit,
        float probeUpYalms = 1.5f,
        float maxDropYalms = 4.0f,
        float minNormalY = 0.7f);

    /// <summary>
    /// 沿腰高水平射线检测两邻格之间是否存在空气墙或竖直实体障碍（命中距离小于线段长度减 0.05y 且法线竖直分量绝对值小于 0.7）。
    /// 模块不可用、输入非法、距离过短或无阻挡命中时返回 false 且 <paramref name="hit"/> 为 default。
    /// </summary>
    bool TryProbeHorizontalBarrier(
        Vector2 fromXZ,
        Vector2 toXZ,
        float referenceY,
        out CollisionRaycastHit hit,
        float waistHeightYalms = 0.9f);

    /// <summary>
    /// 使用视线遮挡碰撞掩码（0x4000，区别于角色实体掩码 0x2800/0x2000）检测两点间是否存在直线视线。
    /// 直接在给定三维端点间发射射线（调用方若传入角色脚底坐标，须先抬升至眼高/胸高以免擦碰地面 0x4000 碰撞面）。
    /// 模块不可用或输入非法时返回 false；无阻挡命中时返回 true。
    /// </summary>
    bool HasLineOfSight(Vector3 from, Vector3 to) => false;
}
