using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Machinist;

public sealed class P09_P8RouletteScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-wind", "p8-fire", "p8-earth");

        plan.AllowBurstWindow("p8-wind", 0, 1_782);
        plan.AllowBurstWindow("p8-fire", 0, 1_782);
        plan.AllowBurstWindow("p8-earth", 0, 1_782);
    }
}
