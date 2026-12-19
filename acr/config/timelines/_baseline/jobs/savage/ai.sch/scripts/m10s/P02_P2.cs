using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Scholar;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 30386, 45386);

        plan.OnMechanic("p2_46540_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("惊涛骇浪 (击退/魔法) - 沉稳咏唱防击退保读条", "P2 Sick Swell (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深海冲击 (死刑/致命物理) - 豆子就绪时挂深谋远虑之策", "P2 Deep Impact (Physical Tankbuster / Lethal) - Excogitation if Aetherflow ready")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p2_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬 (全场AOE/魔法) - 炽天附体 (20s全队HoT+瞬发盾)", "P2 Divers' Dare (Magical Raidwide / Medium) - Seraphism (party instant shields & HoT)")
            .UseCommand("mit.party.seraphism");
        plan.OnMechanic("p2_48640_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深蓝平A (单体高伤物理) - 生命回生法 (+10%HP上限与受疗)", "P2 Attack (Physical Tankbuster / High) - Protraction (max HP & healing boost) [tank swap, 2 hits]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p2_47050_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限炫技 (全场AOE/致命魔法) - 预铺野战治疗阵", "P2 Xtreme Spectacular (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
    }

    private static void TryExcogitationIfAetherflow(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
        {
            ctx.InvokeCommand("mit.ally.excogitation");
        }
    }
}
