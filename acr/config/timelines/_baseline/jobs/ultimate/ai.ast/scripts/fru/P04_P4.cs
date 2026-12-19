using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Astrologian;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11808, 31808);
        plan.HoldBurstWindow("p4", 104891, 153733);
        plan.AllowBurstWindow("p4", 153733, 160516);
        plan.AllowBurstWindow("p4-end", 0, 10605);

        plan.OnMechanic("p4_40177_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 未来改写·开场双体死刑（交天星交错）", "P4 Attack (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [opener, tank swap, 3 hits]")
            .UseCommand("mit.ally.celestial_intersection");

        plan.OnMechanic("p4_40239_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P4 光与暗的龙诗（全屏致命AOE交中间学派）", "P4 Darklit Dragonsong (Magical Raidwide / Lethal) - Neutral Sect (party shield & heal boost)")
            .Run(TryNeutralSect);

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 真夜舞蹈（双体引导死刑第一段交擢升）", "P4 Somber Dance (Physical Tankbuster / Lethal) - Exaltation (single-target mitigation)")
            .Run(TryExaltation);

        plan.OnMechanic("p4_40285_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 真夜舞蹈（双体引导死刑第二段交天星交错）", "P4 Somber Dance (Physical Tankbuster / Lethal) - Celestial Intersection (single-target shield)")
            .Run(TryCelestialIntersection);

        plan.OnMechanic("p4_40250_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 无尽顿悟（光暗龙诗后致命AOE交命运之轮）", "P4 Morn Afah (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation)")
            .Run(TryCollectiveUnconscious);

        plan.OnMechanic("p4_40298_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .Note("P4 时间结晶（全屏致命AOE交大宇宙）", "P4 Crystallize Time (Magical Raidwide / Lethal) - Macrocosmos (party damage-revert heal)")
            .Poll(TryMacrocosmos);

        plan.OnMechanic("p4_40241_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 时间结晶·圣龙气息（上天阶段死刑交天星交错）", "P4 Longing of the Lost (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection");

        plan.OnMechanic("p4_40289_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 时间结晶·碎灵一击（上天阶段分摊死刑交擢升）", "P4 Spirit Taker (Physical Tankbuster / Medium) - Exaltation (single-target mitigation)")
            .UseCommand("mit.ally.exaltation");

        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 时间结晶·神圣之翼（击退前开沉稳咏唱）", "P4 Hallowed Wings (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_40332_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 时间结晶·神圣之翼（落地前致命AOE交命运之轮）", "P4 Hallowed Wings (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen) [post-retarget]")
            .UseCommand("mit.party.collective_unconscious");

        plan.OnMechanic("p4_40250_2", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P4 无尽顿悟（收尾全屏致命AOE交中间学派）", "P4 Morn Afah (Magical Raidwide / Lethal) - Neutral Sect (party shield & heal boost) [finale]")
            .Run(TryNeutralSect);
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

    private static void TryNeutralSect(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, NeutralSectKey))
            ctx.InvokeCommand("mit.party.neutral_sect");
    }

    private static void TryCollectiveUnconscious(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, CollectiveUnconsciousKey))
            ctx.InvokeCommand("mit.party.collective_unconscious");
    }
}
