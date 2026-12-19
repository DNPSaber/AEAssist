using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Astrologian;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 23384);
        plan.AllowBurstWindow("p2", 123384, 139313);

        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 双体·太阳射线（双T死刑第一目标交天星交错）", "P2 Solar Ray (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection");

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 双体·太阳射线（双T死刑第二目标交天星交错第二层）", "P2 Solar Ray (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection");

        plan.OnMechanic("p2_31742_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 双体联动后平A死刑（男性体交天星交错）", "P2 Attack (Physical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31743_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 双体联动后平A死刑（女性体交擢升）", "P2 Attack (Magical Tankbuster / High) - Exaltation (single-target mitigation) [tank swap, 5 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31528_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 盾连击S（二运分摊前死刑交天星交错）", "P2 Beyond Defense (Physical Tankbuster / Low) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .Note("P2 欧米茄陨石流星（连击分摊大伤害交大宇宙）", "P2 Optimized Meteor (Magical Multi-Hit / Lethal) - Macrocosmos (party damage-revert heal) [3 hits]")
            .Poll(TryMacrocosmos);

        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 宇宙记忆（转场致命全屏AOE交命运之轮）", "P2 Cosmo Memory (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen) [intermission]")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
    }

    private static readonly ActionCatalogKey MacrocosmosKey = new("macrocosmos");
    private const uint MacrocosmosStatusId = 2718u;

    private static bool TryMacrocosmos(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.AoeDisabled
            || FrameQuery.HasOwnedStatus(in frame, MacrocosmosStatusId)
            || !FrameQuery.ActionReadyForExplicitTarget(in frame, MacrocosmosKey))
        {
            return false;
        }

        ctx.InvokeCommand("mit.party.macrocosmos");
        return true;
    }
}
