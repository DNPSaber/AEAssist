using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Samurai;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82_235, 97_235);

        plan.OnMechanic("p5_11143_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P5 魔导核爆（究极开场高伤全团AOE交天眼通）", "P5 Tank Purge (Magical Raidwide / High) - Tengentsu (personal mitigation) [opener]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_11092_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 寒风之啸（一运致命全团AOE交天眼通）", "P5 Mistral Shriek (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
