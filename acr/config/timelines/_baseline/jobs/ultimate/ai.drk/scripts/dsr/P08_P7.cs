using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.DarkKnight;

public sealed class P08_P7Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29754, 84086);
        plan.AllowBurstWindow("p7", 84086, 99086);
        plan.AllowBurstWindow("p7", 143550, 151550);
        plan.AllowBurstWindow("p7", 204086, 219086);
        plan.AllowBurstWindow("p7", 263550, 271550);

        plan.OnMechanic("p7_28064_2", TimelineAnchor.Impact, leadMs: 10000, windowMs: 2000)
            .Note("P7 第1次三剑一体（提前开铁壁覆盖全段）", "P7 Trinity (Magical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28064_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 第1次三剑一体·前段（开奉献）", "P7 Trinity (Magical Tankbuster / High) - Oblation (10% mitigation) [tank swap]")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28065_2", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .Note("P7 第1次三剑一体·后段（开暗影墙）", "P7 Trinity (Physical Tankbuster / High) - Shadowed Vigil (major personal mitigation)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28063_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 第1次三剑一体（魔力充足时开启黑盾）", "P7 Trinity (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p7_28063_2", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("P7 第1次三剑一体·魔法段（开弃明投暗）", "P7 Trinity (Magical Tankbuster / High) - Dark Mind (personal magic mitigation) [tank swap]")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28063_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 第2次三剑一体（魔力充足时开启黑盾）", "P7 Trinity (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p7_28058_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("P7 第1次十亿核爆剑（致命AOE提前交雪仇）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28114_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P7 第1次十亿核爆剑（致命魔法AOE交暗黑布道）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28063_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 第3次三剑一体（魔力充足时开启黑盾）", "P7 Trinity (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p7_28063_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 第3次三剑一体·后段（开奉献）", "P7 Trinity (Magical Tankbuster / High) - Oblation (10% mitigation) [tank swap]")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28064_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 第4次三剑一体（魔法段开弃明投暗）", "P7 Trinity (Magical Tankbuster / High) - Dark Mind (personal magic mitigation) [tank swap]")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28063_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 第4次三剑一体（魔力充足时开启黑盾）", "P7 Trinity (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p7_28063_9", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 第5次三剑一体（魔力充足时开启黑盾）", "P7 Trinity (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 第2次十亿核爆剑（致命AOE交雪仇）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28115_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 第2次十亿核爆剑·尾段（魔法AOE交暗黑布道）", "P7 Gigaflare's Edge (Magical Raidwide / High) - Dark Missionary (party magic mitigation) [finale]")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28065_11", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 第6次三剑一体（魔力充足时开启黑盾）", "P7 Trinity (Physical Tankbuster / High) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p7_28055_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 第3次死亡轮回剑（致命死刑开奉献）", "P7 Akh Morn's Edge (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [tank swap, 6 hits]")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28055_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 第3次死亡轮回剑（魔力充足时叠加黑盾）", "P7 Akh Morn's Edge (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [tank swap, 6 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p7_28064_15", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P7 第8次三剑一体（致命死刑提前开铁壁）", "P7 Trinity (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28064_15", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 第8次三剑一体（魔法段叠加弃明投暗）", "P7 Trinity (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28064_16", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 第8次三剑一体·后段（开暗影墙）", "P7 Trinity (Magical Tankbuster / Lethal) - Shadowed Vigil (major personal mitigation)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28064_16", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 第8次三剑一体·后段（魔力充足时叠加黑盾）", "P7 Trinity (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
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
