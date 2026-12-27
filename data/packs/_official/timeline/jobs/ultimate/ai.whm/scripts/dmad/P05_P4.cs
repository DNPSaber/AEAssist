using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.WhiteMage;

public sealed class P05_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey LiturgyKey = new("liturgy-of-the-bell");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73898, 88898);
        plan.AllowBurstWindow("p4", 193898, 208898);

        plan.OnMechanic("p4_47858_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 开场AOE（Magical/Raidwide/High）· 全大赦", "[H1] P4 Opener Raidwide (47858) (Magical Raidwide / High) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷暴死刑 #1a（Magical/TankBuster/Lethal）· 神祝祷(MT) · 单减MT", "[H1] P4 Thunder TB #1a (47884) (Magical TankBuster / Lethal) - Divine Benison [target=mt] - spot mit MT")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷暴死刑 #1a（Magical/TankBuster/Lethal）· 神祝祷(ST) · 单减ST", "[H2] P4 Thunder TB #1a (47884) (Magical TankBuster / Lethal) - Divine Benison [target=st] - spot mit ST")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47861_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 双体强死刑（Magical/TankBuster/Lethal）· 水流幕(MT) · 单减MT", "[H1] P4 Dual Heavy TB (47861) (Magical TankBuster / Lethal) - Aquaveil [target=mt] - spot mit MT")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47861_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 双体强死刑（Magical/TankBuster/Lethal）· 水流幕(ST) · 单减ST", "[H2] P4 Dual Heavy TB (47861) (Magical TankBuster / Lethal) - Aquaveil [target=st] - spot mit ST")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 致命八段连击（Magical/MultiHit/Lethal）· 节制", "[H1] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 致命八段连击（Magical/MultiHit/Lethal）· 全大赦", "[H2] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷暴死刑 #2a（Magical/TankBuster/Lethal）· 神祝祷(MT) · 单减MT", "[H1] P4 Thunder TB #2a (47884) (Magical TankBuster / Lethal) - Divine Benison [target=mt] - spot mit MT")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷暴死刑 #2a（Magical/TankBuster/Lethal）· 神祝祷(ST) · 单减ST", "[H2] P4 Thunder TB #2a (47884) (Magical TankBuster / Lethal) - Divine Benison [target=st] - spot mit ST")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47850_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 致命全屏AOE（Magical/Raidwide/Lethal）· 全大赦", "[H1] P4 Lethal Raidwide (47850) (Magical Raidwide / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47850_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 致命全屏AOE（Magical/Raidwide/Lethal）· 节制", "[H2] P4 Lethal Raidwide (47850) (Magical Raidwide / Lethal) - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷暴死刑 #4a（Magical/TankBuster/Lethal）· 水流幕(MT) · 单减MT", "[H1] P4 Thunder TB #4a (47884) (Magical TankBuster / Lethal) - Aquaveil [target=mt] - spot mit MT")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷暴死刑 #4a（Magical/TankBuster/Lethal）· 水流幕(ST) · 单减ST", "[H2] P4 Thunder TB #4a (47884) (Magical TankBuster / Lethal) - Aquaveil [target=st] - spot mit ST")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 致命三段AOE #1（Magical/MultiHit/Lethal）· 礼仪之铃", "[H1] P4 Lethal 3-Hit Multi #1 (47868) (Magical MultiHit / Lethal) - Liturgy of the Bell")
            .Run(TryLiturgy);

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 致命三段AOE #1（Magical/MultiHit/Lethal）· 全大赦", "[H2] P4 Lethal 3-Hit Multi #1 (47868) (Magical MultiHit / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷暴死刑 #5a（Magical/TankBuster/Lethal）· 神祝祷(MT) · 单减MT", "[H1] P4 Thunder TB #5a (47884) (Magical TankBuster / Lethal) - Divine Benison [target=mt] - spot mit MT")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷暴死刑 #5a（Magical/TankBuster/Lethal）· 神祝祷(ST) · 单减ST", "[H2] P4 Thunder TB #5a (47884) (Magical TankBuster / Lethal) - Divine Benison [target=st] - spot mit ST")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 致命三段AOE #2（Magical/MultiHit/Lethal）· 全大赦", "[H1] P4 Lethal 3-Hit Multi #2 (47868) (Magical MultiHit / Lethal) - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd()
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 结尾死刑（Magical/TankBuster/Lethal）· 水流幕(MT) · 单减MT", "[H1] P4 Finale TB (47868) (Magical TankBuster / Lethal) - Aquaveil [target=mt] - spot mit MT")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 结尾死刑（Magical/TankBuster/Lethal）· 水流幕(ST) · 单减ST", "[H2] P4 Finale TB (47868) (Magical TankBuster / Lethal) - Aquaveil [target=st] - spot mit ST")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, LiturgyKey))
            ctx.InvokeCommand("mit.party.liturgy");
    }
}
