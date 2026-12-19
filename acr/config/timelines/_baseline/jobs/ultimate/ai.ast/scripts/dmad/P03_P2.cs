using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Astrologian;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 45917, 65917);
        plan.AllowBurstWindow("p2", 165917, 168746);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 终末双腕（开场双T死刑交擢升）", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Exaltation (single-target mitigation) [opener]")
            .Run(TryExaltation);

        plan.OnMechanic("p2_49746_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 终末双腕后平A死刑（交天星交错）", "P2 Attack (Physical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap, 3 hits]")
            .Run(TryCelestialIntersection);

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P2 遗弃末世（全屏致命AOE交中间学派）", "P2 Forsaken (Magical Raidwide / Lethal) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47833_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 过去终结（全队分摊多段伤害交命运之轮）", "P2 Past's End (Magical Multi-Hit / High) - Collective Unconscious (party mitigation & regen) [5 hits]")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47831_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 过去终结（死刑段交天星交错）", "P2 Past's End (Magical Tankbuster / High) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47832_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .Note("P2 未来终结（全队分摊多段伤害交大宇宙）", "P2 Future's End (Magical Multi-Hit / High) - Macrocosmos (party damage-revert heal) [5 hits]")
            .Poll(TryMacrocosmos);

        plan.OnMechanic("p2_47810_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 咏唱危机·波动（死刑交擢升）", "P2 Spellwave (Magical Tankbuster / High) - Exaltation (single-target mitigation) [2 hits]")
            .Run(TryExaltation);

        plan.OnMechanic("p2_47810_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 咏唱危机·波动（下一轮死刑交天星交错）", "P2 Spellwave (Magical Tankbuster / High) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 制裁之光（全屏致命AOE交命运之轮）", "P2 Light of Judgment (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation)")
            .Run(TryCollectiveUnconscious);

        plan.OnMechanic("p2_49746_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 破坏之翼前平A死刑（交天星交错）", "P2 Attack (Physical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 破坏之翼（大死刑交擢升）", "P2 Wings of Destruction (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 终末双腕（收尾双T死刑交天星交错）", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [finale]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }

    private static readonly ActionCatalogKey MacrocosmosKey = new("macrocosmos");
    private static readonly ActionCatalogKey ExaltationKey = new("exaltation");
    private static readonly ActionCatalogKey CelestialIntersectionKey = new("celestial-intersection");
    private static readonly ActionCatalogKey CollectiveUnconsciousKey = new("collective-unconscious");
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

    private static void TryExaltation(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, ExaltationKey))
            ctx.InvokeCommand("mit.ally.exaltation");
    }

    private static void TryCelestialIntersection(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, CelestialIntersectionKey))
            ctx.InvokeCommand("mit.ally.celestial_intersection");
    }

    private static void TryCollectiveUnconscious(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, CollectiveUnconsciousKey))
            ctx.InvokeCommand("mit.party.collective_unconscious");
    }
}
