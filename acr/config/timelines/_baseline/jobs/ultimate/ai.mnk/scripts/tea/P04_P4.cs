using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Monk;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey FeintKey = new("feint");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 88430);

        plan.OnMechanic("p4_18812_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 3000)
            .Note("P4 攻击（潜行落地高伤物理死刑交牵制）", "P4 Attack (Physical Tankbuster / High) - Feint on re-target [post-retarget, tank swap, 2 hits]")
            .Poll(TryFeintOnLand);

        plan.OnMechanic("p4_18517_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 激光战轮（断绝不可选中期间击退前开亲疏自行）", "P4 Eye of the Chakram (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_18535_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 罪恶感（断绝死刑开金刚极意自保）", "P4 Repentance (Magical Tankbuster / Medium) - Riddle of Earth (personal mitigation) [2 hits]")
            .UseCommand("mit.self.riddle_of_earth");

        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万神圣 #1（断绝落地致命AOE交真言增疗）", "P4 Mega Holy (Magical Raidwide / Lethal) - Mantra (party healing boost) [post-retarget]")
            .UseCommand("mit.party.mantra")
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryFeintOnLand(in CombatFrame frame, ITimelineJobContext context)
    {
        if (!FrameQuery.HasAttackableTarget(in frame))
            return false;

        if (FrameQuery.Action(in frame, FeintKey)?.IsOffCooldown != true)
            return false;

        context.InvokeCommand("mit.party.feint");
        return true;
    }
}
