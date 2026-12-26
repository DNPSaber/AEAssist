using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.OnMechanic("p3_19072_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 神罚射线（Magical/TankBuster/Lethal）· 深谋远虑之策(MT) · 豆子就绪时深谋远虑(MT)", "[H1] P3 Chastening Heat (Magical TankBuster / Lethal) - Excogitation [target=mt] - Excogitation if Aetherflow ready (MT)")
            .Run(TryExcogitationMt);

        plan.OnMechanic("p3_19072_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 神罚射线（Magical/TankBuster/Lethal）· 深谋远虑之策(ST) · 豆子就绪时深谋远虑(ST)", "[H2] P3 Chastening Heat (Magical TankBuster / Lethal) - Excogitation [target=st] - Excogitation if Aetherflow ready (ST)")
            .Run(TryExcogitationSt);
    }

    private static void TryExcogitationMt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"));
    }

    private static void TryExcogitationSt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
            ctx.InvokeCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("st"));
    }
}
