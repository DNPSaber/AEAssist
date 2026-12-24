using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Gunbreaker;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.AllowBurstWindow("p1", 125_000, 140_000);



        plan.OnMechanic("p1", "p1_18864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 流体摆动 #1（顺劈死刑交伪装）", "P1 Fluid Swing (Physical Tankbuster / High) - Camouflage (personal mitigation & parry)")
            .UseCommand("mit.self.camouflage")
            .RetryUntilWindowEnd()
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);










        plan.OnMechanic("p1", "p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万变水波（致命连续扇形交雪仇）", "P1 Protean Wave (Magical Multi-Hit / Lethal) - Reprisal (party mitigation) [3 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);



        plan.OnMechanic("p1", "p1_18471_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 排水（拉水连线魔法伤害交极光）", "P1 Drainage (Magical Tankbuster / High) - Aurora (regen) [3 hits]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 倾泻 #2（致命魔法AOE交光之心）", "P1 Cascade (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);






    }
}
