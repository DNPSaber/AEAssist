using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Dancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.HoldBurstWindow("p1", 125000, 132344);
        plan.HoldBurstWindow("wind-end", 0, 6331);

        plan.OnMechanic("p1", "p1_11074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 寒风之歌 · 防守之桑巴", "[D3] Mistral Song - mit.party.shield_samba")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 大气爆发 · 即兴表演（就绪兜底） (Lv80+)", "[D3] Aerial Blast - mit.party.improvisation fallback if ready (Lv80+)")
            .Run(TryImprovisationFallback);
        plan.OnMechanic("p1", "p1_11092_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 寒风之啸 · 治疗之华尔兹", "[D3] Mistral Shriek - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();
    }

    private static void TryImprovisationFallback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.improvisation");
    }
}
