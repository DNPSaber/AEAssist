using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.BlackMage;

public sealed class P05_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey AddleKey = new("addle");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82362, 92170);

        plan.OnMechanic("p5_27530_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 至天之阵螺旋枪（分摊前开魔罩兼顾后续古代爆震）", "P5 Spiral Pierce (Magical Tankbuster / Lethal) - Manaward (personal shield) [2 hits]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_25542_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 3000)
            .Note("P5 死刻后古代爆震（群体致命魔法AOE按目标与冷却状态交昏乱）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Addle if targetable & ready")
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
