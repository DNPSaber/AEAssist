using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Scholar;

public sealed class P08_P7Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58324);
        plan.AllowBurstWindow("p7", 58324, 73324);
        plan.AllowBurstWindow("p7", 178324, 193324);
        plan.AllowBurstWindow("p7", 298324, 313324);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 宇宙记忆（Magical/Raidwide/Lethal） · 野战治疗阵", "[H2] P6 Cosmo Memory (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 宇宙记忆（Magical/Raidwide/Lethal） · 野战治疗阵", "[H1] P6 Cosmo Memory (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 疾风怒涛之计", "[H2] P6 Cosmo Dive (Magical Raidwide / Lethal) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 疾风怒涛之计", "[H1] P6 Cosmo Dive (Magical Raidwide / Lethal) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 深谋远虑(mt)", "[H2] P6 Cosmo Dive (Magical TankBuster / Lethal) - Excogitation [target=mt]")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 深谋远虑(mt)", "[H1] P6 Cosmo Dive (Magical TankBuster / Lethal) - Excogitation [target=mt]")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 波动炮（Magical/Raidwide/Lethal） · 野战治疗阵", "[H2] P6 Wave Cannon (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 波动炮（Magical/Raidwide/Lethal） · 野战治疗阵", "[H1] P6 Wave Cannon (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 波动炮（Magical/Raidwide/Lethal） · 异想的幻光", "[H2] P6 Wave Cannon (Magical Raidwide / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 波动炮（Magical/Raidwide/Lethal） · 异想的幻光", "[H1] P6 Wave Cannon (Magical Raidwide / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 野战治疗阵", "[H2] P6 Cosmo Dive (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 野战治疗阵", "[H1] P6 Cosmo Dive (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_31670_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 魔数（Magical/Raidwide/Lethal） · 炽天召唤", "[H2] P6 Magic Number (Magical Raidwide / Lethal) - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_31670_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 魔数（Magical/Raidwide/Lethal） · 炽天召唤", "[H1] P6 Magic Number (Magical Raidwide / Lethal) - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 代码：＊能＊（Magical/TankBuster/Lethal） · 深谋远虑(boss_target)", "[H2] P6 Run: ****mi* (Magical TankBuster / Lethal) - Excogitation [target=boss_target]")
            .Run(TryExcogitationBoss);

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 代码：＊能＊（Magical/TankBuster/Lethal） · 深谋远虑(boss_target)", "[H1] P6 Run: ****mi* (Magical TankBuster / Lethal) - Excogitation [target=boss_target]")
            .Run(TryExcogitationBoss);
    }

    private static void TryExcogitationMt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ExcogitationKey))
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void TryExcogitationBoss(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ExcogitationKey))
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("boss_target"));
    }
}
