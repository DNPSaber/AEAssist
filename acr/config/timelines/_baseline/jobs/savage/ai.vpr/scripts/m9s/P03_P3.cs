using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Viper;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 37091, 45091);
        plan.AllowBurstWindow("p3", 97091, 117091);

        plan.OnMechanic("p3_48039_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (TankBuster/Low) - 物理三连死刑，牵制过渡并预留P4掉落CD", "P3 Attack (Physical Tankbuster / Low) - Feint (party physical mitigation) [3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
