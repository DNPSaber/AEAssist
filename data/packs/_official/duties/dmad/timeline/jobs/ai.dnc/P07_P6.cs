using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Dancer;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10607, 17636);
        plan.AllowBurstWindow("p6", 65472, 73472);
        plan.AllowBurstWindow("p6", 130607, 150607);
        plan.AllowBurstWindow("p6", 185472, 193472);
        plan.AllowBurstWindow("p6", 250607, 268472);

        plan.OnMechanic("p6_47926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 究极连发 #2（Magical/Raidwide/Lethal）· 防守之桑巴 · 90s团减", "[D3] P6 Ultima Spam #2 (47926) (Magical Raidwide / Lethal) - Shield Samba - 90s party mit")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47926_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 究极连发 #4（Magical/Raidwide/Lethal）· 即兴表演", "[D3] P6 Ultima Spam #4 (47926) (Magical Raidwide / Lethal) - Improvisation")
            .UseCommand("mit.party.improvisation")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47926_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 究极连发 #4（Magical/Raidwide/Lethal）· 治疗之华尔兹", "[D3] P6 Ultima Spam #4 (47926) (Magical Raidwide / Lethal) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }
}
