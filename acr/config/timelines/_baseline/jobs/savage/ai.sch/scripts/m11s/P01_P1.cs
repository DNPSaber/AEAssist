using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Scholar;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1_46085_1", TimelineAnchor.Impact, leadMs: 764, windowMs: 2000)
            .Note("开场平A换T (单体高伤物理) - 豆子就绪时挂深谋远虑之策", "P1 Attack (Physical Tankbuster / High) - Excogitation if Aetherflow ready [opener, tank swap, 2 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p1_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (全场AOE/致命物理) - 预铺野战治疗阵 (-10%减伤+HoT)", "P1 Crown of Arcadia (Physical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p1_46085_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重型平A换T (单体高伤物理) - 生命回生法 (+10%HP上限与受疗)", "P1 Attack (Physical Tankbuster / High) - Protraction (max HP & healing boost) [tank swap, 2 hits]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p1_46107_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重打击 (全场AOE/高伤物理) - 预铺野战治疗阵", "P1 Heavy Weight (Physical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p1_46109_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重斩波 (全场AOE/高伤物理) - 疾风怒涛 (-10%减伤20s+移速)", "P1 Sharp Taste (Physical Raidwide / High) - Expedient (party mitigation & sprint) [2 hits]")
            .UseCommand("mit.party.expedient");
        plan.OnMechanic("p1_46085_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1尾段平A (单体物理) - 豆子就绪时挂深谋远虑之策", "P1 Attack (Physical Tankbuster / Low) - Excogitation if Aetherflow ready [finale, 2 hits]")
            .Run(TryExcogitationIfAetherflow);
    }

    private static void TryExcogitationIfAetherflow(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
        {
            ctx.InvokeCommand("mit.ally.excogitation");
        }
    }
}
