using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28344, 34163);
        plan.AllowBurstWindow("p3", 34163, 49163);
        plan.AllowBurstWindow("p3", 154163, 164075);

        plan.OnMechanic("p3", "p3_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 雷电爆发 (魔法2连死刑/致命) · 豆子就绪时深谋远虑(MT)", "[H1] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Excogitation if ready (MT)")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p3", "p3_45715_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 雷电爆发 (魔法2连死刑/致命) · 豆子就绪时深谋远虑(ST)", "[H2] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Excogitation if ready (ST)")
            .Run(TryExcogitationSt);
        plan.OnMechanic("p3", "p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 无控急行 (物理全屏/致命) · 疾风怒涛之计", "[H1] P3 Unlimited Express (Physical Raidwide/Lethal) - Expedient")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 无控急行 (物理全屏/致命) · 豆子就绪时野战治疗阵", "[H1] P3 Unlimited Express (Physical Raidwide/Lethal) - Sacred Soil if Aetherflow ready")
            .Run(TrySacredSoil);
        plan.OnMechanic("p3", "p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 无控急行 (物理全屏/致命) · 豆子就绪时野战治疗阵", "[H2] P3 Unlimited Express (Physical Raidwide/Lethal) - Sacred Soil if Aetherflow ready")
            .Run(TrySacredSoil);
        plan.OnMechanic("p3", "p3_45715_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 雷电爆发 (魔法2连死刑/致命) · 生命回生法(MT)", "[H1] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Protraction (MT)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 雷电爆发 (魔法2连死刑/致命) · 生命回生法(ST)", "[H2] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Protraction (ST)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45693_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 以太射线 (魔法死刑/轻伤) · 豆子就绪时深谋远虑(MT)", "[H1] P3 Aetherial Ray (Magical TB/Low) - Excogitation if ready (MT)")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p3", "p3_45693_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 以太射线 (魔法死刑/轻伤) · 豆子就绪时深谋远虑(ST)", "[H2] P3 Aetherial Ray (Magical TB/Low) - Excogitation if ready (ST)")
            .Run(TryExcogitationSt);
        plan.OnMechanic("p3", "p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 无尽狂奔 (物理全屏/致命) · 豆子就绪时野战治疗阵", "[H1] P3 Runaway Train (Physical Raidwide/Lethal) - Sacred Soil if Aetherflow ready")
            .Run(TrySacredSoil);
        plan.OnMechanic("p3", "p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 无尽狂奔 (物理全屏/致命) · 豆子就绪时野战治疗阵", "[H2] P3 Runaway Train (Physical Raidwide/Lethal) - Sacred Soil if Aetherflow ready")
            .Run(TrySacredSoil);
        plan.OnMechanic("p3", "p3_45699_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 冲击波 (魔法全屏/高伤) · 异想的幻光魔法团减", "[H1] P3 Shockwave (Magical Raidwide/High) - Fey Illumination (magic)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd()
            .Confirm("fey-illumination", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45699_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 冲击波 (魔法全屏/高伤) · 异想的幻光魔法团减", "[H2] P3 Shockwave (Magical Raidwide/High) - Fey Illumination (magic)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd()
            .Confirm("fey-illumination", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45715_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 雷电爆发 (魔法2连死刑/致命) · 豆子就绪时深谋远虑(MT)", "[H1] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Excogitation if ready (MT)")
            .Run(TryExcogitationMt);
        plan.OnMechanic("p3", "p3_45715_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 雷电爆发 (魔法2连死刑/致命) · 豆子就绪时深谋远虑(ST)", "[H2] P3 Lightning Burst (Magical TB/Lethal, 2 hits) - Excogitation if ready (ST)")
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
