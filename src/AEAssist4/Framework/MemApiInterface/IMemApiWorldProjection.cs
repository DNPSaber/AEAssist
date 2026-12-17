namespace AEAssist4.Framework.MemApi;

// 框架线程上的活动相机投影。
public interface IMemApiWorldProjection
{
    /// <summary>读取当帧相机矩阵和视口尺寸，相机不可用时返回 false。</summary>
    bool TryGetProjection(out WorldProjection projection);
}
