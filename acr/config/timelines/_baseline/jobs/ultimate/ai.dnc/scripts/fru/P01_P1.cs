using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ImprovisationKey = new("improvisation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 光焰圆光（Magical/Raidwide/Lethal）· 防守之桑巴", "[D3] P1 Burnished Glory (Magical Raidwide / Lethal) - Shield Samba")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 光焰圆光（Magical/Raidwide/Lethal）· 即兴表演", "[D3] P1 Burnished Glory (Magical Raidwide / Lethal) - Improvisation")
            .Run(TryImprovisation);

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 光焰圆光（Magical/Raidwide/Lethal）· 治疗之华尔兹", "[D3] P1 Burnished Glory (Magical Raidwide / Lethal) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }

    private static void TryImprovisation(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ImprovisationKey))
            ctx.InvokeCommand("mit.party.improvisation");
    }
}
