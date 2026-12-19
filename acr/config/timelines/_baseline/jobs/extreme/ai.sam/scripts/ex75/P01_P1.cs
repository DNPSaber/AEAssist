using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Samurai;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_49937_1", TimelineAnchor.Impact, leadMs: 760, windowMs: 2000)
            .Note("开场死刑攻击 (TankBuster/Magical/High) - 天眼通自保", "P1 Attack (Magical Tankbuster / High) - Tengentsu (personal mitigation) [opener, tank swap, 4 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49984_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("回归重波动 (Raidwide/Magical/Lethal) - 天眼通自保", "P1 Great Return to Nothing (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50042_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("核心熔毁 (MultiHit/Magical/High) - 天眼通覆盖多段伤害", "P1 Meltdown (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [8 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49937_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("常规魔法攻击 (TankBuster/Low) - 天眼通自保并攒剑气", "P1 Attack (Magical Tankbuster / Low) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50007_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("强爆炸 (TankBuster/Magical/High) - 天眼通自保", "P1 Violent Burst (Magical Tankbuster / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50035_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("集束波动 (Raidwide/Magical/High) - 天眼通自保", "P1 Dense Emptiness (Magical Raidwide / High) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50049_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("流星雨 (Raidwide/Magical/Lethal) - 天眼通自保", "P1 Meteorain (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
