using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Sage;

public sealed class P05_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 36718);
        plan.AllowBurstWindow("p5", 136718, 156718);

        plan.OnMechanic("p5_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 脱轨捶打三连（TankBuster/Lethal）：输血护盾吸收多段物理死刑", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Haima (multi-stack single-target shield) [3 hits]")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 脱轨捶打终结击（TankBuster/Lethal）：若混合就绪则接混合加速主坦抬血", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Krasis on tank if ready")
            .Run(InvokeKrasisIfReady);
        plan.OnMechanic("p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落第一次（Raidwide/High）：开启坚角清汁覆盖高伤物理AOE", "P5 Plummet (Physical Raidwide / High) - Kerachole (party 10% mitigation & regen) [2 hits]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45669_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落第二次连续技（MultiHit/High）：施放整体论提供团盾与10%减伤", "P5 Plummet (Physical Multi-Hit / High) - Holos (party heal, shield & 10% mitigation) [3 hits]")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_45715_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 雷电爆发（TankBuster/Lethal）：使用白牛清汁单减保坦", "P5 Lightning Burst (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45669_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落第三次（MultiHit/Low）：预铺泛输血缓冲后续连击与平A", "P5 Plummet (Physical Multi-Hit / Low) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45707_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("第二轮脱轨捶打（TankBuster/Lethal）：若混合就绪则给主坦挂混合提升治疗收益", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Krasis on tank if ready")
            .Run(InvokeKrasisIfReady);
        plan.OnMechanic("p5_45681_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("终盘雷转质射线（TankBuster/High）：施放白牛清汁单减", "P5 Electray (Magical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [finale]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45666_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("终盘雷光一闪（TankBuster/High）：输血护盾兜底高伤魔法死刑", "P5 Third Rail (Magical Tankbuster / High) - Haima (multi-stack single-target shield) [finale]")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd();
    }

    private static void InvokeKrasisIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis");
    }
}
