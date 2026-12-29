using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Paladin;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 0, 5088);
        plan.AllowBurstWindow("p4", 47703, 55703);

        plan.OnMechanic("p4", "p4_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 脱轨捶打 (物理全屏/高伤) · 神圣幕帘团盾", "[ST] P4 Derailment Siege (Physical Raidwide/High) - Divine Veil")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45714_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 重雷 (魔法多段/轻伤) · 神圣幕帘团盾", "[MT] P4 Hyperconductive Plasma (Magical MultiHit/Low) - Divine Veil")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45714_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 重雷 (魔法多段/轻伤) · 雪仇团减", "[MT] P4 Hyperconductive Plasma (Magical MultiHit/Low) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45713_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 雷光雨 (魔法死刑/中伤) · 圣盾阵", "[MT] P4 Hail of Thunder (Magical TB/Medium) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45713_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 雷光雨 (魔法死刑/中伤) · 干预援护MT", "[ST] P4 Hail of Thunder (Magical TB/Medium) - Intervention (cotank)")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd()
            .Confirm("intervention", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45714_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 重雷 (魔法多段/轻伤) · 雪仇团减", "[ST] P4 Hyperconductive Plasma (Magical MultiHit/Low) - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P4 雷电爆发 (魔法2连死刑/致命) · 圣盾阵", "[MT] P4 Lightning Burst (Magical TB/Lethal, 2 hits) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4", "p4_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P4 雷电爆发 (魔法2连死刑/致命) · 圣盾阵", "[ST] P4 Lightning Burst (Magical TB/Lethal, 2 hits) - Holy Sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
    }
}
