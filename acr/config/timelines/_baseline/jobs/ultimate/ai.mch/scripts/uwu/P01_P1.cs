using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Machinist;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.HoldBurstWindow("p1", 125_000, 132_344);
        plan.HoldBurstWindow("wind-end", 0, 6_331);

        plan.OnMechanic("p1", "p1_11074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 寒风之歌 #1（起手全屏AOE交策动）", "P1 Mistral Song (Magical Raidwide / Lethal) - Tactician (party mitigation) [opener]")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_11077_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 气旋 #1（觉醒死刑交武装解除）", "P1 Cyclone (Magical Tankbuster / High) - Dismantle (party mitigation)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_11083_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P1 寒风之歌 #2（尾段高伤AOE转好即交策动）", "P1 Mistral Song (Magical Raidwide / High) - Tactician (party mitigation) [finale, 2 hits]")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd();
    }
}
