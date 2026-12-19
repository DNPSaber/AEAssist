using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Viper;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.AllowBurstWindow("p1", 65_000, 67_148);

        plan.OnMechanic("p1", "p1_45670_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 超增压急行（第一次击退前开亲疏自行）", "P1 Dead Man's Express (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 无控急行（上天前致命物理AOE交牵制）", "P1 Unlimited Express (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
