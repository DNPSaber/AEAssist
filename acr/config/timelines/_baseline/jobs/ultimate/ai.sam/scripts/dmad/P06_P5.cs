using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Samurai;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5", "p5-end");

        plan.HoldBurstWindow("p5", 7_974, 17_605);
        plan.AllowBurstWindow("p5", 17_605, 32_605);
        plan.AllowBurstWindow("p5", 72_470, 80_470);
        plan.AllowBurstWindow("p5-end", 10_607, 17_636);

        plan.OnMechanic("p5_47892_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 连续致命全团AOE1（交天眼通）", "P5 _rsv_47892_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_47905_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 连续致命全团AOE（交天眼通）", "P5 _rsv_47905_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_49746_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 物理平A5（交牵制覆盖坦克平A）", "P5 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 扑腾腾究极1（致命全团AOE交天眼通）", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_49738_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 扑腾腾究极2（致命全团AOE交天眼通）", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
