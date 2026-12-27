using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Gunbreaker;

public sealed class P02_P2Script : ITimelineJobScript
{
    private const string OptTankSwap = "tank_swap";
    private const string OptOn = "on";
    private const string CmdProvoke = "util.provoke";
    private const string CmdShirk = "ShirkOtherTank";

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2", "fire-end");

        plan.DeclareOption(OptTankSwap, "自动换T (挑衅/退避)", OptOn, OptOn, "off");

        plan.HoldBurstWindow("p2", 0, 13_525);
        plan.AllowBurstWindow("p2", 13_525, 28_525);
        plan.AllowBurstWindow("p2", 52_656, 60_656);

        plan.OnMechanic("p2", "p2_11102_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 地狱之火炎 · 雪仇", "[MT] Hellfire - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_11102_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 地狱之火炎 · 雪仇", "[ST] Hellfire - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_11102_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 地狱之火炎 · 光之心", "[MT] Hellfire - mit.party.heart_of_light")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_11102_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 地狱之火炎 · 光之心", "[ST] Hellfire - mit.party.heart_of_light")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_11094_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2500)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 烈焰焚烧 · 换T挑衅（tank_swap=on）", "[ST] Incinerate - Provoke swap in (tank_swap=on)")
            .Run(TryProvokeForSwap);
        plan.OnMechanic("p2", "p2_11094_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2500)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 烈焰焚烧 · 换T退避给 ST（tank_swap=on）", "[MT] Incinerate - Shirk to ST (tank_swap=on)")
            .Run(TryShirkForSwap);
        plan.OnMechanic("p2", "p2_11094_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 烈焰焚烧 · 铁壁（可选Superbolide / 超火流星）", "[ST] Incinerate - Rampart（可选Superbolide / 超火流星）")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_11289_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 火狱之锁 · 星云", "[ST] Infernal Fetters - mit.self.nebula")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_11094_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 烈焰焚烧 · 刚玉/石之心 (Lv82+)", "[MT] Incinerate - mit.self.heart_of_corundum (Lv82+)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_11094_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 烈焰焚烧 · 刚玉/石之心支援搭档 (Lv82+)", "[ST] Incinerate - mit.ally.heart_of_corundum on cotank (Lv82+)")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_11099_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 灼热咆哮 · 刚玉/石之心 (Lv82+)", "[ST] Inferno Howl - mit.self.heart_of_corundum (Lv82+)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_11099_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 灼热咆哮 · 刚玉/石之心支援搭档 (Lv82+)", "[MT] Inferno Howl - mit.ally.heart_of_corundum on cotank (Lv82+)")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 火神爆裂 · 亲疏自行防击退", "[MT] Vulcan Burst - Arm's Length (anti-KB)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 火神爆裂 · 亲疏自行防击退", "[ST] Vulcan Burst - Arm's Length (anti-KB)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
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
