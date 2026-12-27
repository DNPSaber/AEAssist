using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Machinist;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1", "p1_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 回归重波动 (魔法全屏/致命) · 策动90s团减", "[D3] P1 Great Return to Nothing (Magical Raidwide/Lethal) - Tactician")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 深度冻结 (魔法2连全屏/致命) · 策动90s团减", "[D3] P1 Deep Freeze (Magical Raidwide/Lethal, 2 hits) - Tactician")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_50049_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 流星雨2 (魔法全屏/致命) · 武装解除10%团减", "[D3] P1 Meteorain 2 (Magical Raidwide/Lethal) - Dismantle")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}
