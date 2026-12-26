using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Astrologian;

public sealed class P05_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey MacrocosmosKey = new("macrocosmos");
    private const uint MacrocosmosStatusId = 2718u;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73398, 93398);
        plan.AllowBurstWindow("p4", 193398, 213398);

        plan.OnMechanic("p4_47858_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 开场AOE（Magical/Raidwide/High）· 命运之轮", "[H1] P4 Opener Raidwide (47858) (Magical Raidwide / High) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷暴死刑 #1a（Magical/TankBuster/Lethal）· 天星交错(MT) · 单减MT", "[H1] P4 Thunder TB #1a (47884) (Magical TankBuster / Lethal) - Celestial Intersection [target=mt] - spot mit MT")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷暴死刑 #1a（Magical/TankBuster/Lethal）· 天星交错(ST) · 单减ST", "[H2] P4 Thunder TB #1a (47884) (Magical TankBuster / Lethal) - Celestial Intersection [target=st] - spot mit ST")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47861_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 双体强死刑（Magical/TankBuster/Lethal）· 擢升(MT) · 单减MT", "[H1] P4 Dual Heavy TB (47861) (Magical TankBuster / Lethal) - Exaltation [target=mt] - spot mit MT")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47861_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 双体强死刑（Magical/TankBuster/Lethal）· 擢升(ST) · 单减ST", "[H2] P4 Dual Heavy TB (47861) (Magical TankBuster / Lethal) - Exaltation [target=st] - spot mit ST")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 致命八段连击（Magical/MultiHit/Lethal）· 中间学派", "[H1] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 致命八段连击（Magical/MultiHit/Lethal）· 命运之轮", "[H2] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷暴死刑 #2a（Magical/TankBuster/Lethal）· 天星交错(MT) · 单减MT", "[H1] P4 Thunder TB #2a (47884) (Magical TankBuster / Lethal) - Celestial Intersection [target=mt] - spot mit MT")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷暴死刑 #2a（Magical/TankBuster/Lethal）· 天星交错(ST) · 单减ST", "[H2] P4 Thunder TB #2a (47884) (Magical TankBuster / Lethal) - Celestial Intersection [target=st] - spot mit ST")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47850_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 致命全屏AOE（Magical/Raidwide/Lethal）· 命运之轮", "[H1] P4 Lethal Raidwide (47850) (Magical Raidwide / Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47850_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 致命全屏AOE（Magical/Raidwide/Lethal）· 中间学派", "[H2] P4 Lethal Raidwide (47850) (Magical Raidwide / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷暴死刑 #4a（Magical/TankBuster/Lethal）· 擢升(MT) · 单减MT", "[H1] P4 Thunder TB #4a (47884) (Magical TankBuster / Lethal) - Exaltation [target=mt] - spot mit MT")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷暴死刑 #4a（Magical/TankBuster/Lethal）· 擢升(ST) · 单减ST", "[H2] P4 Thunder TB #4a (47884) (Magical TankBuster / Lethal) - Exaltation [target=st] - spot mit ST")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 致命三段AOE #1（Magical/MultiHit/Lethal）· 大宇宙", "[H1] P4 Lethal 3-Hit Multi #1 (47868) (Magical MultiHit / Lethal) - Macrocosmos")
            .Poll(TryMacrocosmos);

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 致命三段AOE #1（Magical/MultiHit/Lethal）· 命运之轮", "[H2] P4 Lethal 3-Hit Multi #1 (47868) (Magical MultiHit / Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷暴死刑 #5a（Magical/TankBuster/Lethal）· 天星交错(MT) · 单减MT", "[H1] P4 Thunder TB #5a (47884) (Magical TankBuster / Lethal) - Celestial Intersection [target=mt] - spot mit MT")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷暴死刑 #5a（Magical/TankBuster/Lethal）· 天星交错(ST) · 单减ST", "[H2] P4 Thunder TB #5a (47884) (Magical TankBuster / Lethal) - Celestial Intersection [target=st] - spot mit ST")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 致命三段AOE #2（Magical/MultiHit/Lethal）· 命运之轮", "[H1] P4 Lethal 3-Hit Multi #2 (47868) (Magical MultiHit / Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 结尾死刑（Magical/TankBuster/Lethal）· 擢升(MT) · 单减MT", "[H1] P4 Finale TB (47868) (Magical TankBuster / Lethal) - Exaltation [target=mt] - spot mit MT")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 结尾死刑（Magical/TankBuster/Lethal）· 擢升(ST) · 单减ST", "[H2] P4 Finale TB (47868) (Magical TankBuster / Lethal) - Exaltation [target=st] - spot mit ST")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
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
}
