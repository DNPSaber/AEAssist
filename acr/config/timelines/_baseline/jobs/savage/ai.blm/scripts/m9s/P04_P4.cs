using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.BlackMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 74607, 94607);
        plan.AllowBurstWindow("p4", 194607, 214607);

        plan.OnMechanic("p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命的闭幕曲：二轮致命魔法全屏 AOE，挂昏乱配合团减稳血", "P4 Finale Fatale (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_47235_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("音速流散：致命魔法联动高伤，开魔罩吸收爆发伤害避免减员", "P4 Ultrasonic Spread (Magical Tankbuster / Lethal) - Manaward (personal shield)")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("粗暴之雨：终盘连续魔法伤害，昏乱转好即交覆盖尾盘团血", "P4 Brutal Rain (Magical Raidwide / Medium) - Addle (party magic mitigation) [finale]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}
