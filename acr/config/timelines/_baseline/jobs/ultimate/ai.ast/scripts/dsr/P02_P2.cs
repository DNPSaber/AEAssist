using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Astrologian;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 73845, 93845);

        plan.OnMechanic("p2_26382_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 堕天龙炎冲·黑暗高跳（交天星交错）", "P2 Dark High Jump (Physical Tankbuster / Medium) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_26388_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 暴君之瞳（第二发全屏致命AOE交命运之轮）", "P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_26416_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 四塔后平A死刑（交天星交错）", "P2 attack (Magical Tankbuster / Medium) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 追魂炮（大死刑分摊交擢升）", "P2 Soul Tether (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_26416_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 绝命怒嚎前平A死刑（交天星交错）", "P2 attack (Magical Tankbuster / Low) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
