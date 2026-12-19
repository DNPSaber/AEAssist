using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Sage;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58324);
        plan.AllowBurstWindow("p7", 58324, 78324);
        plan.AllowBurstWindow("p7", 178324, 198324);
        plan.AllowBurstWindow("p7", 298324, 318324);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 宇宙记忆（开场致命AOE交坚角清汁）", "P6 Cosmo Memory (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen) [opener]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 宇宙龙炎（第1轮分摊AOE交坚角清汁）", "P6 Cosmo Dive (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 宇宙龙炎（第1轮死刑交白牛清汁）", "P6 Cosmo Dive (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 波动炮（第1轮波动炮致命AOE交坚角清汁）", "P6 Wave Cannon (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p7_32223_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 闪光风（光流普攻死刑交白牛清汁）", "P6 Flash Gale (Magical Tankbuster / Medium) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 波动炮（第2轮波动炮致命AOE交坚角清汁）", "P6 Wave Cannon (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p7_32223_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 闪光风（第2轮后普攻死刑交输血）", "P6 Flash Gale (Magical Tankbuster / Medium) - Haima (multi-stack single-target shield) [2 hits]")
            .UseCommand("mit.ally.haima")
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 宇宙龙炎（第2轮分摊AOE交坚角清汁）", "P6 Cosmo Dive (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p7_32223_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 闪光风（第2轮后死刑交白牛清汁）", "P6 Flash Gale (Magical Tankbuster / Medium) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p7_31667_1", TimelineAnchor.Impact, leadMs: 6000, windowMs: 2000)
            .Note("P6 宇宙流星（宇宙流星分摊AOE交整体论）", "P6 Cosmo Meteor (Magical Raidwide / High) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos")
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31668_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 宇宙流星（宇宙流星连续伤害交智慧之爱）", "P6 Cosmo Meteor (Magical Multi-Hit / High) - Philosophia (party healing boost & HoT) [3 hits]")
            .UseCommand("mit.party.philosophia")
            .Confirm("philosophia", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31670_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 魔数（第1轮魔数致命AOE交坚角清汁）", "P6 Magic Number (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 魔数（第2轮魔数致命AOE交泛输血）", "P6 Magic Number (Magical Raidwide / Lethal) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 代码：＊能＊（狂暴前死刑交白牛清汁）", "P6 Run: ****mi* (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
    }
}
