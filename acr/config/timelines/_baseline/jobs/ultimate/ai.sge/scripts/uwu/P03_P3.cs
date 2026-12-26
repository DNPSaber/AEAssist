using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Sage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 31699, 44024);
        plan.AllowBurstWindow("p3", 44024, 64024);

        plan.OnMechanic("p3", "p3_11111_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 大怒震 · 坚角清汁 (Lv78+)", "[H2] Upheaval - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11288_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 怒震 · 坚角清汁 (Lv78+)", "[H2] Tumult - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11152_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 大地之怒 · 整体论 (Lv76+)", "[H2] Earthen Fury - Holos (Lv76+)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11288_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 怒震 · 泛输血 (Lv80+)", "[H2] Tumult - Panhaima (Lv80+)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_11288_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 怒震 · 智慧之爱 (Lv100)", "[H2] Tumult - Philosophia (Lv100)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd()
            .Confirm("philosophia", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_11107_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 山崩 · 白牛清汁 (MT)", "[H2] Mountain Buster - Taurochole (mt)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11107_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 山崩 · 白牛清汁 (MT)", "[H2] Mountain Buster - Taurochole (mt)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11107_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 山崩 · 输血 (MT)", "[H2] Mountain Buster - Haima (mt)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11152_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 大地之怒 · 坚角清汁 (Lv78+)", "[H1] Earthen Fury - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11152_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 大地之怒 · 整体论 (Lv76+)", "[H1] Earthen Fury - Holos (Lv76+)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11288_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 怒震 · 泛输血 (Lv80+)", "[H1] Tumult - Panhaima (Lv80+)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_11288_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 怒震 · 智慧之爱 (Lv100)", "[H1] Tumult - Philosophia (Lv100)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd()
            .Confirm("philosophia", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_11107_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 山崩 · 白牛清汁 (MT)", "[H1] Mountain Buster - Taurochole (mt)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11107_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 山崩 · 白牛清汁 (MT)", "[H1] Mountain Buster - Taurochole (mt)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_11107_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 山崩 · 输血 (MT)", "[H1] Mountain Buster - Haima (mt)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
    }
}
