using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Dancer;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ImprovisationKey = new("improvisation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31927, 51927);
        plan.AllowBurstWindow("p6", 116852, 124852);
        plan.AllowBurstWindow("p6", 151927, 158970);

        plan.OnMechanic("p6_27970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 无尽轮回（Magical/Raidwide/Lethal）· 防守之桑巴 · 远敏90s团减", "[D3] P6 Akh Afah (Magical Raidwide / Lethal) - Shield Samba - ranged 90s party mit")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27974_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 死亡轮回（Magical/Raidwide/High）· 治疗之华尔兹", "[D3] P6 Akh Morn (Magical Raidwide / High) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd()
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27967_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 圣力俯冲（Magical/Raidwide/Lethal）· 防守之桑巴 · 远敏90s团减", "[D3] P6 Cauterize (Magical Raidwide / Lethal) - Shield Samba - ranged 90s party mit")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27966_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P6 邪炎俯冲（Magical/Raidwide/High）· 即兴表演", "[D3] P6 Cauterize (Magical Raidwide / High) - Improvisation")
            .Run(TryImprovisation);
    }

    private static void TryImprovisation(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ImprovisationKey))
            ctx.InvokeCommand("mit.party.improvisation");
    }
}
