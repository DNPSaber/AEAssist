using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Scholar;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1_48639_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("开场平A换T (单体高伤物理) - 豆子就绪时挂深谋远虑之策", "P1 Attack (Physical Tankbuster / High) - Excogitation if Aetherflow ready [opener, tank swap, 3 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("炽焰冲击 (死刑/致命物理) - 生命回生法 (+10%HP上限与受疗)", "P1 Hot Impact (Physical Tankbuster / Lethal) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p1_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("空中旋火 (多段AOE/魔法) - 异想的幻光 (-5%魔法减伤/+10%治疗)", "P1 Alley-oop Inferno (Magical Multi-Hit / Medium) - Fey Illumination (party magic mitigation & heal boost) [8 hits]")
            .UseCommand("mit.party.fey_illumination");
        plan.OnMechanic("p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪回切 (全场AOE/高伤魔法) - 预铺野战治疗阵 (-10%减伤+HoT)", "P1 Cutback Blaze (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p1_48639_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1后段平A (单体中等物理) - 生命回生法补单保", "P1 Attack (Physical Tankbuster / Medium) - Protraction (max HP & healing boost) [3 hits]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p1_46520_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬 (全场AOE/魔法) - 召唤炽天准备慰藉双群盾", "P1 Divers' Dare (Magical Raidwide / Medium) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph");
    }

    private static void TryExcogitationIfAetherflow(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
        {
            ctx.InvokeCommand("mit.ally.excogitation");
        }
    }
}
