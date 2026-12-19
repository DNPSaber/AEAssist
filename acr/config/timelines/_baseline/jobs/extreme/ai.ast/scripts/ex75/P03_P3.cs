using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Astrologian;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 12625);
        plan.AllowBurstWindow("p3", 112625, 132625);

        plan.OnMechanic("p3_49937_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("死刑平A (TankBuster/Low) · 耀星威光单保", "P3 Attack (Magical Tankbuster / Low) - Exaltation (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("至高无上 (Raidwide/High) · 命运之轮团减（兼容分支入口）", "P3 Almagest (Magical Raidwide / High) - Collective Unconscious (party mitigation & regen) [slow-kill branch]")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("死刑平A (TankBuster/Low) · 天星交错单保", "P3 Attack (Magical Tankbuster / Low) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50046_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("暗影神圣 (Raidwide/High) · 中间学派盾疗团减", "P3 Shrouded Holy (Magical Raidwide / High) - Neutral Sect (party shield & healing boost) [2 hits]")
            .UseCommand("mit.party.neutral_sect")
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("死刑平A (TankBuster/Low) · 天星交错单保", "P3 Attack (Magical Tankbuster / Low) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("回归重波动 (Raidwide/Lethal) · 命运之轮团减", "P3 Great Return to Nothing (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("死刑平A (TankBuster/Medium) · 耀星威光单保", "P3 Attack (Magical Tankbuster / Medium) - Exaltation (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强爆炸 (TankBuster/Medium) · 天星交错单保", "P3 Violent Burst (Magical Tankbuster / Medium) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49972_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("至高无上 (Raidwide/High) · 命运之轮团减", "P3 Almagest (Magical Raidwide / High) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
    }
}
