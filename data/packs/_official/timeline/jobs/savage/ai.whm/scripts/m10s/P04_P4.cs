using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.WhiteMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22397, 37397);
        plan.AllowBurstWindow("p4", 142397, 157397);

        plan.OnMechanic("p4", "p4_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 惊涛骇浪（Magical/Knockback/Medium）· 沉稳咏唱防击退", "[H1] P4 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 惊涛骇浪（Magical/Knockback/Medium）· 沉稳咏唱防击退", "[H2] P4 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_44487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 混合爆破（Magical/Raidwide/Medium）· 全大赦10%减伤联动群疗", "[H1] P4 Scathing Steam (Magical Raidwide / Medium) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 空中旋火（Magical/MultiHit/Medium）· 礼仪之铃覆盖8段火旋", "[H1] P4 Alley-oop Inferno (Magical MultiHit / Medium) - Liturgy of the Bell (if ready)")
            .Run(TryCastLiturgy);

        plan.OnMechanic("p4", "p4_46521_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 斗志昂扬（Magical/Raidwide/Medium）· 全大赦10%减伤联动群疗", "[H1] P4 Divers' Dare (Magical Raidwide / Medium) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 节制10%团减+20%增疗", "[H1] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_44487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 混合爆破（Magical/Raidwide/Medium）· 全大赦10%减伤联动群疗", "[H2] P4 Scathing Steam (Magical Raidwide / Medium) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 节制10%团减+20%增疗", "[H2] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46546_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 极限浪波（Magical/TankBuster/Medium）· 神祝祷给MT", "[H1] P4 Xtreme Wave (Magical TankBuster / Medium) - Divine Benison [target=mt]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46546_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 极限浪波（Magical/TankBuster/Medium）· 神祝祷给MT", "[H2] P4 Xtreme Wave (Magical TankBuster / Medium) - Divine Benison [target=mt]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46585_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 立式火浪（Magical/TankBuster/High）· 神祝祷给MT [finale]", "[H1] P4 Vertical Blast (Magical TankBuster / High) - Divine Benison [target=mt] [finale]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46585_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 立式火浪（Magical/TankBuster/High）· 神祝祷给MT [finale]", "[H2] P4 Vertical Blast (Magical TankBuster / High) - Divine Benison [target=mt] [finale]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 立式水浪（Magical/TankBuster/Lethal）· 水流幕15%减伤给ST [finale]", "[H1] P4 Vertical Plunge (Magical TankBuster / Lethal) - Aquaveil [target=st] [finale]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46586_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 立式水浪（Magical/TankBuster/Lethal）· 水流幕15%减伤给ST [finale]", "[H2] P4 Vertical Plunge (Magical TankBuster / Lethal) - Aquaveil [target=st] [finale]")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46577_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 火浪急转（Magical/TankBuster/Medium）· 神祝祷收尾 [finale]", "[H1] P4 Blasting Snap (Magical TankBuster / Medium) - Divine Benison [target=mt] [finale]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4", "p4_46577_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 火浪急转（Magical/TankBuster/Medium）· 神祝祷收尾 [finale]", "[H2] P4 Blasting Snap (Magical TankBuster / Medium) - Divine Benison [target=mt] [finale]")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}
