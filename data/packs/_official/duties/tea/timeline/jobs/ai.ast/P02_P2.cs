using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Astrologian;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey MacrocosmosKey = new("macrocosmos");
    private const uint MacrocosmosStatusId = 2718u;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 92305, 112305);

        plan.OnMechanic("p2_18882_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 龙卷风（Magical/Raidwide/High）· 命运之轮", "[H1] P2 Whirlwind (Magical Raidwide / High) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 光子炮（Magical/MultiHit/Lethal）· 中间学派", "[H1] P2 Photon (Magical MultiHit / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 光子炮（Magical/MultiHit/Lethal）· 命运之轮", "[H2] P2 Photon (Magical MultiHit / Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18497_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 冲击雷（Magical/TankBuster/High）· 天星交错(MT)", "[H1] P2 Crashing Thunder (Magical TankBuster / High) - Celestial Intersection [target=mt]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18497_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 冲击雷（Magical/TankBuster/High）· 天星交错(ST)", "[H2] P2 Crashing Thunder (Magical TankBuster / High) - Celestial Intersection [target=st]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18497_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 冲击雷（Magical/TankBuster/High）· 天星交错(MT)", "[H1] P2 Crashing Thunder (Magical TankBuster / High) - Celestial Intersection [target=mt]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18497_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 冲击雷（Magical/TankBuster/High）· 天星交错(ST)", "[H2] P2 Crashing Thunder (Magical TankBuster / High) - Celestial Intersection [target=st]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 龙卷风（Magical/Raidwide/High）· 大宇宙 · Lv90技能，Lv80同步不可用", "[H1] P2 Whirlwind (Magical Raidwide / High) - Macrocosmos - Lv90 skill, N/A synced Lv80")
            .Run(TryMacrocosmos);

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 龙卷风（Magical/Raidwide/High）· 命运之轮", "[H1] P2 Whirlwind (Magical Raidwide / High) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 龙卷风（Magical/Raidwide/High）· 命运之轮", "[H2] P2 Whirlwind (Magical Raidwide / High) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 龙卷风（Magical/Raidwide/High）· 中间学派", "[H2] P2 Whirlwind (Magical Raidwide / High) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_18497_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 冲击雷（Magical/TankBuster/High）· 天星交错(MT)", "[H1] P2 Crashing Thunder (Magical TankBuster / High) - Celestial Intersection [target=mt]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18497_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 冲击雷（Magical/TankBuster/High）· 天星交错(ST)", "[H2] P2 Crashing Thunder (Magical TankBuster / High) - Celestial Intersection [target=st]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 擢升(MT) · Lv86技能，Lv80同步不可用", "[H1] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Exaltation [target=mt] - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P2 双重火箭飞拳（Physical/TankBuster/Lethal）· 擢升(ST) · Lv86技能，Lv80同步不可用", "[H2] P2 Double Rocket Punch (Physical TankBuster / Lethal) - Exaltation [target=st] - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryMacrocosmos(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.AoeDisabled
            || FrameQuery.HasOwnedStatus(in frame, MacrocosmosStatusId)
            || !FrameQuery.ActionReadyForExplicitTarget(in frame, MacrocosmosKey))
        {
            return;
        }

        ctx.InvokeCommand("mit.party.macrocosmos");
    }
}
