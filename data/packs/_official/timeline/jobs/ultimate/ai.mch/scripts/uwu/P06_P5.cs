using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Machinist;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82_235, 97_235);

        plan.OnMechanic("p5", "p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 寒风之啸 · 策动", "[D3] Mistral Shriek - mit.party.tactician")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5", "p5_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 魔导核爆 · 拆卸", "[D3] Tank Purge - mit.party.dismantle")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd();
    }
}
