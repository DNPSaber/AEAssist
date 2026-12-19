using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.BlackMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);

        // 天顶的主宰为物理全屏 AOE，昏乱仅 -5% 不划算；开场 0s 开启魔罩可同步覆盖 10.9s 的天顶的主宰
        plan.OnMechanic("p1_46085_1", TimelineAnchor.Impact, leadMs: 764, windowMs: 2000)
            .Note("攻击/天顶的主宰：开场提前开启魔罩（20s 盾）同步覆盖开场死刑与首轮物理全屏 AOE", "P1 Attack (Physical Tankbuster / High) - Manaward (personal shield) [opener, tank swap, 2 hits]")
            .UseCommand("mit.self.manaward");
    }
}
