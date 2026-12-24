using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.DarkKnight;

public sealed class P06_P5Script : ITimelineJobScript
{

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5", "p5-end");

        plan.HoldBurstWindow("p5", 7974, 17605);
        plan.AllowBurstWindow("p5", 17605, 32605);
        plan.AllowBurstWindow("p5", 72470, 80470);

        plan.OnMechanic("p5_47905_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("全屏大AOE (魔法) · 雪仇", "P5 _rsv_47905_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("扑腾腾究极 (全屏AOE/魔法) · 暗黑布道", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_49738_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("扑腾腾究极 (全屏AOE/魔法) · 雪仇", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
