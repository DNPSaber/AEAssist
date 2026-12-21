namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>框架提供的群体攻击（AoE）控制，可作为 mutation 绑定目标或时间轴设置动作。</summary>
public static class FrameworkAoe
{
    /// <summary>启用自动群体攻击（AoE）动作。</summary>
    public const string Enable = "aoe.on";

    /// <summary>暂缓/禁用自动群体攻击（AoE）动作。</summary>
    public const string Disable = "aoe.off";

    /// <summary>判断给定变更键是否属于框架群体攻击控制。</summary>
    public static bool IsMutation(string key) => key is Enable or Disable;
}
