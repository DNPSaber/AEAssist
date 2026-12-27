using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.RedMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 37091, 45091);
        plan.AllowBurstWindow("p3", 97091, 117091);

        plan.OnMechanic("p3", "p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 致命的闭幕曲 (魔法全屏/致命) · 昏乱(魔法团减)", "[D4] P3 Finale Fatale (Magical Raidwide/Lethal) - Addle (magic party mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 贪欲无厌 (魔法全屏/高伤) · 昏乱(魔法团减)", "[D4] P3 Insatiable Thirst (Magical Raidwide/High) - Addle (magic party mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 以太流失 (魔法多段/高伤) · 抗死(魔法团减+增疗)", "[D4] P3 Aetherletting (Magical MultiHit/High, 6 hits) - Magick Barrier (magic party mitigation)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);
    }
}
