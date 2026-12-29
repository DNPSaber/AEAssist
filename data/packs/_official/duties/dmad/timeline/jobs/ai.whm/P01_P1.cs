using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey LiturgyKey = new("liturgy-of-the-bell");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 水流幕(MT) · 单减MT", "[H1] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Aquaveil [target=mt] - spot mit MT")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 水流幕(ST) · 单减ST", "[H2] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Aquaveil [target=st] - spot mit ST")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50401_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 神祝祷(MT) · 单减MT", "[H1] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Divine Benison [target=mt] - spot mit MT")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50401_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 神祝祷(ST) · 单减ST", "[H2] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Divine Benison [target=st] - spot mit ST")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 爆炸（Magical/MultiHit/Lethal）· 节制", "[H1] P1 Explosion (Magical MultiHit / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 爆炸（Magical/MultiHit/Lethal）· 全大赦", "[H2] P1 Explosion (Magical MultiHit / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 制裁之光（Magical/Raidwide/Lethal）· 全大赦", "[H1] P1 Light of Judgment (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 制裁之光（Magical/Raidwide/Lethal）· 节制", "[H2] P1 Light of Judgment (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 超驱动（Magical/TankBuster/Lethal）· 神祝祷(MT) · 单减MT", "[H1] P1 Hyperdrive (Magical TankBuster / Lethal) - Divine Benison [target=mt] - spot mit MT")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 超驱动（Magical/TankBuster/Lethal）· 神祝祷(ST) · 单减ST", "[H2] P1 Hyperdrive (Magical TankBuster / Lethal) - Divine Benison [target=st] - spot mit ST")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 水流幕(MT) · 单减MT", "[H1] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Aquaveil [target=mt] - spot mit MT")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 恶狠狠毁荡（Magical/TankBuster/Lethal）· 水流幕(ST) · 单减ST", "[H2] P1 Revolting Ruin III (Magical TankBuster / Lethal) - Aquaveil [target=st] - spot mit ST")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 制裁之光（Magical/Raidwide/Lethal）· 全大赦", "[H1] P1 Light of Judgment (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 制裁之光（Magical/Raidwide/Lethal）· 礼仪之铃", "[H2] P1 Light of Judgment (Magical Raidwide / Lethal) - Liturgy of the Bell")
            .Run(TryLiturgy);

        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 超驱动（Magical/TankBuster/Lethal）· 神祝祷(MT) · 单减MT", "[H1] P1 Hyperdrive (Magical TankBuster / Lethal) - Divine Benison [target=mt] - spot mit MT")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 超驱动（Magical/TankBuster/Lethal）· 神祝祷(ST) · 单减ST", "[H2] P1 Hyperdrive (Magical TankBuster / Lethal) - Divine Benison [target=st] - spot mit ST")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, LiturgyKey))
            ctx.InvokeCommand("mit.party.liturgy");
    }
}
