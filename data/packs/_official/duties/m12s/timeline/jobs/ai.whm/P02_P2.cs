using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.WhiteMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 34849, 49849);
        plan.AllowBurstWindow("p2", 154849, 169849);

        plan.OnMechanic("p2_46251_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 分裂灾变 (TankBuster/Magical/Lethal) · 水流幕→mt", "[H1] Split Scourge (Magical TankBuster / Lethal) - Aquaveil -> mt")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46251_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 分裂灾变 (TankBuster/Magical/Lethal) · 水流幕→st", "[H2] Split Scourge (Magical TankBuster / Lethal) - Aquaveil -> st")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 补天之手 (Raidwide/Magical/Lethal) · 节制（H1轴）", "[H1] The Fixer (Magical Raidwide / Lethal) - Temperance (H1 rotation)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46237_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 极饿伸展 (Raidwide/Magical/Lethal) · 全大赦（H2轴）", "[H2] Ravenous Reach (Magical Raidwide / Lethal) - Plenary Indulgence (H2 rotation)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46230_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命灾变 (TankBuster/Magical/High) · 神祝祷→mt", "[H1] Mortal Slayer (Magical TankBuster / High) - Divine Benison -> mt")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46230_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 致命灾变 (TankBuster/Magical/High) · 神祝祷→st", "[H2] Mortal Slayer (Magical TankBuster / High) - Divine Benison -> st")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46232_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命灾变 (TankBuster/Magical/Lethal) · 水流幕→mt", "[H1] Mortal Slayer (Magical TankBuster / Lethal) - Aquaveil -> mt")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46232_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 致命灾变 (TankBuster/Magical/Lethal) · 水流幕→st", "[H2] Mortal Slayer (Magical TankBuster / Lethal) - Aquaveil -> st")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 喋血 (Raidwide/Magical/Lethal) · 礼仪之铃（H1轴）", "[H1] Slaughtershed (Magical Raidwide / Lethal) - Liturgy of the Bell (H1 rotation)")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p2_44489_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 喋血 (Raidwide/Magical/Lethal) · 节制（H2轴）", "[H2] Slaughtershed (Magical Raidwide / Lethal) - Temperance (H2 rotation)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_47559_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("追猎重击 (P2末尾击退) · 沉稳咏唱防击退", "P2 Raptor Knuckles (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}
