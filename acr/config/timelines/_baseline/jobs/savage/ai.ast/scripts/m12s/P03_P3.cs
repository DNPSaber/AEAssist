using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Astrologian;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34349, 54349);
        plan.AllowBurstWindow("p3", 154349, 174349);
        plan.AllowBurstWindow("p3", 274349, 294349);
        plan.AllowBurstWindow("p3", 394349, 414349);
        plan.AllowBurstWindow("p3", 514349, 534349);
        plan.AllowBurstWindow("p3", 634349, 654349);

        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 境中奇焰 (Raidwide/Magical/Lethal) · 命运之轮（H1轴）", "[H1] Arcadia Aflame (Magical Raidwide / Lethal) - Collective Unconscious (H1 rotation)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46304_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 强力魔法 (Raidwide/Magical/High) · 命运之轮（H2轴）", "[H2] Mighty Magic (Magical Raidwide / High) - Collective Unconscious (H2 rotation)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 落火飞溅 (TankBuster/Magical/High) · 天星交错→boss_target", "[H1] Firefall Splash (Magical TankBuster / High) - Celestial Intersection -> boss_target")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 落火飞溅 (TankBuster/Magical/High) · 天星交错→boss_target", "[H2] Firefall Splash (Magical TankBuster / High) - Celestial Intersection -> boss_target")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔力爆发 (MultiHit/Magical/High) · 命运之轮（H1轴）", "[H1] Mana Burst (Magical MultiHit / High) - Collective Unconscious (H1 rotation)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46312_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 重猛击 (Raidwide/Magical/High) · 中间学派（H2轴）", "[H2] Heavy Slam (Magical Raidwide / High) - Neutral Sect (H2 rotation)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46384_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 阴怒波 (Raidwide/Magical/High) · 命运之轮（H2轴）", "[H2] Timeless Spite (Magical Raidwide / High) - Collective Unconscious (H2 rotation)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 境中奇焰 (Raidwide/Magical/Lethal) · 命运之轮（H1轴）", "[H1] Arcadia Aflame (Magical Raidwide / Lethal) - Collective Unconscious (H1 rotation)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 双重飞踢 (TankBuster/Physical/Lethal) · 擢升→mt", "[H1] Double Sobat (Physical TankBuster / Lethal) - Exaltation -> mt")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 双重飞踢 (TankBuster/Physical/Lethal) · 擢升→st", "[H2] Double Sobat (Physical TankBuster / Lethal) - Exaltation -> st")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔力连击 (TankBuster/Magical/Lethal) · 天星交错→mt", "[H1] Esoteric Finisher (Magical TankBuster / Lethal) - Celestial Intersection -> mt")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔力连击 (TankBuster/Magical/Lethal) · 天星交错→st", "[H2] Esoteric Finisher (Magical TankBuster / Lethal) - Celestial Intersection -> st")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 境中奇梦 (Raidwide/Magical/Lethal) · 中间学派（H1轴）", "[H1] Idyllic Dream (Magical Raidwide / Lethal) - Neutral Sect (H1 rotation)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 林德布鲁姆陨石 (Raidwide/Magical/Lethal) · 命运之轮（H1轴）", "[H1] Lindwurm's Meteor (Magical Raidwide / Lethal) - Collective Unconscious (H1 rotation)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔力爆发 (TankBuster/Magical/High) · 擢升→boss_target", "[H1] Mana Burst (Magical TankBuster / High) - Exaltation -> boss_target")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔力爆发 (TankBuster/Magical/High) · 擢升→boss_target", "[H2] Mana Burst (Magical TankBuster / High) - Exaltation -> boss_target")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46361_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 重猛击 (Raidwide/Magical/High) · 中间学派（H2轴）", "[H2] Heavy Slam (Magical Raidwide / High) - Neutral Sect (H2 rotation)")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 林德布鲁姆闪耀 (MultiHit/Magical/High) · 命运之轮（H2轴）", "[H2] Lindwurm's Glare (Magical MultiHit / High) - Collective Unconscious (H2 rotation)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 境中奇梦 (Raidwide/Magical/Lethal) · 命运之轮（H1轴）", "[H1] Idyllic Dream (Magical Raidwide / Lethal) - Collective Unconscious (H1 rotation)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 魔力连击 (TankBuster/Magical/Lethal) · 擢升→mt", "[H1] Esoteric Finisher (Magical TankBuster / Lethal) - Exaltation -> mt")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 魔力连击 (TankBuster/Magical/Lethal) · 擢升→st", "[H2] Esoteric Finisher (Magical TankBuster / Lethal) - Exaltation -> st")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);
    }
}
