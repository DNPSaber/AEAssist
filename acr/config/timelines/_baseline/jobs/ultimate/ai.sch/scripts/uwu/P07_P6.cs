using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Scholar;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ProtractionKey = new("protraction");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.OnMechanic("p6", "p6_11137_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 二运以太炸弹（高伤AOE前召唤炽天铺慰藉盾）", "P6 Aetheroplasm (Magical Raidwide / High) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd()
            .Confirm("summon-seraph", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6", "p6_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 二运魔导核爆（高伤全屏AOE交野战治疗阵）", "P6 Tank Purge (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6", "p6_11131_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 追踪射线（死刑交生命回生法）", "P6 Homing Lasers (Magical Tankbuster / Low) - Protraction if ready (+10% max HP & healing)")
            .Run(TryProtractionIfReady);
    }

    private static void TryProtractionIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(in frame, ProtractionKey) is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0, IsUsable: true } state
            && (state.CooldownRemainingMs ?? 0) <= 0)
        {
            ctx.InvokeCommand("mit.ally.protraction");
        }
    }
}
