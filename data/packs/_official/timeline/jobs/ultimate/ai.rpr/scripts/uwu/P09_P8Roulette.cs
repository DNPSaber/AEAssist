using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Reaper;

public sealed class P09_P8RouletteScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-wind", "p8-fire", "p8-earth");

        plan.AllowBurstWindow("p8-wind", 0, 6_782);
        plan.AllowBurstWindow("p8-fire", 0, 6_782);
        plan.AllowBurstWindow("p8-earth", 0, 6_782);
    }
}
