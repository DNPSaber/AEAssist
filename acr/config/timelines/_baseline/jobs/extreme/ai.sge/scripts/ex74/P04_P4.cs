using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Sage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 0, 10088);

        plan.OnMechanic("p4_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打前两段（MultiHit/Medium）：提前开启智慧之爱加强后续团血恢复", "P4 Derailment Siege (Physical Multi-Hit / Medium) - Philosophia (party healing boost & HoT) [2 hits]")
            .UseCommand("mit.party.philosophia")
            .Confirm("philosophia", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打尾段（Raidwide/High）：开启坚角清汁覆盖高伤全屏AOE", "P4 Derailment Siege (Physical Raidwide / High) - Kerachole (party 10% mitigation & regen) [finale]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p4_45716_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨阶段连续平A（TankBuster/Low）：施放混合提升主坦受疗量", "P4 unknown_b294 (Magical Tankbuster / Low) - Krasis (single-target healing boost) [2 hits]")
            .UseCommand("mit.ally.krasis");
        plan.OnMechanic("p4_45715_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 末段雷电爆发（TankBuster/Lethal）：白牛清汁单减应对致死死刑", "P4 Lightning Burst (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
    }
}
