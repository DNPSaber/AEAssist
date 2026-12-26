using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Dancer;

public sealed class P06_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 62442, 70442);
        plan.AllowBurstWindow("p4", 82612, 93849);
        plan.AllowBurstWindow("p4", 182442, 190442);
        plan.AllowBurstWindow("p4", 202612, 222612);

        plan.OnMechanic("p4", "p4_9906_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P4 旋风冲（Physical/Knockback/Medium）· 防击退（FFLogs 78%）", "P4 Twisting Dive (Physical Knockback / Medium) - knockback immunity (FFLogs 78%)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_9950_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 百万核爆（Magical/Raidwide/Lethal）· 防守之桑巴团减（Lv56）", "[D3] P4 Megaflare (Magical Raidwide / Lethal) - Shield Samba (party mit, Lv56)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9961_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 万亿核爆（Magical/Raidwide/Lethal）· 防守之桑巴团减（Lv56）", "[D3] P4 Teraflare (Magical Raidwide / Lethal) - Shield Samba (party mit, Lv56)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4", "p4_9914_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 百万核爆 · 治疗之华尔兹（Lv52）", "[D3] P4 Megaflare - Curing Waltz (Lv52)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_9961_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 万亿核爆 · 治疗之华尔兹（Lv52）", "[D3] P4 Teraflare - Curing Waltz (Lv52)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
