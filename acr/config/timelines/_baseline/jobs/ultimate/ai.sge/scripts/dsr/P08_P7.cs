using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Sage;

public sealed class P08_P7Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29754, 84086);
        plan.AllowBurstWindow("p7", 84086, 104086);
        plan.AllowBurstWindow("p7", 204086, 224086);

        plan.OnMechanic("p7_28063_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 三剑一体（Magical/TankBuster/High）· 智慧神佑(MT)", "[H1] P7 Trinity (Magical TankBuster / High) - Krasis [target=mt]")
            .Run(TryKrasisMt);

        plan.OnMechanic("p7_28063_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 三剑一体（Magical/TankBuster/High）· 智慧神佑(ST)", "[H2] P7 Trinity (Magical TankBuster / High) - Krasis [target=st]")
            .Run(TryKrasisSt);

        plan.OnMechanic("p7_29453_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 死亡轮回剑（Magical/Raidwide/High）· 坚角清汁", "[H1] P7 Akh Morn's Edge (Magical Raidwide / High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28114_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 泛输血", "[H2] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28115_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 整体论", "[H1] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28115_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 坚角清汁", "[H2] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 三剑一体（Magical/TankBuster/High）· 白牛清汁(MT)", "[H1] P7 Trinity (Magical TankBuster / High) - Taurochole [target=mt]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 三剑一体（Magical/TankBuster/High）· 白牛清汁(ST)", "[H2] P7 Trinity (Magical TankBuster / High) - Taurochole [target=st]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_29453_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 死亡轮回剑（Magical/Raidwide/Low）· 坚角清汁", "[H1] P7 Akh Morn's Edge (Magical Raidwide / Low) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 三剑一体（Magical/TankBuster/High）· 智慧神佑(MT)", "[H1] P7 Trinity (Magical TankBuster / High) - Krasis [target=mt]")
            .Run(TryKrasisMt);

        plan.OnMechanic("p7_28063_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 三剑一体（Magical/TankBuster/High）· 智慧神佑(ST)", "[H2] P7 Trinity (Magical TankBuster / High) - Krasis [target=st]")
            .Run(TryKrasisSt);

        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 坚角清汁", "[H2] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28115_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 十亿核爆剑（Magical/Raidwide/High）· 智慧之爱(Lv100技能，Lv90同步不可用)", "[H2] P7 Gigaflare's Edge (Magical Raidwide / High) - Philosophia (Lv100 skill, N/A synced Lv90)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_13", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 三剑一体（Magical/TankBuster/High）· 白牛清汁(MT)", "[H1] P7 Trinity (Magical TankBuster / High) - Taurochole [target=mt]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_13", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 三剑一体（Magical/TankBuster/High）· 白牛清汁(ST)", "[H2] P7 Trinity (Magical TankBuster / High) - Taurochole [target=st]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_29453_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 死亡轮回剑（Magical/Raidwide/Medium）· 泛输血", "[H2] P7 Akh Morn's Edge (Magical Raidwide / Medium) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_29453_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 死亡轮回剑（Magical/Raidwide/Medium）· 坚角清汁", "[H1] P7 Akh Morn's Edge (Magical Raidwide / Medium) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd()
            .Confirm("kerachole", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28063_15", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P7 三剑一体（Magical/TankBuster/High）· 输血(MT)", "[H1] P7 Trinity (Magical TankBuster / High) - Haima [target=mt]")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p7_28063_15", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P7 三剑一体（Magical/TankBuster/High）· 输血(ST)", "[H2] P7 Trinity (Magical TankBuster / High) - Haima [target=st]")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryKrasisMt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void TryKrasisSt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("st"));
    }
}
