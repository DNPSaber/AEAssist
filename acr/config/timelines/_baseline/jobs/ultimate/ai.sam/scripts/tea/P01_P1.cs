using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Samurai;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.AllowBurstWindow("p1", 125_000, 140_000);

        plan.OnMechanic("p1_18808_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 开场物理顺劈（交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [opener, tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18470_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 倾泻1（高伤全团AOE交天眼通）", "P1 Cascade (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 万变水波（致命多段诱导交天眼通）", "P1 Protean Wave (Magical Multi-Hit / Lethal) - Tengentsu (personal mitigation) [3 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18864_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 流体摆动3（高伤物理死刑交天眼通）", "P1 Fluid Swing (Physical Tankbuster / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 倾泻2（致命全团AOE交天眼通）", "P1 Cascade (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18484_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P1 阿尔法之剑（水柱击退前开亲疏自行）", "P1 Alpha Sword (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18516_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 正义飞踢（转P2高伤全团AOE交天眼通）", "P1 J Kick (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18811_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 末尾物理死刑（交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
