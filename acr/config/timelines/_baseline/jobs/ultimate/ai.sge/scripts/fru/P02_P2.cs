using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Sage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 77047, 97047);
        plan.HoldBurstWindow("p2", 179036, 204787);
        plan.AllowBurstWindow("p2", 204787, 224787);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 四剑斩（开场双段死刑第1段交输血）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Haima (multi-stack single-target shield) [opener, tank swap]")
            .UseCommand("mit.ally.haima")
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 四剑斩（开场双段死刑第2段交白牛清汁）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [opener, tank swap]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 钻石星尘（DD致命全屏AOE交坚角清汁）", "P2 Diamond Dust (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p2_40209_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 罪神圣（DD分摊连击交泛输血）", "P2 Sinbound Holy (Magical Multi-Hit / High) - Panhaima (party multi-stack shield) [8 hits]")
            .UseCommand("mit.party.panhaima");
        plan.OnMechanic("p2_40211_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 神圣射线（镜子前致命AOE交坚角清汁）", "P2 Hallowed Ray (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p2_40176_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 攻撃（镜子前普攻交白牛清汁）", "P2 Attack (Physical Tankbuster / Medium) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光之失控（镜子后致命AOE交坚角清汁）", "P2 Light Rampant (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p2_40176_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 攻撃（光暴前普攻交白牛清汁）", "P2 Attack (Physical Tankbuster / Medium) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p2_40218_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光流侵蚀（光暴引导坦克点名交输血）", "P2 Luminous Hammer (Magical Tankbuster / Medium) - Haima (multi-stack single-target shield) [8 hits]")
            .UseCommand("mit.ally.haima");
        plan.OnMechanic("p2_40217_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光爆（光暴分摊高伤AOE交整体论）", "P2 Powerful Light (Magical Raidwide / High) - Holos (party heal, shield & 10% mitigation) [2 hits]")
            .UseCommand("mit.party.holos");
        plan.OnMechanic("p2_40333_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 绝对零度（转冰晶前致命AOE交坚角清汁）", "P2 Absolute Zero (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p2_40257_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 严冬射线（冰晶期间交白牛清汁）", "P2 Hiemal Ray (Magical Tankbuster / Low) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 融合光波（进P3转场致命AOE交坚角清汁）", "P2 Junction (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen) [intermission]")
            .UseCommand("mit.party.kerachole");
    }
}
