using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Gunbreaker;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58_324);
        plan.AllowBurstWindow("p7", 58_324, 73_324);
        plan.AllowBurstWindow("p7", 92_403, 100_403);
        plan.AllowBurstWindow("p7", 152_403, 160_403);
        plan.AllowBurstWindow("p7", 178_324, 193_324);
        plan.AllowBurstWindow("p7", 212_403, 220_403);
        plan.AllowBurstWindow("p7", 272_403, 280_403);
        plan.AllowBurstWindow("p7", 298_324, 313_324);

        plan.OnMechanic("p7", "p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 宇宙记忆（开场致命AOE交雪仇）", "P7 Cosmo Memory (Magical Raidwide / Lethal) - Reprisal (party mitigation) [opener]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_32223_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 闪光风 #1（双T平A死刑交石之心）", "P7 Flash Gale (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31655_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("P7 宇宙龙炎 #1（致命魔法死刑交星云）", "P7 Cosmo Dive (Magical Tankbuster / Lethal) - Great Nebula (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31655_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P7 宇宙龙炎 #1（致命魔法死刑叠极光抬血）", "P7 Cosmo Dive (Magical Tankbuster / Lethal) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31656_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 宇宙龙炎 #1（全团魔法分摊交光之心）", "P7 Cosmo Dive (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31655_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P7 宇宙龙炎 #1（致命魔法死刑叠石之心）", "P7 Cosmo Dive (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_32223_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 闪光风 #2（龙炎后平A高压交铁壁）", "P7 Flash Gale (Magical Tankbuster / Low) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31658_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 波动炮 #1（致命全屏AOE交雪仇）", "P7 Wave Cannon (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_32223_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 闪光风 #3（平A死刑交石之心）", "P7 Flash Gale (Magical Tankbuster / Medium) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_32223_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 闪光风 #4（平A死刑交石之心）", "P7 Flash Gale (Magical Tankbuster / Medium) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 宇宙龙炎 #2（全团分摊交雪仇）", "P7 Cosmo Dive (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_32223_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 闪光风 #5（平A死刑交石之心）", "P7 Flash Gale (Magical Tankbuster / Medium) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31670_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 魔数 #1（塔后致命魔法AOE交光之心）", "P7 Magic Number (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31670_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 魔数 #2（连击致命AOE交雪仇）", "P7 Magic Number (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31648_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("P7 代码：＊能＊（狂暴前致命魔法死刑交星云）", "P7 Run: ****mi* (Magical Tankbuster / Lethal) - Great Nebula (major personal mitigation)")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31648_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P7 代码：＊能＊（狂暴前致命魔法死刑叠铁壁）", "P7 Run: ****mi* (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31648_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 代码：＊能＊（狂暴前致命魔法死刑叠极光抬血）", "P7 Run: ****mi* (Magical Tankbuster / Lethal) - Aurora (regen)")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31648_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P7 代码：＊能＊（狂暴前致命魔法死刑叠石之心）", "P7 Run: ****mi* (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
