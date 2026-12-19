using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Paladin;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 32347, 40347);
        plan.AllowBurstWindow("p3", 92347, 100976);
        plan.AllowBurstWindow("p3", 212347, 227347);

        plan.OnMechanic("p3_9941_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地（致命物理死刑开铁壁）", "P3 Flatten (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9941_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地（致命物理死刑开壁垒）", "P3 Flatten (Physical Tankbuster / Lethal) - Bulwark (guaranteed block)")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9943_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 风暴之翼（高伤死刑交圣盾阵）", "P3 Tempest Wing (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p3_9940_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆吐息（连段死刑开神圣领域无敌，覆盖后续夷为平地）", "P3 Flare Breath (Magical Tankbuster / High) - Hallowed Ground (invuln) [tank swap]")
            .UseCommand("mit.self.hallowed_ground");
        plan.OnMechanic("p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆（全屏致命AOE交雪仇）", "P3 Gigaflare (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal");
        plan.OnMechanic("p3_9940_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆吐息（高伤顺劈死刑交圣盾阵）", "P3 Flare Breath (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron")
            .Confirm("sheltron", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9943_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 风暴之翼（高伤死刑开铁壁）", "P3 Tempest Wing (Magical Tankbuster / High) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart");
        plan.OnMechanic("p3_9942_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆（全屏致命AOE开神圣幕帘）", "P3 Gigaflare (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil");
        plan.OnMechanic("p3_9940_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆吐息（高伤顺劈死刑交圣盾阵）", "P3 Flare Breath (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .Confirm("sheltron", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9941_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地（致命物理死刑开警戒）", "P3 Flatten (Physical Tankbuster / Lethal) - Guardian (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9941_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地（致命物理死刑开壁垒）", "P3 Flatten (Physical Tankbuster / Lethal) - Bulwark (guaranteed block) [tank swap]")
            .UseCommand("mit.self.bulwark")
            .Confirm("bulwark", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 天崩地裂（天地双重奏致命AOE开武装戍卫）", "P3 Heavensfall (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms");
        plan.OnMechanic("p3_9942_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆（全屏致命AOE交雪仇，覆盖后续火球）", "P3 Gigaflare (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal");
        plan.OnMechanic("p3_9940_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆吐息（高伤顺劈死刑交圣盾阵）", "P3 Flare Breath (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.sheltron")
            .Confirm("sheltron", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9920_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 陨石流（连击塔阶段高伤AOE开神圣幕帘）", "P3 Meteor Stream (Physical Multi-Hit / High) - Divine Veil (party shield) [8 hits]")
            .UseCommand("mit.party.divine_veil");
        plan.OnMechanic("p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆（全屏致命AOE交雪仇）", "P3 Gigaflare (Magical Raidwide / Lethal) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9941_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地（致命物理死刑开警戒）", "P3 Flatten (Physical Tankbuster / Lethal) - Guardian (major personal mitigation)")
            .UseCommand("mit.self.sentinel");
        plan.OnMechanic("p3_9941_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地（致命物理死刑叠圣盾阵）", "P3 Flatten (Physical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .Confirm("sheltron", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_9940_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆吐息（顺劈死刑开铁壁）", "P3 Flare Breath (Magical Tankbuster / Medium) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
    }
}
