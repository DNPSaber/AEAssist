using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Sage;

public sealed class P05_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73898, 93898);
        plan.AllowBurstWindow("p4", 193898, 213898);

        plan.OnMechanic("p4_47858_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 开场AOE（Magical/Raidwide/High）· 坚角清汁", "[H1] P4 Opener Raidwide (47858) (Magical Raidwide / High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷暴死刑 #1a（Magical/TankBuster/Lethal）· 白牛清汁(MT) · 单减MT", "[H1] P4 Thunder TB #1a (47884) (Magical TankBuster / Lethal) - Taurochole [target=mt] - spot mit MT")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷暴死刑 #1a（Magical/TankBuster/Lethal）· 白牛清汁(ST) · 单减ST", "[H2] P4 Thunder TB #1a (47884) (Magical TankBuster / Lethal) - Taurochole [target=st] - spot mit ST")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47861_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 双体强死刑（Magical/TankBuster/Lethal）· 自生(MT) · 单减MT", "[H1] P4 Dual Heavy TB (47861) (Magical TankBuster / Lethal) - Krasis [target=mt] - spot mit MT")
            .Run(InvokeKrasisMtIfReady);

        plan.OnMechanic("p4_47861_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 双体强死刑（Magical/TankBuster/Lethal）· 自生(ST) · 单减ST", "[H2] P4 Dual Heavy TB (47861) (Magical TankBuster / Lethal) - Krasis [target=st] - spot mit ST")
            .Run(InvokeKrasisStIfReady);

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 致命八段连击（Magical/MultiHit/Lethal）· 整体论", "[H1] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 致命八段连击（Magical/MultiHit/Lethal）· 坚角清汁", "[H2] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷暴死刑 #2a（Magical/TankBuster/Lethal）· 白牛清汁(MT) · 单减MT", "[H1] P4 Thunder TB #2a (47884) (Magical TankBuster / Lethal) - Taurochole [target=mt] - spot mit MT")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷暴死刑 #2a（Magical/TankBuster/Lethal）· 白牛清汁(ST) · 单减ST", "[H2] P4 Thunder TB #2a (47884) (Magical TankBuster / Lethal) - Taurochole [target=st] - spot mit ST")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47850_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 致命全屏AOE（Magical/Raidwide/Lethal）· 坚角清汁", "[H1] P4 Lethal Raidwide (47850) (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47850_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 致命全屏AOE（Magical/Raidwide/Lethal）· 泛输血", "[H2] P4 Lethal Raidwide (47850) (Magical Raidwide / Lethal) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷暴死刑 #4a（Magical/TankBuster/Lethal）· 自生(MT) · 单减MT", "[H1] P4 Thunder TB #4a (47884) (Magical TankBuster / Lethal) - Krasis [target=mt] - spot mit MT")
            .Run(InvokeKrasisMtIfReady);

        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷暴死刑 #4a（Magical/TankBuster/Lethal）· 自生(ST) · 单减ST", "[H2] P4 Thunder TB #4a (47884) (Magical TankBuster / Lethal) - Krasis [target=st] - spot mit ST")
            .Run(InvokeKrasisStIfReady);

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 致命三段AOE #1（Magical/MultiHit/Lethal）· 智慧之爱", "[H1] P4 Lethal 3-Hit Multi #1 (47868) (Magical MultiHit / Lethal) - Philosophia")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd()
            .Confirm("philosophia", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 致命三段AOE #1（Magical/MultiHit/Lethal）· 坚角清汁", "[H2] P4 Lethal 3-Hit Multi #1 (47868) (Magical MultiHit / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷暴死刑 #5a（Magical/TankBuster/Lethal）· 白牛清汁(MT) · 单减MT", "[H1] P4 Thunder TB #5a (47884) (Magical TankBuster / Lethal) - Taurochole [target=mt] - spot mit MT")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷暴死刑 #5a（Magical/TankBuster/Lethal）· 白牛清汁(ST) · 单减ST", "[H2] P4 Thunder TB #5a (47884) (Magical TankBuster / Lethal) - Taurochole [target=st] - spot mit ST")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 致命三段AOE #2（Magical/MultiHit/Lethal）· 坚角清汁", "[H1] P4 Lethal 3-Hit Multi #2 (47868) (Magical MultiHit / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 结尾死刑（Magical/TankBuster/Lethal）· 自生(MT) · 单减MT", "[H1] P4 Finale TB (47868) (Magical TankBuster / Lethal) - Krasis [target=mt] - spot mit MT")
            .Run(InvokeKrasisMtIfReady);

        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 结尾死刑（Magical/TankBuster/Lethal）· 自生(ST) · 单减ST", "[H2] P4 Finale TB (47868) (Magical TankBuster / Lethal) - Krasis [target=st] - spot mit ST")
            .Run(InvokeKrasisStIfReady);
    }

    private static void InvokeKrasisMtIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void InvokeKrasisStIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("st"));
    }
}
