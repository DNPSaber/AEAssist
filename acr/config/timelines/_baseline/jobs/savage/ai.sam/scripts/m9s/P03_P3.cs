using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Samurai;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 37091, 45091);
        plan.AllowBurstWindow("p3", 97091, 112091);

        plan.OnMechanic("p3_45935_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命AOE · 致命的闭幕曲 (Raidwide/Magical/Lethal) - 天眼通", "P3 Finale Fatale (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45970_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("多段分摊 · 以太流失 (MultiHit/Magical/High) - 天眼通", "P3 Aetherletting (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [6 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45951_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("双段死刑 · 硬核之声 (TankBuster/Magical/Lethal) - 天眼通", "P3 Hardcore (Magical Tankbuster / Lethal) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45938_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("全场AOE · 贪欲无厌 (Raidwide/Magical/High) - 天眼通", "P3 Insatiable Thirst (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_48039_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/Low) - 牵制", "P3 Attack (Physical Tankbuster / Low) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
