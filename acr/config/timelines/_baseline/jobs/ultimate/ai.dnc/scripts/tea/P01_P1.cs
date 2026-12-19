using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_18470_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P1 倾泻 #1（开场全屏AOE交治疗之华尔兹抬血）", "P1 Cascade (Magical Raidwide / High) - Curing Waltz (party heal) [opener]")
            .UseCommand("mit.party.curing_waltz")
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万变水波（多段高伤AOE交防守之桑巴）", "P1 Protean Wave (Magical Multi-Hit / Lethal) - Shield Samba (party mitigation) [3 hits]")
            .UseCommand("mit.party.shield_samba")
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P1 倾泻 #2（致命全屏AOE交治疗之华尔兹抬血）", "P1 Cascade (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz");
        plan.OnMechanic("p1_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 阿尔法之剑（麻将击退阶段开亲疏自行）", "P1 Alpha Sword (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
    }
}
