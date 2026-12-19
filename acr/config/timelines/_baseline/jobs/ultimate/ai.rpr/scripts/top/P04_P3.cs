using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Reaper;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 0, 4_071);
        plan.AllowBurstWindow("p3", 41_977, 49_977);
        plan.AllowBurstWindow("p3", 104_071, 124_071);

        plan.OnMechanic("p3", "p3_31573_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 你好，世界（起手致命全屏AOE交神秘纹）", "P3 Hello, World (Magical Raidwide / Lethal) - Arcane Crest (personal shield) [opener]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_31744_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击 #1（物理死刑交牵制）", "P3 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_31588_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 严重错误（HW收尾致命全屏AOE交神秘纹）", "P3 Critical Error (Magical Raidwide / Lethal) - Arcane Crest (personal shield) [finale]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3", "p3_31744_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击 #6（物理死刑交牵制）", "P3 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation) [3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
