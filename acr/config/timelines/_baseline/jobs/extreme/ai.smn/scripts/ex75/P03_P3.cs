using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Summoner;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 11125);
        plan.AllowBurstWindow("p3", 53125, 61125);
        plan.AllowBurstWindow("p3", 113125, 131125);
        plan.AllowBurstWindow("p3", 173125, 181125);

        plan.OnMechanic("p3", "p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 回归重波动 (魔法全屏/致命) · 昏乱(魔法团减)", "[D4] P3 Great Return to Nothing (Magical Raidwide/Lethal) - Addle (magic party mit)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50030_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 无光的世界 (魔法8连/中伤) · 守护之光个人护盾", "[D4] P3 Lightless World (Magical MultiHit/Med, 8 hits) - Radiant Aegis")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50046_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 暗影神圣 (魔法2连全屏/高伤) · 守护之光个人护盾", "[D4] P3 Shrouded Holy (Magical Raidwide/High, 2 hits) - Radiant Aegis")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50006_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 爆炸1 (魔法3连/高伤) · 守护之光个人护盾", "[D4] P3 Burst 1 (Magical MultiHit/High, 3 hits) - Radiant Aegis")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
