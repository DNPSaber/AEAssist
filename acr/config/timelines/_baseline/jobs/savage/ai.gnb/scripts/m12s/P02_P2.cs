using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Gunbreaker;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 34849, 49849);
        plan.AllowBurstWindow("p2", 94849, 102849);
        plan.AllowBurstWindow("p2", 154849, 169849);

        plan.OnMechanic("p2_46251_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("分裂灾变 (死刑魔法/致死) · 铁壁减伤", "P2 Split Scourge (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46251_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("分裂灾变 (死刑魔法/致死) · 刚玉之心", "P2 Split Scourge (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("补天之手 (全屏魔法/致死) · 雪仇团减", "P2 The Fixer (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46237_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极饿伸展 (全屏魔法/致死) · 光之心魔法团减", "P2 Ravenous Reach (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46230_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("致命灾变 (死刑魔法/高伤) · 极光续命", "P2 Mortal Slayer (Magical Tankbuster / High) - Aurora (regen) [4 hits]")
            .UseCommand("mit.self.aurora")
            .RetryUntilWindowEnd()
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46232_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("致命灾变 (死刑魔法/致死) · 铁壁减伤", "P2 Mortal Slayer (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46232_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命灾变 (死刑魔法/致死) · 刚玉之心", "P2 Mortal Slayer (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46230_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命灾变 (死刑魔法/高伤) · 大星云减伤", "P2 Mortal Slayer (Magical Tankbuster / High) - Great Nebula (major personal mitigation) [4 hits]")
            .UseCommand("mit.self.nebula")
            .RetryUntilWindowEnd()
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("喋血 (全屏魔法/致死) · 雪仇团减", "P2 Slaughtershed (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_44489_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("喋血 (全屏魔法/致死) · 光之心魔法团减", "P2 Slaughtershed (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .RetryUntilWindowEnd()
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47559_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("追猎重击 (击退物理/中伤) · 亲疏自行防击退", "P2 Raptor Knuckles (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }
}
