using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Bard;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.AllowBurstWindow("p1", 125_000, 145_000);

        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万变水波（麻将前多段致命伤害交行吟）", "P1 Protean Wave (Magical Multi-Hit / Lethal) - Troubadour (party mitigation) [3 hits]")
            .UseCommand("mit.party.troubadour")
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 倾泻 #2（狂暴前致命AOE交大地神增疗）", "P1 Cascade (Magical Raidwide / Lethal) - Nature's Minne (party healing boost)")
            .UseCommand("mit.party.natures_minne")
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 阿尔法之剑（尾段击退前开亲疏自行）", "P1 Alpha Sword (Physical Knockback / Medium) - Arm's Length (knockback immunity) [finale]")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }
}
