using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Paladin;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 0, 5088);
        plan.AllowBurstWindow("p4", 47703, 55703);

        plan.OnMechanic("p4_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打 (Raidwide/High) · 武装戍卫团减", "P4 Derailment Siege (Physical Raidwide / High) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45713_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷光雨 (TankBuster/Medium) · 圣盾阵自保", "P4 Hail of Thunder (Magical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Lethal) · 铁壁长减伤", "P4 Lightning Burst (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Lethal) · 圣盾阵叠加自保", "P4 Lightning Burst (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
    }
}
