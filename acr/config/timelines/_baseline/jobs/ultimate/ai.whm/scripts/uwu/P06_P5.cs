using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.WhiteMage;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82235, 97235);

        plan.OnMechanic("p5_11143_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 一运起手魔导核爆（全屏AOE交全大赦）", "P5 Tank Purge (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost) [opener]")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11129_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 一运吸附式以太炸弹（死刑交神祝祷）", "P5 Viscous Aetheroplasm (Magical Tankbuster / High) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11131_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 一运追踪射线（致命死刑交水流幕）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 一运寒风之啸（致命AOE交节制）", "P5 Mistral Shriek (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11130_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 一运引爆吸附式炸弹（致命死刑交神祝祷）", "P5 Viscous Aetheroplasm (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11131_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 一运追踪射线（致命死刑交水流幕）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
    }
}
