using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Ninja;

public sealed class P02_P2Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 17_047, 25_047);
        plan.AllowBurstWindow("p2", 77_047, 92_047);
        plan.HoldBurstWindow("p2", 179_036, 204_787);
        plan.AllowBurstWindow("p2", 204_787, 219_787);
        plan.AllowBurstWindow("p2", 257_047, 265_047);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 四剑斩（希瓦开场致命连斩交残影）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Shade Shift (personal shield) [opener, tank swap]")
            .UseCommand("mit.self.shade_shift")
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40176_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻击（钻石星尘落地物理平砍避开结印交牵制）", "P2 Attack (Physical Tankbuster / Medium) - Feint (when ready / avoiding Mudra) [post-retarget, avoid Mudra, 2 hits]")
            .Poll(TryUseFeint);

        plan.OnMechanic("p2_40218_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 光流侵蚀（光之暴走前连段交残影）", "P2 Luminous Hammer (Magical Tankbuster / Medium) - Shade Shift (personal shield) [8 hits]")
            .UseCommand("mit.self.shade_shift");
    }

    private static bool TryUseFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId) || frame.HasPlayerStatus(TenChiJinStatusId))
            return false;

        ctx.InvokeCommand("mit.party.feint");
        return true;
    }
}
