using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Sage;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 92347, 100976);
        plan.AllowBurstWindow("p3", 212347, 218923);

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 十亿核爆 · 坚角清汁10%减伤（Lv50）", "[H1] P3 Gigaflare - Kerachole (Lv50)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 十亿核爆 · 坚角清汁10%减伤（Lv50）", "[H1] P3 Gigaflare - Kerachole (Lv50)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 天崩地裂 · 坚角清汁10%减伤（Lv50）", "[H1] P3 Heavensfall - Kerachole (Lv50)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 十亿核爆 · 坚角清汁10%减伤（Lv50）", "[H1] P3 Gigaflare - Kerachole (Lv50)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 十亿核爆 · 坚角清汁10%减伤（Lv50）", "[H2] P3 Gigaflare - Kerachole (Lv50)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 十亿核爆 · 坚角清汁10%减伤（Lv50）", "[H2] P3 Gigaflare - Kerachole (Lv50)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 天崩地裂 · 坚角清汁10%减伤（Lv50）", "[H2] P3 Heavensfall - Kerachole (Lv50)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 十亿核爆 · 坚角清汁10%减伤（Lv50）", "[H2] P3 Gigaflare - Kerachole (Lv50)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 十亿核爆 · 整体论（Lv76+，70级同步不可用）", "[H2] P3 Gigaflare - Holos (Lv76+)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 十亿核爆 · 整体论（Lv76+，70级同步不可用）", "[H2] P3 Gigaflare - Holos (Lv76+)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 十亿核爆 · 泛海马（Lv80+，70级同步不可用）", "[H2] P3 Gigaflare - Panhaima (Lv80+)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 十亿核爆 · 泛海马（Lv80+，70级同步不可用）", "[H2] P3 Gigaflare - Panhaima (Lv80+)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 十亿核爆 · 整体论（Lv76+，70级同步不可用）", "[H1] P3 Gigaflare - Holos (Lv76+)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 十亿核爆 · 整体论（Lv76+，70级同步不可用）", "[H1] P3 Gigaflare - Holos (Lv76+)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 十亿核爆 · 泛海马（Lv80+，70级同步不可用）", "[H1] P3 Gigaflare - Panhaima (Lv80+)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 十亿核爆 · 泛海马（Lv80+，70级同步不可用）", "[H1] P3 Gigaflare - Panhaima (Lv80+)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9912_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 天崩地裂 · 哲学（Lv100，70级同步不可用）", "[H2] P3 Heavensfall - Philosophia (Lv100)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 夷为平地 · 白牛清汁10%减伤（Lv62）", "[H1] P3 Flatten - Taurochole [target=mt] (Lv62)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 夷为平地 · 白牛清汁10%减伤（Lv62）", "[H2] P3 Flatten - Taurochole [target=st] (Lv62)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 夷为平地 · 白牛清汁10%减伤（Lv62）", "[H1] P3 Flatten - Taurochole [target=mt] (Lv62)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 夷为平地 · 白牛清汁10%减伤（Lv62）", "[H2] P3 Flatten - Taurochole [target=st] (Lv62)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 夷为平地 · 白牛清汁10%减伤（Lv62）", "[H1] P3 Flatten - Taurochole [target=mt] (Lv62)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 夷为平地 · 白牛清汁10%减伤（Lv62）", "[H2] P3 Flatten - Taurochole [target=st] (Lv62)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 夷为平地 · 混合（Lv86+，70级同步不可用）", "[H1] P3 Flatten - Krasis [target=mt] (Lv86+)")
            .Run(TryKrasisMt);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 夷为平地 · 混合（Lv86+，70级同步不可用）", "[H2] P3 Flatten - Krasis [target=st] (Lv86+)")
            .Run(TryKrasisSt);

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 夷为平地 · 混合（Lv86+，70级同步不可用）", "[H1] P3 Flatten - Krasis [target=mt] (Lv86+)")
            .Run(TryKrasisMt);

        plan.OnMechanic("p3", "p3_9941_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 夷为平地 · 混合（Lv86+，70级同步不可用）", "[H2] P3 Flatten - Krasis [target=st] (Lv86+)")
            .Run(TryKrasisSt);

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 夷为平地 · 混合（Lv86+，70级同步不可用）", "[H1] P3 Flatten - Krasis [target=mt] (Lv86+)")
            .Run(TryKrasisMt);

        plan.OnMechanic("p3", "p3_9941_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 夷为平地 · 混合（Lv86+，70级同步不可用）", "[H2] P3 Flatten - Krasis [target=st] (Lv86+)")
            .Run(TryKrasisSt);

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 夷为平地 · 海马（Lv70）", "[H1] P3 Flatten - Haima [target=mt] (Lv70)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3", "p3_9941_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 夷为平地 · 海马（Lv70）", "[H2] P3 Flatten - Haima [target=st] (Lv70)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryKrasisMt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void TryKrasisSt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("st"));
    }
}
