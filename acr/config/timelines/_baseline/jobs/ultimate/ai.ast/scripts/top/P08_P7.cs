using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Astrologian;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58324);
        plan.AllowBurstWindow("p7", 58324, 78324);
        plan.AllowBurstWindow("p7", 178324, 198324);
        plan.AllowBurstWindow("p7", 298324, 318324);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 阿尔法欧米茄·宇宙记忆（开场致命AOE交命运之轮）", "P6 Cosmo Memory (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen) [opener]")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_32223_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 闪光风（第一轮死刑交天星交错）", "P6 Flash Gale (Magical Tankbuster / Low) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .Note("P6 第一轮宇宙龙炎（全屏致命AOE交大宇宙）", "P6 Cosmo Dive (Magical Raidwide / Lethal) - Macrocosmos (party damage-revert heal)")
            .Poll(TryMacrocosmos);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 第一轮宇宙龙炎（双T大死刑交擢升）", "P6 Cosmo Dive (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_32223_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 闪光风（第二轮死刑交天星交错）", "P6 Flash Gale (Magical Tankbuster / Low) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 第一轮波动炮（全屏致命AOE交命运之轮）", "P6 Wave Cannon (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_32223_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 闪光风（第三轮死刑交天星交错）", "P6 Flash Gale (Magical Tankbuster / Medium) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P6 第二轮波动炮（全屏致命AOE交中间学派）", "P6 Wave Cannon (Magical Raidwide / Lethal) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect")
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_32223_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 闪光风（第四轮死刑交擢升）", "P6 Flash Gale (Magical Tankbuster / Medium) - Exaltation (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 第二轮宇宙龙炎（全屏致命AOE交命运之轮）", "P6 Cosmo Dive (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_32223_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 闪光风（第五轮死刑交天星交错）", "P6 Flash Gale (Magical Tankbuster / Medium) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 魔数（第二轮踩塔致命AOE交命运之轮）", "P6 Magic Number (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 狂暴阶段代码：＊能＊（死刑交擢升）", "P6 Run: ****mi* (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation)")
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
}
