using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Paladin;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73898, 88898);
        plan.AllowBurstWindow("p4", 133898, 141898);
        plan.AllowBurstWindow("p4", 193898, 208898);
        plan.AllowBurstWindow("p4", 253898, 261898);

        plan.OnMechanic("p4_47858_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 开场AOE（Magical/Raidwide/High）· 雪仇 · 错峰雪仇", "[ST] P4 Opener Raidwide (47858) (Magical Raidwide / High) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 雷暴死刑 #1a（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌或换T · 可选神圣领域单吃", "[MT] P4 Thunder TB #1a (47884) (Magical TankBuster / Lethal) - Rampart - optional invuln or swap - optional Hallowed Ground")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 雷暴死刑 #1a（Magical/TankBuster/Lethal）· 铁壁 · 可选无敌或换T · 可选神圣领域单吃", "[ST] P4 Thunder TB #1a (47884) (Magical TankBuster / Lethal) - Rampart - optional invuln or swap - optional Hallowed Ground")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 雷暴死刑 #1a（Magical/TankBuster/Lethal）· 干预(COTANK) · 支援副T", "[MT] P4 Thunder TB #1a (47884) (Magical TankBuster / Lethal) - Intervention [target=cotank] - support co-tank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 雷暴死刑 #1a（Magical/TankBuster/Lethal）· 圣盾阵 · 可选无敌或换T", "[MT] P4 Thunder TB #1a (47884) (Magical TankBuster / Lethal) - Holy Sheltron - optional invuln or swap")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 雷暴死刑 #1a（Magical/TankBuster/Lethal）· 干预(COTANK) · 支援主T", "[ST] P4 Thunder TB #1a (47884) (Magical TankBuster / Lethal) - Intervention [target=cotank] - support co-tank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 雷暴死刑 #1a（Magical/TankBuster/Lethal）· 圣盾阵 · 可选无敌或换T", "[ST] P4 Thunder TB #1a (47884) (Magical TankBuster / Lethal) - Holy Sheltron - optional invuln or swap")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 致命八段连击（Magical/MultiHit/Lethal）· 圣光幕帘 · 错峰90s团减", "[MT] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 致命八段连击（Magical/MultiHit/Lethal）· 武装戍卫 · 武装戍卫", "[MT] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Passage of Arms - Passage of Arms")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 致命八段连击（Magical/MultiHit/Lethal）· 雪仇 · 错峰雪仇", "[MT] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 雷暴死刑 #2a（Magical/TankBuster/Lethal）· 极端防御 · 可选无敌(FFLogs 56%) · 可选神圣领域单吃", "[MT] P4 Thunder TB #2a (47884) (Magical TankBuster / Lethal) - Guardian - optional invuln (FFLogs 56%) - optional Hallowed Ground")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 雷暴死刑 #2a（Magical/TankBuster/Lethal）· 极端防御 · 可选无敌(FFLogs 56%) · 可选神圣领域单吃", "[ST] P4 Thunder TB #2a (47884) (Magical TankBuster / Lethal) - Guardian - optional invuln (FFLogs 56%) - optional Hallowed Ground")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 雷暴死刑 #2a（Magical/TankBuster/Lethal）· 干预(COTANK) · 支援副T", "[MT] P4 Thunder TB #2a (47884) (Magical TankBuster / Lethal) - Intervention [target=cotank] - support co-tank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 雷暴死刑 #2a（Magical/TankBuster/Lethal）· 圣盾阵 · 可选无敌(FFLogs 56%)", "[MT] P4 Thunder TB #2a (47884) (Magical TankBuster / Lethal) - Holy Sheltron - optional invuln (FFLogs 56%)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 雷暴死刑 #2a（Magical/TankBuster/Lethal）· 干预(COTANK) · 支援主T", "[ST] P4 Thunder TB #2a (47884) (Magical TankBuster / Lethal) - Intervention [target=cotank] - support co-tank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 雷暴死刑 #2a（Magical/TankBuster/Lethal）· 圣盾阵 · 可选无敌(FFLogs 56%)", "[ST] P4 Thunder TB #2a (47884) (Magical TankBuster / Lethal) - Holy Sheltron - optional invuln (FFLogs 56%)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47850_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 致命全屏AOE（Magical/Raidwide/Lethal）· 圣光幕帘 · 错峰90s团减", "[ST] P4 Lethal Raidwide (47850) (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47850_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 致命全屏AOE（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P4 Lethal Raidwide (47850) (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 雷暴死刑 #4a（Magical/TankBuster/Lethal）· 铁壁 · 推荐无敌(FFLogs 100%) · 可选神圣领域单吃", "[MT] P4 Thunder TB #4a (47884) (Magical TankBuster / Lethal) - Rampart - invuln recommended (FFLogs 100%) - optional Hallowed Ground")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 雷暴死刑 #4a（Magical/TankBuster/Lethal）· 铁壁 · 推荐无敌(FFLogs 100%) · 可选神圣领域单吃", "[ST] P4 Thunder TB #4a (47884) (Magical TankBuster / Lethal) - Rampart - invuln recommended (FFLogs 100%) - optional Hallowed Ground")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 雷暴死刑 #4a（Magical/TankBuster/Lethal）· 圣盾阵 · 推荐无敌(FFLogs 100%)", "[MT] P4 Thunder TB #4a (47884) (Magical TankBuster / Lethal) - Holy Sheltron - invuln recommended (FFLogs 100%)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 雷暴死刑 #4a（Magical/TankBuster/Lethal）· 圣盾阵 · 推荐无敌(FFLogs 100%)", "[ST] P4 Thunder TB #4a (47884) (Magical TankBuster / Lethal) - Holy Sheltron - invuln recommended (FFLogs 100%)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 致命三段AOE #1（Magical/MultiHit/Lethal）· 圣光幕帘 · 错峰90s团减", "[MT] P4 Lethal 3-Hit Multi #1 (47868) (Magical MultiHit / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 致命三段AOE #1（Magical/MultiHit/Lethal）· 雪仇 · 错峰雪仇", "[MT] P4 Lethal 3-Hit Multi #1 (47868) (Magical MultiHit / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 雷暴死刑 #5a（Magical/TankBuster/Lethal）· 干预(COTANK) · 支援副T", "[MT] P4 Thunder TB #5a (47884) (Magical TankBuster / Lethal) - Intervention [target=cotank] - support co-tank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 雷暴死刑 #5a（Magical/TankBuster/Lethal）· 圣盾阵", "[MT] P4 Thunder TB #5a (47884) (Magical TankBuster / Lethal) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 雷暴死刑 #5a（Magical/TankBuster/Lethal）· 干预(COTANK) · 支援主T", "[ST] P4 Thunder TB #5a (47884) (Magical TankBuster / Lethal) - Intervention [target=cotank] - support co-tank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 雷暴死刑 #5a（Magical/TankBuster/Lethal）· 圣盾阵", "[ST] P4 Thunder TB #5a (47884) (Magical TankBuster / Lethal) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 致命三段AOE #2（Magical/MultiHit/Lethal）· 武装戍卫 · 武装戍卫", "[ST] P4 Lethal 3-Hit Multi #2 (47868) (Magical MultiHit / Lethal) - Passage of Arms - Passage of Arms")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47868_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 致命三段AOE #2（Magical/MultiHit/Lethal）· 雪仇 · 错峰雪仇", "[ST] P4 Lethal 3-Hit Multi #2 (47868) (Magical MultiHit / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 结尾死刑（Magical/TankBuster/Lethal）· 铁壁", "[MT] P4 Finale TB (47868) (Magical TankBuster / Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 结尾死刑（Magical/TankBuster/Lethal）· 铁壁", "[ST] P4 Finale TB (47868) (Magical TankBuster / Lethal) - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 结尾死刑（Magical/TankBuster/Lethal）· 圣盾阵", "[MT] P4 Finale TB (47868) (Magical TankBuster / Lethal) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 结尾死刑（Magical/TankBuster/Lethal）· 圣盾阵", "[ST] P4 Finale TB (47868) (Magical TankBuster / Lethal) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47875_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 狂暴前致命AOE（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P4 Finale Raidwide (47875) (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47856_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 转场前致命AOE（Magical/Raidwide/Lethal）· 圣光幕帘 · 错峰90s团减", "[ST] P4 Pre-Exit Raidwide (47856) (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
    }
}
