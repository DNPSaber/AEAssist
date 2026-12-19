using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Machinist;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.HoldBurstWindow("p1", 101_891, 152_528);
        plan.AllowBurstWindow("p1", 152_528, 167_528);

        plan.OnMechanic("p1", "p1_25565_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 穿天（雷枪运动会致命多段机制交策动）", "P1 Skyward Leap (Magical Multi-Hit / Lethal) - Tactician (party mitigation) [3 hits]")
            .UseCommand("mit.party.tactician");

        plan.OnMechanic("p1", "p1_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 天踵（雷枪后高伤死刑交武装解除）", "P1 Heavenly Heel (Physical Tankbuster / Lethal) - Dismantle (party mitigation) [tank swap]")
            .UseCommand("mit.party.dismantle")
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_25577_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 神圣彗星 #1（圣杖击退前开亲疏自行）", "P1 Holy Comet (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1", "p1_25534_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万物终结（托尔丹落地致命全屏AOE交策动）", "P1 Ultimate End (Magical Raidwide / Lethal) - Tactician (party mitigation) [post-retarget]")
            .UseCommand("mit.party.tactician")
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
