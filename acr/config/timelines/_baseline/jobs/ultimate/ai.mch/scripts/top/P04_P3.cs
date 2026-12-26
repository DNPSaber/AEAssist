using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Machinist;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 104_071, 119_071);

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 严重错误（Magical/Raidwide/Lethal） · 策动 · 远敏90s团减", "[D3] P3 Critical Error (Magical Raidwide / Lethal) - Tactician - ranged 90s party mit")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 严重错误（Magical/Raidwide/Lethal） · 拆卸 · 额外团减/抬血", "[D3] P3 Critical Error (Magical Raidwide / Lethal) - Dismantle - extra utility")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}
