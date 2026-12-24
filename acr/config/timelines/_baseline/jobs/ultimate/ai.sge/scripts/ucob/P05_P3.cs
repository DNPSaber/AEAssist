using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Sage;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 92347, 100976);
        plan.AllowBurstWindow("p3", 212347, 218923);

        plan.OnMechanic("p3_9941_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 夷为平地（转阶段落地致命死刑交输血）", "P3 Flatten (Physical Tankbuster / Lethal) - Haima (multi-stack single-target shield) [post-retarget]")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9950_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 百万核爆（进军前高伤AOE交坚角清汁）", "P3 Megaflare (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9941_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 夷为平地（致命死刑交白牛清汁）", "P3 Flatten (Physical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆（进军后致命AOE交坚角清汁）", "P3 Gigaflare (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9920_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 陨石流（黑炎连击高伤交整体论）", "P3 Meteor Stream (Physical Multi-Hit / High) - Holos (party heal, shield & 10% mitigation) [4 hits]")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9942_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆（黑炎后致命AOE交坚角清汁）", "P3 Gigaflare (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9940_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆吐息（死刑前高伤吐息交输血）", "P3 Flare Breath (Magical Tankbuster / High) - Haima (multi-stack single-target shield) [tank swap]")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9941_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 夷为平地（致命死刑交白牛清汁）", "P3 Flatten (Physical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 天崩地裂（天地致命AOE交坚角清汁）", "P3 Heavensfall (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9900_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 火球（天地分摊前高伤交智慧之爱）", "P3 Fireball (Magical Raidwide / High) - Philosophia (party healing boost & HoT)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9942_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 十亿核爆（天地后致命AOE交泛输血）", "P3 Gigaflare (Magical Raidwide / Lethal) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9940_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 核爆吐息（连击高伤吐息交白牛清汁）", "P3 Flare Breath (Magical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9942_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 十亿核爆（连击后致命AOE交坚角清汁）", "P3 Gigaflare (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen) [2 hits]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9941_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 夷为平地（群龙前致命死刑交白牛清汁）", "P3 Flatten (Physical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9940_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆吐息（吐息交输血）", "P3 Flare Breath (Magical Tankbuster / Medium) - Haima (multi-stack single-target shield)")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd();
    }
}
