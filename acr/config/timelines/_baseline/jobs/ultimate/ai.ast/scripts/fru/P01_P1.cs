using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Astrologian;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.OnPhaseEnter("p1")
            .Note("进入战斗：关闭自动治疗与地星绑定，由时间轴精确安排减伤", "On combat start: disable auto-heal & Earthly Star so timeline controls mitigation")
            .Run(DisableAutoHealAndStar);

        plan.AllowBurstWindow("p1", 4500, 24500);
        plan.AllowBurstWindow("p1", 124500, 144500);

        plan.OnMechanic("p1_40149_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 破坏者·罪雷（开场连续分摊AOE交命运之轮）", "P1 Sinsmite (Magical Multi-Hit / High) - Collective Unconscious (party mitigation & regen) [opener, 8 hits]")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 连锁爆印铭刻（第一轮爆印死刑交擢升）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40116_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 爆印前平A死刑（交天星交错）", "P1 Attack (Physical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [tank swap, 2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40169_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 爆印（雾龙分摊前死刑引爆交天星交错第二层）", "P1 Burn Mark (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection");

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 光焰圆光（雾龙落地全屏致命AOE交命运之轮）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen) [post-retarget]")
            .UseCommand("mit.party.collective_unconscious");

        plan.OnMechanic("p1_40156_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P1 罪烈焰（抓人踩塔分摊阶段交中间学派）", "P1 Sinblaze (Magical Multi-Hit / High) - Neutral Sect (party shield & healing boost) [2 hits]")
            .UseCommand("mit.party.neutral_sect")
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40142_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 罪雷（踩塔后点名死刑交天星交错）", "P1 Sinsmite (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .Note("P1 光焰圆光（狂暴前全屏致命AOE交大宇宙）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Macrocosmos (party damage-revert heal)")
            .Poll(TryMacrocosmos);

        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 连锁爆印铭刻（第二轮死刑交擢升）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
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

    private static void DisableAutoHealAndStar(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.ApplyMutation("mut.heal.off");
        ctx.ApplyMutation("mut.divination_star.off");
    }
}
