using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.WhiteMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey LiturgyKey = new("liturgy-of-the-bell");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 18384);
        plan.AllowBurstWindow("p2", 123384, 138384);

        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 太阳射线（Magical/TankBuster/Lethal） · 水流幕(mt)", "[H1] P2 Solar Ray (Magical TankBuster / Lethal) - Aquaveil [target=mt]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("aquaveil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 太阳射线（Magical/TankBuster/Lethal） · 水流幕(mt)", "[H2] P2 Solar Ray (Magical TankBuster / Lethal) - Aquaveil [target=mt]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("aquaveil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 太阳射线（Magical/TankBuster/Lethal） · 神祝祷(st)", "[H1] P2 Solar Ray (Magical TankBuster / Lethal) - Divine Benison [target=st]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 太阳射线（Magical/TankBuster/Lethal） · 神祝祷(st)", "[H2] P2 Solar Ray (Magical TankBuster / Lethal) - Divine Benison [target=st]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 礼赞之铃", "[H1] P2 Optimized Meteor (Magical MultiHit / Lethal) - Liturgy of the Bell")
            .Run(TryLiturgy);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 礼赞之铃", "[H2] P2 Optimized Meteor (Magical MultiHit / Lethal) - Liturgy of the Bell")
            .Run(TryLiturgy);

        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 宇宙记忆（Magical/Raidwide/Lethal） · 节制", "[H1] P2 Cosmo Memory (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 宇宙记忆（Magical/Raidwide/Lethal） · 节制", "[H2] P2 Cosmo Memory (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, LiturgyKey))
            ctx.InvokeCommand("mit.party.liturgy");
    }
}
