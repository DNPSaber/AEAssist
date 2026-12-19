using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Ninja;

public sealed class P01_P1Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.AllowBurstWindow("p1", 125_000, 140_000);

        plan.OnMechanic("p1_40149_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 罪雷（起手八方分散与爆印连击避开结印交残影）", "P1 Sinsmite (Magical Multi-Hit / High) - Shade Shift (avoiding Mudra window) [opener, avoid Mudra, 8 hits]")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p1_40116_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（连锁爆印后致命物理平砍交牵制）", "P1 Attack (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_40116_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（二轮爆印前物理死刑避开结印交牵制）", "P1 Attack (Physical Tankbuster / High) - Feint (when ready / avoiding Mudra) [tank swap, avoid Mudra]")
            .Poll(TryUseFeint);
    }

    private static bool TryUseFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId) || frame.HasPlayerStatus(TenChiJinStatusId))
            return false;

        ctx.InvokeCommand("mit.party.feint");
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
