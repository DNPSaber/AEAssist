using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Sage;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 36718);
        plan.AllowBurstWindow("p5", 136718, 156718);

        plan.OnMechanic("p5", "p5_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 脱轨捶打 (物理3连死刑/致命) · 输血单盾(MT)", "[H1] P5 Derailment Siege (Physical TB/Lethal, 3 hits) - Haima (MT)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 脱轨捶打 (物理3连死刑/致命) · 输血单盾(ST)", "[H2] P5 Derailment Siege (Physical TB/Lethal, 3 hits) - Haima (ST)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 脱轨捶打 (物理死刑/致命) · 混合就绪则增疗(MT)", "[H1] P5 Derailment Siege (Physical TB/Lethal) - Krasis if ready (MT)")
            .Run(InvokeKrasisMtIfReady);
        plan.OnMechanic("p5", "p5_45707_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 脱轨捶打 (物理死刑/致命) · 混合就绪则增疗(ST)", "[H2] P5 Derailment Siege (Physical TB/Lethal) - Krasis if ready (ST)")
            .Run(InvokeKrasisStIfReady);
        plan.OnMechanic("p5", "p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 掉落 (物理2连全屏/高伤) · 坚角清汁10%团减", "[H1] P5 Plummet (Physical Raidwide/High, 2 hits) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 掉落 (物理2连全屏/高伤) · 坚角清汁10%团减", "[H2] P5 Plummet (Physical Raidwide/High, 2 hits) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45669_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 掉落 (物理3连多段/高伤) · 整体论群盾10%团减", "[H1] P5 Plummet (Physical MultiHit/High, 3 hits) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 掉落 (物理3连多段/高伤) · 整体论群盾10%团减", "[H2] P5 Plummet (Physical MultiHit/High, 3 hits) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45715_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 雷电爆发 (魔法2连死刑/致命) · 白牛清汁(MT)", "[H1] P5 Lightning Burst (Magical TB/Lethal, 2 hits) - Taurochole (MT)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45715_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 雷电爆发 (魔法2连死刑/致命) · 白牛清汁(ST)", "[H2] P5 Lightning Burst (Magical TB/Lethal, 2 hits) - Taurochole (ST)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45669_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 掉落 (物理多段/轻伤) · 泛输血多层群盾", "[H1] P5 Plummet (Physical MultiHit/Low) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45669_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 掉落 (物理多段/轻伤) · 泛输血多层群盾", "[H2] P5 Plummet (Physical MultiHit/Low) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45707_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 脱轨捶打 (物理死刑/致命) · 混合就绪则增疗(MT)", "[H1] P5 Derailment Siege (Physical TB/Lethal) - Krasis if ready (MT)")
            .Run(InvokeKrasisMtIfReady);
        plan.OnMechanic("p5", "p5_45707_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 脱轨捶打 (物理死刑/致命) · 混合就绪则增疗(ST)", "[H2] P5 Derailment Siege (Physical TB/Lethal) - Krasis if ready (ST)")
            .Run(InvokeKrasisStIfReady);
        plan.OnMechanic("p5", "p5_45681_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 雷转质射线 (魔法死刑/高伤) · 白牛清汁(MT)", "[H1] P5 Electray (Magical TB/High) - Taurochole (MT)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45681_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 雷转质射线 (魔法死刑/高伤) · 白牛清汁(ST)", "[H2] P5 Electray (Magical TB/High) - Taurochole (ST)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45666_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 雷光一闪 (魔法死刑/高伤) · 输血单盾(MT)", "[H1] P5 Third Rail (Magical TB/High) - Haima (MT)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_45666_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 雷光一闪 (魔法死刑/高伤) · 输血单盾(ST)", "[H2] P5 Third Rail (Magical TB/High) - Haima (ST)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static readonly ActionCatalogKey KrasisKey = new("krasis");

    private static void InvokeKrasisMtIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void InvokeKrasisStIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReadyForExplicitTarget(in frame, KrasisKey))
            ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("st"));
    }
}
