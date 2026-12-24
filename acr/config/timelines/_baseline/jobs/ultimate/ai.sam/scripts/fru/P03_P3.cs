using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Samurai;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53_172, 68_172);
        plan.AllowBurstWindow("p3", 105_432, 113_432);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 时间压缩·绝（一运开场致命AOE交天眼通）", "P3 Ultimate Relativity (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [opener]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40277_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 黑暗神圣3（末轮致命分摊交天眼通）", "P3 Unholy Darkness (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40282_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 脉冲星震波1（致命全团AOE交天眼通）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40289_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 碎灵一击（二运物理死刑交天眼通）", "P3 Spirit Taker (Physical Tankbuster / Medium) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40182_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 暗夜舞蹈（物理跳跃致命死刑交牵制）", "P3 Darkest Dance (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_40335_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 记忆终结（狂暴前致命AOE交天眼通）", "P3 Memory's End (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
