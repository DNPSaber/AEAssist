using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Paladin;

/// <summary>妖星乱舞绝境战 P6 究极连发凯夫卡：纯魔法死刑与末尾连发团减链。</summary>
public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10607, 17636);
        plan.AllowBurstWindow("p6", 65472, 73472);
        plan.AllowBurstWindow("p6", 130607, 145607);
        plan.AllowBurstWindow("p6", 185472, 193472);
        plan.AllowBurstWindow("p6", 250607, 265607);

        plan.OnMechanic("p6_47937_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("开场多段高伤 AOE：武装戍卫覆盖全队", "P6 _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / High) - Passage of Arms (party mitigation) [opener, 4 hits]")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_50771_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔击：极致防御自减", "P6 Fell Forces (Magical Tankbuster / Lethal) - Guardian (major personal mitigation)")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_50771_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔击：圣盾阵叠加自减", "P6 Fell Forces (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_50772_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔击（副坦侧）：干预支援", "P6 Fell Forces (Magical Tankbuster / Medium) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47954_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("连续魔法死刑起手：铁壁覆盖 20s 魔法连击", "P6 _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [opener, tank swap, 2 hits]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_47954_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("连续魔法死刑起手：圣盾阵叠加自减", "P6 _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [opener, tank swap, 2 hits]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("连续魔法死刑（副坦侧）：干预支援（铁壁已覆盖自身）", "P6 _rsv_47955_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Intervention (co-tank mitigation) [tank swap]")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47958_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("连续魔法死刑：圣盾阵续接自减", "P6 _rsv_47958_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47939_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高伤魔法死刑第一波：圣盾阵自减", "P6 _rsv_47939_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47940_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高伤魔法死刑第一波（副坦侧）：干预支援", "P6 _rsv_47940_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / High) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47941_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高伤魔法死刑第二波：圣盾阵自减", "P6 _rsv_47941_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / High) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47939_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高伤魔法死刑第三波（副坦侧）：干预支援", "P6 _rsv_47939_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / High) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47940_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("高伤魔法死刑第三波：圣盾阵自减", "P6 _rsv_47940_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47937_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("第二波多段高伤 AOE：雪仇覆盖", "P6 _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / High) - Reprisal (party mitigation) [4 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_50771_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔击（副坦侧）：干预支援", "P6 Fell Forces (Magical Tankbuster / Lethal) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_50771_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魔击：圣盾阵自减", "P6 Fell Forces (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47955_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("第二轮连续魔法死刑起手：极致防御覆盖全套连击", "P6 _rsv_47955_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [opener, tank swap]")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47955_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("第二轮连续魔法死刑起手：圣盾阵叠加自减", "P6 _rsv_47955_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [opener, tank swap]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47957_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("第二轮连续魔法死刑：铁壁接力覆盖双死刑与后续魔击", "P6 _rsv_47957_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_50771_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("连发魔击（副坦侧）：干预支援", "P6 Fell Forces (Magical Tankbuster / Lethal) - Intervention (co-tank mitigation)")
            .UseCommand("mit.ally.intervention")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_50771_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("连发魔击：圣盾阵自减", "P6 Fell Forces (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47925_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("狂暴连发 AOE 第一轮：圣光幕帘提供团盾", "P6 _rsv_47925_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_47929_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("狂暴连发 AOE：雪仇覆盖", "P6 _rsv_47929_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_47926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("狂暴连发 AOE：武装戍卫覆盖全队", "P6 _rsv_47926_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
    }
}
