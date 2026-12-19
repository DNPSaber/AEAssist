using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Samurai;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("开场致命AOE · 补天之手 (Raidwide/Magical/Lethal) - 天眼通", "P1 The Fixer (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [opener]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46232_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命灾变末段 · 致命灾变 (TankBuster/Magical/Lethal) - 天眼通", "P1 Mortal Slayer (Magical Tankbuster / Lethal) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命AOE · 细胞轰炸 (Raidwide/Magical/Lethal) - 天眼通", "P1 Fourth-wall Fusion (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命AOE · 补天之手 (Raidwide/Magical/Lethal) - 天眼通", "P1 The Fixer (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46291_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("魔法死刑 · 攻击 (TankBuster/Magical/Medium) - 天眼通", "P1 Attack (Magical Tankbuster / Medium) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("细胞爆炸 · 细胞爆炸 (TankBuster/Magical/High) - 天眼通", "P1 Dramatic Lysis (Magical Tankbuster / High) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_47558_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("转阶段AOE · 溅血 (Raidwide/Magical/High) - 天眼通", "P1 Splattershed (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
