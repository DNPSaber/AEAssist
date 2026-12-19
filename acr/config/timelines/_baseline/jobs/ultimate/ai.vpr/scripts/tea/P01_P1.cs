using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Viper;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.AllowBurstWindow("p1", 125_000, 145_000);

        plan.OnMechanic("p1_18808_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 活体液体·起手平A与流体摆动（物理死刑前摇交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [opener, tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 麻将·阿尔法之剑（击退前开亲疏自行）", "P1 Alpha Sword (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18811_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 阶段末期双体平A（高伤物理死刑前交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
