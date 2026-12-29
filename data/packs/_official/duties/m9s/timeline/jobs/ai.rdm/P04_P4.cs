using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.RedMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 14607, 22607);
        plan.AllowBurstWindow("p4", 74607, 94607);
        plan.AllowBurstWindow("p4", 134607, 142607);
        plan.AllowBurstWindow("p4", 194607, 214607);

        plan.OnMechanic("p4", "p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 致命的闭幕曲 (魔法全屏/致命) · 昏乱(魔法团减)", "[D4] P4 Finale Fatale (Magical Raidwide/Lethal) - Addle (magic party mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 粗暴之雨 (魔法收尾AOE/中伤) · 昏乱(魔法团减)", "[D4] P4 Brutal Rain (Magical Raidwide/Med, finale) - Addle (magic party mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45956_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 魅亡之音2 (魔法全屏/高伤) · 抗死(魔法团减+增疗)", "[D4] P4 Killer Voice 2 (Magical Raidwide/High) - Magick Barrier (magic party mitigation)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 血锁牢狱 (魔法全屏/高伤) · 抗死(魔法团减+增疗)", "[D4] P4 Bloody Bondage (Magical Raidwide/High, 2 hits) - Magick Barrier (magic party mitigation)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);
    }
}
