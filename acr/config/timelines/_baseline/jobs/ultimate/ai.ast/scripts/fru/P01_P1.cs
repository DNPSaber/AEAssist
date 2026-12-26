using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Astrologian;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey MacrocosmosKey = new("macrocosmos");
    private const uint MacrocosmosStatusId = 2718u;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.OnPhaseEnter("p1")
            .Note("进入战斗：关闭自动治疗与地星绑定，由时间轴精确安排减伤", "On combat start: disable auto-heal & Earthly Star so timeline controls mitigation")
            .Run(DisableAutoHealAndStar);

        plan.AllowBurstWindow("p1", 4500, 24500);
        plan.AllowBurstWindow("p1", 124500, 144500);

        plan.OnMechanic("p1_40149_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 罪雷（Magical/MultiHit/High）· 命运之轮", "[H1] P1 Sinsmite (Magical MultiHit / High) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 天星交错(MT)", "[H1] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Celestial Intersection [target=mt]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 擢升(MT)", "[H1] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Exaltation [target=mt]")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 天星交错(ST)", "[H2] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Celestial Intersection [target=st]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 连锁爆印铭刻（Magical/TankBuster/Lethal）· 擢升(ST)", "[H2] P1 Powder Mark Trail (Magical TankBuster / Lethal) - Exaltation [target=st]")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40169_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 爆印（Magical/TankBuster/Lethal）· 天星交错(MT)", "[H1] P1 Burn Mark (Magical TankBuster / Lethal) - Celestial Intersection [target=mt]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40169_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 爆印（Magical/TankBuster/Lethal）· 天星交错(ST)", "[H2] P1 Burn Mark (Magical TankBuster / Lethal) - Celestial Intersection [target=st]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 光焰圆光（Magical/Raidwide/Lethal）· 中间学派", "[H1] P1 Burnished Glory (Magical Raidwide / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 光焰圆光（Magical/Raidwide/Lethal）· 命运之轮", "[H1] P1 Burnished Glory (Magical Raidwide / Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 光焰圆光（Magical/Raidwide/Lethal）· 大宇宙", "[H2] P1 Burnished Glory (Magical Raidwide / Lethal) - Macrocosmos")
            .Poll(TryMacrocosmos);

        plan.OnMechanic("p1_40142_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 罪雷（Magical/TankBuster/High）· 天星交错(MT)", "[H1] P1 Sinsmite (Magical TankBuster / High) - Celestial Intersection [target=mt]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40142_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 罪雷（Magical/TankBuster/High）· 天星交错(ST)", "[H2] P1 Sinsmite (Magical TankBuster / High) - Celestial Intersection [target=st]")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 光焰圆光（Magical/Raidwide/Lethal）· 大宇宙", "[H1] P1 Burnished Glory (Magical Raidwide / Lethal) - Macrocosmos")
            .Poll(TryMacrocosmos);

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 光焰圆光（Magical/Raidwide/Lethal）· 中间学派", "[H2] P1 Burnished Glory (Magical Raidwide / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 光焰圆光（Magical/Raidwide/Lethal）· 命运之轮", "[H2] P1 Burnished Glory (Magical Raidwide / Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryMacrocosmos(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.AoeDisabled
            || FrameQuery.HasOwnedStatus(in frame, MacrocosmosStatusId)
            || !FrameQuery.ActionReadyForExplicitTarget(in frame, MacrocosmosKey))
        {
            return false;
        }

        ctx.InvokeCommand("mit.party.macrocosmos");
        return true;
    }

    private static void DisableAutoHealAndStar(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.ApplyMutation("mut.heal.off");
        ctx.ApplyMutation("mut.divination_star.off");
    }
}
