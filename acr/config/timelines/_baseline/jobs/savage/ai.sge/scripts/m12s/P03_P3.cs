using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Sage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34849, 54849);
        plan.AllowBurstWindow("p3", 154849, 174849);
        plan.AllowBurstWindow("p3", 274849, 294849);
        plan.AllowBurstWindow("p3", 394849, 414849);
        plan.AllowBurstWindow("p3", 514849, 534849);
        plan.AllowBurstWindow("p3", 634849, 654849);

        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 境中奇焰 (Raidwide/Magical/Lethal) · 坚角清汁（H1轴）", "[H1] Arcadia Aflame (Magical Raidwide / Lethal) - Kerachole (H1 rotation)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 境中奇焰 (Raidwide/Magical/Lethal) · 坚角清汁（H2轴）", "[H2] Arcadia Aflame (Magical Raidwide / Lethal) - Kerachole (H2 rotation)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46304_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 强力魔法 (Raidwide/Magical/High) · 泛海马（H2轴）", "[H2] Mighty Magic (Magical Raidwide / High) - Panhaima (H2 rotation)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 强力魔法 (MultiHit/Magical/High) · 坚角清汁（H2轴）", "[H2] Mighty Magic (Magical MultiHit / High) - Kerachole (H2 rotation)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 落火飞溅 (TankBuster/Magical/High) · 白牛清汁→boss_target", "[H1] Firefall Splash (Magical TankBuster / High) - Taurochole -> boss_target")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 落火飞溅 (TankBuster/Magical/High) · 白牛清汁→boss_target", "[H2] Firefall Splash (Magical TankBuster / High) - Taurochole -> boss_target")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔力爆发 (MultiHit/Magical/High) · 坚角清汁（H1轴）", "[H1] Mana Burst (Magical MultiHit / High) - Kerachole (H1 rotation)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔力爆发 (MultiHit/Magical/High) · 坚角清汁（H2轴）", "[H2] Mana Burst (Magical MultiHit / High) - Kerachole (H2 rotation)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46384_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 阴怒波 (Raidwide/Magical/High) · 坚角清汁（H2轴）", "[H2] Timeless Spite (Magical Raidwide / High) - Kerachole (H2 rotation)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46334_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔力扩散 (Raidwide/Magical/High) · 坚角清汁（H2轴）", "[H2] Bloody Burst (Magical Raidwide / High) - Kerachole (H2 rotation)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46381_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 阴界波 (Raidwide/Magical/High) · 整体论（H2轴）", "[H2] Wailing Wave (Magical Raidwide / High) - Holos (H2 rotation)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 境中奇焰 (Raidwide/Magical/Lethal) · 坚角清汁（H1轴）", "[H1] Arcadia Aflame (Magical Raidwide / Lethal) - Kerachole (H1 rotation)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 境中奇焰 (Raidwide/Magical/Lethal) · 坚角清汁（H2轴）", "[H2] Arcadia Aflame (Magical Raidwide / Lethal) - Kerachole (H2 rotation)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 双重飞踢 (TankBuster/Physical/Lethal) · 白牛清汁→mt", "[H1] Double Sobat (Physical TankBuster / Lethal) - Taurochole -> mt")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 双重飞踢 (TankBuster/Physical/Lethal) · 白牛清汁→st", "[H2] Double Sobat (Physical TankBuster / Lethal) - Taurochole -> st")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔力连击 (TankBuster/Magical/Lethal) · 海马→mt", "[H1] Esoteric Finisher (Magical TankBuster / Lethal) - Haima -> mt")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔力连击 (TankBuster/Magical/Lethal) · 海马→st", "[H2] Esoteric Finisher (Magical TankBuster / Lethal) - Haima -> st")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 境中奇梦 (Raidwide/Magical/Lethal) · 坚角清汁（H2轴）", "[H2] Idyllic Dream (Magical Raidwide / Lethal) - Kerachole (H2 rotation)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 林德布鲁姆陨石 (Raidwide/Magical/Lethal) · 哲学（H1轴）", "[H1] Lindwurm's Meteor (Magical Raidwide / Lethal) - Philosophia (H1 rotation)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 林德布鲁姆陨石 (Raidwide/Magical/Lethal) · 坚角清汁（H2轴）", "[H2] Lindwurm's Meteor (Magical Raidwide / Lethal) - Kerachole (H2 rotation)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔力爆发 (TankBuster/Magical/High) · 白牛清汁→boss_target", "[H1] Mana Burst (Magical TankBuster / High) - Taurochole -> boss_target")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔力爆发 (TankBuster/Magical/High) · 白牛清汁→boss_target", "[H2] Mana Burst (Magical TankBuster / High) - Taurochole -> boss_target")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 林德布鲁姆闪耀 (MultiHit/Magical/High) · 泛海马（H2轴）", "[H2] Lindwurm's Glare (Magical MultiHit / High) - Panhaima (H2 rotation)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 境中奇梦 (Raidwide/Magical/Lethal) · 坚角清汁（H1轴）", "[H1] Idyllic Dream (Magical Raidwide / Lethal) - Kerachole (H1 rotation)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 境中奇梦 (Raidwide/Magical/Lethal) · 坚角清汁（H2轴）", "[H2] Idyllic Dream (Magical Raidwide / Lethal) - Kerachole (H2 rotation)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔力连击 (TankBuster/Magical/Lethal) · 白牛清汁→mt", "[H1] Esoteric Finisher (Magical TankBuster / Lethal) - Taurochole -> mt")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔力连击 (TankBuster/Magical/Lethal) · 白牛清汁→st", "[H2] Esoteric Finisher (Magical TankBuster / Lethal) - Taurochole -> st")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }
}
