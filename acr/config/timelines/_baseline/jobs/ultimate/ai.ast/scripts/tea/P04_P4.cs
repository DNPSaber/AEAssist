using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Astrologian;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 88430);

        plan.OnMechanic("p4_19080_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 一运·结晶破碎（上天阶段单目标伤害交天星交错）", "P4 Tetrashatter (Magical Tankbuster / Low) - Celestial Intersection (single-target shield)")
            .UseCommand("mit.ally.celestial_intersection");

        plan.OnMechanic("p4_18539_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 一运·阿尔法之剑（落地前连击交命运之轮）", "P4 Alpha Sword (Physical Multi-Hit / High) - Collective Unconscious (party mitigation & regen) [post-retarget, 3 hits]")
            .UseCommand("mit.party.collective_unconscious");

        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 神罚射线（落地后致命死刑交擢升）", "P4 Chastening Heat (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [post-retarget]")
            .UseCommand("mit.ally.exaltation");

        plan.OnMechanic("p4_19074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 圣炎（后续分摊死刑交天星交错）", "P4 Divine Spear (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [tank swap, 3 hits]")
            .UseCommand("mit.ally.celestial_intersection")
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_18517_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 二运·激光战轮（麻将击退前开沉稳咏唱）", "P4 Eye of the Chakram (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_18535_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 二运·罪恶感（上天高伤交天星交错）", "P4 Repentance (Magical Tankbuster / Medium) - Celestial Intersection (single-target shield) [2 hits]")
            .UseCommand("mit.ally.celestial_intersection");

        plan.OnMechanic("p4_19025_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P4 二运·净化射线（分摊AOE前交中间学派）", "P4 Incinerating Heat (Magical Raidwide / High) - Neutral Sect (party shield & healing boost)")
            .UseCommand("mit.party.neutral_sect");

        plan.OnMechanic("p4_18812_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 落地平A死刑（交擢升）", "P4 Attack (Physical Tankbuster / Low) - Exaltation (single-target mitigation) [post-retarget]")
            .UseCommand("mit.ally.exaltation")
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .Note("P4 百万神圣（第一发全屏致命AOE交大宇宙）", "P4 Mega Holy (Magical Raidwide / Lethal) - Macrocosmos (party damage-revert heal)")
            .Poll(TryMacrocosmos);

        plan.OnMechanic("p4_19075_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万神圣（第二发全屏致命AOE交命运之轮）", "P4 Mega Holy (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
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
