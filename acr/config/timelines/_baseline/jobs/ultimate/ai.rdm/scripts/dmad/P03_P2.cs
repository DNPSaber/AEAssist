using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.RedMage;

public sealed class P03_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46417, 66417);
        plan.AllowBurstWindow("p2", 106417, 114417);
        plan.AllowBurstWindow("p2", 166417, 168746);

        plan.OnMechanic("p2_47804_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 遗弃末世（双腕开幕致命AOE交昏乱）", "P2 Forsaken (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47808_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 咏唱危机·驱动（连击高压AOE交抗魔振奋）", "P2 Spelldriver (Magical Raidwide / High) - Magick Barrier (party magic mitigation & heal boost) [2 hits]")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_47805_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 制裁之光（双腕末段致命AOE交昏乱）", "P2 Light of Judgment (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}
