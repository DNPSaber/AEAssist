using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Astrologian;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 10605);
        plan.AllowBurstWindow("p5", 113217, 133217);
        plan.AllowBurstWindow("p5", 233217, 253217);
        plan.AllowBurstWindow("p5", 353217, 363552);

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第一轮双T死刑交擢升）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Exaltation (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_39880_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第一轮双T死刑交天星交错）", "P5 Wings Dark and Light (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [tank swap]")
            .Run(TryCelestialIntersection);

        plan.OnMechanic("p5_40314_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第一轮第二击死刑交天星交错第二层）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [tank swap]")
            .Run(TryCelestialIntersection);

        plan.OnMechanic("p5_40326_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 潘多拉魔盒（全屏致命AOE交命运之轮）", "P5 Pandora's Box (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .Note("P5 第二轮光尘之剑（踩塔全屏致命AOE交大宇宙）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Macrocosmos (party damage-revert heal)")
            .Poll(TryMacrocosmos);

        plan.OnMechanic("p5_40312_2", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P5 第二轮死亡轮回（连续分摊致命AOE交中间学派）", "P5 Akh Morn (Magical Raidwide / Lethal) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第二轮双T死刑交擢升）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Exaltation (single-target mitigation) [tank swap]")
            .Run(TryExaltation);

        plan.OnMechanic("p5_39880_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第二轮双T死刑交天星交错）", "P5 Wings Dark and Light (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [tank swap]")
            .Run(TryCelestialIntersection);

        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第三轮光尘之剑（全屏致命AOE交命运之轮）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Collective Unconscious (party mitigation)")
            .Run(TryCollectiveUnconscious);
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
