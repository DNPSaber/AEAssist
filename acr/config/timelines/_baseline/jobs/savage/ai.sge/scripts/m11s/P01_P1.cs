using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);

        plan.OnMechanic("p1_46085_1", TimelineAnchor.Impact, leadMs: 764, windowMs: 2000)
            .Note("兵器库开场平A (TankBuster/High) · 白牛清汁单体10%减伤", "P1 Attack (Physical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [opener, tank swap, 2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p1_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (Raidwide/Lethal) · 坚角清汁强力群减", "P1 Crown of Arcadia (Physical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p1_46085_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("开场死刑后平A (TankBuster/Low) · 混合强化受疗", "P1 Attack (Physical Tankbuster / Low) - Krasis (single-target healing boost) [opener, 2 hits]")
            .UseCommand("mit.ally.krasis");
        plan.OnMechanic("p1_46085_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("兵器库二段平A (TankBuster/High) · 海马单体多层盾", "P1 Attack (Physical Tankbuster / High) - Haima (multi-stack single-target shield) [tank swap, 2 hits]")
            .UseCommand("mit.ally.haima");
        plan.OnMechanic("p1_46107_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重打击连击 (Raidwide/High) · 坚角清汁同时覆盖后续重斩波", "P1 Heavy Weight (Physical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p1_46085_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("转阶段前平A (TankBuster/Low) · 白牛清汁稳T血线", "P1 Attack (Physical Tankbuster / Low) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
    }
}
