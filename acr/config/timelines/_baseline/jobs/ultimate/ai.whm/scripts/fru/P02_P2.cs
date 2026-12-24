using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.WhiteMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 77047, 92047);
        plan.HoldBurstWindow("p2", 179036, 204787);
        plan.AllowBurstWindow("p2", 204787, 219787);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 希瓦开场四剑斩（致命死刑交神祝祷）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Divine Benison (single-target shield) [opener, tank swap]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 钻石星尘（全屏致命AOE交全大赦）", "P2 Diamond Dust (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_40185_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 闪光护甲（运动会死刑保护交神祝祷）", "P2 Shining Armor (Magical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_40211_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 神圣射线（镜之国前致命AOE交节制）", "P2 Hallowed Ray (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 光之失控（致命AOE交全大赦）", "P2 Light Rampant (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_40257_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 冰花期严冬射线（死刑交水流幕）", "P2 Hiemal Ray (Magical Tankbuster / Low) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 融合光波（P2.5收尾致命AOE交节制）", "P2 Junction (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost) [finale]")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
    }
}
