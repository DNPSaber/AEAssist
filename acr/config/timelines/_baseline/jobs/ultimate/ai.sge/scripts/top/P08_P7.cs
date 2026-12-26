using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Sage;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58324);
        plan.AllowBurstWindow("p7", 58324, 78324);
        plan.AllowBurstWindow("p7", 178324, 198324);
        plan.AllowBurstWindow("p7", 298324, 318324);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 宇宙记忆（Magical/Raidwide/Lethal） · 坚角清汁", "[H2] P6 Cosmo Memory (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 宇宙记忆（Magical/Raidwide/Lethal） · 坚角清汁", "[H1] P6 Cosmo Memory (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 整体论", "[H2] P6 Cosmo Dive (Magical Raidwide / Lethal) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 整体论", "[H1] P6 Cosmo Dive (Magical Raidwide / Lethal) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 白牛清汁(mt)", "[H2] P6 Cosmo Dive (Magical TankBuster / Lethal) - Taurochole [target=mt]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("taurochole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 白牛清汁(mt)", "[H1] P6 Cosmo Dive (Magical TankBuster / Lethal) - Taurochole [target=mt]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("taurochole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 波动炮（Magical/Raidwide/Lethal） · 坚角清汁", "[H2] P6 Wave Cannon (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 波动炮（Magical/Raidwide/Lethal） · 坚角清汁", "[H1] P6 Wave Cannon (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 波动炮（Magical/Raidwide/Lethal） · 泛输血", "[H2] P6 Wave Cannon (Magical Raidwide / Lethal) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 波动炮（Magical/Raidwide/Lethal） · 泛输血", "[H1] P6 Wave Cannon (Magical Raidwide / Lethal) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 坚角清汁", "[H2] P6 Cosmo Dive (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 坚角清汁", "[H1] P6 Cosmo Dive (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31670_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 魔数（Magical/Raidwide/Lethal） · 坚角清汁", "[H2] P6 Magic Number (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31670_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 魔数（Magical/Raidwide/Lethal） · 坚角清汁", "[H1] P6 Magic Number (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 代码：＊能＊（Magical/TankBuster/Lethal） · 白牛清汁(boss_target)", "[H2] P6 Run: ****mi* (Magical TankBuster / Lethal) - Taurochole [target=boss_target]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd()
            .Confirm("taurochole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 代码：＊能＊（Magical/TankBuster/Lethal） · 白牛清汁(boss_target)", "[H1] P6 Run: ****mi* (Magical TankBuster / Lethal) - Taurochole [target=boss_target]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd()
            .Confirm("taurochole", timeoutMs: 4000, phaseBound: true);
    }
}
