using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Summoner;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46417, 64417);
        plan.AllowBurstWindow("p2", 106417, 114417);
        plan.AllowBurstWindow("p2", 166417, 168746);

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 遗弃末世（开场致命全屏AOE交昏乱）", "P2 Forsaken (Magical Raidwide / Lethal) - Addle (party magic mitigation) [opener]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47808_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 咏唱危机·驱动（高伤全屏AOE及过去终结连段交守护之光）", "P2 Spelldriver (Magical Raidwide / High) - Radiant Aegis (personal shield) [2 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47808_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 咏唱危机·驱动（末轮高伤全屏AOE交守护之光）", "P2 Spelldriver (Magical Raidwide / High) - Radiant Aegis (personal shield) [2 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 制裁之光（转场前致命全屏AOE交昏乱）", "P2 Light of Judgment (Magical Raidwide / Lethal) - Addle (party magic mitigation) [pre-intermission]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47823_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 破坏之翼（P2末期致命点名及终末双腕前开守护之光）", "P2 Wings of Destruction (Magical Tankbuster / Lethal) - Radiant Aegis (personal shield) [2 hits]")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
