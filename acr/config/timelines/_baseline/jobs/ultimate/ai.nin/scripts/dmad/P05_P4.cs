using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Ninja;

public sealed class P05_P4Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;
    private static readonly ActionCatalogKey FeintKey = new("feint");
    private static readonly ActionCatalogKey ShadeShiftKey = new("shade-shift");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73_898, 88_898);
        plan.AllowBurstWindow("p4", 133_898, 141_898);
        plan.AllowBurstWindow("p4", 193_898, 208_898);
        plan.AllowBurstWindow("p4", 253_898, 261_898);

        plan.OnMechanic("p4_49744_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 攻击（双Boss起手物理平砍避开结印交牵制）", "P4 Attack (Physical Tankbuster / Medium) - Feint (when ready / avoiding Mudra) [opener, avoid Mudra, 6 hits]")
            .Poll(TryUseFeint);

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 双Boss战（中段致命多段连击避开结印交残影）", "P4 _rsv_47864_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Shade Shift (avoiding Mudra window) [avoid Mudra, 8 hits]")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p4_49744_10", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 攻击（中段双Boss物理平砍避开结印交牵制）", "P4 Attack (Physical Tankbuster / Medium) - Feint (when ready / avoiding Mudra) [avoid Mudra, 3 hits]")
            .Poll(TryUseFeint);

        plan.OnMechanic("p4_47856_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 双Boss战（尾段连续致命死刑与全屏AOE避开结印交残影）", "P4 _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Shade Shift (avoiding Mudra window) [finale, avoid Mudra]")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p4_49744_20", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 攻击（尾段高伤物理平砍避开结印交牵制）", "P4 Attack (Physical Tankbuster / High) - Feint (when ready / avoiding Mudra) [finale, tank swap, avoid Mudra]")
            .Poll(TryUseFeint);
    }

    private static bool TryUseFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId)
            || frame.HasPlayerStatus(TenChiJinStatusId)
            || !FrameQuery.HasAttackableTarget(in frame)
            || FrameQuery.ActionOffCooldown(in frame, FeintKey) != true)
        {
            return false;
        }

        ctx.InvokeCommand("mit.party.feint");
        return true;
    }

    private static bool TryUseShadeShift(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId)
            || frame.HasPlayerStatus(TenChiJinStatusId)
            || FrameQuery.ActionOffCooldown(in frame, ShadeShiftKey) != true)
        {
            return false;
        }

        ctx.InvokeCommand("mit.self.shade_shift");
        return true;
    }
}
