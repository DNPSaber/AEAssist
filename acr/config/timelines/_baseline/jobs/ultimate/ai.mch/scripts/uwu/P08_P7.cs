using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Machinist;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 32_840, 73_112);
        plan.AllowBurstWindow("p7", 73_112, 86_330);

        plan.OnMechanic("p7", "p7_11145_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 以太炸弹 · 策动", "[D3] Aetheroplasm - mit.party.tactician")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 究极 · 拆卸", "[D3] Ultima - mit.party.dismantle")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 以太波动 · 亲疏自行防击退", "[D3] Aetheric Boom - Arm's Length (anti-KB)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }
}
