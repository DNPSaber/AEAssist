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

        plan.OnMechanic("p5_47905_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 全屏致命 AOE：雪仇覆盖", "P5 _rsv_47905_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("扑腾腾究极：圣光幕帘提供团盾", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_49738_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("扑腾腾究极：雪仇覆盖全屏致命 AOE", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
