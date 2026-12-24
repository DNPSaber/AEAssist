using System.Numerics;
using Dalamud.Game.ClientState.Objects.Types;

namespace AEAssist4.Framework.MemApi;
// 目标信息 MemApi 接口。

public interface IMemApiTarget
{
    // ── 目标操作 ──────────────────────────────────────────────────────

    /// <summary>设置当前目标</summary>
    void SetTarget(IGameObject? target);
    /// <summary>清除当前目标</summary>
    void ClearTarget();

    /// <summary>当前焦点目标的实体 ObjectId；无焦点目标时为 null。</summary>
    ulong? FocusTargetObjectId => null;

    /// <summary>当前鼠标悬停目标的实体 ObjectId；无悬停目标时为 null。</summary>
    ulong? MouseOverTargetObjectId => null;

    /// <summary>仅在当前硬目标仍匹配指定实体和数据 ID 时清除。未清除或读回不符时返回 false。</summary>
    bool TryClearTarget(ulong objectId, uint dataId);

    /// <summary>
    /// 在框架线程写入硬目标。当前目标须仍与快照相同，候选须仍是同一存活、可选中的敌人。
    /// 找不到、条件已变化或设置后读回不符时返回 false。
    /// </summary>
    bool TrySetHostileTarget(ulong objectId, uint dataId, ulong? expectedCurrentTargetId);

    /// <summary>查询客户端是否允许对该战斗 NPC 使用敌对判定技能。</summary>
    bool CanAttackBattleNpc(IGameObject target);

    /// <summary>查询客户端是否允许对该玩家角色使用敌对判定技能（用于 PvP 敌我区分）。</summary>
    bool CanAttackPlayer(IGameObject target);

    /// <summary>核对身份、存活和可选性后，确认缺少原始敌对标志的战斗 NPC 允许被攻击。</summary>
    bool CanAttackUnflaggedBattleNpc(ulong objectId, uint dataId);

    /// <summary>
    /// 写入选敌规则确认可攻击的机制目标。复核当前目标及候选的身份、战斗 NPC 类型、存活和可选状态。
    /// 找不到、条件已变化或读回不符时返回 false。
    /// </summary>
    bool TrySetMechanicTarget(ulong objectId, uint dataId, ulong? expectedCurrentTargetId);

    /// <summary>
    /// 静默恢复先前保存的目标（如战斗中交互机关后还原原 Boss 或队友目标）；
    /// 仅当当前目标仍为 <paramref name="expectedCurrentTargetId"/> 时执行，避免覆盖用户手动切换的新目标。
    /// </summary>
    bool TryRestoreTarget(ulong objectId, ulong? expectedCurrentTargetId) => false;

    // ── 位置计算 ──────────────────────────────────────────────────────

    /// <summary>目标前方位置</summary>
    Vector3 FrontPosition(IBattleChara? target);
    /// <summary>目标后方位置</summary>
    Vector3 BehindPosition(IBattleChara? target);
    /// <summary>目标侧方位置</summary>
    Vector3 SidePosition(IBattleChara? target);
    /// <summary>距目标最近的攻击位置</summary>
    Vector3 ClosestAttackPosition(IBattleChara? target);
    /// <summary>目标侧翼位置</summary>
    Vector3 FlankPosition(IBattleChara? target);

    // ── 对象查找 ──────────────────────────────────────────────────────

    /// <summary>按数据 ID 查找游戏对象</summary>
    List<IGameObject> FindByDataId(uint dataId);
    /// <summary>按正则名称在范围内查找最近的可选中非战斗 NPC 对象（排除 BattleNpc）。</summary>
    bool TryFindByName(string name, float range, out IGameObject? result);

    // ── 目标判定 ──────────────────────────────────────────────────────

    /// <summary>目标是否处于剧情状态</summary>
    bool InStoryline(IBattleChara? target);
    /// <summary>能否对目标使用指定技能</summary>
    bool CanUseActionOn(IGameObject? target, uint actionId);
    /// <summary>目标是否有身位要求</summary>
    bool HasPositional(IBattleChara? target);
    /// <summary>获取目标护盾百分比</summary>
    uint ShieldPercent(IGameObject? obj);

    // ── 距离 / 身份 ───────────────────────────────────────────────────

    /// <summary>两点之间的距离 (yalms)</summary>
    float DistanceTo(IGameObject? source, IGameObject? target);
    /// <summary>对象到玩家的距离 (yalms)</summary>
    float DistanceToPlayer(IGameObject? obj);
    /// <summary>对象中心到玩家中心的 3D 距离是否在指定范围内 (yalms，不含碰撞箱半径)。</summary>
    bool InRange(IGameObject? obj, float rangeYalms);
    /// <summary>对象是否是玩家</summary>
    bool IsPlayer(IGameObject? obj);
}
