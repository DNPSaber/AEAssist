using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Samurai;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 48497, 63497);
        plan.AllowBurstWindow("p2", 108497, 116497);

        plan.OnMechanic("p2_46107_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理AOE · 重打击 (Raidwide/Physical/High) - 天眼通", "P2 Heavy Weight (Physical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命物理AOE · 天顶的主宰 (Raidwide/Physical/Lethal) - 牵制", "P2 Crown of Arcadia (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46086_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命物理AOE · 天顶的主宰 (Raidwide/Physical/Lethal) - 天眼通", "P2 Crown of Arcadia (Physical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47082_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("连续AOE · 统治的战舞 (Raidwide/Physical/High) - 天眼通", "P2 Dance of Domination (Physical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46085_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/Low) - 天眼通", "P2 Attack (Physical Tankbuster / Low) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46107_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理AOE · 重打击 (Raidwide/Physical/High) - 天眼通", "P2 Heavy Weight (Physical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
