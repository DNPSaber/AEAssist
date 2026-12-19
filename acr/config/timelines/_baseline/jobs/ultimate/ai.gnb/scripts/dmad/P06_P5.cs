using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Gunbreaker;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5", "p5-end");

        plan.HoldBurstWindow("p5", 7974, 17605);
        plan.AllowBurstWindow("p5", 17605, 32605);
        plan.AllowBurstWindow("p5", 72470, 80470);
        plan.AllowBurstWindow("p5-end", 10607, 17636);

        plan.OnMechanic("p5_49746_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 双Boss开场平A（刚玉之心减伤）", "P5 Attack (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation) [opener]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_47905_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 终极魔法连环AOE（雪仇团减）", "P5 _rsv_47905_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_49746_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 中盘物理平A（刚玉之心减伤）", "P5 Attack (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_49746_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 究极前平A（极光持续回血）", "P5 Attack (Physical Tankbuster / Medium) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第一次扑腾腾究极全屏AOE（光之心全队魔法减伤）", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_49746_9", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 狂暴前平A（刚玉之心减伤）", "P5 Attack (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_49738_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第二次扑腾腾究极全屏AOE（雪仇群体减伤）", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
