using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Sage;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10607, 17636);
        plan.AllowBurstWindow("p6", 130607, 150607);
        plan.AllowBurstWindow("p6", 250607, 268472);

        plan.OnMechanic("p6_50771_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 魔击（Magical/TankBuster/Lethal）· 自生(MT) · 单减MT", "[H1] P6 Fell Forces (Magical TankBuster / Lethal) - Krasis [target=mt] - spot mit MT")
            .Run(InvokeKrasisMtIfReady);

        plan.OnMechanic("p6_50771_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 魔击（Magical/TankBuster/Lethal）· 自生(ST) · 单减ST", "[H2] P6 Fell Forces (Magical TankBuster / Lethal) - Krasis [target=st] - spot mit ST")
            .Run(InvokeKrasisStIfReady);

        plan.OnMechanic("p6_47955_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 连续死刑 #1b（Magical/TankBuster/Lethal）· 白牛清汁(MT) · 单减MT", "[H1] P6 Swap TB #1b (47955) (Magical TankBuster / Lethal) - Taurochole [target=mt] - spot mit MT")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47955_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 连续死刑 #1b（Magical/TankBuster/Lethal）· 白牛清汁(ST) · 单减ST", "[H2] P6 Swap TB #1b (47955) (Magical TankBuster / Lethal) - Taurochole [target=st] - spot mit ST")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47937_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 二段多段AOE（Magical/MultiHit/High）· 坚角清汁", "[H1] P6 Multi #2 (47937) (Magical MultiHit / High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_50771_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 魔击（Magical/TankBuster/Lethal）· 白牛清汁(MT) · 单减MT", "[H1] P6 Fell Forces (Magical TankBuster / Lethal) - Taurochole [target=mt] - spot mit MT")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_50771_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 魔击（Magical/TankBuster/Lethal）· 白牛清汁(ST) · 单减ST", "[H2] P6 Fell Forces (Magical TankBuster / Lethal) - Taurochole [target=st] - spot mit ST")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47955_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 连续死刑 #2a（Magical/TankBuster/Lethal）· 自生(MT) · 单减MT", "[H1] P6 Swap TB #2a (47955) (Magical TankBuster / Lethal) - Krasis [target=mt] - spot mit MT")
            .Run(InvokeKrasisMtIfReady);

        plan.OnMechanic("p6_47955_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 连续死刑 #2a（Magical/TankBuster/Lethal）· 自生(ST) · 单减ST", "[H2] P6 Swap TB #2a (47955) (Magical TankBuster / Lethal) - Krasis [target=st] - spot mit ST")
            .Run(InvokeKrasisStIfReady);

        plan.OnMechanic("p6_47925_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 终章大招（Magical/Raidwide/Lethal）· 整体论", "[H1] P6 Finale Opener (47925) (Magical Raidwide / Lethal) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47929_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 究极连发 #1（Magical/Raidwide/Lethal）· 智慧之爱", "[H1] P6 Ultima Spam #1 (47929) (Magical Raidwide / Lethal) - Philosophia")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd()
            .Confirm("philosophia", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47929_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 究极连发 #3（Magical/Raidwide/Lethal）· 泛输血", "[H2] P6 Ultima Spam #3 (47929) (Magical Raidwide / Lethal) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47929_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 究极连发 #5（Magical/Raidwide/Lethal）· 坚角清汁", "[H1] P6 Ultima Spam #5 (47929) (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47926_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 究极连发 #6（Magical/Raidwide/Lethal）· 坚角清汁", "[H2] P6 Ultima Spam #6 (47926) (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47929_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 究极连发 #7（Magical/Raidwide/Lethal）· 智慧之爱", "[H2] P6 Ultima Spam #7 (47929) (Magical Raidwide / Lethal) - Philosophia")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd()
            .Confirm("philosophia", timeoutMs: 4000, phaseBound: true);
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
