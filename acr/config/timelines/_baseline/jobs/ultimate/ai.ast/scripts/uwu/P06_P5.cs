using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Astrologian;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82235, 99023);

        plan.OnMechanic("p5_11143_1", TimelineAnchor.Impact, leadMs: 3971, windowMs: 2000)
            .Note("P5 一运·魔导核爆（究极神兵开场全屏AOE交中间学派）", "P5 Tank Purge (Magical Raidwide / High) - Neutral Sect (party shield & healing boost) [opener]")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_11129_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 一运·吸附式以太炸弹（开场单T点名死刑交天星交错）", "P5 Viscous Aetheroplasm (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [opener, tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_11131_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 一运·追踪射线（大死刑交擢升）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation)")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_11129_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 一运·吸附式以太炸弹（一运末尾点名死刑交天星交错）", "P5 Viscous Aetheroplasm (Magical Tankbuster / High) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 一运·寒风之啸（爆裂阶段致命AOE交命运之轮）", "P5 Mistral Shriek (Magical Raidwide / Lethal) - Collective Unconscious (party mitigation & regen)")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_11131_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 一运·追踪射线（一运末尾射线死刑交擢升）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Exaltation (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.exaltation")
            .RetryUntilWindowEnd()
            .Confirm("exaltation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_11130_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 一运·引爆吸附式炸弹（死刑引爆交天星交错第二层）", "P5 Viscous Aetheroplasm (Magical Tankbuster / Lethal) - Celestial Intersection (single-target shield) [tank swap]")
            .UseCommand("mit.ally.celestial_intersection")
            .RetryUntilWindowEnd()
            .Confirm("celestial-intersection", timeoutMs: 4000, phaseBound: true);
    }
}
