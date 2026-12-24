using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.HoldBurstWindow("p1", 125000, 132344);
        plan.HoldBurstWindow("wind-end", 0, 6331);

        plan.OnMechanic("p1_11074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 风神开场寒风之歌（致命AOE交节制）", "P1 Mistral Song (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost) [opener]")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11077_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 气旋（高伤死刑交水流幕）", "P1 Cyclone (Magical Tankbuster / High) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_11077_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 气旋（高伤死刑交神祝祷）", "P1 Cyclone (Magical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_11092_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 寒风之啸（高伤AOE交全大赦）", "P1 Mistral Shriek (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_11088_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 慢击杀下行突风（高伤死刑交水流幕）", "P1 Downburst (Physical Tankbuster / High) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_11189_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 慢击杀超级气旋（高伤AOE交全大赦）", "P1 Super Cyclone (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
    }
}
