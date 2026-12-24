using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 135645);

        plan.OnMechanic("p1_9896_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 垂直下落（起手死刑交混合）", "P1 Plummet (Physical Tankbuster / Medium) - Krasis (single-target healing boost) [opener]")
            .UseCommand("mit.ally.krasis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_9900_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 火球（致命全屏分摊交坚角清汁）", "P1 Fireball (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 死刑（高伤死刑交白牛清汁）", "P1 Death Sentence (Physical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_9897_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 死刑（换坦死刑交输血）", "P1 Death Sentence (Physical Tankbuster / High) - Haima (multi-stack single-target shield) [tank swap]")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd()
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_9900_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 火球（第二轮致命分摊交坚角清汁）", "P1 Fireball (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_9897_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 死刑（致命死刑交白牛清汁）", "P1 Death Sentence (Physical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_9896_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 垂直下落（高伤死刑交混合）", "P1 Plummet (Physical Tankbuster / High) - Krasis (single-target healing boost) [tank swap]")
            .UseCommand("mit.ally.krasis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_9900_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 火球（慢轴高伤分摊交坚角清汁）", "P1 Fireball (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_9897_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 死刑（慢轴高伤死刑交白牛清汁）", "P1 Death Sentence (Physical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
    }
}
