using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Scholar;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 31718);
        plan.AllowBurstWindow("p5", 136718, 151718);

        plan.OnMechanic("p5", "p5_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 脱轨捶打 (物理3连死刑/致命) · 生命回生法(MT)", "[H1] P5 Derailment Siege (Physical TB/Lethal, 3 hits) - Protraction (MT)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45706_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 脱轨捶打 (物理3连死刑/致命) · 生命回生法(ST)", "[H2] P5 Derailment Siege (Physical TB/Lethal, 3 hits) - Protraction (ST)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 掉落 (物理2连全屏/高伤) · 豆子就绪时野战治疗阵", "[H1] P5 Plummet (Physical Raidwide/High, 2 hits) - Sacred Soil if Aetherflow ready")
            .Run(TrySacredSoil);
        plan.OnMechanic("p5", "p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 掉落 (物理2连全屏/高伤) · 豆子就绪时野战治疗阵", "[H2] P5 Plummet (Physical Raidwide/High, 2 hits) - Sacred Soil if Aetherflow ready")
            .Run(TrySacredSoil);
        plan.OnMechanic("p5", "p5_45669_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 掉落 (物理3连多段/高伤) · 疾风怒涛之计", "[H1] P5 Plummet (Physical MultiHit/High, 3 hits) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45669_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 掉落 (物理3连多段/高伤) · 疾风怒涛之计", "[H2] P5 Plummet (Physical MultiHit/High, 3 hits) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 雷电爆发 (魔法2连死刑/致命) · 豆子就绪时深谋远虑(MT)", "[H1] P5 Lightning Burst (Magical TB/Lethal, 2 hits) - Excogitation if ready (MT)")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p5", "p5_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 雷电爆发 (魔法2连死刑/致命) · 豆子就绪时深谋远虑(ST)", "[H2] P5 Lightning Burst (Magical TB/Lethal, 2 hits) - Excogitation if ready (ST)")
            .Run(TryExcogitationSt);
        plan.OnMechanic("p5", "p5_45707_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 脱轨捶打 (物理死刑/致命) · 生命回生法(MT)", "[H1] P5 Derailment Siege (Physical TB/Lethal) - Protraction (MT)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45707_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 脱轨捶打 (物理死刑/致命) · 生命回生法(ST)", "[H2] P5 Derailment Siege (Physical TB/Lethal) - Protraction (ST)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5", "p5_45681_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P5 雷转质射线 (魔法死刑/高伤) · 豆子就绪时深谋远虑(MT)", "[H1] P5 Electray (Magical TB/High) - Excogitation if ready (MT)")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p5", "p5_45681_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P5 雷转质射线 (魔法死刑/高伤) · 豆子就绪时深谋远虑(ST)", "[H2] P5 Electray (Magical TB/High) - Excogitation if ready (ST)")
            .Run(TryExcogitationSt);
    }

    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");
    private static readonly ActionCatalogKey SacredSoilKey = new("sacred-soil");

    private static bool IsActionReady(in CombatFrame frame, ActionCatalogKey key) =>
        FrameQuery.Action(in frame, key) is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0 } state
        && (state.IsUsable == true || (state.IsOffCooldown == true && state.IsResourceSufficient != false))
        && (state.CooldownRemainingMs ?? 0) <= 0;

    private static void TrySacredSoil(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 } && IsActionReady(in frame, SacredSoilKey))
            ctx.InvokeCommand("mit.party.sacred_soil");
    }

    private static void TryExcogitationMt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 } && IsActionReady(in frame, ExcogitationKey))
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void TryExcogitationSt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 } && IsActionReady(in frame, ExcogitationKey))
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"));
    }
}
