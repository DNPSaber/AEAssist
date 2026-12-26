using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Reaper;

public sealed class P07_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 10_606, 18_606);
        plan.AllowBurstWindow("p5", 70_606, 78_606);
        plan.AllowBurstWindow("p5", 90_776, 110_776);
        plan.AllowBurstWindow("p5", 130_606, 138_606);
        plan.AllowBurstWindow("p5", 190_606, 198_606);
        plan.AllowBurstWindow("p5", 210_776, 230_776);
        plan.AllowBurstWindow("p5", 250_606, 258_606);
    }
}
