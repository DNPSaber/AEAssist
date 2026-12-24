using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Astrologian;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73398, 93398);
        plan.AllowBurstWindow("p4", 193398, 213398);

        plan.OnMechanic("p4_47858_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 开场全屏AOE（交命运之轮）", "P4 _rsv_47858_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / High) - Collective Unconscious (party mitigation & regen) [opener]")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 第一轮点名死刑（主目标交擢升）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation)")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 第一轮点名死刑（副目标交天星交错）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47861_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 单独致命死刑（交天星交错第二层）", "P4 _rsv_47861_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P4 连续分摊致命伤害（交中间学派）", "P4 _rsv_47864_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Neutral Sect (party shield & healing boost) [8 hits]")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 第二轮点名死刑（主目标交天星交错）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 第二轮点名死刑（副目标交擢升）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation)")
            .Run(TryExaltation);

        plan.OnMechanic("p4_47850_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 全屏致命AOE（交命运之轮）", "P4 _rsv_47850_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 第三轮点名死刑（主目标交天星交错）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 第三轮点名死刑（副目标交天星交错第二层）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .Note("P4 分摊连续AOE（交大宇宙）", "P4 _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Macrocosmos (party damage-revert heal) [3 hits]")
            .Poll(TryMacrocosmos);

        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 第四轮点名死刑（主目标交擢升）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation)")
            .Run(TryExaltation);

        plan.OnMechanic("p4_47884_10", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 第四轮点名死刑（副目标交天星交错）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 末尾单目标死刑（交天星交错）", "P4 _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47875_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 末尾全屏致命AOE（交命运之轮）", "P4 _rsv_47875_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47856_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 末尾双体死刑（第一段交擢升）", "P4 _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation)")
            .Run(TryExaltation);

        plan.OnMechanic("p4_47856_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 末尾双体死刑（第二段交天星交错第二层）", "P4 _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47856_3", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P4 末尾全屏致命AOE（交中间学派）", "P4 _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Neutral Sect (party shield & heal boost) [2 hits]")
            .Run(TryNeutralSect);
    }

    private static readonly ActionCatalogKey MacrocosmosKey = new("macrocosmos");
    private static readonly ActionCatalogKey ExaltationKey = new("exaltation");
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

    private static void TryNeutralSect(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, NeutralSectKey))
            ctx.InvokeCommand("mit.party.neutral_sect");
    }
}
