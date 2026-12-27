using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Paladin;

public sealed class P06_P5Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";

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
            .Note("[MT] 寒风之啸 · 圣光幕帘", "[MT] Mistral Shriek - mit.party.divine_veil")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 魔导核爆 · 圣光幕帘", "[ST] Tank Purge - mit.party.divine_veil")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 寒风之啸 · 武装戍卫", "[ST] Mistral Shriek - mit.party.passage_of_arms")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);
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
            .Note("[ST] 追踪射线 · 铁壁（可选Hallowed Ground / 神圣领域）", "[ST] Homing Lasers - Rampart（可选Hallowed Ground / 神圣领域）")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11129_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 吸附式以太炸弹 · 警戒", "[MT] Viscous Aetheroplasm - mit.self.sentinel")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11129_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 吸附式以太炸弹 · 警戒", "[ST] Viscous Aetheroplasm - mit.self.sentinel")
            .UseCommand("mit.self.sentinel")
            .RetryUntilWindowEnd()
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11131_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 追踪射线 · 圣盾阵", "[MT] Homing Lasers - mit.self.sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11131_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 追踪射线 · 干预支援搭档", "[ST] Homing Lasers - mit.ally.intervention on cotank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11289_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 火狱之锁 · 圣盾阵", "[ST] Infernal Fetters - mit.self.sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11289_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 火狱之锁 · 干预支援搭档", "[MT] Infernal Fetters - mit.ally.intervention on cotank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11131_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 追踪射线 · 圣盾阵", "[ST] Homing Lasers - mit.self.sheltron")
            .UseCommand("mit.self.sheltron")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_11131_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 追踪射线 · 干预支援搭档", "[MT] Homing Lasers - mit.ally.intervention on cotank")
            .UseCommand("mit.ally.intervention", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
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
}
