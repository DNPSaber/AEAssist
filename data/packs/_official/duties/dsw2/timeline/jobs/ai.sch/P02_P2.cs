using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Scholar;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 73845, 88845);

        plan.OnMechanic("p2_26388_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 暴君之瞳（Magical/Raidwide/Lethal）· 野战治疗阵", "[H1] P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_26388_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 暴君之瞳（Magical/Raidwide/Lethal）· 野战治疗阵", "[H2] P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 追魂炮（Magical/TankBuster/Lethal）· 生命回生法(MT)", "[H1] P2 Soul Tether (Magical TankBuster / Lethal) - Protraction [target=mt]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 追魂炮（Magical/TankBuster/Lethal）· 生命回生法(ST)", "[H2] P2 Soul Tether (Magical TankBuster / Lethal) - Protraction [target=st]")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }
}
