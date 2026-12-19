using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.BlackMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey AddleKey = new("addle");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 88430);

        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 二体落地神罚射线（高伤死刑开魔罩自保）", "P4 Chastening Heat (Magical Tankbuster / Lethal) - Manaward (personal shield) [post-retarget]")
            .UseCommand("mit.self.manaward");
        plan.OnMechanic("p4_18517_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 次元断绝激光战轮（击退机制前开沉稳咏唱防击退）", "P4 Eye of the Chakram (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 第一次百万神圣（群体致命魔法AOE按目标与冷却状态交昏乱）", "P4 Mega Holy (Magical Raidwide / Lethal) - Addle if targetable & ready")
            .Poll(TryAddle);
    }

    private static bool TryAddle(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!FrameQuery.TryCurrentEntity(in frame, out var target)
            || target.IsTargetable != true
            || target.IsHostile != true
            || target.IsDead == true
            || FrameQuery.HitboxDistanceYalms(frame.Player, target) is > 25f)
        {
            return false;
        }

        if (FrameQuery.Action(in frame, AddleKey) is not
            {
                Availability: Availability.Available,
                IsUnlocked: true
            } addle
            || (addle.IsUsable != true && (addle.IsOffCooldown != true || addle.IsResourceSufficient == false)))
        {
            return false;
        }

        ctx.InvokeCommand("mit.party.addle");
        return true;
    }
}
