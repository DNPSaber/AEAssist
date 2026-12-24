using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.WhiteMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2", "fire-end");

        plan.HoldBurstWindow("p2", 0, 13525);
        plan.AllowBurstWindow("p2", 13525, 28525);

        plan.OnMechanic("p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 火神爆裂（落地击退前开沉稳咏唱）", "P2 Vulcan Burst (Magical Knockback / Medium) - Surecast (knockback immunity) [post-retarget]")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p2_11094_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 烈焰焚烧（顺劈死刑交神祝祷）", "P2 Incinerate (Magical Tankbuster / High) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd()
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_11102_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 地狱之火炎（转阶段致命AOE交节制）", "P2 Hellfire (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_11099_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 灼热咆哮（点名伤害前补神祝祷）", "P2 Inferno Howl (Magical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd()
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
    }
}
