namespace AEAssist4.Jobs.Bard;

/// <summary>
/// 诗人职业事实的唯一事实源：GCD、战歌、DoT 时长与基础威力常量。
/// 数值核对 <c>docs/ffxiv-brd-pve.md</c> 与世界侧 <c>BardActionTable</c>。
/// </summary>
public static class BardJobFacts
{
    /// <summary>GCD 槽长。出处：官方 "2.5s 基础" 复唱（技能速度另算）。</summary>
    public const long GcdSlotMs = 2_500L;
    /// <summary>光明神的最终乐章的冷却时间，单位为毫秒。</summary>
    public const int RadiantFinaleRecastMs = 110_000;

    /// <summary>一首歌的自然时长。出处：官方 "各持续 45s"。</summary>
    public const long SongDurationMs = 45_000L;

    /// <summary>歌周期的长度。出处：三首歌复唱各 120s。</summary>
    public const long SongCycleMs = 120_000L;

    /// <summary>DoT 一跳的间隔。出处：官方 DoT 每 3s 结算。</summary>
    public const long DotTickMs = 3_000L;

    /// <summary>一条 DoT 的完整时长。出处：官方烈毒咬箭 / 狂风蚀箭 45s。</summary>
    public const long DotDurationMs = 45_000L;

    /// <summary>满覆盖跳数。出处：45s ÷ 3s = 15。</summary>
    public const int DotFullTicks = 15;

    /// <summary>烈毒咬箭（Caustic Bite）单跳威力。</summary>
    public const float CausticTickPotency = 20f;

    /// <summary>狂风蚀箭（Stormbite）单跳威力。</summary>
    public const float StormTickPotency = 25f;

    /// <summary>伶牙俐齿（Iron Jaws）本体威力。</summary>
    public const float IronJawsBasePotency = 100f;

    /// <summary>烈毒咬箭本体威力。</summary>
    public const float CausticBiteBasePotency = 150f;

    /// <summary>狂风蚀箭本体威力。</summary>
    public const float StormbiteBasePotency = 100f;

    /// <summary>诗人职业动作与量谱事实稳定哈希。</summary>
    public const string FactsHash = "a822ce6ffe949d62957709048e3dcc2ad2e9e301146146719fe63eae1e4d3f97";

    /// <summary>根据当前职业动作和伤害修正重新计算事实哈希。</summary>
    public static string ComputeFactsHash()
    {
        var world = new BardJobWorld();
        return JobFactsHasher.ComputeHash(
            typeof(BardJobFacts),
            damageModifiers: world.DamageModifiers,
            actionsForLevel: world.ActionsForLevel);
    }
}
