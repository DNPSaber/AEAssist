using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.RedMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.HoldBurstWindow("p1", 125000, 132344);
        plan.HoldBurstWindow("wind-end", 0, 6331);

        plan.OnMechanic("p1_11074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 寒风之歌 · 昏乱（魔法）", "[D4] Mistral Song - Addle (Magical)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 大气爆发 · 抗死（魔法）(Lv86+)", "[D4] Aerial Blast - Magick Barrier (Magical, Lv86+)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);
    }
}
