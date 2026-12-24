using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Pictomancer;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82362, 92170);

        plan.OnMechanic("p5_25542_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 至天风枪后 古代爆震#1（全团致命AOE，交坦培拉扩散团盾）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5_25542_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 至天死刻后 古代爆震#2（全团致命魔法AOE，目标可选中且就绪时交昏乱）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Addle if targetable & ready")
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
