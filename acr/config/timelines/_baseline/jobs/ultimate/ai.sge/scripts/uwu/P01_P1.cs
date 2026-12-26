using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.HoldBurstWindow("p1", 125000, 132344);
        plan.HoldBurstWindow("wind-end", 0, 6331);

        plan.OnMechanic("p1", "p1_11074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 寒风之歌 · 坚角清汁 (Lv78+)", "[H2] Mistral Song - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 大气爆发 · 坚角清汁 (Lv78+)", "[H2] Aerial Blast - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 寒风之啸 · 整体论 (Lv76+)", "[H2] Mistral Shriek - Holos (Lv76+)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11080_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 烈风刃 · 泛输血 (Lv80+)", "[H2] Friction - Panhaima (Lv80+)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_11083_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 寒风之歌 · 智慧之爱 (Lv100)", "[H2] Mistral Song - Philosophia (Lv100)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd()
            .Confirm("philosophia", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_11077_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 气旋 · 白牛清汁 (MT)", "[H2] Cyclone - Taurochole (mt)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11077_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 气旋 · 输血 (MT)", "[H2] Cyclone - Haima (mt)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 寒风之歌 · 坚角清汁 (Lv78+)", "[H1] Mistral Song - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 大气爆发 · 坚角清汁 (Lv78+)", "[H1] Aerial Blast - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 寒风之啸 · 整体论 (Lv76+)", "[H1] Mistral Shriek - Holos (Lv76+)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11080_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 烈风刃 · 泛输血 (Lv80+)", "[H1] Friction - Panhaima (Lv80+)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_11083_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 寒风之歌 · 智慧之爱 (Lv100)", "[H1] Mistral Song - Philosophia (Lv100)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd()
            .Confirm("philosophia", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_11077_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 气旋 · 白牛清汁 (MT)", "[H1] Cyclone - Taurochole (mt)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11077_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 气旋 · 输血 (MT)", "[H1] Cyclone - Haima (mt)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
    }
}
