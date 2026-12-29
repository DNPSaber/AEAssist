using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.WhiteMage;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey LiturgyKey = new("liturgy-of-the-bell");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10607, 17636);
        plan.AllowBurstWindow("p6", 130607, 145607);
        plan.AllowBurstWindow("p6", 250607, 265607);

        plan.OnMechanic("p6_50771_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 魔击（Magical/TankBuster/Lethal）· 水流幕(MT) · 单减MT", "[H1] P6 Fell Forces (Magical TankBuster / Lethal) - Aquaveil [target=mt] - spot mit MT")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_50771_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 魔击（Magical/TankBuster/Lethal）· 水流幕(ST) · 单减ST", "[H2] P6 Fell Forces (Magical TankBuster / Lethal) - Aquaveil [target=st] - spot mit ST")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47955_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 连续死刑 #1b（Magical/TankBuster/Lethal）· 神祝祷(MT) · 单减MT", "[H1] P6 Swap TB #1b (47955) (Magical TankBuster / Lethal) - Divine Benison [target=mt] - spot mit MT")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47955_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 连续死刑 #1b（Magical/TankBuster/Lethal）· 神祝祷(ST) · 单减ST", "[H2] P6 Swap TB #1b (47955) (Magical TankBuster / Lethal) - Divine Benison [target=st] - spot mit ST")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47937_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 二段多段AOE（Magical/MultiHit/High）· 全大赦", "[H1] P6 Multi #2 (47937) (Magical MultiHit / High) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_50771_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 魔击（Magical/TankBuster/Lethal）· 神祝祷(MT) · 单减MT", "[H1] P6 Fell Forces (Magical TankBuster / Lethal) - Divine Benison [target=mt] - spot mit MT")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_50771_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 魔击（Magical/TankBuster/Lethal）· 神祝祷(ST) · 单减ST", "[H2] P6 Fell Forces (Magical TankBuster / Lethal) - Divine Benison [target=st] - spot mit ST")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47955_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 连续死刑 #2a（Magical/TankBuster/Lethal）· 水流幕(MT) · 单减MT", "[H1] P6 Swap TB #2a (47955) (Magical TankBuster / Lethal) - Aquaveil [target=mt] - spot mit MT")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47955_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 连续死刑 #2a（Magical/TankBuster/Lethal）· 水流幕(ST) · 单减ST", "[H2] P6 Swap TB #2a (47955) (Magical TankBuster / Lethal) - Aquaveil [target=st] - spot mit ST")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47925_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 终章大招（Magical/Raidwide/Lethal）· 节制", "[H1] P6 Finale Opener (47925) (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47929_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 究极连发 #1（Magical/Raidwide/Lethal）· 礼仪之铃", "[H1] P6 Ultima Spam #1 (47929) (Magical Raidwide / Lethal) - Liturgy of the Bell")
            .Run(TryLiturgy);

        plan.OnMechanic("p6_47929_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 究极连发 #3（Magical/Raidwide/Lethal）· 节制", "[H2] P6 Ultima Spam #3 (47929) (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47929_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 究极连发 #5（Magical/Raidwide/Lethal）· 全大赦", "[H1] P6 Ultima Spam #5 (47929) (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47926_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 究极连发 #6（Magical/Raidwide/Lethal）· 全大赦", "[H2] P6 Ultima Spam #6 (47926) (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47929_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 究极连发 #7（Magical/Raidwide/Lethal）· 礼仪之铃", "[H2] P6 Ultima Spam #7 (47929) (Magical Raidwide / Lethal) - Liturgy of the Bell")
            .Run(TryLiturgy);
    }

    private static void TryLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, LiturgyKey))
            ctx.InvokeCommand("mit.party.liturgy");
    }
}
