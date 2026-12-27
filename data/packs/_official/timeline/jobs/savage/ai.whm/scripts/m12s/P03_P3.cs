using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.WhiteMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34849, 49849);
        plan.AllowBurstWindow("p3", 154849, 169849);
        plan.AllowBurstWindow("p3", 274849, 289849);
        plan.AllowBurstWindow("p3", 394849, 409849);
        plan.AllowBurstWindow("p3", 514849, 529849);
        plan.AllowBurstWindow("p3", 634849, 649849);

        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 境中奇焰 (Raidwide/Magical/Lethal) · 全大赦（H1轴）", "[H1] Arcadia Aflame (Magical Raidwide / Lethal) - Plenary Indulgence (H1 rotation)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 强力魔法 (MultiHit/Magical/High) · 全大赦（H2轴）", "[H2] Mighty Magic (Magical MultiHit / High) - Plenary Indulgence (H2 rotation)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 落火飞溅 (TankBuster/Magical/High) · 神祝祷→boss_target", "[H1] Firefall Splash (Magical TankBuster / High) - Divine Benison -> boss_target")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 落火飞溅 (TankBuster/Magical/High) · 神祝祷→boss_target", "[H2] Firefall Splash (Magical TankBuster / High) - Divine Benison -> boss_target")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔力爆发 (MultiHit/Magical/High) · 全大赦（H1轴）", "[H1] Mana Burst (Magical MultiHit / High) - Plenary Indulgence (H1 rotation)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46384_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 阴怒波 (Raidwide/Magical/High) · 节制（H2轴）", "[H2] Timeless Spite (Magical Raidwide / High) - Temperance (H2 rotation)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 境中奇焰 (Raidwide/Magical/Lethal) · 节制（H1轴）", "[H1] Arcadia Aflame (Magical Raidwide / Lethal) - Temperance (H1 rotation)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 双重飞踢 (TankBuster/Physical/Lethal) · 水流幕→mt", "[H1] Double Sobat (Physical TankBuster / Lethal) - Aquaveil -> mt")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 双重飞踢 (TankBuster/Physical/Lethal) · 水流幕→st", "[H2] Double Sobat (Physical TankBuster / Lethal) - Aquaveil -> st")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔力连击 (TankBuster/Magical/Lethal) · 神祝祷→mt", "[H1] Esoteric Finisher (Magical TankBuster / Lethal) - Divine Benison -> mt")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔力连击 (TankBuster/Magical/Lethal) · 神祝祷→st", "[H2] Esoteric Finisher (Magical TankBuster / Lethal) - Divine Benison -> st")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 境中奇梦 (Raidwide/Magical/Lethal) · 礼仪之铃（H2轴）", "[H2] Idyllic Dream (Magical Raidwide / Lethal) - Liturgy of the Bell (H2 rotation)")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 林德布鲁姆陨石 (Raidwide/Magical/Lethal) · 全大赦（H1轴）", "[H1] Lindwurm's Meteor (Magical Raidwide / Lethal) - Plenary Indulgence (H1 rotation)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔力爆发 (TankBuster/Magical/High) · 水流幕→boss_target", "[H1] Mana Burst (Magical TankBuster / High) - Aquaveil -> boss_target")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔力爆发 (TankBuster/Magical/High) · 水流幕→boss_target", "[H2] Mana Burst (Magical TankBuster / High) - Aquaveil -> boss_target")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 林德布鲁姆闪耀 (MultiHit/Magical/High) · 全大赦（H2轴）", "[H2] Lindwurm's Glare (Magical MultiHit / High) - Plenary Indulgence (H2 rotation)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 境中奇梦 (Raidwide/Magical/Lethal) · 节制（H1轴）", "[H1] Idyllic Dream (Magical Raidwide / Lethal) - Temperance (H1 rotation)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔力连击 (TankBuster/Magical/Lethal) · 水流幕→mt", "[H1] Esoteric Finisher (Magical TankBuster / Lethal) - Aquaveil -> mt")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔力连击 (TankBuster/Magical/Lethal) · 水流幕→st", "[H2] Esoteric Finisher (Magical TankBuster / Lethal) - Aquaveil -> st")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}
