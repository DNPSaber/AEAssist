using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Samurai;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 30386, 45386);
        plan.AllowBurstWindow("p2", 90386, 94889);

        plan.OnMechanic("p2_48640_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("开场物理 · 攻击 (TankBuster/Physical/Low) - 天眼通", "P2 Attack (Physical Tankbuster / Low) - Tengentsu (personal mitigation) [opener, 2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46540_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("海浪击退 · 惊涛骇浪 (Knockback/Magical/Medium) - 亲疏自行", "P2 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_48640_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/Low) - 天眼通", "P2 Attack (Physical Tankbuster / Low) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命物理死刑 · 深海冲击 (TankBuster/Physical/Lethal) - 牵制", "P2 Deep Impact (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_48640_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/High) - 天眼通", "P2 Attack (Physical Tankbuster / High) - Tengentsu (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47050_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命转场AOE · 极限炫技 (Raidwide/Magical/Lethal) - 天眼通", "P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [intermission]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
