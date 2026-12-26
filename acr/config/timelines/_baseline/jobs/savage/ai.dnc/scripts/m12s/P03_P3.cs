using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Dancer;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34849, 54849);
        plan.AllowBurstWindow("p3", 94849, 102849);
        plan.AllowBurstWindow("p3", 154849, 174849);
        plan.AllowBurstWindow("p3", 214849, 222849);
        plan.AllowBurstWindow("p3", 274849, 294849);
        plan.AllowBurstWindow("p3", 334849, 342849);
        plan.AllowBurstWindow("p3", 394849, 414849);
        plan.AllowBurstWindow("p3", 454849, 462849);
        plan.AllowBurstWindow("p3", 514849, 534849);
        plan.AllowBurstWindow("p3", 574849, 582849);
        plan.AllowBurstWindow("p3", 634849, 654849);
        plan.AllowBurstWindow("p3", 694849, 700849);

        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 境中奇焰 (Raidwide/Magical/Lethal) · 即兴表演团队辅助", "[D3] Arcadia Aflame (Magical Raidwide / Lethal) - Improvisation (party utility)")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd()
            .Confirm("improvisation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 强力魔法 (MultiHit/Magical/High) · 守卫之桑巴团减", "[D3] Mighty Magic (Magical MultiHit / High) - Shield Samba (party mit)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 强力魔法 (MultiHit/Magical/High) · 治疗之华尔兹团血回复", "[D3] Mighty Magic (Magical MultiHit / High) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 魔力爆发 (MultiHit/Magical/High) · 治疗之华尔兹团血回复", "[D3] Mana Burst (Magical MultiHit / High) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46312_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 重猛击 (Raidwide/Magical/High) · 即兴表演团队辅助", "[D3] Heavy Slam (Magical Raidwide / High) - Improvisation (party utility)")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd()
            .Confirm("improvisation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 境中奇焰 (Raidwide/Magical/Lethal) · 守卫之桑巴团减", "[D3] Arcadia Aflame (Magical Raidwide / Lethal) - Shield Samba (party mit)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 境中奇焰 (Raidwide/Magical/Lethal) · 治疗之华尔兹团血回复", "[D3] Arcadia Aflame (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 境中奇梦 (Raidwide/Magical/Lethal) · 即兴表演团队辅助", "[D3] Idyllic Dream (Magical Raidwide / Lethal) - Improvisation (party utility)")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd()
            .Confirm("improvisation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 林德布鲁姆陨石 (Raidwide/Magical/Lethal) · 守卫之桑巴团减", "[D3] Lindwurm's Meteor (Magical Raidwide / Lethal) - Shield Samba (party mit)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 林德布鲁姆陨石 (Raidwide/Magical/Lethal) · 治疗之华尔兹团血回复", "[D3] Lindwurm's Meteor (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 林德布鲁姆闪耀 (MultiHit/Magical/High) · 即兴表演团队辅助", "[D3] Lindwurm's Glare (Magical MultiHit / High) - Improvisation (party utility)")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd()
            .Confirm("improvisation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 境中奇梦 (Raidwide/Magical/Lethal) · 守卫之桑巴团减", "[D3] Idyllic Dream (Magical Raidwide / Lethal) - Shield Samba (party mit)")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 境中奇梦 (Raidwide/Magical/Lethal) · 治疗之华尔兹团血回复", "[D3] Idyllic Dream (Magical Raidwide / Lethal) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
    }
}
