using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Scholar;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("补天之手 (全场AOE/致命魔法) - 预铺野战治疗阵 (-10%减伤+HoT)", "P1 The Fixer (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46230_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命灾变第1击 (死刑/高伤魔法) - 生命回生法覆盖连击", "P1 Mortal Slayer (Magical Tankbuster / High) - Protraction (max HP & healing boost) [2 hits]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46232_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命灾变终结击 (死刑/致命魔法) - 豆子就绪时挂深谋远虑之策", "P1 Mortal Slayer (Magical Tankbuster / Lethal) - Excogitation if Aetherflow ready [2 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("细胞轰炸 (全场AOE/致命魔法) - 预铺野战治疗阵", "P1 Fourth-wall Fusion (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46294_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("脏腑爆裂 (死刑/致命魔法) - 豆子就绪时挂深谋远虑之策", "P1 Visceral Burst (Magical Tankbuster / Lethal) - Excogitation if Aetherflow ready [2 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p1_47545_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("细胞轰炸 (全场AOE/高伤魔法) - 疾风怒涛 (-10%减伤20s+移速, 兼顾后续补天)", "P1 Fourth-wall Fusion (Magical Raidwide / High) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("补天之手 (全场AOE/致命魔法) - 异想的幻光 (-5%魔法减伤/+10%治疗)", "P1 The Fixer (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("细胞爆炸第1轮 (死刑/高伤魔法) - 豆子就绪时挂深谋远虑之策", "P1 Dramatic Lysis (Magical Tankbuster / High) - Excogitation if Aetherflow ready [2 hits]")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p1_46260_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("细胞爆炸第2轮 (死刑/高伤魔法) - 生命回生法覆盖第3轮", "P1 Dramatic Lysis (Magical Tankbuster / High) - Protraction (max HP & healing boost) [2 hits]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_47558_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("溅血 (全场AOE/高伤魔法) - 炽天附体 (20s全队HoT+瞬发盾)", "P1 Splattershed (Magical Raidwide / High) - Seraphism (party instant shields & HoT)")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
    }

    private static void TryExcogitationIfAetherflow(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
        {
            ctx.InvokeCommand("mit.ally.excogitation");
        }
    }
}
