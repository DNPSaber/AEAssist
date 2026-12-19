using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_49937_1", TimelineAnchor.Impact, leadMs: 760, windowMs: 2000)
            .Note("开场四连攻击（TankBuster/High）：立即对主坦施放白牛清汁单减", "P1 Attack (Magical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [opener, tank swap, 4 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p1_49937_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("换坦前后高压攻击（TankBuster/High）：给主坦套输血护盾", "P1 Attack (Magical Tankbuster / High) - Haima (multi-stack single-target shield) [tank swap]")
            .UseCommand("mit.ally.haima");
        plan.OnMechanic("p1_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("回归重波动（Raidwide/Lethal）：开启坚角清汁覆盖全屏致死魔法AOE", "P1 Great Return to Nothing (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p1_49937_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("波动后两连攻击（TankBuster/Low）：若混合就绪则挂混合增强主坦受疗", "P1 Attack (Magical Tankbuster / Low) - Krasis on tank if ready [2 hits]")
            .Run(InvokeKrasisIfReady);
        plan.OnMechanic("p1_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("核心熔毁八连（MultiHit/High）：开启整体论提供全队护盾与减伤", "P1 Meltdown (Magical Multi-Hit / High) - Holos (party heal, shield & 10% mitigation) [8 hits]")
            .UseCommand("mit.party.holos")
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50006_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("爆炸连续分摊/点名（MultiHit/Medium）：提前开启坚角清汁覆盖两轮爆炸", "P1 Burst (Magical Multi-Hit / Medium) - Kerachole (party 10% mitigation & regen) [3 hits]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p1_50007_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("强爆炸第一次（TankBuster/High）：对承伤坦克施放白牛清汁", "P1 Violent Burst (Magical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p1_50007_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强爆炸第二次（TankBuster/High）：若混合就绪则给坦克挂混合辅助抬血", "P1 Violent Burst (Magical Tankbuster / High) - Krasis on tank if ready")
            .Run(InvokeKrasisIfReady);
        plan.OnMechanic("p1_50035_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("集束波动（Raidwide/High）：开启智慧之爱强化后续连续AOE治疗", "P1 Dense Emptiness (Magical Raidwide / High) - Philosophia (party healing boost & HoT) [2 hits]")
            .UseCommand("mit.party.philosophia")
            .Confirm("philosophia", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深度冻结（Raidwide/Lethal）：预铺坚角清汁减免致死两段伤害", "P1 Deep Freeze (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen) [2 hits]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p1_50049_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 末段流星雨（Raidwide/Lethal）：开启泛输血应对高危连续AOE", "P1 Meteorain (Magical Raidwide / Lethal) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49937_8", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("上天前两连攻击（TankBuster/Low）：补白牛清汁稳住坦克血线", "P1 Attack (Magical Tankbuster / Low) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
    }

    private static void InvokeKrasisIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis");
    }
}
