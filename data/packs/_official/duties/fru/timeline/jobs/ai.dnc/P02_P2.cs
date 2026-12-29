using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Dancer;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ImprovisationKey = new("improvisation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 17047, 25047);
        plan.AllowBurstWindow("p2", 77047, 97047);
        plan.HoldBurstWindow("p2", 179036, 204787);
        plan.AllowBurstWindow("p2", 204787, 224787);
        plan.AllowBurstWindow("p2", 257047, 265047);

        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 钻石星尘（Magical/Raidwide/Lethal）· 防守之桑巴", "[D3] P2 Diamond Dust (Magical Raidwide / Lethal) - Shield Samba")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40211_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 神圣射线（Magical/Raidwide/Lethal）· 治疗之华尔兹", "[D3] P2 Hallowed Ray (Magical Raidwide / Lethal) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 光之失控（Magical/Raidwide/Lethal）· 即兴表演", "[D3] P2 Light Rampant (Magical Raidwide / Lethal) - Improvisation")
            .Run(TryImprovisation);

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 光之失控（Magical/Raidwide/Lethal）· 防守之桑巴", "[D3] P2 Light Rampant (Magical Raidwide / Lethal) - Shield Samba")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 融合光波（Magical/Raidwide/Lethal）· 即兴表演", "[D3] P2 Junction (Magical Raidwide / Lethal) - Improvisation")
            .Run(TryImprovisation);

        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 融合光波（Magical/Raidwide/Lethal）· 防守之桑巴", "[D3] P2 Junction (Magical Raidwide / Lethal) - Shield Samba")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P2 融合光波（Magical/Raidwide/Lethal）· 治疗之华尔兹", "[D3] P2 Junction (Magical Raidwide / Lethal) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }

    private static void TryImprovisation(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ImprovisationKey))
            ctx.InvokeCommand("mit.party.improvisation");
    }
}
