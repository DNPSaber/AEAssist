using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_40149_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 罪雷（起手雷分散多段伤害交坚角清汁）", "P1 Sinsmite (Magical Multi-Hit / High) - Kerachole (party 10% mitigation & regen) [opener, 8 hits]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 连锁爆印铭刻（第1次爆印死刑交白牛清汁）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p1_40116_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（死刑后高伤普攻交输血）", "P1 Attack (Physical Tankbuster / Lethal) - Haima (multi-stack single-target shield) [tank swap, 2 hits]")
            .UseCommand("mit.ally.haima")
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40116_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 攻击（雾龙后普攻交白牛清汁）", "P1 Attack (Physical Tankbuster / Medium) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 光焰圆光（第1次全屏致命AOE交坚角清汁）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p1_40156_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 罪烈焰（八人分摊多段高伤交整体论）", "P1 Sinblaze (Magical Multi-Hit / High) - Holos (party heal, shield & 10% mitigation) [2 hits]")
            .UseCommand("mit.party.holos")
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 光焰圆光（第2次全屏致命AOE交坚角清汁）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 连锁爆印铭刻（第2次爆印死刑交白牛清汁）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole");
    }
}
