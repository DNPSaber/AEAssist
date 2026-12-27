using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Ninja;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1", "p1_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 回归重波动 (魔法全屏/致命) · 牵制(条件5%魔减,D1错峰)", "[D1] P1 Great Return to Nothing (Magical Raidwide/Lethal) - Feint (conditional 5% magic mit, D1 staggered)")
            .Run(TryFeint);
        plan.OnMechanic("p1", "p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 深度冻结 (魔法2连全屏/致命) · 牵制(条件5%魔减,D1错峰)", "[D1] P1 Deep Freeze (Magical Raidwide/Lethal, 2 hits) - Feint (conditional 5% magic mit, D1 staggered)")
            .Run(TryFeint);
        plan.OnMechanic("p1", "p1_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 核心熔毁 (魔法8连分摊/高伤) · 牵制(条件5%魔减,D2错峰)", "[D2] P1 Meltdown (Magical MultiHit/High, 8 hits) - Feint (conditional 5% magic mit, D2 staggered)")
            .Run(TryFeint);
        plan.OnMechanic("p1", "p1_50049_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 流星雨2 (魔法全屏/致命) · 牵制(条件5%魔减,D2错峰)", "[D2] P1 Meteorain 2 (Magical Raidwide/Lethal) - Feint (conditional 5% magic mit, D2 staggered)")
            .Run(TryFeint);
        plan.OnMechanic("p1", "p1_49984_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 回归重波动 (魔法全屏/致命) · 残影个人护盾", "[D1/D2] P1 Great Return to Nothing (Magical Raidwide/Lethal) - Shade Shift")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.feint");
    }
}
