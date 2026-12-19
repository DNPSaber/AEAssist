using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Scholar;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1_48039_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("开场平A换T (单体高伤物理) - 豆子就绪时挂深谋远虑之策", "P1 Attack (Physical Tankbuster / High) - Excogitation if Aetherflow ready [opener, tank swap]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p1_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魅亡之音 (全场AOE/高伤魔法) - 预铺野战治疗阵 (-10%减伤+HoT)", "P1 Killer Voice (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p1_45951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("硬核之声 (死刑2连/致命魔法) - 生命回生法 (+10%HP上限与受疗)", "P1 Hardcore (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [2 hits]")
            .UseCommand("mit.ally.protraction")
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("共振波 (多段AOE/魔法) - 异想的幻光 (-5%魔法减伤/+10%治疗)", "P1 Blast Beat (Magical Multi-Hit / Medium) - Fey Illumination (party magic mitigation & heal boost) [12 hits]")
            .UseCommand("mit.party.fey_illumination");
        plan.OnMechanic("p1_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("施虐的尖啸 (全场AOE/高伤魔法) - 预铺野战治疗阵", "P1 Sadistic Screech (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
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
