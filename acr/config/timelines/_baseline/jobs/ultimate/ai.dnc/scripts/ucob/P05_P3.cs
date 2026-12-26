using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Dancer;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 32347, 40347);
        plan.HoldBurstWindow("p3", 92347, 112517);
        plan.AllowBurstWindow("p3", 121991, 132517);
        plan.AllowBurstWindow("p3", 212347, 218923);
        plan.AllowBurstWindow("p3", 238260, 245585);

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 十亿核爆（Magical/Raidwide/Lethal）· 防守之桑巴团减（Lv56）", "[D3] P3 Gigaflare (Magical Raidwide / Lethal) - Shield Samba (party mit, Lv56)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 天崩地裂（Magical/Raidwide/Lethal）· 防守之桑巴团减（Lv56）", "[D3] P3 Heavensfall (Magical Raidwide / Lethal) - Shield Samba (party mit, Lv56)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 十亿核爆 · 治疗之华尔兹（Lv52）", "[D3] P3 Gigaflare - Curing Waltz (Lv52)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9912_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 天崩地裂 · 治疗之华尔兹（Lv52）", "[D3] P3 Heavensfall - Curing Waltz (Lv52)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 十亿核爆 · 治疗之华尔兹（Lv52）", "[D3] P3 Gigaflare - Curing Waltz (Lv52)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
