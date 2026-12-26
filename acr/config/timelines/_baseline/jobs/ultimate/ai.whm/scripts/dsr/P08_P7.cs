using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.WhiteMage;

public sealed class P08_P7Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey LiturgyKey = new("liturgy-of-the-bell");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29754, 84086);
        plan.AllowBurstWindow("p7", 84086, 99086);
        plan.AllowBurstWindow("p7", 204086, 219086);

        plan.OnMechanic("p7_28063_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 三剑一体（Magical/TankBuster/High）· 水流幕(MT)", "[H1] P7 Trinity (Magical TankBuster / High) - Aquaveil [target=mt]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 三剑一体（Magical/TankBuster/High）· 水流幕(ST)", "[H2] P7 Trinity (Magical TankBuster / High) - Aquaveil [target=st]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28058_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 礼仪之铃", "[H1] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Liturgy of the Bell")
            .Run(TryLiturgy);

        plan.OnMechanic("p7_28114_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 节制", "[H2] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 三剑一体（Magical/TankBuster/High）· 神祝祷(MT)", "[H1] P7 Trinity (Magical TankBuster / High) - Divine Benison [target=mt]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 三剑一体（Magical/TankBuster/High）· 神祝祷(ST)", "[H2] P7 Trinity (Magical TankBuster / High) - Divine Benison [target=st]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_29453_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 死亡轮回剑（Magical/Raidwide/Low）· 全大赦", "[H1] P7 Akh Morn's Edge (Magical Raidwide / Low) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 三剑一体（Magical/TankBuster/High）· 水流幕(MT)", "[H1] P7 Trinity (Magical TankBuster / High) - Aquaveil [target=mt]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 三剑一体（Magical/TankBuster/High）· 水流幕(ST)", "[H2] P7 Trinity (Magical TankBuster / High) - Aquaveil [target=st]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 全大赦", "[H2] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_13", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 三剑一体（Magical/TankBuster/High）· 神祝祷(MT)", "[H1] P7 Trinity (Magical TankBuster / High) - Divine Benison [target=mt]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_13", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 三剑一体（Magical/TankBuster/High）· 神祝祷(ST)", "[H2] P7 Trinity (Magical TankBuster / High) - Divine Benison [target=st]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_29453_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 死亡轮回剑（Magical/Raidwide/Medium）· 节制", "[H2] P7 Akh Morn's Edge (Magical Raidwide / Medium) - Temperance")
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
