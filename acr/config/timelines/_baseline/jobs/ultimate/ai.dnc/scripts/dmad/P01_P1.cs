using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 145000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 爆炸（Magical/MultiHit/Lethal）· 防守之桑巴 · 90s团减", "[D3] P1 Explosion (Magical MultiHit / Lethal) - Shield Samba - 90s party mit")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 制裁之光（Magical/Raidwide/Lethal）· 即兴表演", "[D3] P1 Light of Judgment (Magical Raidwide / Lethal) - Improvisation")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 制裁之光（Magical/Raidwide/Lethal）· 治疗之华尔兹", "[D3] P1 Light of Judgment (Magical Raidwide / Lethal) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
