using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Machinist;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_49937_1", TimelineAnchor.Impact, leadMs: 760, windowMs: 2000)
            .Note("攻击 (多段死刑/魔法/高)：开场挂武装解除降伤10%", "P1 Attack (Magical Tankbuster / High) - Dismantle (party mitigation) [opener, tank swap, 4 hits]")
            .UseCommand("mit.party.dismantle")
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("回归重波动 (全屏AOE/魔法/致命)：判定前开策动提供15%群体减伤", "P1 Great Return to Nothing (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深度冻结 (双段全屏AOE/魔法/致命)：判定前开策动覆盖群体减伤", "P1 Deep Freeze (Magical Raidwide / Lethal) - Tactician (party mitigation) [2 hits]")
            .UseCommand("mit.party.tactician")
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50049_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("流星雨 (全屏AOE/魔法/致命)：读条期挂武装解除降伤10%", "P1 Meteorain (Magical Raidwide / Lethal) - Dismantle (party mitigation)")
            .UseCommand("mit.party.dismantle")
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}
