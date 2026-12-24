using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Sage;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29754, 84086);
        plan.AllowBurstWindow("p7", 84086, 104086);
        plan.AllowBurstWindow("p7", 204086, 224086);

        plan.OnMechanic("p7_28064_1", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P7 三剑一体（第1轮死刑交智慧神佑）", "P7 Trinity (Magical Tankbuster / High) - Krasis (single-target healing boost) [tank swap]")
            .UseCommand("mit.ally.krasis")
            .RetryUntilWindowEnd()
            .Confirm("krasis", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28063_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三剑一体（第1轮死刑交白牛清汁）", "P7 Trinity (Magical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28058_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑（第1轮致命AOE交坚角清汁）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28114_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑（第1轮致命AOE交泛输血）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28115_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑（第1轮尾段致命AOE交整体论）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Holos (party heal, shield & 10% mitigation) [finale]")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28063_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三剑一体（第2轮死刑交白牛清汁）", "P7 Trinity (Magical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28063_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三剑一体（第3轮死刑交白牛清汁）", "P7 Trinity (Magical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑（第2轮致命AOE交坚角清汁）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28115_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑（第2轮尾段AOE交智慧之爱）", "P7 Gigaflare's Edge (Magical Raidwide / High) - Philosophia (party healing boost & HoT) [finale]")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd()
            .Confirm("philosophia", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_29453_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑（第3轮分摊AOE交坚角清汁）", "P7 Akh Morn's Edge (Magical Raidwide / Medium) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28055_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 死亡轮回剑（第3轮致命死刑交白牛清汁）", "P7 Akh Morn's Edge (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap, 6 hits]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28064_15", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（狂暴前死刑交输血）", "P7 Trinity (Magical Tankbuster / Lethal) - Haima (multi-stack single-target shield)")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd()
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
    }
}
