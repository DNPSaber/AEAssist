using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Paladin;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 37091, 45091);
        plan.AllowBurstWindow("p3", 97091, 112091);

        plan.OnMechanic("p3_45933_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("全场杀伤 (高伤魔法全屏) - 武装戍卫", "P3 Crowd Kill (Magical Raidwide / High) - Passage of Arms (party mitigation)")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命的闭幕曲 (致命魔法全屏) - 神圣幕帘", "P3 Finale Fatale (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("以太流失 (高伤魔法死刑) - 圣盾阵", "P3 Aetherletting (Magical Tankbuster / High) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_45951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("硬核之声 (致命魔法死刑) - 守护者", "P3 Hardcore (Magical Tankbuster / Lethal) - Guardian (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("硬核之声 (致命魔法死刑) - 圣盾阵叠减", "P3 Hardcore (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_45942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("共振波 (中伤多段分摊) - 雪仇", "P3 Blast Beat (Magical Multi-Hit / Medium) - Reprisal (party mitigation) [8 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("贪欲无厌 (高伤魔法全屏) - 神圣幕帘", "P3 Insatiable Thirst (Magical Raidwide / High) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
    }
}
