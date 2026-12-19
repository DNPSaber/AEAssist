using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Sage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 64618, 84311);

        plan.OnMechanic("p3_26811_1", TimelineAnchor.Impact, leadMs: 1114, windowMs: 2000)
            .Note("P3 攻击（双邪眼开场高伤死刑交白牛清汁）", "P3 attack (Physical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [opener, tank swap, 4 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_26810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 苦闷怒嚎（开场全屏AOE交坚角清汁）", "P3 Resentment (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen) [opener]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_26817_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆灾祸（连线撞球AOE交泛输血覆盖耀星）", "P3 Flare Nova (Magical Multi-Hit / High) - Panhaima (party multi-stack shield) [3 hits]")
            .UseCommand("mit.party.panhaima")
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_26820_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 幻象冲（第1次连线死刑交输血）", "P3 Mirage Dive (Physical Tankbuster / High) - Haima (multi-stack single-target shield) [3 hits]")
            .UseCommand("mit.ally.haima")
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_26820_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 幻象冲（第3次连线死刑交白牛清汁）", "P3 Mirage Dive (Physical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [3 hits]")
            .UseCommand("mit.ally.taurochole");
    }
}
