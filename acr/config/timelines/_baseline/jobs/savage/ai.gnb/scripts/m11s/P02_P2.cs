using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Gunbreaker;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 48497, 63497);
        plan.AllowBurstWindow("p2", 108497, 116497);

        plan.OnMechanic("p2_46085_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (死刑物理/低伤) · 刚玉之心", "P2 Attack (Physical Tankbuster / Low) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (全屏物理/致死) · 雪仇团减", "P2 Crown of Arcadia (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46085_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (死刑物理/低伤) · 伪装减伤", "P2 Attack (Physical Tankbuster / Low) - Camouflage (personal mitigation & parry) [3 hits]")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46116_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("霸王飓风 (连击魔法/高伤) · 光之心魔法团减", "P2 Eye of the Hurricane (Magical Multi-Hit / High) - Heart of Light (party magic mitigation) [4 hits]")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46085_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (死刑物理/低伤) · 刚玉之心", "P2 Attack (Physical Tankbuster / Low) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
