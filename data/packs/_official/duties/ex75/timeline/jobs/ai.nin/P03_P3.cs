using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Ninja;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 20000);
        plan.AllowBurstWindow("p3", 55000, 75000);
        plan.AllowBurstWindow("p3", 115000, 140000);
        plan.AllowBurstWindow("p3", 173125, 183095);

        plan.OnMechanic("p3", "p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 回归重波动 (魔法全屏/致命) · 牵制(条件5%魔减,D1错峰)", "[D1] P3 Great Return to Nothing (Magical Raidwide/Lethal) - Feint (conditional 5% magic mit, D1 staggered)")
            .Run(TryFeint);
        plan.OnMechanic("p3", "p3_50030_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 无光的世界 (魔法8连/中伤) · 牵制(条件5%魔减,D2错峰)", "[D2] P3 Lightless World (Magical MultiHit/Med, 8 hits) - Feint (conditional 5% magic mit, D2 staggered)")
            .Run(TryFeint);
        plan.OnMechanic("p3", "p3_49972_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 至高无上2 (魔法全屏/高伤) · 牵制(条件5%魔减,D2错峰)", "[D2] P3 Almagest 2 (Magical Raidwide/High) - Feint (conditional 5% magic mit, D2 staggered)")
            .Run(TryFeint);
        plan.OnMechanic("p3", "p3_49972_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 至高无上1 (魔法全屏/高伤) · 残影个人护盾", "[D1/D2] P3 Almagest 1 (Magical Raidwide/High) - Shade Shift")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50006_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 爆炸1 (魔法3连/高伤) · 残影个人护盾", "[D1/D2] P3 Burst 1 (Magical MultiHit/High, 3 hits) - Shade Shift")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.feint");
    }
}
