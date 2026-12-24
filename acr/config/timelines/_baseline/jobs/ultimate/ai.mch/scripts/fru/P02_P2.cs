using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Machinist;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 77_047, 92_047);
        plan.HoldBurstWindow("p2", 179_036, 204_787);
        plan.AllowBurstWindow("p2", 204_787, 219_787);

        plan.OnMechanic("p2", "p2_40191_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 四剑斩 #1（冰女开场致命死刑交武装解除）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Dismantle (party mitigation) [opener, tank swap]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 钻石星尘（开场全屏致命AOE交策动）", "P2 Diamond Dust (Magical Raidwide / Lethal) - Tactician (party mitigation) [opener]")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光之失控（镜子后致命全屏AOE交策动）", "P2 Light Rampant (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_40333_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 绝对零度（冰女上天前致命AOE交武装解除）", "P2 Absolute Zero (Magical Raidwide / Lethal) - Dismantle (party mitigation)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2", "p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 融合光波（光晶后致命全屏AOE交策动）", "P2 Junction (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
