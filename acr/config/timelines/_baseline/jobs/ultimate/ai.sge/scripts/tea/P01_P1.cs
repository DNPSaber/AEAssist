using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_18808_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 攻击（起手高伤死刑交白牛清汁）", "P1 Attack (Physical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [opener, tank swap]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p1_18864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 流体摆动（顺劈死刑交输血）", "P1 Fluid Swing (Physical Tankbuster / High) - Haima (multi-stack single-target shield)")
            .UseCommand("mit.ally.haima")
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18470_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 倾泻（第1次全屏AOE交整体论）", "P1 Cascade (Magical Raidwide / High) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos")
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18870_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万变水波（致命多段水波交坚角清汁）", "P1 Protean Wave (Magical Multi-Hit / Lethal) - Kerachole (party 10% mitigation & regen) [3 hits]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p1_18464_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 复杂性还原（全团抬血与双体转火前交智慧之爱）", "P1 Reducible Complexity (Magical Raidwide / Medium) - Philosophia (party healing boost & HoT)")
            .UseCommand("mit.party.philosophia")
            .Confirm("philosophia", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_18864_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 流体摆动（双体高伤死刑交白牛清汁）", "P1 Fluid Swing (Physical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p1_18470_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 倾泻（第2次致命全屏AOE交坚角清汁）", "P1 Cascade (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p1_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 阿尔法之剑（麻将三刀击退前开沉稳咏唱）", "P1 Alpha Sword (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p1_18516_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 正义飞踢（P2进场全屏AOE交坚角清汁）", "P1 J Kick (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p1_18810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（双Boss开场死刑交输血）", "P1 Attack (Physical Tankbuster / High) - Haima (multi-stack single-target shield) [opener, tank swap]")
            .UseCommand("mit.ally.haima");
        plan.OnMechanic("p1_18811_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 攻击（双Boss开场死刑交白牛清汁）", "P1 Attack (Physical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [opener, tank swap, 2 hits]")
            .UseCommand("mit.ally.taurochole");
    }
}
