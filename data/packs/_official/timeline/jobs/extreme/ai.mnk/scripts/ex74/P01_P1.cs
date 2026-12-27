using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Monk;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 67148);

        plan.OnMechanic("p1", "p1_45677_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("[All] P1 超增压抽雾 (物理击退/中伤) · 亲疏自行防击退", "[All] P1 Dead Man's Windpipe (Physical Knockback/Medium) - Arm's Length (anti-knockback)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 无控急行 (物理全屏/致命) · 牵制物理团减", "[D1] P1 Unlimited Express (Physical Raidwide/Lethal) - Feint (Physical, staggered)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45680_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 无控急行 (物理全屏/致命) · 金刚极意AoE减伤", "[D1] P1 Unlimited Express (Physical Raidwide/Lethal) - Riddle of Earth (AoE)")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 无控急行 (物理全屏/致命) · 真言团疗增益", "[D2] P1 Unlimited Express (Physical Raidwide/Lethal) - Mantra")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45680_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 无控急行 (物理全屏/致命) · 金刚极意AoE减伤", "[D2] P1 Unlimited Express (Physical Raidwide/Lethal) - Riddle of Earth (AoE)")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);
    }
}
