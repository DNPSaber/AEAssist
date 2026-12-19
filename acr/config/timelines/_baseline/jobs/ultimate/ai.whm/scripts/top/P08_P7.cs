using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.WhiteMage;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58324);
        plan.AllowBurstWindow("p7", 58324, 73324);
        plan.AllowBurstWindow("p7", 178324, 193324);
        plan.AllowBurstWindow("p7", 298324, 313324);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 阿尔法开场宇宙记忆（致命AOE交节制）", "P6 Cosmo Memory (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost) [opener]")
            .UseCommand("mit.party.temperance");
        plan.OnMechanic("p7_32223_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 闪光风1（平砍期坦克保护交神祝祷）", "P6 Flash Gale (Magical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 宇宙龙炎1（致命分摊AOE交全大赦）", "P6 Cosmo Dive (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 宇宙龙炎1（致命死刑交水流幕）", "P6 Cosmo Dive (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p7_32223_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 闪光风2（坦克保护交神祝祷）", "P6 Flash Gale (Magical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p7_32223_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 闪光风3（坦克保护交神祝祷）", "P6 Flash Gale (Magical Tankbuster / Medium) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 波动炮2（致命分摊AOE交全大赦）", "P6 Wave Cannon (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p7_32223_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 闪光风4（坦克保护交水流幕）", "P6 Flash Gale (Magical Tankbuster / Medium) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 宇宙龙炎2（致命分摊AOE交节制）", "P6 Cosmo Dive (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance");
        plan.OnMechanic("p7_32223_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 闪光风5（坦克保护交神祝祷）", "P6 Flash Gale (Magical Tankbuster / Medium) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p7_31670_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 魔数1（末段致命连续AOE交全大赦）", "P6 Magic Number (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 狂暴前代码＊能＊（致命死刑交水流幕）", "P6 Run: ****mi* (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil");
    }
}
