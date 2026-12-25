namespace AEAssist4.Framework.MemApi;

// 本地玩家自身状态 MemApi 接口。
// 状态的详细查询统一走每帧的 StatusSnapshot 与 FrameQuery；本接口只暴露写操作。
public interface IMemApiStatus
{
    /// <summary>
    /// 取消本地玩家身上指定状态（等价于 <c>/statusoff</c>）。
    /// 状态不存在、不可手动取消或原生函数不可用时返回 false。
    /// </summary>
    bool CancelOwnStatus(uint statusId);
}
