using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Ninja;

public sealed class P01_P1Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.HoldBurstWindow("p1", 101_891, 152_528);
        plan.AllowBurstWindow("p1", 152_528, 167_528);
        plan.AllowBurstWindow("p1", 185_000, 193_000);

        plan.OnMechanic("p1_25531_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 攻击（起手物理死刑交残影）", "P1 attack (Physical Tankbuster / High) - Shade Shift (personal shield) [opener, tank swap, 2 hits]")
            .UseCommand("mit.self.shade_shift")
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 天踵（雷枪后物理死刑交牵制）", "P1 Heavenly Heel (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25577_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 神圣彗星（圣杖击退开亲疏自行）", "P1 Holy Comet (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1_26377_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 灭绝之诗（尾段致命全屏AOE避开结印交残影）", "P1 Final Chorus (Magical Raidwide / Lethal) - Shade Shift (avoiding Mudra window) [finale, avoid Mudra]")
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
