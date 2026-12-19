using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Astrologian;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 47997, 67997);

        plan.OnMechanic("p2_46085_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("彗星后平砍「攻击」(Physical/Low)：天星交错护盾稳血", "P2 Attack (Physical Tankbuster / Low) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致死级全屏「天顶的主宰」(Physical/Lethal)：命运之轮覆盖群体减伤与HOT", "P2 Crown of Arcadia (Physical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46085_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("统治的战舞后平砍「攻击」(Physical/Low)：擢升缓回护坦", "P2 Attack (Physical Tankbuster / Low) - Exaltation (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46107_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("转阶段前高伤AOE「重打击」(Physical/High)：命运之轮覆减伤", "P2 Heavy Weight (Physical Raidwide / High) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
    }
}
