using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Pictomancer;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 88430);

        plan.OnMechanic("p4_18539_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 时空潜行 阿尔法之剑（不可选中高伤连击，交坦培拉扩散团盾）", "P4 Alpha Sword (Physical Multi-Hit / High) - Tempera Grassa (party shield) [3 hits]")
            .UseCommand("mit.party.tempera_grassa");

        plan.OnMechanic("p4_18517_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 次元断绝 激光战轮（不可选中期间击退前开沉稳咏唱防击退）", "P4 Eye of the Chakram (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万神圣#1（全团致命魔法AOE，目标可选中且就绪时交昏乱）", "P4 Mega Holy (Magical Raidwide / Lethal) - Addle if targetable & ready")
            .Poll(TryCastAddle);
    }

    private static bool TryCastAddle(in CombatFrame frame, ITimelineJobContext context)
    {
        if (!FrameQuery.TryCurrentEntity(in frame, out var target)
            || target.IsTargetable != true
            || target.IsHostile != true
            || target.IsDead == true)
        {
            return false;
        }

        if (FrameQuery.Action(in frame, new ActionCatalogKey("addle")) is not
            {
                Availability: Availability.Available,
                IsUnlocked: true,
                IsOffCooldown: true
            })
        {
            return false;
        }

        context.InvokeCommand("mit.party.addle");
        return true;
    }
}
