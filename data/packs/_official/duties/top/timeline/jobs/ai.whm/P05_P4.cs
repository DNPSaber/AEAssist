using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.WhiteMage;

public sealed class P05_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey LiturgyKey = new("liturgy-of-the-bell");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.OnMechanic("p4_31615_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 波动炮（Magical/Raidwide/High） · 礼赞之铃", "[H1] P4 Wave Cannon (Magical Raidwide / High) - Liturgy of the Bell")
            .Run(TryLiturgy);

        plan.OnMechanic("p4_31615_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 波动炮（Magical/Raidwide/High） · 礼赞之铃", "[H2] P4 Wave Cannon (Magical Raidwide / High) - Liturgy of the Bell")
            .Run(TryLiturgy);

        plan.OnMechanic("p4_31612_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 蓝屏（Magical/Raidwide/Lethal） · 全大赦", "[H1] P4 Blue Screen (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_31612_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 蓝屏（Magical/Raidwide/Lethal） · 全大赦", "[H2] P4 Blue Screen (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, LiturgyKey))
            ctx.InvokeCommand("mit.party.liturgy");
    }
}
