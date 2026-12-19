using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Astrologian;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 38705);

        plan.OnMechanic("p5_33196_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 德尔塔·开场太阳射线（双T死刑交擢升）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [opener, tank swap]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 德尔塔·第二段太阳射线（双T死刑交天星交错）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31745_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 德尔塔·射线后平A死刑（交天星交错第二层）", "P5 Attack (Physical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .Note("P5 代码：＊能＊（德尔塔）（全屏致命AOE交大宇宙）", "P5 Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Macrocosmos (party damage-revert heal)")
            .Poll(TryMacrocosmos);

        plan.OnMechanic("p5_31587_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 德尔塔·补丁（上天连续拉线交命运之轮）", "P5 Patch (Magical Multi-Hit / Medium) - Collective Unconscious (party mitigation & regen) [4 hits]")
            .UseCommand("mit.party.collective_unconscious");

        plan.OnMechanic("p5_31528_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 德尔塔·盾连击S（点名死刑交天星交错）", "P5 Beyond Defense (Physical Tankbuster / Medium) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection");

        plan.OnMechanic("p5_33196_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 德尔塔后·太阳射线（第一段死刑交擢升）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_31489_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 德尔塔后·太阳射线（第二段死刑交天星交错）", "P5 Solar Ray (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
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
