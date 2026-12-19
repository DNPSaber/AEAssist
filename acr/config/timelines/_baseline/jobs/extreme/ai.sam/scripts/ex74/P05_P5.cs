using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Samurai;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 31718);
        plan.AllowBurstWindow("p5", 74333, 82333);
        plan.AllowBurstWindow("p5", 136718, 151718);

        plan.OnMechanic("p5_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脱轨捶打连击 (TankBuster/Physical/Lethal) - 牵制覆盖连续物理死刑", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45707_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("脱轨捶打二段 (TankBuster/Physical/Lethal) - 天眼通自保", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45669_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("掉落第一次 (Raidwide/Physical/High) - 天眼通自保", "P5 Plummet (Physical Raidwide / High) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45669_2", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("掉落第二次 (MultiHit/Physical/High) - 天眼通自保", "P5 Plummet (Physical Multi-Hit / High) - Tengentsu (personal mitigation) [3 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45707_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("脱轨捶打二段 (TankBuster/Physical/Lethal) - 天眼通自保", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45716_11", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("常规魔法攻击 (TankBuster/Low) - 天眼通自保", "P5 unknown_b294 (Magical Tankbuster / Low) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
