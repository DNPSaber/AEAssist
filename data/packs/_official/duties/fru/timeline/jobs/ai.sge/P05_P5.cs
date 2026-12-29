using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Sage;

public sealed class P05_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 10605);
        plan.AllowBurstWindow("p5", 113217, 133217);
        plan.AllowBurstWindow("p5", 233217, 253217);
        plan.AllowBurstWindow("p5", 353217, 363552);

        plan.OnMechanic("p5_40306_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 光尘之剑（Physical/Raidwide/Lethal）· 泛输血", "[H2] P5 Fulgent Blade (Physical Raidwide / Lethal) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 死亡轮回（Magical/Raidwide/Lethal）· 坚角清汁", "[H1] P5 Akh Morn (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40312_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 死亡轮回（Magical/Raidwide/Lethal）· 坚角清汁", "[H2] P5 Akh Morn (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 输血(MT)", "[H1] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Haima [target=mt]")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 自生(MT)", "[H1] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Krasis [target=mt]")
            .Run(TryKrasisMt);

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 白牛清汁(MT)", "[H1] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Taurochole [target=mt]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 输血(ST)", "[H2] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Haima [target=st]")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 自生(ST)", "[H2] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Krasis [target=st]")
            .Run(TryKrasisSt);

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 白牛清汁(ST)", "[H2] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Taurochole [target=st]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40326_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 潘多拉魔盒（Magical/Raidwide/Lethal）· 坚角清汁", "[H1] P5 Pandora's Box (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 光尘之剑（Physical/Raidwide/Lethal）· 智慧之爱", "[H1] P5 Fulgent Blade (Physical Raidwide / Lethal) - Philosophia")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 光尘之剑（Physical/Raidwide/Lethal）· 坚角清汁", "[H2] P5 Fulgent Blade (Physical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40312_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 死亡轮回（Magical/Raidwide/Lethal）· 整体论", "[H1] P5 Akh Morn (Magical Raidwide / Lethal) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40312_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 死亡轮回（Magical/Raidwide/Lethal）· 坚角清汁", "[H1] P5 Akh Morn (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 自生(MT)", "[H1] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Krasis [target=mt]")
            .Run(TryKrasisMt);

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 白牛清汁(MT)", "[H1] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Taurochole [target=mt]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 自生(ST)", "[H2] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Krasis [target=st]")
            .Run(TryKrasisSt);

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 白牛清汁(ST)", "[H2] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Taurochole [target=st]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 光尘之剑（Physical/Raidwide/Lethal）· 坚角清汁", "[H1] P5 Fulgent Blade (Physical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 光尘之剑（Physical/Raidwide/Lethal）· 泛输血", "[H2] P5 Fulgent Blade (Physical Raidwide / Lethal) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 光尘之剑（Physical/Raidwide/Lethal）· 智慧之爱", "[H2] P5 Fulgent Blade (Physical Raidwide / Lethal) - Philosophia")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_40311_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 死亡轮回（Magical/Raidwide/Lethal）· 坚角清汁", "[H2] P5 Akh Morn (Magical Raidwide / Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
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
