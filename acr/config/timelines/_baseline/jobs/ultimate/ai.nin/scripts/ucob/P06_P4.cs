using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.Ninja;

public sealed class P06_P4Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 62_442, 77_442);
        plan.AllowBurstWindow("p4", 182_442, 197_442);

        plan.OnMechanic("p4_9906_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 旋风冲（八重奏击退前开亲疏自行）", "P4 Twisting Dive (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_9897_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 死刑（双体物理死刑避开结印交牵制）", "P4 Death Sentence (Physical Tankbuster / Lethal) - Feint (when ready / avoiding Mudra) [tank swap, avoid Mudra]")
            .Poll(TryUseFeint);

        plan.OnMechanic("p4_9910_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 凶鸟尖喙（双体致命死刑避开结印交残影）", "P4 Ravensbeak (Physical Tankbuster / Lethal) - Shade Shift (avoiding Mudra window) [tank swap, avoid Mudra]")
            .Poll(TryUseShadeShift);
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
