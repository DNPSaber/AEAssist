using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.WhiteMage;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 8217);
        plan.AllowBurstWindow("p5", 113217, 128217);
        plan.AllowBurstWindow("p5", 233217, 248217);
        plan.AllowBurstWindow("p5", 353217, 363552);

        plan.OnMechanic("p5_40115_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 潘多拉平砍1（坦克保护交神祝祷）", "P5 unknown_9cb3 (Physical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 光与暗的孤翼1（双T死刑交水流幕）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p5_39880_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 光与暗的孤翼1（双T死刑交神祝祷）", "P5 Wings Dark and Light (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p5_40115_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 潘多拉平砍6（坦克保护交神祝祷）", "P5 unknown_9cb3 (Physical Tankbuster / Medium) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p5_40326_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 潘多拉魔盒（全屏致命AOE交节制）", "P5 Pandora's Box (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance");
        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 光尘之剑2（致命AOE交全大赦）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p5_40115_8", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 潘多拉平砍8（坦克保护交神祝祷）", "P5 unknown_9cb3 (Physical Tankbuster / Medium) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 光与暗的孤翼2（双T死刑交水流幕）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p5_39880_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 光与暗的孤翼2（双T死刑交神祝祷）", "P5 Wings Dark and Light (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p5_40115_11", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 潘多拉平砍11（高伤死刑交神祝祷）", "P5 unknown_9cb3 (Physical Tankbuster / High) - Divine Benison (single-target shield) [tank swap, 2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 光尘之剑3（致命AOE交全大赦）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p5_40312_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回3（致命多段分摊AOE交节制）", "P5 Akh Morn (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance");
        plan.OnMechanic("p5_40115_16", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 狂暴前平砍（死刑保护交水流幕）", "P5 unknown_9cb3 (Physical Tankbuster / Low) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil");
    }
}
