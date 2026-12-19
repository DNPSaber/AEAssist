using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Samurai;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1_48639_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("开场死刑 · 攻击 (TankBuster/Physical/High) - 天眼通", "P1 Attack (Physical Tankbuster / High) - Tengentsu (personal mitigation) [opener, tank swap, 3 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命物理死刑 · 炽焰冲击 (TankBuster/Physical/Lethal) - 牵制", "P1 Hot Impact (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46523_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("点名炽火 · 浪顶炽火 (TankBuster/Magical/High) - 天眼通", "P1 Flame Floater (Magical Tankbuster / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46538_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("全场AOE · 火浪回切 (Raidwide/Magical/High) - 天眼通", "P1 Cutback Blaze (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
