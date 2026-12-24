using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Pictomancer;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 14607, 22607);
        plan.AllowBurstWindow("p4", 74607, 94607);
        plan.AllowBurstWindow("p4", 134607, 142607);
        plan.AllowBurstWindow("p4", 194607, 214607);

        plan.OnMechanic("p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命的闭幕曲：致命魔法全屏，开启昏乱", "P4 Finale Fatale (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_45983_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("音速集聚：高伤害连续魔法全屏，开启守护之涂鸦", "P4 Ultrasonic Amp (Magical Raidwide / High) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
    }
}
