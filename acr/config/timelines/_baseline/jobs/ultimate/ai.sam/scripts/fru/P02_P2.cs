using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Samurai;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 17_047, 25_047);
        plan.AllowBurstWindow("p2", 77_047, 92_047);
        plan.HoldBurstWindow("p2", 179_036, 204_787);
        plan.AllowBurstWindow("p2", 204_787, 219_787);
        plan.AllowBurstWindow("p2", 257_047, 265_047);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("P2 四剑斩（开场物理致命死刑交天眼通）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Tengentsu (personal mitigation) [opener, tank swap]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 钻石星尘（上天前致命全团AOE交天眼通）", "P2 Diamond Dust (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40209_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 罪神圣（钻石星尘分摊高伤AOE开天眼通自保）", "P2 Sinbound Holy (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [8 hits]")
            .UseCommand("mit.self.tengentsu");

        plan.OnMechanic("p2_40211_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 神圣射线（落地致命全团AOE交天眼通）", "P2 Hallowed Ray (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [post-retarget]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40176_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 物理平A3（交牵制覆盖坦克平A）", "P2 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation) [2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 光之失控（上天前致命全团AOE交天眼通）", "P2 Light Rampant (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40217_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 光爆（连线高伤AOE开天眼通自保）", "P2 Powerful Light (Magical Raidwide / High) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu");

        plan.OnMechanic("p2_40333_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 绝对零度（冰柱转场致命AOE开天眼通自保）", "P2 Absolute Zero (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [intermission]")
            .UseCommand("mit.self.tengentsu");

        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 融合光波（P2狂暴前致命AOE交天眼通）", "P2 Junction (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
