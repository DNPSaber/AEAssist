using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.WhiteMage;

public sealed class P08_P7Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey LiturgyKey = new("liturgy-of-the-bell");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58324);
        plan.AllowBurstWindow("p7", 58324, 73324);
        plan.AllowBurstWindow("p7", 178324, 193324);
        plan.AllowBurstWindow("p7", 298324, 313324);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 宇宙记忆（Magical/Raidwide/Lethal） · 节制", "[H1] P6 Cosmo Memory (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 宇宙记忆（Magical/Raidwide/Lethal） · 节制", "[H2] P6 Cosmo Memory (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 礼赞之铃", "[H1] P6 Cosmo Dive (Magical Raidwide / Lethal) - Liturgy of the Bell")
            .Run(TryLiturgy);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 礼赞之铃", "[H2] P6 Cosmo Dive (Magical Raidwide / Lethal) - Liturgy of the Bell")
            .Run(TryLiturgy);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 水流幕(mt)", "[H1] P6 Cosmo Dive (Magical TankBuster / Lethal) - Aquaveil [target=mt]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("aquaveil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 宇宙龙炎（Magical/TankBuster/Lethal） · 水流幕(mt)", "[H2] P6 Cosmo Dive (Magical TankBuster / Lethal) - Aquaveil [target=mt]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("aquaveil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 波动炮（Magical/Raidwide/Lethal） · 全大赦", "[H1] P6 Wave Cannon (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 波动炮（Magical/Raidwide/Lethal） · 全大赦", "[H2] P6 Wave Cannon (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 节制", "[H1] P6 Cosmo Dive (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 节制", "[H2] P6 Cosmo Dive (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31670_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 魔数（Magical/Raidwide/Lethal） · 全大赦", "[H1] P6 Magic Number (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31670_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 魔数（Magical/Raidwide/Lethal） · 全大赦", "[H2] P6 Magic Number (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 代码：＊能＊（Magical/TankBuster/Lethal） · 水流幕(boss_target)", "[H1] P6 Run: ****mi* (Magical TankBuster / Lethal) - Aquaveil [target=boss_target]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd()
            .Confirm("aquaveil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 代码：＊能＊（Magical/TankBuster/Lethal） · 水流幕(boss_target)", "[H2] P6 Run: ****mi* (Magical TankBuster / Lethal) - Aquaveil [target=boss_target]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd()
            .Confirm("aquaveil", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, LiturgyKey))
            ctx.InvokeCommand("mit.party.liturgy");
    }
}
