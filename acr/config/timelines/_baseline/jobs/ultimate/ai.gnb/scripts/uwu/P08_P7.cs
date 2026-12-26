using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Gunbreaker;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 32_840, 73_112);
        plan.AllowBurstWindow("p7", 73_112, 86_330);

        plan.OnMechanic("p7", "p7_11101_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 烈焰碎击 · 雪仇", "[MT] Flaming Crush - Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7", "p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 究极 · 光之心", "[MT] Ultima - mit.party.heart_of_light")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7", "p7_11075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 羽枪 · 星云", "[ST] Featherlance - mit.self.nebula")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7", "p7_11075_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 羽枪 · 刚玉/石之心 (Lv82+)", "[ST] Featherlance - mit.self.heart_of_corundum (Lv82+)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7", "p7_11075_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 羽枪 · 刚玉/石之心支援搭档 (Lv82+)", "[MT] Featherlance - mit.ally.heart_of_corundum on cotank (Lv82+)")
            .UseCommand("mit.ally.heart_of_corundum", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7", "p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 以太波动 · 亲疏自行防击退", "[MT] Aetheric Boom - Arm's Length (anti-KB)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7", "p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 以太波动 · 亲疏自行防击退", "[ST] Aetheric Boom - Arm's Length (anti-KB)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }
}
