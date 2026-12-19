using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.DarkKnight;

public sealed class P05_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 8217);
        plan.AllowBurstWindow("p5", 113217, 128217);
        plan.AllowBurstWindow("p5", 143552, 151552);
        plan.AllowBurstWindow("p5", 203552, 211552);
        plan.AllowBurstWindow("p5", 233217, 248217);
        plan.AllowBurstWindow("p5", 263552, 271552);
        plan.AllowBurstWindow("p5", 323552, 331552);
        plan.AllowBurstWindow("p5", 353217, 363552);

        plan.OnMechanic("p5_40115_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光暗龙平A（魔力充足时开启黑盾）", "P5 unknown_9cb3 (Physical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_40311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第1次死亡轮回（致命AOE交暗黑布道）", "P5 Akh Morn (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_39880_1", TimelineAnchor.Impact, leadMs: 7000, windowMs: 2000)
            .Note("P5 第1次光与暗的孤翼（提前开铁壁覆盖双T连击死刑）", "P5 Wings Dark and Light (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P5 第1次光与暗的孤翼（死刑开奉献）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Oblation (10% mitigation) [tank swap]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 第1次光与暗的孤翼（魔力充足时叠加黑盾）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_39880_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P5 第1次光与暗的孤翼·魔法段（开弃明投暗）", "P5 Wings Dark and Light (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [tank swap]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40314_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P5 第1次光与暗的孤翼·尾段（交行尸走肉单吃）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Living Dead (invuln) [finale, tank swap]")
            .UseCommand("mit.self.living_dead");
        plan.OnMechanic("p5_40115_6", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光暗龙平A（魔力充足时开启黑盾）", "P5 unknown_9cb3 (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_40326_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 潘多拉魔盒（致命AOE交雪仇）", "P5 Pandora's Box (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40115_8", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光暗龙平A（魔力充足时开启黑盾）", "P5 unknown_9cb3 (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_40312_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第2次死亡轮回（致命AOE交暗黑布道）", "P5 Akh Morn (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40115_9", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光暗龙平A（魔力充足时开启黑盾）", "P5 unknown_9cb3 (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap, 2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_39880_2", TimelineAnchor.Impact, leadMs: 7000, windowMs: 2000)
            .Note("P5 第2次光与暗的孤翼（提前开铁壁覆盖双T连击死刑）", "P5 Wings Dark and Light (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P5 第2次光与暗的孤翼（死刑开奉献）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Oblation (10% mitigation) [tank swap]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 第2次光与暗的孤翼（魔力充足时叠加黑盾）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_39880_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P5 第2次光与暗的孤翼·魔法段（开弃明投暗）", "P5 Wings Dark and Light (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [tank swap]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40314_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P5 第2次光与暗的孤翼·尾段（开暗影墙）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Shadowed Vigil (major personal mitigation) [finale]")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40115_11", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光暗龙平A（魔力充足时开启黑盾）", "P5 unknown_9cb3 (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap, 2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第3次光尘之剑（致命AOE交雪仇）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40115_12", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光暗龙平A（魔力充足时开启黑盾）", "P5 unknown_9cb3 (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_40312_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第3次死亡轮回（致命AOE交暗黑布道）", "P5 Akh Morn (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40115_16", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光暗龙平A（狂暴前魔力充足时开启黑盾）", "P5 unknown_9cb3 (Physical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
