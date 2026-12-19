using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.WhiteMage;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46417, 61417);
        plan.AllowBurstWindow("p2", 166417, 168746);

        plan.OnMechanic("p2_49740_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 终末双腕1（致命死刑交水流幕）", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p2_49746_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 开场平砍（高伤死刑交神祝祷）", "P2 Attack (Physical Tankbuster / High) - Divine Benison (single-target shield) [opener, tank swap, 3 hits]")
            .UseCommand("mit.ally.benison")
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 遗弃末世（致命全屏AOE交节制）", "P2 Forsaken (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47833_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 过去终结（高伤多段AOE交全大赦）", "P2 Past's End (Magical Multi-Hit / High) - Plenary Indulgence (party AoE heal boost) [5 hits]")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p2_47831_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 过去终结（高伤死刑交神祝祷）", "P2 Past's End (Magical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p2_47809_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 咏唱危机·散碎（高伤死刑交水流幕）", "P2 Spellscatter (Magical Tankbuster / High) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p2_47810_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 咏唱危机·波动（高伤死刑交神祝祷）", "P2 Spellwave (Magical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 制裁之光（致命全屏AOE交全大赦）", "P2 Light of Judgment (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p2_49746_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 尾声平砍（高伤死刑交神祝祷）", "P2 Attack (Physical Tankbuster / High) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 破坏之翼（致命死刑交水流幕）", "P2 Wings of Destruction (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 终末双腕2（致命死刑交神祝祷）", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
    }
}
