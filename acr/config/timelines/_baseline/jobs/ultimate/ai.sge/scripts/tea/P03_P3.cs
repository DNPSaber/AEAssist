using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Sage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.OnMechanic("p3_18539_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 阿尔法之剑（时停后高伤连击交坚角清汁）", "P3 Alpha Sword (Physical Multi-Hit / High) - Kerachole (party 10% mitigation & regen) [3 hits]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_19072_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 神罚射线（至尊致命死刑交输血）", "P3 Chastening Heat (Magical Tankbuster / Lethal) - Haima (multi-stack single-target shield) [tank swap]")
            .UseCommand("mit.ally.haima")
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_18812_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 攻击（死刑后普攻与圣炎交白牛清汁）", "P3 Attack (Physical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.ally.taurochole");
    }
}
