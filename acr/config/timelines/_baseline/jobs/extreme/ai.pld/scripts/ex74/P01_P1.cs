using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Paladin;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 67148);

        plan.OnMechanic("p1_45716_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("开场高频伤害 b294 (TankBuster/Low) · 圣盾阵自保", "P1 unknown_b294 (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation) [opener, 3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_45716_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 圣盾阵自保", "P1 unknown_b294 (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_45670_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("超增压急行 (Knockback/Medium) · 亲疏自行防击退", "P1 Dead Man's Express (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45716_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 圣盾阵自保", "P1 unknown_b294 (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_45716_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 铁壁覆盖连续平A与死刑", "P1 unknown_b294 (Magical Tankbuster / Low) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45696_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("超增压抽雾 (TankBuster/Low) · 圣盾阵自保", "P1 Dead Man's Windpipe (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无控急行 (Raidwide/Lethal) · 雪仇团减", "P1 Unlimited Express (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45716_5", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("上天后高频伤害 b294 (TankBuster/Low) · 圣盾阵自保", "P1 unknown_b294 (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p1_45716_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高频伤害 b294 (TankBuster/Low) · 干预支援搭档", "P1 unknown_b294 (Magical Tankbuster / Low) - Intervention (co-tank mitigation) [3 hits]")
            .UseCommand("mit.ally.intervention");
    }
}
