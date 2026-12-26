using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Astrologian;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey MacrocosmosKey = new("macrocosmos");
    private const uint MacrocosmosStatusId = 2718u;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10607, 17636);
        plan.AllowBurstWindow("p6", 130607, 150607);
        plan.AllowBurstWindow("p6", 250607, 268472);

        plan.OnMechanic("p6_50771_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 魔击（Magical/TankBuster/Lethal）· 擢升(MT) · 单减MT", "[H1] P6 Fell Forces (Magical TankBuster / Lethal) - Exaltation [target=mt] - spot mit MT")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_50771_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 魔击（Magical/TankBuster/Lethal）· 擢升(ST) · 单减ST", "[H2] P6 Fell Forces (Magical TankBuster / Lethal) - Exaltation [target=st] - spot mit ST")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47955_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 连续死刑 #1b（Magical/TankBuster/Lethal）· 天星交错(MT) · 单减MT", "[H1] P6 Swap TB #1b (47955) (Magical TankBuster / Lethal) - Celestial Intersection [target=mt] - spot mit MT")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47955_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 连续死刑 #1b（Magical/TankBuster/Lethal）· 天星交错(ST) · 单减ST", "[H2] P6 Swap TB #1b (47955) (Magical TankBuster / Lethal) - Celestial Intersection [target=st] - spot mit ST")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47937_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 二段多段AOE（Magical/MultiHit/High）· 命运之轮", "[H1] P6 Multi #2 (47937) (Magical MultiHit / High) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_50771_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 魔击（Magical/TankBuster/Lethal）· 天星交错(MT) · 单减MT", "[H1] P6 Fell Forces (Magical TankBuster / Lethal) - Celestial Intersection [target=mt] - spot mit MT")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_50771_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 魔击（Magical/TankBuster/Lethal）· 天星交错(ST) · 单减ST", "[H2] P6 Fell Forces (Magical TankBuster / Lethal) - Celestial Intersection [target=st] - spot mit ST")
            .UseCommand("mit.ally.celestial_intersection", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47955_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 连续死刑 #2a（Magical/TankBuster/Lethal）· 擢升(MT) · 单减MT", "[H1] P6 Swap TB #2a (47955) (Magical TankBuster / Lethal) - Exaltation [target=mt] - spot mit MT")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47955_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 连续死刑 #2a（Magical/TankBuster/Lethal）· 擢升(ST) · 单减ST", "[H2] P6 Swap TB #2a (47955) (Magical TankBuster / Lethal) - Exaltation [target=st] - spot mit ST")
            .UseCommand("mit.ally.exaltation", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47925_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 终章大招（Magical/Raidwide/Lethal）· 中间学派", "[H1] P6 Finale Opener (47925) (Magical Raidwide / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47929_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 究极连发 #1（Magical/Raidwide/Lethal）· 大宇宙", "[H1] P6 Ultima Spam #1 (47929) (Magical Raidwide / Lethal) - Macrocosmos")
            .Poll(TryMacrocosmos);

        plan.OnMechanic("p6_47929_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 究极连发 #3（Magical/Raidwide/Lethal）· 中间学派", "[H2] P6 Ultima Spam #3 (47929) (Magical Raidwide / Lethal) - Neutral Sect")
            .UseCommand("mit.party.neutral_sect")
            .RetryUntilWindowEnd()
            .Confirm("neutral-sect", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47929_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 究极连发 #5（Magical/Raidwide/Lethal）· 命运之轮", "[H1] P6 Ultima Spam #5 (47929) (Magical Raidwide / Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47926_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 究极连发 #6（Magical/Raidwide/Lethal）· 命运之轮", "[H2] P6 Ultima Spam #6 (47926) (Magical Raidwide / Lethal) - Collective Unconscious")
            .UseCommand("mit.party.collective_unconscious")
            .RetryUntilWindowEnd()
            .Confirm("collective-unconscious", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47929_4", TimelineAnchor.Impact, leadMs: 4000, windowMs: 3000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 究极连发 #7（Magical/Raidwide/Lethal）· 大宇宙", "[H2] P6 Ultima Spam #7 (47929) (Magical Raidwide / Lethal) - Macrocosmos")
            .Poll(TryMacrocosmos);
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
