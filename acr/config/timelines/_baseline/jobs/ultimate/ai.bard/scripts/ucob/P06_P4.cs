using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Bard;

public sealed class P06_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 82_612, 93_849);
        plan.AllowBurstWindow("p4", 202_612, 222_612);

        plan.OnMechanic("p4", "p4_9906_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P4 旋风冲（Physical/Knockback/Medium）· 防击退（FFLogs 78%）", "P4 Twisting Dive (Physical Knockback / Medium) - knockback immunity (FFLogs 78%)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_9950_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 百万核爆（Magical/Raidwide/Lethal）· 行吟团减（Lv56）", "[D3] P4 Megaflare (Magical Raidwide / Lethal) - Troubadour (party mit, Lv56)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9961_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 万亿核爆（Magical/Raidwide/Lethal）· 行吟团减（Lv56）", "[D3] P4 Teraflare (Magical Raidwide / Lethal) - Troubadour (party mit, Lv56)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 百万核爆 · 大地神增疗（Lv66）", "[D3] P4 Megaflare - Nature's Minne (Lv66)")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
