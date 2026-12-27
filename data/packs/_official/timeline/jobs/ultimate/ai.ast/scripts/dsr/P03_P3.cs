using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Astrologian;

public sealed class P03_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey MacrocosmosKey = new("macrocosmos");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 64618, 84311);

        plan.OnMechanic("p3_26810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 苦闷怒嚎（Magical/Raidwide/High）· 大宇宙", "[H1] P3 Resentment (Magical Raidwide / High) - Macrocosmos")
            .Run(TryMacrocosmos);

        plan.OnMechanic("p3_26820_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 幻象冲（Physical/TankBuster/High）· 天星交错(MT)", "[H1] P3 Mirage Dive (Physical TankBuster / High) - Celestial Intersection [target=mt]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_26820_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 幻象冲（Physical/TankBuster/High）· 天星交错(ST)", "[H2] P3 Mirage Dive (Physical TankBuster / High) - Celestial Intersection [target=st]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryMacrocosmos(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, MacrocosmosKey))
            ctx.InvokeCommand("mit.party.macrocosmos");
    }
}
