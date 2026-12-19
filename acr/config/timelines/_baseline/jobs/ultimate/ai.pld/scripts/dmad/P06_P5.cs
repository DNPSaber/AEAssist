using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Paladin;

/// <summary>妖星乱舞绝境战 P5 凯夫卡与新生艾克斯迪斯：开场停手窗与扑腾腾究极团减。</summary>
public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5", "p5-end");

        plan.HoldBurstWindow("p5", 7974, 17605);
        plan.AllowBurstWindow("p5", 17605, 32605);
        plan.AllowBurstWindow("p5", 72470, 80470);
        plan.AllowBurstWindow("p5-end", 10607, 17636);

        plan.OnMechanic("p5_49746_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P5 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_49746_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P5 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [3 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_47905_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 全屏致命 AOE：雪仇覆盖", "P5 _rsv_47905_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_49746_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P5 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_49746_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P5 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_49746_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P5 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_49746_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P5 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_49746_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P5 Attack (Physical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("扑腾腾究极：圣光幕帘提供团盾", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_49746_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P5 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_49746_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P5 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_49746_10", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理顺劈：圣盾阵减伤", "P5 Attack (Physical Tankbuster / Medium) - Holy Sheltron (personal mitigation) [4 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p5_49738_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("扑腾腾究极：雪仇覆盖全屏致命 AOE", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
