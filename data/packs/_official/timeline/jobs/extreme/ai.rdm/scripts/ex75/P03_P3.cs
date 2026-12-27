using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.RedMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 13125);
        plan.AllowBurstWindow("p3", 53125, 61125);
        plan.AllowBurstWindow("p3", 113125, 133125);
        plan.AllowBurstWindow("p3", 173125, 181125);

        plan.OnMechanic("p3", "p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 回归重波动 (魔法全屏/致命) · 昏乱(魔法团减)", "[D4] P3 Great Return to Nothing (Magical Raidwide/Lethal) - Addle (magic party mit)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 至高无上1 (魔法全屏/高伤) · 抗魔振奋(10%魔减+增疗)", "[D4] P3 Almagest 1 (Magical Raidwide/High) - Magick Barrier")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50006_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 爆炸1 (魔法3连/高伤) · 抗魔振奋(10%魔减+增疗)", "[D4] P3 Burst 1 (Magical MultiHit/High, 3 hits) - Magick Barrier")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);
    }
}
