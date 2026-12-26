using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Machinist;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1", "p1_45677_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("[All] P1 超增压抽雾 (物理击退/中伤) · 亲疏自行防击退", "[All] P1 Dead Man's Windpipe (Physical Knockback/Medium) - Arm's Length (anti-knockback)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 无控急行 (物理全屏/致命) · 策动90s团减", "[D3] P1 Unlimited Express (Physical Raidwide/Lethal) - Tactician")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
