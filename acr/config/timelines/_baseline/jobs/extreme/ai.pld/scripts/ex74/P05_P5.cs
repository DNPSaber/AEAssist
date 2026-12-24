using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Paladin;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 31718);
        plan.AllowBurstWindow("p5", 74333, 82333);
        plan.AllowBurstWindow("p5", 136718, 151718);

        plan.OnMechanic("p5_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 (TankBuster/Physical/Lethal) · 干预支援搭档", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 (TankBuster/Physical/Lethal) · 圣盾阵补强自保", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落 (Raidwide/High) · 神圣幕帘全队护盾", "P5 Plummet (Physical Raidwide / High) - Divine Veil (party shield) [2 hits]")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45669_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落 (MultiHit/High) · 雪仇团减", "P5 Plummet (Physical Multi-Hit / High) - Reprisal (party mitigation) [3 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Lethal) · 守护者大减伤", "P5 Lightning Burst (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Lethal) · 圣盾阵叠加自保", "P5 Lightning Burst (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45706_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 (TankBuster/Physical/High) · 壁垒全格挡自保", "P5 Derailment Siege (Physical Tankbuster / High) - Bulwark (guaranteed block) [4 hits]")
            .UseCommand("mit.self.bulwark")
            .RetryUntilWindowEnd()
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45707_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 (TankBuster/Physical/Lethal) · 干预支援搭档", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45707_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 (TankBuster/Physical/Lethal) · 圣盾阵叠加自保", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45681_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷转质射线 (TankBuster/High) · 圣盾阵自保", "P5 Electray (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45666_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷光一闪 (TankBuster/High) · 圣盾阵自保", "P5 Third Rail (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
    }
}
