using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Ninja;

public sealed class P08_P7Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 32_840, 73_112);
        plan.AllowBurstWindow("p7", 73_112, 86_330);

        plan.OnMechanic("p7_11147_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("[D1/D2] 究极 · 残影（避开结印）", "[D1/D2] Ultima - Shade Shift (avoid Mudra)")
            .Poll(TryUseShadeShift);
        plan.OnMechanic("p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("[D1/D2] 以太波动 · 亲疏自行（避开结印）", "[D1/D2] Aetheric Boom - Arm's Length (avoid Mudra)")
            .Poll(TryUseAntiKb);
    }

    private static bool TryUseAntiKb(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId) || frame.HasPlayerStatus(TenChiJinStatusId))
            return false;

        ctx.InvokeCommand("util.anti_kb");
        return true;
    }

    private static bool TryUseShadeShift(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId) || frame.HasPlayerStatus(TenChiJinStatusId))
            return false;

        ctx.InvokeCommand("mit.self.shade_shift");
        return true;
    }
}
