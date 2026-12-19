using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Samurai;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 0, 5088);
        plan.AllowBurstWindow("p4", 47703, 55703);

        plan.OnMechanic("p4_45707_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("脱轨捶打 (Raidwide/Physical/High) - 天眼通自保", "P4 Derailment Siege (Physical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45716_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("常规魔法攻击 (TankBuster/Low) - 天眼通自保", "P4 unknown_b294 (Magical Tankbuster / Low) - Tengentsu (personal mitigation) [3 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45713_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("雷光雨 (TankBuster/Magical/Medium) - 天眼通自保", "P4 Hail of Thunder (Magical Tankbuster / Medium) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
