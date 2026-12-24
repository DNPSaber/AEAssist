using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Samurai;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82_362, 92_170);

        plan.OnMechanic("p5_25542_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 古代爆震1（风枪后致命全团AOE交天眼通）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 天踵1（物理致命死刑交牵制）", "P5 Heavenly Heel (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_25542_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 古代爆震2（死刻后致命全团AOE交天眼通）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
