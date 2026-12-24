using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.WhiteMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 31699, 44024);
        plan.AllowBurstWindow("p3", 44024, 59024);

        plan.OnMechanic("p3_11152_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 泰坦开场大地之怒（致命AOE交全大赦）", "P3 Earthen Fury (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost) [opener]")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_11106_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 碎岩（连击死刑首段交神祝祷）", "P3 Rock Buster (Physical Tankbuster / Medium) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd()
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_11107_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 山崩（致命死刑交水流幕）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_11110_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 掀桌后大地粉碎（全屏AOE交全大赦）", "P3 Geocrush (Magical Raidwide / Medium) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_11107_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 慢击杀山崩（致命死刑交水流幕）", "P3 Mountain Buster (Physical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_11106_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 慢击杀碎岩（高伤死刑交神祝祷）", "P3 Rock Buster (Physical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
    }
}
