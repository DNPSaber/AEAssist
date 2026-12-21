using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.BlackMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);

        // 天顶的主宰为物理全屏 AOE，昏乱仅 -5% 不划算；开场 0s 开启魔罩可同步覆盖 10.9s 的天顶的主宰
    }
}
