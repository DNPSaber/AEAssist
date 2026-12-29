using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.DarkKnight;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");
        plan.DeclareOption("tank_swap", "自动换T (挑衅/退避)", "on", "on", "off");

        plan.AllowBurstWindow("p3", 34849, 49849);
        plan.AllowBurstWindow("p3", 94849, 102849);
        plan.AllowBurstWindow("p3", 154849, 169849);
        plan.AllowBurstWindow("p3", 214849, 222849);
        plan.AllowBurstWindow("p3", 274849, 289849);
        plan.AllowBurstWindow("p3", 334849, 342849);
        plan.AllowBurstWindow("p3", 394849, 409849);
        plan.AllowBurstWindow("p3", 454849, 462849);
        plan.AllowBurstWindow("p3", 514849, 529849);
        plan.AllowBurstWindow("p3", 574849, 582849);
        plan.AllowBurstWindow("p3", 634849, 649849);
        plan.AllowBurstWindow("p3", 694849, 700849);

        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 境中奇焰 (Raidwide/Magical/Lethal) · 暗黑布道团减（ST轴）", "[ST] Arcadia Aflame (Magical Raidwide / Lethal) - Dark Missionary (ST rotation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46302_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 天顶猛击 (TankBuster/Magical/High) · 献奉支援搭档坦", "[MT] Top-tier Slam (Magical TankBuster / High) - Oblation (co-tank)")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46302_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 天顶猛击 (TankBuster/Magical/High) · 献奉支援搭档坦", "[ST] Top-tier Slam (Magical TankBuster / High) - Oblation (co-tank)")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46302_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 天顶猛击 (TankBuster/Magical/High) · 至黑之夜短减", "[MT] Top-tier Slam (Magical TankBuster / High) - The Blackest Night (short mit)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46302_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 天顶猛击 (TankBuster/Magical/High) · 至黑之夜短减", "[ST] Top-tier Slam (Magical TankBuster / High) - The Blackest Night (short mit)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46304_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 强力魔法 (Raidwide/Magical/High) · 雪仇团减（MT轴）", "[MT] Mighty Magic (Magical Raidwide / High) - Reprisal (MT rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 强力魔法 (MultiHit/Magical/High) · 雪仇团减（ST轴）", "[ST] Mighty Magic (Magical MultiHit / High) - Reprisal (ST rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 落火飞溅 (TankBuster/Magical/High) · 铁壁个人减伤", "[MT] Firefall Splash (Magical TankBuster / High) - Rampart (personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 落火飞溅 (TankBuster/Magical/High) · 铁壁个人减伤", "[ST] Firefall Splash (Magical TankBuster / High) - Rampart (personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 落火飞溅 (TankBuster/Magical/High) · 弃明投暗魔法减伤", "[MT] Firefall Splash (Magical TankBuster / High) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 落火飞溅 (TankBuster/Magical/High) · 弃明投暗魔法减伤", "[ST] Firefall Splash (Magical TankBuster / High) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 落火飞溅 (TankBuster/Magical/High) · 至黑之夜短减", "[MT] Firefall Splash (Magical TankBuster / High) - The Blackest Night (short mit)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46308_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 落火飞溅 (TankBuster/Magical/High) · 至黑之夜短减", "[ST] Firefall Splash (Magical TankBuster / High) - The Blackest Night (short mit)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 魔力爆发 (MultiHit/Magical/High) · 暗黑布道团减（MT轴）", "[MT] Mana Burst (Magical MultiHit / High) - Dark Missionary (MT rotation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 魔力爆发 (MultiHit/Magical/High) · 雪仇团减（MT轴）", "[MT] Mana Burst (Magical MultiHit / High) - Reprisal (MT rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46312_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 重猛击 (Raidwide/Magical/High) · 暗黑布道团减（ST轴）", "[ST] Heavy Slam (Magical Raidwide / High) - Dark Missionary (ST rotation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46384_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 阴怒波 (Raidwide/Magical/High) · 雪仇团减（ST轴）", "[ST] Timeless Spite (Magical Raidwide / High) - Reprisal (ST rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46334_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 魔力扩散 (Raidwide/Magical/High) · 雪仇团减（MT轴）", "[MT] Bloody Burst (Magical Raidwide / High) - Reprisal (MT rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46343_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 魔力扩散后换坦（MT→ST） · 挑衅接仇", "[ST] Post-Bloody Burst tank swap (MT->ST) - Provoke")
            .Run(TryProvoke);
        plan.OnMechanic("p3_46343_1", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 魔力扩散后换坦（MT→ST） · 退避交仇", "[MT] Post-Bloody Burst tank swap (MT->ST) - Shirk")
            .Run(TryShirk);
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 境中奇焰 (Raidwide/Magical/Lethal) · 暗黑布道团减（ST轴）", "[ST] Arcadia Aflame (Magical Raidwide / Lethal) - Dark Missionary (ST rotation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 境中奇焰 (Raidwide/Magical/Lethal) · 雪仇团减（ST轴）", "[ST] Arcadia Aflame (Magical Raidwide / Lethal) - Reprisal (ST rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 双重飞踢 (TankBuster/Physical/Lethal) · 暗影卫大减（可选行尸走肉）", "[MT] Double Sobat (Physical TankBuster / Lethal) - Shadowed Vigil (major mit; optional Living Dead)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 双重飞踢 (TankBuster/Physical/Lethal) · 暗影卫大减（可选行尸走肉）", "[ST] Double Sobat (Physical TankBuster / Lethal) - Shadowed Vigil (major mit; optional Living Dead)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 双重飞踢 (TankBuster/Physical/Lethal) · 至黑之夜短减叠减", "[MT] Double Sobat (Physical TankBuster / Lethal) - The Blackest Night (short mit)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 双重飞踢 (TankBuster/Physical/Lethal) · 至黑之夜短减叠减", "[ST] Double Sobat (Physical TankBuster / Lethal) - The Blackest Night (short mit)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 魔力连击 (TankBuster/Magical/Lethal) · 铁壁覆罩（可选行尸走肉）", "[MT] Esoteric Finisher (Magical TankBuster / Lethal) - Rampart (personal mit; optional Living Dead)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 魔力连击 (TankBuster/Magical/Lethal) · 铁壁覆罩（可选行尸走肉）", "[ST] Esoteric Finisher (Magical TankBuster / Lethal) - Rampart (personal mit; optional Living Dead)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 魔力连击 (TankBuster/Magical/Lethal) · 弃明投暗魔法减伤", "[MT] Esoteric Finisher (Magical TankBuster / Lethal) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 魔力连击 (TankBuster/Magical/Lethal) · 弃明投暗魔法减伤", "[ST] Esoteric Finisher (Magical TankBuster / Lethal) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 魔力连击 (TankBuster/Magical/Lethal) · 献奉支援搭档坦", "[MT] Esoteric Finisher (Magical TankBuster / Lethal) - Oblation (co-tank)")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 魔力连击 (TankBuster/Magical/Lethal) · 献奉支援搭档坦", "[ST] Esoteric Finisher (Magical TankBuster / Lethal) - Oblation (co-tank)")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 魔力连击 #1 换回（ST→MT，可选无敌） · 挑衅接仇", "[MT] Esoteric Finisher #1 swap back (ST->MT, optional invuln) - Provoke")
            .Run(TryProvoke);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 魔力连击 #1 换回（ST→MT，可选无敌） · 退避交仇", "[ST] Esoteric Finisher #1 swap back (ST->MT, optional invuln) - Shirk")
            .Run(TryShirk);
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 境中奇梦 (Raidwide/Magical/Lethal) · 暗黑布道团减（MT轴）", "[MT] Idyllic Dream (Magical Raidwide / Lethal) - Dark Missionary (MT rotation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 境中奇梦 (Raidwide/Magical/Lethal) · 雪仇团减（MT轴）", "[MT] Idyllic Dream (Magical Raidwide / Lethal) - Reprisal (MT rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 林德布鲁姆陨石 (Raidwide/Magical/Lethal) · 暗黑布道团减（ST轴）", "[ST] Lindwurm's Meteor (Magical Raidwide / Lethal) - Dark Missionary (ST rotation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 林德布鲁姆陨石 (Raidwide/Magical/Lethal) · 雪仇团减（ST轴）", "[ST] Lindwurm's Meteor (Magical Raidwide / Lethal) - Reprisal (ST rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 魔力爆发 (TankBuster/Magical/High) · 铁壁个人减伤", "[MT] Mana Burst (Magical TankBuster / High) - Rampart (personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 魔力爆发 (TankBuster/Magical/High) · 铁壁个人减伤", "[ST] Mana Burst (Magical TankBuster / High) - Rampart (personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 魔力爆发 (TankBuster/Magical/High) · 至黑之夜短减", "[MT] Mana Burst (Magical TankBuster / High) - The Blackest Night (short mit)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46360_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 魔力爆发 (TankBuster/Magical/High) · 至黑之夜短减", "[ST] Mana Burst (Magical TankBuster / High) - The Blackest Night (short mit)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46361_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 重猛击 (Raidwide/Magical/High) · 暗黑布道团减（MT轴）", "[MT] Heavy Slam (Magical Raidwide / High) - Dark Missionary (MT rotation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46361_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 重猛击 (Raidwide/Magical/High) · 雪仇团减（MT轴）", "[MT] Heavy Slam (Magical Raidwide / High) - Reprisal (MT rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46326_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 林德布鲁姆昏暗 (TankBuster/Magical/Medium) · 弃明投暗魔法减伤", "[MT] Lindwurm's Dark II (Magical TankBuster / Medium) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46326_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 林德布鲁姆昏暗 (TankBuster/Magical/Medium) · 弃明投暗魔法减伤", "[ST] Lindwurm's Dark II (Magical TankBuster / Medium) - Dark Mind (magic mit)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46326_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 林德布鲁姆昏暗 (TankBuster/Magical/Medium) · 献奉支援搭档坦", "[MT] Lindwurm's Dark II (Magical TankBuster / Medium) - Oblation (co-tank)")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46326_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 林德布鲁姆昏暗 (TankBuster/Magical/Medium) · 献奉支援搭档坦", "[ST] Lindwurm's Dark II (Magical TankBuster / Medium) - Oblation (co-tank)")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 林德布鲁姆闪耀 (MultiHit/Magical/High) · 雪仇团减（ST轴）", "[ST] Lindwurm's Glare (Magical MultiHit / High) - Reprisal (ST rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 境中奇梦 (Raidwide/Magical/Lethal) · 雪仇团减（MT轴）", "[MT] Idyllic Dream (Magical Raidwide / Lethal) - Reprisal (MT rotation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 境中奇梦 (Raidwide/Magical/Lethal) · 暗黑布道团减（ST轴）", "[ST] Idyllic Dream (Magical Raidwide / Lethal) - Dark Missionary (ST rotation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 境中奇梦 #2 换坦（MT→ST） · 挑衅接仇", "[ST] Idyllic Dream #2 tank swap (MT->ST) - Provoke")
            .Run(TryProvoke);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 境中奇梦 #2 换坦（MT→ST） · 退避交仇", "[MT] Idyllic Dream #2 tank swap (MT->ST) - Shirk")
            .Run(TryShirk);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 魔力连击 (TankBuster/Magical/Lethal) · 暗影卫大减（可选行尸走肉）", "[MT] Esoteric Finisher (Magical TankBuster / Lethal) - Shadowed Vigil (major mit; optional Living Dead)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 魔力连击 (TankBuster/Magical/Lethal) · 暗影卫大减（可选行尸走肉）", "[ST] Esoteric Finisher (Magical TankBuster / Lethal) - Shadowed Vigil (major mit; optional Living Dead)")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 魔力连击 (TankBuster/Magical/Lethal) · 至黑之夜短减叠减", "[MT] Esoteric Finisher (Magical TankBuster / Lethal) - The Blackest Night (short mit)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 魔力连击 (TankBuster/Magical/Lethal) · 至黑之夜短减叠减", "[ST] Esoteric Finisher (Magical TankBuster / Lethal) - The Blackest Night (short mit)")
            .UseCommand("mit.self.blackest_night")
            .RetryUntilWindowEnd()
            .Confirm("the-blackest-night", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 魔力连击 #2 换回（ST→MT，可选无敌） · 挑衅接仇", "[MT] Esoteric Finisher #2 swap back (ST->MT, optional invuln) - Provoke")
            .Run(TryProvoke);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 魔力连击 #2 换回（ST→MT，可选无敌） · 退避交仇", "[ST] Esoteric Finisher #2 swap back (ST->MT, optional invuln) - Shirk")
            .Run(TryShirk);
    }

    private static void TryProvoke(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals("tank_swap", "on"))
            return;
        ctx.InvokeCommand("util.provoke");
    }

    private static void TryShirk(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals("tank_swap", "on"))
            return;
        ctx.InvokeCommand("ShirkOtherTank");
    }
}
