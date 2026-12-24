using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 97091, 112091);

        plan.OnMechanic("p3_45933_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("全场杀伤 (全场AOE/高伤魔法) - 召唤炽天准备慰藉双群盾", "P3 Crowd Kill (Magical Raidwide / High) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命的闭幕曲 (全场AOE/致命魔法) - 预铺野战治疗阵", "P3 Finale Fatale (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_45970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("以太流失 (死刑/高伤魔法) - 生命回生法 (+10%HP上限与受疗)", "P3 Aetherletting (Magical Tankbuster / High) - Protraction (max HP & healing boost) [2 hits]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("以太流失 (多段AOE/高伤魔法) - 异想的幻光 (-5%魔法减伤/+10%治疗)", "P3 Aetherletting (Magical Multi-Hit / High) - Fey Illumination (party magic mitigation & heal boost) [6 hits]")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_45951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("硬核之声 (死刑2连/致命魔法) - 豆子就绪时挂深谋远虑之策", "P3 Hardcore (Magical Tankbuster / Lethal) - Excogitation if Aetherflow ready [2 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_45942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("共振波 (多段AOE/魔法) - 预铺野战治疗阵", "P3 Blast Beat (Magical Multi-Hit / Medium) - Sacred Soil (party 10% mitigation & regen) [8 hits]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_45938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("贪欲无厌 (全场AOE/高伤魔法) - 预铺野战治疗阵", "P3 Insatiable Thirst (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("施虐的尖啸 (全场AOE/高伤魔法) - 疾风怒涛 (-10%减伤20s+移速)", "P3 Sadistic Screech (Magical Raidwide / High) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryExcogitationIfAetherflow(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
        {
            ctx.InvokeCommand("mit.ally.excogitation");
        }
    }
}
