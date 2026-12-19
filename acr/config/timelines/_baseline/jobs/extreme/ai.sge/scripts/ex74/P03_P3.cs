using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Sage;

public sealed class P03_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28344, 34163);
        plan.AllowBurstWindow("p3", 34163, 54163);
        plan.AllowBurstWindow("p3", 154163, 164075);

        plan.OnMechanic("p3_45715_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2500)
            .Note("雷电爆发（TankBuster/Lethal）：对当前承伤坦克使用白牛清汁", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_45716_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("雷电爆发前平A高压（TankBuster/Medium）：若混合就绪则给坦克挂混合抬血", "P3 unknown_b294 (Magical Tankbuster / Medium) - Krasis on tank if ready")
            .Run(InvokeKrasisIfReady);
        plan.OnMechanic("p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无控急行（Raidwide/Lethal）：开启坚角清汁减免全屏致死伤害", "P3 Unlimited Express (Physical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_45715_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("第二次雷电爆发（TankBuster/Lethal）：使用输血护盾应对两段伤害", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Haima (multi-stack single-target shield) [2 hits]")
            .UseCommand("mit.ally.haima");
        plan.OnMechanic("p3_45693_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("以太射线（TankBuster/Low）：上天回归后对坦克使用白牛清汁", "P3 Aetherial Ray (Magical Tankbuster / Low) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无尽狂奔（Raidwide/Lethal）：提前开启坚角清汁覆盖全屏致死AOE", "P3 Runaway Train (Physical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_45716_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("狂奔后高压平A（TankBuster/Medium）：若混合就绪则对主坦施放混合增强治疗", "P3 unknown_b294 (Magical Tankbuster / Medium) - Krasis on tank if ready")
            .Run(InvokeKrasisIfReady);
        plan.OnMechanic("p3_45699_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("冲击波（Raidwide/High）：预铺泛输血减轻全队高额魔法AOE", "P3 Shockwave (Magical Raidwide / High) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45715_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 末段雷电爆发（TankBuster/Lethal）：补白牛清汁保住主坦血线", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
    }

    private static void InvokeKrasisIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis");
    }
}
