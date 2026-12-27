using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_40149_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 罪雷（Magical/MultiHit/High）· 坚角清汁", "[H1] P1 Sinsmite (Magical MultiHit / High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40149_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 罪雷（Magical/MultiHit/High）· 坚角清汁", "[H2] P1 Sinsmite (Magical MultiHit / High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 输血(MT)", "[H1] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Haima [target=mt]")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 自生(MT)", "[H1] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Krasis [target=mt]")
            .Run(TryKrasisMt);

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 白牛清汁(MT)", "[H1] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Taurochole [target=mt]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 输血(ST)", "[H2] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Haima [target=st]")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 自生(ST)", "[H2] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Krasis [target=st]")
            .Run(TryKrasisSt);

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 白牛清汁(ST)", "[H2] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Taurochole [target=st]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 光焰圆光（Magical/Raidwide/Lethal）· 整体论", "[H1] P1 Burnished Glory (Magical Raidwide / Lethal) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 光焰圆光（Magical/Raidwide/Lethal）· 坚角清汁", "[H1] P1 Burnished Glory (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 光焰圆光（Magical/Raidwide/Lethal）· 坚角清汁", "[H2] P1 Burnished Glory (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 光焰圆光（Magical/Raidwide/Lethal）· 智慧之爱", "[H2] P1 Burnished Glory (Magical Raidwide / Lethal) - Philosophia")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 光焰圆光（Magical/Raidwide/Lethal）· 坚角清汁", "[H1] P1 Burnished Glory (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 光焰圆光（Magical/Raidwide/Lethal）· 智慧之爱", "[H1] P1 Burnished Glory (Magical Raidwide / Lethal) - Philosophia")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 光焰圆光（Magical/Raidwide/Lethal）· 坚角清汁", "[H2] P1 Burnished Glory (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 光焰圆光（Magical/Raidwide/Lethal）· 泛输血", "[H2] P1 Burnished Glory (Magical Raidwide / Lethal) - Panhaima")
            .UseCommand("mit.party.panhaima")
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
