using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Samurai;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.AllowBurstWindow("p1", 125_000, 140_000);

        plan.OnMechanic("p1_40149_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 罪雷（高伤多段分摊交天眼通）", "P1 Sinsmite (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [8 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40116_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 物理死刑平A（爆印后物理攻击交牵制）", "P1 Attack (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("P1 光焰圆光1（雾龙后致命全团AOE交天眼通）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 光焰圆光2（转场前致命全团AOE交天眼通）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [pre-intermission]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40116_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 物理平A7（交牵制覆盖坦克平A）", "P1 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40116_8", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 物理平A8（高伤物理死刑交天眼通）", "P1 Attack (Physical Tankbuster / High) - Tengentsu (personal mitigation) [tank swap]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
