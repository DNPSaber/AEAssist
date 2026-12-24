using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Sage;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10607, 17636);
        plan.AllowBurstWindow("p6", 130607, 150607);
        plan.AllowBurstWindow("p6", 250607, 268472);

        plan.OnMechanic("p6_47937_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 多段AOE（终局开场高伤连击交泛输血）", "P6 _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / High) - Panhaima (party multi-stack shield) [opener, 4 hits]")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_50771_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 魔击（第1次魔击死刑交白牛清汁）", "P6 Fell Forces (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 多段AOE（第1轮终局连击AOE交整体论）", "P6 _rsv_47951_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Medium) - Holos (party heal, shield & 10% mitigation) [4 hits]")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_47954_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 死刑（点名死刑交输血）", "P6 _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Haima (multi-stack single-target shield) [tank swap, 2 hits]")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd()
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_50773_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 魔击（第2次魔击分摊AOE交坚角清汁）", "P6 Fell Forces (Magical Raidwide / Medium) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47937_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 多段AOE（第2轮高伤连击交坚角清汁）", "P6 _rsv_47937_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / High) - Kerachole (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_50771_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 魔击（第3次魔击死刑交白牛清汁）", "P6 Fell Forces (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_50771_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 魔击（第4次魔击死刑交白牛清汁）", "P6 Fell Forces (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47925_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 群体AOE（究极连发前奏致命AOE交整体论）", "P6 _rsv_47925_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_47929_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 群体AOE（究极连发第1段致命AOE交坚角清汁）", "P6 _rsv_47929_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_47926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 群体AOE（究极连发第2段致命AOE交泛输血）", "P6 _rsv_47926_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_47929_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 群体AOE（究极连发后段连发交智慧之爱）", "P6 _rsv_47929_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Philosophia (party healing boost & HoT)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd()
            .Confirm("philosophia", timeoutMs: 4000, phaseBound: true);
    }
}
