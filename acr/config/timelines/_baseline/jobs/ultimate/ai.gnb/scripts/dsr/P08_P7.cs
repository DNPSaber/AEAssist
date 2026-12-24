using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Gunbreaker;

public sealed class P08_P7Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey HeartOfStoneKey = new("heart-of-stone");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29_754, 84_086);
        plan.AllowBurstWindow("p7", 84_086, 99_086);
        plan.AllowBurstWindow("p7", 143_550, 151_550);
        plan.AllowBurstWindow("p7", 204_086, 219_086);
        plan.AllowBurstWindow("p7", 263_550, 271_550);

        plan.OnMechanic("p7", "p7_28065_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体 #1（物理分段死刑交伪装）", "P7 Trinity (Physical Tankbuster / Medium) - Camouflage (personal mitigation & parry)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28063_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 三剑一体 #1（分摊死刑叠石之心）", "P7 Trinity (Magical Tankbuster / High) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28064_2", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("P7 三剑一体 #2（高压分段死刑交星云）", "P7 Trinity (Magical Tankbuster / High) - Great Nebula (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28063_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P7 三剑一体 #2（高压分段死刑叠铁壁）", "P7 Trinity (Magical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28065_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三剑一体 #2（高压分段死刑叠极光抬血）", "P7 Trinity (Physical Tankbuster / High) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28065_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 三剑一体 #4（物理死刑交石之心）", "P7 Trinity (Physical Tankbuster / High) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28058_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑 #1（致命全屏AOE交雪仇）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28114_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 十亿核爆剑 #1（致命魔法AOE叠光之心）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28063_5", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .Note("P7 三剑一体 #5（死刑交石之心）", "P7 Trinity (Magical Tankbuster / High) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28063_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三剑一体 #7（死刑交极光抬血）", "P7 Trinity (Magical Tankbuster / High) - Aurora (regen) [tank swap]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28063_8", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("P7 三剑一体 #8（死刑交石之心）", "P7 Trinity (Magical Tankbuster / High) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28065_10", TimelineAnchor.Impact, leadMs: 1000, windowMs: 3000)
            .Note("P7 三剑一体 #10（物理死刑交石之心）", "P7 Trinity (Physical Tankbuster / High) - Heart of Corundum if ready")
            .Poll(PollCorundumIfReady);

        plan.OnMechanic("p7", "p7_28058_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑 #2（致命全屏AOE交雪仇）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28065_11", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 三剑一体 #11（物理死刑交石之心）", "P7 Trinity (Physical Tankbuster / High) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28115_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑 #2 尾段（魔法AOE交光之心）", "P7 Gigaflare's Edge (Magical Raidwide / High) - Heart of Light (party magic mitigation) [finale]")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28055_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑 #3（致命魔法死刑交极光抬血）", "P7 Akh Morn's Edge (Magical Tankbuster / Lethal) - Aurora (regen) [tank swap, 6 hits]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28055_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 死亡轮回剑 #3（致命魔法死刑叠石之心）", "P7 Akh Morn's Edge (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap, 6 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28064_15", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P7 三剑一体 #15（致命死刑交星云）", "P7 Trinity (Magical Tankbuster / Lethal) - Great Nebula (major personal mitigation)")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_28064_15", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三剑一体 #15（致命死刑叠铁壁）", "P7 Trinity (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);


        plan.OnMechanic("p7", "p7_28064_16", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 三剑一体 #16（无敌后补极光抬血）", "P7 Trinity (Magical Tankbuster / Lethal) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
    }

    private static bool PollCorundumIfReady(in CombatFrame frame, ITimelineJobContext context)
    {
        if (FrameQuery.Action(frame, HeartOfStoneKey)?.IsOffCooldown != true)
            return false;
        context.InvokeCommand("mit.self.heart_of_corundum");
        return true;
    }
}
