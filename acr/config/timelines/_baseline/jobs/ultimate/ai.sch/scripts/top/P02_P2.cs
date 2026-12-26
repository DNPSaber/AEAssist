using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Scholar;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 18384);
        plan.AllowBurstWindow("p2", 123384, 138384);

        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 太阳射线（Magical/TankBuster/Lethal） · 深谋远虑(mt)", "[H2] P2 Solar Ray (Magical TankBuster / Lethal) - Excogitation [target=mt]")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 太阳射线（Magical/TankBuster/Lethal） · 深谋远虑(mt)", "[H1] P2 Solar Ray (Magical TankBuster / Lethal) - Excogitation [target=mt]")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 太阳射线（Magical/TankBuster/Lethal） · 生命回生法(st)", "[H2] P2 Solar Ray (Magical TankBuster / Lethal) - Protraction [target=st]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 太阳射线（Magical/TankBuster/Lethal） · 生命回生法(st)", "[H1] P2 Solar Ray (Magical TankBuster / Lethal) - Protraction [target=st]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 野战治疗阵", "[H2] P2 Optimized Meteor (Magical MultiHit / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 野战治疗阵", "[H1] P2 Optimized Meteor (Magical MultiHit / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 异想的幻光", "[H2] P2 Optimized Meteor (Magical MultiHit / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 异想的幻光", "[H1] P2 Optimized Meteor (Magical MultiHit / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 宇宙记忆（Magical/Raidwide/Lethal） · 疾风怒涛之计", "[H2] P2 Cosmo Memory (Magical Raidwide / Lethal) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 宇宙记忆（Magical/Raidwide/Lethal） · 疾风怒涛之计", "[H1] P2 Cosmo Memory (Magical Raidwide / Lethal) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryExcogitationMt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ExcogitationKey))
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"));
    }
}
