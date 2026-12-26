using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.DarkKnight;

public sealed class P07_P6Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 50029, 57928);

        plan.OnMechanic("p6_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 魔导核爆 · 雪仇", "[ST] Tank Purge - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 魔导核爆 · 暗黑布道 (Lv76+)", "[ST] Tank Purge - mit.party.dark_missionary (Lv76+)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_11131_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 追踪射线 · 换T挑衅（tank_swap=on）", "[ST] Homing Lasers - Provoke swap in (tank_swap=on)")
            .Run(TryProvokeForSwap);
        plan.OnMechanic("p6_11131_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 追踪射线 · 换T退避给 ST（tank_swap=on）", "[MT] Homing Lasers - Shirk to ST (tank_swap=on)")
            .Run(TryShirkForSwap);
        plan.OnMechanic("p6_11137_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 以太炸弹 · 铁壁", "[MT] Aetheroplasm - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_11137_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 以太炸弹 · 至黑之夜（MP>=3000）", "[MT] Aetheroplasm - TBN (MP>=3000)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p6_11131_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 追踪射线 · 至黑之夜（MP>=3000）", "[ST] Homing Lasers - TBN (MP>=3000)")
            .Poll(TryBlackestNight);
    }

    private static void TryProvokeForSwap(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals(OptTankSwap, OptOn))
            return;

        ctx.InvokeCommand(CmdProvoke);
    }

    private static void TryShirkForSwap(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetOptionEquals(OptTankSwap, OptOn))
            return;

        ctx.InvokeCommand(CmdShirk);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
