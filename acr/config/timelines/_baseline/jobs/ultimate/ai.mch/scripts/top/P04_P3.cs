using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Machinist;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 104_071, 119_071);

        plan.OnMechanic("p3", "p3_31744_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击 #3（Hello World 循环中段高压平A交武装解除）", "P3 Attack (Physical Tankbuster / Medium) - Dismantle (party mitigation) [3 hits]")
            .UseCommand("mit.party.dismantle")
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误（Hello World 尾段致命AOE交策动）", "P3 Critical Error (Magical Raidwide / Lethal) - Tactician (party mitigation) [finale]")
            .UseCommand("mit.party.tactician")
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
