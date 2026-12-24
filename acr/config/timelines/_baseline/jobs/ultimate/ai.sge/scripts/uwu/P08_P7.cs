using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Sage;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 32840, 73112);
        plan.AllowBurstWindow("p7", 73112, 86330);

        plan.OnMechanic("p7_11083_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 寒风之歌（三运上天AOE交坚角清汁）", "P7 Mistral Song (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen) [2 hits]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11101_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 烈焰碎击（三运连续AOE交智慧之爱覆盖魔导核爆）", "P7 Flaming Crush (Magical Raidwide / High) - Philosophia (party healing boost & HoT)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11075_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 羽枪（三运死刑交白牛清汁）", "P7 Featherlance (Magical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三运究极（落地致命AOE交坚角清汁）", "P7 Ultima (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen) [post-retarget]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 以太波动（击退前开沉稳咏唱）", "P7 Aetheric Boom (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p7_11145_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 以太炸弹（三连撞球致命多段AOE交泛输血）", "P7 Aetheroplasm (Magical Multi-Hit / Lethal) - Panhaima (party multi-stack shield) [4 hits]")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
    }
}
