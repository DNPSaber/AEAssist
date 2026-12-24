using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.BlackMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.HoldBurstWindow("p1", 125000, 132344);
        plan.HoldBurstWindow("wind-end", 0, 6331);

        plan.OnMechanic("p1_11074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 风神开场寒风之歌（群体致命魔法AOE交昏乱）", "P1 Mistral Song (Magical Raidwide / Lethal) - Addle (party magic mitigation) [opener]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11077_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 气旋（高伤魔法点名开魔罩自保）", "P1 Cyclone (Magical Tankbuster / High) - Manaward (personal shield)")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
    }
}
