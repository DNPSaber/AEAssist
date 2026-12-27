using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Scholar;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10607, 17636);
        plan.AllowBurstWindow("p6", 130607, 145607);
        plan.AllowBurstWindow("p6", 250607, 265607);

        plan.OnMechanic("p6_50771_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 魔击（Magical/TankBuster/Lethal）· 生命回生法(MT) · 单减MT", "[H1] P6 Fell Forces (Magical TankBuster / Lethal) - Protraction [target=mt] - spot mit MT")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_50771_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 魔击（Magical/TankBuster/Lethal）· 生命回生法(ST) · 单减ST", "[H2] P6 Fell Forces (Magical TankBuster / Lethal) - Protraction [target=st] - spot mit ST")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47955_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 连续死刑 #1b（Magical/TankBuster/Lethal）· 深谋远虑之策(MT) · 单减MT", "[H1] P6 Swap TB #1b (47955) (Magical TankBuster / Lethal) - Excogitation [target=mt] - spot mit MT")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p6_47955_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 连续死刑 #1b（Magical/TankBuster/Lethal）· 深谋远虑之策(ST) · 单减ST", "[H2] P6 Swap TB #1b (47955) (Magical TankBuster / Lethal) - Excogitation [target=st] - spot mit ST")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p6_47937_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 二段多段AOE（Magical/MultiHit/High）· 野战治疗阵", "[H1] P6 Multi #2 (47937) (Magical MultiHit / High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_50771_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 魔击（Magical/TankBuster/Lethal）· 深谋远虑之策(MT) · 单减MT", "[H1] P6 Fell Forces (Magical TankBuster / Lethal) - Excogitation [target=mt] - spot mit MT")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p6_50771_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 魔击（Magical/TankBuster/Lethal）· 深谋远虑之策(ST) · 单减ST", "[H2] P6 Fell Forces (Magical TankBuster / Lethal) - Excogitation [target=st] - spot mit ST")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p6_47955_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 连续死刑 #2a（Magical/TankBuster/Lethal）· 生命回生法(MT) · 单减MT", "[H1] P6 Swap TB #2a (47955) (Magical TankBuster / Lethal) - Protraction [target=mt] - spot mit MT")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47955_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 连续死刑 #2a（Magical/TankBuster/Lethal）· 生命回生法(ST) · 单减ST", "[H2] P6 Swap TB #2a (47955) (Magical TankBuster / Lethal) - Protraction [target=st] - spot mit ST")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47925_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 终章大招（Magical/Raidwide/Lethal）· 异想的幻光", "[H1] P6 Finale Opener (47925) (Magical Raidwide / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47929_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 究极连发 #1（Magical/Raidwide/Lethal）· 炽天召唤", "[H1] P6 Ultima Spam #1 (47929) (Magical Raidwide / Lethal) - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47929_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 究极连发 #3（Magical/Raidwide/Lethal）· 疾风怒涛之计", "[H2] P6 Ultima Spam #3 (47929) (Magical Raidwide / Lethal) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_47929_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P6 究极连发 #5（Magical/Raidwide/Lethal）· 野战治疗阵", "[H1] P6 Ultima Spam #5 (47929) (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47926_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 究极连发 #6（Magical/Raidwide/Lethal）· 野战治疗阵", "[H2] P6 Ultima Spam #6 (47926) (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6_47929_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P6 究极连发 #7（Magical/Raidwide/Lethal）· 炽天附体", "[H2] P6 Ultima Spam #7 (47929) (Magical Raidwide / Lethal) - Seraphism")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
    }

    private static void TryExcogitationMt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ExcogitationKey))
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void TryExcogitationSt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ExcogitationKey))
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"));
    }
}
