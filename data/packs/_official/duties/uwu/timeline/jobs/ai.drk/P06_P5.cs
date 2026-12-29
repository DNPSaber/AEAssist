using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.DarkKnight;

public sealed class P06_P5Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82235, 97235);

        plan.OnMechanic("p5_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 魔导核爆 · 雪仇", "[MT] Tank Purge - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 寒风之啸 · 雪仇", "[MT] Mistral Shriek - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11130_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 引爆吸附式炸弹 · 雪仇", "[ST] Viscous Aetheroplasm - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 寒风之啸 · 暗黑布道 (Lv76+)", "[MT] Mistral Shriek - mit.party.dark_missionary (Lv76+)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 魔导核爆 · 暗黑布道 (Lv76+)", "[ST] Tank Purge - mit.party.dark_missionary (Lv76+)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11129_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 吸附式以太炸弹 · 换T挑衅（tank_swap=on）", "[ST] Viscous Aetheroplasm - Provoke swap in (tank_swap=on)")
            .Run(TryProvokeForSwap);
        plan.OnMechanic("p5_11129_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 吸附式以太炸弹 · 换T挑衅（tank_swap=on）", "[MT] Viscous Aetheroplasm - Provoke swap in (tank_swap=on)")
            .Run(TryProvokeForSwap);
        plan.OnMechanic("p5_11129_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 吸附式以太炸弹 · 换T退避给 MT（tank_swap=on）", "[ST] Viscous Aetheroplasm - Shirk to MT (tank_swap=on)")
            .Run(TryShirkForSwap);
        plan.OnMechanic("p5_11131_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 追踪射线 · 铁壁", "[MT] Homing Lasers - Rampart")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11131_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 追踪射线 · 铁壁（可选Living Dead / 行尸走肉）", "[ST] Homing Lasers - Rampart（可选Living Dead / 行尸走肉）")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11129_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 吸附式以太炸弹 · 暗影墙", "[MT] Viscous Aetheroplasm - mit.self.shadow_wall")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11129_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 吸附式以太炸弹 · 暗影墙", "[ST] Viscous Aetheroplasm - mit.self.shadow_wall")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11131_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 追踪射线 · 至黑之夜（MP>=3000）", "[MT] Homing Lasers - TBN (MP>=3000)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_11131_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 追踪射线 · 奉献支援搭档 (Lv82+)", "[ST] Homing Lasers - mit.ally.oblation on cotank (Lv82+)")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11289_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 火狱之锁 · 至黑之夜（MP>=3000）", "[ST] Infernal Fetters - TBN (MP>=3000)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_11131_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 追踪射线 · 至黑之夜（MP>=3000）", "[ST] Homing Lasers - TBN (MP>=3000)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_11131_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 追踪射线 · 奉献支援搭档 (Lv82+)", "[MT] Homing Lasers - mit.ally.oblation on cotank (Lv82+)")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11131_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 追踪射线 · 弃明投暗（魔法死刑）", "[MT] Homing Lasers - mit.self.dark_mind (Magical TB)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11129_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 吸附式以太炸弹 · 弃明投暗（魔法死刑）", "[MT] Viscous Aetheroplasm - mit.self.dark_mind (Magical TB)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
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
