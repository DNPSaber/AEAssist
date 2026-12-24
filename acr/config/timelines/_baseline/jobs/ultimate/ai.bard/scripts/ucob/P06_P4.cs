using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Bard;

public sealed class P06_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 82_612, 93_849);
        plan.AllowBurstWindow("p4", 202_612, 222_612);

        plan.OnMechanic("p4_9906_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 1500)
            .Note("P4 群龙八重奏旋风冲+百万核爆（击退前开亲疏自行）", "P4 Twisting Dive (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万核爆（双体复活转火期致命AOE交行吟）", "P4 Megaflare (Magical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_9961_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 万亿核爆（进黄金巴哈前致命AOE交大地神增疗）", "P4 Teraflare (Magical Raidwide / Lethal) - Nature's Minne (party healing boost)")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
