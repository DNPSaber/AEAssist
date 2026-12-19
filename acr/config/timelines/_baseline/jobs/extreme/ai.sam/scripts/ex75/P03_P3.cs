using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Samurai;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 8125);
        plan.AllowBurstWindow("p3", 53125, 61125);
        plan.AllowBurstWindow("p3", 113125, 128125);
        plan.AllowBurstWindow("p3", 173125, 181125);

        plan.OnMechanic("p3_49972_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("至高无上 (Raidwide/Magical/High) - 天眼通自保", "P3 Almagest (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49937_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("常规魔法攻击 (TankBuster/Low) - 天眼通自保", "P3 Attack (Magical Tankbuster / Low) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50046_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("暗影神圣 (Raidwide/Magical/High) - 天眼通自保", "P3 Shrouded Holy (Magical Raidwide / High) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49984_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("回归重波动 (Raidwide/Magical/Lethal) - 天眼通自保", "P3 Great Return to Nothing (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50042_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("核心熔毁 (MultiHit/Magical/High) - 天眼通覆盖多段伤害", "P3 Meltdown (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [8 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_50006_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("爆炸第一次 (MultiHit/Magical/High) - 天眼通自保", "P3 Burst (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [3 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_49972_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("至高无上 (Raidwide/Magical/High) - 天眼通自保", "P3 Almagest (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
