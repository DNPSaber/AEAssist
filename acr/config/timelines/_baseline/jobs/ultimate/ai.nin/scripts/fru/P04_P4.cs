using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Ninja;

public sealed class P04_P4Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496;
    private const uint TenChiJinStatusId = 1186;
    private static readonly ActionCatalogKey FeintKey = new("feint");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11_808, 26_808);
        plan.AllowBurstWindow("p4", 64_068, 72_068);
        plan.HoldBurstWindow("p4", 104_891, 153_733);
        plan.AllowBurstWindow("p4", 153_733, 160_516);
        plan.AllowBurstWindow("p4-end", 0, 8_217);

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 真夜舞蹈（暗之巫女物理死刑连斩避开结印交牵制）", "P4 Somber Dance (Physical Tankbuster / Lethal) - Feint (when ready / avoiding Mudra) [avoid Mudra]")
            .Poll(TryUseFeint);

        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 神圣之翼（时间结晶击退前开亲疏自行）", "P4 Hallowed Wings (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_40332_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 神圣之翼（时间结晶尾段致命AOE交残影）", "P4 Hallowed Wings (Magical Raidwide / Lethal) - Shade Shift (personal shield) [finale]")
            .UseCommand("mit.self.shade_shift");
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
}
