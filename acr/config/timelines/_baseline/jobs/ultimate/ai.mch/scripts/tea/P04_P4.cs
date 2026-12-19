using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Machinist;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey DismantleKey = new("dismantle");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8_833, 68_430);
        plan.AllowBurstWindow("p4", 68_430, 83_430);

        plan.OnMechanic("p4", "p4_19072_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 神罚射线（潜行落地后死刑在目标可选中且就绪时交武装解除）", "P4 Chastening Heat (Magical Tankbuster / Lethal) - Dismantle if boss targetable & ready [post-retarget]")
            .Run(TryUseDismantle);

        plan.OnMechanic("p4", "p4_18517_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 激光战轮（次元断绝击退前开亲疏自行）", "P4 Eye of the Chakram (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万神圣 #1（尾段致命全屏AOE交策动）", "P4 Mega Holy (Magical Raidwide / Lethal) - Tactician (party mitigation) [finale]")
            .UseCommand("mit.party.tactician")
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryUseDismantle(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.HasAttackableTarget(in frame)
            && FrameQuery.Action(in frame, DismantleKey) is
                { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0, IsOffCooldown: true })
        {
            ctx.InvokeCommand("mit.party.dismantle");
        }
    }
}
