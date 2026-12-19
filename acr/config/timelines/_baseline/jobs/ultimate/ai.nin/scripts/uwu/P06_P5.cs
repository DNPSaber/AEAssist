using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Ninja;

public sealed class P06_P5Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 29_052, 37_052);
        plan.AllowBurstWindow("p5", 82_235, 97_235);

        plan.OnMechanic("p5_11092_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 寒风之啸（追击后致命全屏AOE避开结印交残影）", "P5 Mistral Shriek (Magical Raidwide / Lethal) - Shade Shift (avoiding Mudra window) [avoid Mudra]")
            .Poll(TryUseShadeShift);
    }

    private static bool TryUseShadeShift(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId) || frame.HasPlayerStatus(TenChiJinStatusId))
            return false;

        ctx.InvokeCommand("mit.self.shade_shift");
        return true;
    }
}
