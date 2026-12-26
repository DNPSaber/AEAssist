using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Ninja;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 14607, 22607);
        plan.AllowBurstWindow("p4", 74607, 89607);
        plan.AllowBurstWindow("p4", 134607, 142607);
        plan.AllowBurstWindow("p4", 194607, 209607);

        plan.OnMechanic("p4", "p4_45963_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 掉落1 (物理坦克塔死刑/中伤) · 牵制错峰团减", "[D1] P4 Plummet 1 (Physical TB/Med, 2 hits) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45963_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 掉落2 (物理坦克塔死刑/中伤) · 牵制错峰团减", "[D2] P4 Plummet 2 (Physical TB/Med, 2 hits) - Feint (staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45982_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 音速流散 (魔法全屏/高伤) · 残影个人护盾", "[D1] P4 Ultrasonic Spread (Magical Raidwide/High, 2 hits) - Shade Shift")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45982_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 音速流散 (魔法全屏/高伤) · 残影个人护盾", "[D2] P4 Ultrasonic Spread (Magical Raidwide/High, 2 hits) - Shade Shift")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }
}
