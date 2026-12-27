using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1", "p1_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 空中旋火（Magical/MultiHit/Medium）· 节制10%团减+20%增疗", "[H1] P1 Alley-oop Inferno (Magical MultiHit / Medium) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 火浪回切（Magical/Raidwide/High）· 礼仪之铃离体群抬兜底", "[H1] P1 Cutback Blaze (Magical Raidwide / High) - Liturgy of the Bell (if ready)")
            .Run(TryCastLiturgy);

        plan.OnMechanic("p1", "p1_46520_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 斗志昂扬（Magical/Raidwide/Medium）· 全大赦10%减伤联动群疗", "[H1] P1 Divers' Dare (Magical Raidwide / Medium) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 空中旋火（Magical/MultiHit/Medium）· 节制10%团减+20%增疗", "[H2] P1 Alley-oop Inferno (Magical MultiHit / Medium) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46520_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 斗志昂扬（Magical/Raidwide/Medium）· 全大赦10%减伤联动群疗", "[H2] P1 Divers' Dare (Magical Raidwide / Medium) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46518_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 炽焰冲击（Physical/TankBuster/Lethal）· 水流幕15%减伤", "[H1] P1 Hot Impact (Physical TankBuster / Lethal) - Aquaveil [target=mt]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46518_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 炽焰冲击（Physical/TankBuster/Lethal）· 水流幕15%减伤", "[H2] P1 Hot Impact (Physical TankBuster / Lethal) - Aquaveil [target=st]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46525_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 浪顶炽火（Magical/TankBuster/High）· 神祝祷单体护盾", "[H1] P1 Flame Floater (Magical TankBuster / High) - Divine Benison [target=mt]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46525_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 浪顶炽火（Magical/TankBuster/High）· 神祝祷单体护盾", "[H2] P1 Flame Floater (Magical TankBuster / High) - Divine Benison [target=st]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}
