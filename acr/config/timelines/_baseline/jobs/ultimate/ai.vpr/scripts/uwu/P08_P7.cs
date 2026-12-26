using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Viper;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 32_840, 73_112);
        plan.AllowBurstWindow("p7", 73_112, 86_330);

        plan.OnMechanic("p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("[D1/D2] 以太波动 · 亲疏自行防击退", "[D1/D2] Aetheric Boom - Arm's Length (anti-KB)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }
}
