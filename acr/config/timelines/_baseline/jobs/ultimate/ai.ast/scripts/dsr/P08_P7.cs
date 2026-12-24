using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Astrologian;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29754, 84086);
        plan.AllowBurstWindow("p7", 84086, 104086);
        plan.AllowBurstWindow("p7", 204086, 224086);

        plan.OnMechanic("p7_28064_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 天龙托尔丹·第一轮三剑一体（交天星交错）", "P7 Trinity (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 天龙托尔丹·第一轮三剑一体（交擢升）", "P7 Trinity (Magical Tankbuster / High) - Exaltation (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28058_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 第一轮十亿核爆剑（连续分摊致命AOE交命运之轮）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28114_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P7 第一轮十亿核爆剑（开启中间学派强化群盾）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 第二轮三剑一体（交天星交错）", "P7 Trinity (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap]")
            .Run(TryCelestialIntersection);

        plan.OnMechanic("p7_28063_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 第二轮三剑一体·二段（交擢升）", "P7 Trinity (Magical Tankbuster / High) - Exaltation (single-target mitigation) [tank swap]")
            .Run(TryExaltation);

        plan.OnMechanic("p7_28115_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .Note("P7 第一轮十亿核爆剑·大AoE（交大宇宙）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Macrocosmos (party damage-revert heal)")
            .Poll(TryMacrocosmos);

        plan.OnMechanic("p7_29454_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 第二轮死亡轮回剑（起手死刑交天星交错）", "P7 Akh Morn's Edge (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [opener, tank swap]")
            .Run(TryCelestialIntersection);

        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 第二轮十亿核爆剑（全屏致命AOE交命运之轮）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation)")
            .Run(TryCollectiveUnconscious);

        plan.OnMechanic("p7_28065_11", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 第三轮三剑一体（交天星交错）", "P7 Trinity (Physical Tankbuster / High) - Celestial Intersection (single-target shield)")
            .Run(TryCelestialIntersection);

        plan.OnMechanic("p7_29453_3", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P7 第三轮死亡轮回剑（连续分摊AOE交中间学派）", "P7 Akh Morn's Edge (Magical Raidwide / Medium) - Neutral Sect (party shield & heal boost)")
            .Run(TryNeutralSect);

        plan.OnMechanic("p7_28055_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 第三轮死亡轮回剑（末段致命死刑交擢升）", "P7 Akh Morn's Edge (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [tank swap, 6 hits]")
            .Run(TryExaltation);

        plan.OnMechanic("p7_28064_15", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 狂暴前第四轮三剑一体（第一段交天星交错）", "P7 Trinity (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield)")
            .Run(TryCelestialIntersection);

        plan.OnMechanic("p7_28064_16", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 狂暴前第四轮三剑一体（第二段交天星交错第二层）", "P7 Trinity (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd();
    }

    private static readonly ActionCatalogKey MacrocosmosKey = new("macrocosmos");
    private static readonly ActionCatalogKey ExaltationKey = new("exaltation");
    private static readonly ActionCatalogKey CelestialIntersectionKey = new("celestial-intersection");
    private static readonly ActionCatalogKey CollectiveUnconsciousKey = new("collective-unconscious");
    private static readonly ActionCatalogKey NeutralSectKey = new("neutral-sect");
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

    private static void TryNeutralSect(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, NeutralSectKey))
            ctx.InvokeCommand("mit.party.neutral_sect");
    }
}
