using Dalamud.Game.ClientState.Objects.Types;

namespace AEAssist4.Framework.MemApi;
// 战斗状态 MemApi 接口。

public interface IMemApiCombat
{
    // ── GCD ──────────────────────────────────────────────────────────

    /// <summary>上一个 GCD 剩余时间 (ms)</summary>
    float LastGcdRemainingMs();

    // ── 身位 ─────────────────────────────────────────────────────────

    /// <summary>是否在目标背后</summary>
    bool IsBehind(IBattleChara? target);
    /// <summary>是否在目标正面</summary>
    bool IsFront(IBattleChara? target);
    /// <summary>是否在目标侧翼</summary>
    bool IsFlanking(IBattleChara? target);

    // ── 移动 ─────────────────────────────────────────────────────────

    /// <summary>角色是否在移动。**读不到报 <c>null</c>（未知），不报 <c>false</c>**——
    /// <c>false</c> 在别处意味着"可以放技能"，用它顶替"没读到"是个乐观值（约定 6/7）。
    /// 目标槽位 <c>PlayerSnapshot.IsMoving</c> 本来就是 <c>bool?</c>，未知直接传得下去。</summary>
    bool? IsMoving();
    /// <summary>设置角色朝向 (弧度)</summary>
    void SetRotation(float rotation);
    /// <summary>面向目标</summary>
    void FaceTarget(IBattleChara? target);
    /// <summary>背对目标</summary>
    void FaceAwayFromTarget(IBattleChara? target);

    // ── HP ───────────────────────────────────────────────────────────

    /// <summary>当前血量百分比 (0~1)</summary>
    float CurrentHpPercent(IBattleChara? chara);

    // ── 目标 / 职能 / 分类 ───────────────────────────────────────────

    /// <summary>是否可选中</summary>
    bool IsTargetable(ICharacter? chara);
    /// <summary>获取职业职能 ID (1=T 2=近战 3=远程 4=治疗 5=法系)</summary>
    byte Role(ICharacter? chara);
    /// <summary>是否是 Boss（三条判据：训练假人的 NameId / <c>BNpcBase.Rank</c> 2 或 6 / 血量 ≥ 玩家 20 倍）。
    /// 训练假人算 Boss——它就是要被打的那个目标。传 <c>null</c> 报 <c>false</c>。</summary>
    bool IsBoss(IBattleChara? chara);
    /// <summary>是否是训练假人（NameId 541）。与 <see cref="IsBoss"/> 是两件事：假人是 Boss，
    /// 但 Boss 不都是假人。传 <c>null</c> 报 <c>false</c>；要区分"读不到"的调用方自己带可空标志
    /// （帧侧 <c>EntitySnapshot.IsDummy</c> 就是 <c>bool?</c>）。</summary>
    bool IsDummy(IBattleChara? chara);
}
