namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 宿主自身状态控制接口：供 ACR 包请求取消本地玩家身上可手动取消的状态
/// （等价于游戏内右键点击状态图标或 <c>/statusoff</c> 宏）。
/// 只作用于本地玩家自身，不提交动作；不可取消的状态由游戏原生检查拒绝。
/// </summary>
public interface IOwnStatusControl
{
    /// <summary>取消本地玩家身上指定状态；状态不存在或不可取消时返回 false。</summary>
    bool CancelOwnStatus(uint statusId);
}
