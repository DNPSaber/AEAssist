using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Scholar;

public sealed class P05_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73898, 88898);
        plan.AllowBurstWindow("p4", 193898, 208898);

        plan.OnMechanic("p4_47858_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 开场AOE（Magical/Raidwide/High）· 野战治疗阵", "[H1] P4 Opener Raidwide (47858) (Magical Raidwide / High) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷暴死刑 #1a（Magical/TankBuster/Lethal）· 深谋远虑之策(MT) · 单减MT", "[H1] P4 Thunder TB #1a (47884) (Magical TankBuster / Lethal) - Excogitation [target=mt] - spot mit MT")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷暴死刑 #1a（Magical/TankBuster/Lethal）· 深谋远虑之策(ST) · 单减ST", "[H2] P4 Thunder TB #1a (47884) (Magical TankBuster / Lethal) - Excogitation [target=st] - spot mit ST")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p4_47861_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 双体强死刑（Magical/TankBuster/Lethal）· 生命回生法(MT) · 单减MT", "[H1] P4 Dual Heavy TB (47861) (Magical TankBuster / Lethal) - Protraction [target=mt] - spot mit MT")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47861_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 双体强死刑（Magical/TankBuster/Lethal）· 生命回生法(ST) · 单减ST", "[H2] P4 Dual Heavy TB (47861) (Magical TankBuster / Lethal) - Protraction [target=st] - spot mit ST")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 致命八段连击（Magical/MultiHit/Lethal）· 异想的幻光", "[H1] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Fey Illumination")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 致命八段连击（Magical/MultiHit/Lethal）· 野战治疗阵", "[H2] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷暴死刑 #2a（Magical/TankBuster/Lethal）· 深谋远虑之策(MT) · 单减MT", "[H1] P4 Thunder TB #2a (47884) (Magical TankBuster / Lethal) - Excogitation [target=mt] - spot mit MT")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷暴死刑 #2a（Magical/TankBuster/Lethal）· 深谋远虑之策(ST) · 单减ST", "[H2] P4 Thunder TB #2a (47884) (Magical TankBuster / Lethal) - Excogitation [target=st] - spot mit ST")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p4_47850_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 致命全屏AOE（Magical/Raidwide/Lethal）· 野战治疗阵", "[H1] P4 Lethal Raidwide (47850) (Magical Raidwide / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47850_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 致命全屏AOE（Magical/Raidwide/Lethal）· 疾风怒涛之计", "[H2] P4 Lethal Raidwide (47850) (Magical Raidwide / Lethal) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷暴死刑 #4a（Magical/TankBuster/Lethal）· 生命回生法(MT) · 单减MT", "[H1] P4 Thunder TB #4a (47884) (Magical TankBuster / Lethal) - Protraction [target=mt] - spot mit MT")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷暴死刑 #4a（Magical/TankBuster/Lethal）· 生命回生法(ST) · 单减ST", "[H2] P4 Thunder TB #4a (47884) (Magical TankBuster / Lethal) - Protraction [target=st] - spot mit ST")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 致命三段AOE #1（Magical/MultiHit/Lethal）· 炽天召唤", "[H1] P4 Lethal 3-Hit Multi #1 (47868) (Magical MultiHit / Lethal) - Summon Seraph")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 致命三段AOE #1（Magical/MultiHit/Lethal）· 野战治疗阵", "[H2] P4 Lethal 3-Hit Multi #1 (47868) (Magical MultiHit / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 雷暴死刑 #5a（Magical/TankBuster/Lethal）· 深谋远虑之策(MT) · 单减MT", "[H1] P4 Thunder TB #5a (47884) (Magical TankBuster / Lethal) - Excogitation [target=mt] - spot mit MT")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 雷暴死刑 #5a（Magical/TankBuster/Lethal）· 深谋远虑之策(ST) · 单减ST", "[H2] P4 Thunder TB #5a (47884) (Magical TankBuster / Lethal) - Excogitation [target=st] - spot mit ST")
            .Run(TryExcogitationSt);

        plan.OnMechanic("p4_47868_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 致命三段AOE #2（Magical/MultiHit/Lethal）· 野战治疗阵", "[H1] P4 Lethal 3-Hit Multi #2 (47868) (Magical MultiHit / Lethal) - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P4 结尾死刑（Magical/TankBuster/Lethal）· 生命回生法(MT) · 单减MT", "[H1] P4 Finale TB (47868) (Magical TankBuster / Lethal) - Protraction [target=mt] - spot mit MT")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P4 结尾死刑（Magical/TankBuster/Lethal）· 生命回生法(ST) · 单减ST", "[H2] P4 Finale TB (47868) (Magical TankBuster / Lethal) - Protraction [target=st] - spot mit ST")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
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
