using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Samurai;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46_417, 61_417);
        plan.AllowBurstWindow("p2", 106_417, 114_417);
        plan.AllowBurstWindow("p2", 166_417, 168_746);

        plan.OnMechanic("p2_49746_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 物理平A1（高伤物理死刑交牵制）", "P2 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 遗弃末世（致命全团AOE交天眼通）", "P2 Forsaken (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47833_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 过去终结（高伤多段伤害交天眼通）", "P2 Past's End (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [5 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47832_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 未来终结1（高伤多段伤害交天眼通）", "P2 Future's End (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [5 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47832_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 未来终结2（高伤多段伤害交天眼通）", "P2 Future's End (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [5 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 制裁之光（致命全团AOE交天眼通）", "P2 Light of Judgment (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_49746_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 物理平A6（物理死刑平A交牵制）", "P2 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation) [2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_49740_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 终末双腕2（物理致命死刑交天眼通）", "P2 Ultimate Embrace (Physical Tankbuster / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
