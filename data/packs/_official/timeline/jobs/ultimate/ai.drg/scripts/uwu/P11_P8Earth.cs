using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Dragoon;

public sealed class P11_P8EarthScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p8-earth");

        plan.AllowBurstWindow("p8-earth", 0, 6782);
    }
}
