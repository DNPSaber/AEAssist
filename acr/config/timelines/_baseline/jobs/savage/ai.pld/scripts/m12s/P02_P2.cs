using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Paladin;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 34849, 49849);
        plan.AllowBurstWindow("p2", 94849, 102849);
        plan.AllowBurstWindow("p2", 154849, 169849);

        plan.OnMechanic("p2_46251_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("分裂灾变 (致命魔法死刑) - 守护者", "P2 Split Scourge (Magical Tankbuster / Lethal) - Guardian (major personal mitigation)")
            .UseCommand("mit.self.sentinel")
            .Confirm("sentinel", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46251_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("分裂灾变 (致命魔法死刑) - 圣盾阵叠减", "P2 Split Scourge (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("补天之手 (致命魔法全屏) - 神圣幕帘", "P2 The Fixer (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46237_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极饿伸展 (致命魔法全屏) - 雪仇", "P2 Ravenous Reach (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46232_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命灾变 (致命魔法死刑) - 铁壁", "P2 Mortal Slayer (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46232_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命灾变 (致命魔法死刑) - 圣盾阵叠减", "P2 Mortal Slayer (Magical Tankbuster / Lethal) - Holy Sheltron (personal mitigation) [2 hits]")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_46230_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命灾变 (高伤魔法死刑) - 神圣领域无敌", "P2 Mortal Slayer (Magical Tankbuster / High) - Hallowed Ground (invuln) [4 hits]")
            .UseCommand("mit.self.hallowed_ground");
        plan.OnMechanic("p2_46291_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (魔法平A) - 圣盾阵", "P2 Attack (Magical Tankbuster / Low) - Holy Sheltron (personal mitigation)")
            .UseCommand("mit.self.sheltron");
        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("喋血 (致命魔法全屏) - 雪仇", "P2 Slaughtershed (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_44489_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("喋血 (致命魔法全屏) - 神圣幕帘", "P2 Slaughtershed (Magical Raidwide / Lethal) - Divine Veil (party shield)")
            .UseCommand("mit.party.divine_veil")
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47559_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("追猎重击 (击退机制) - 亲疏自行防击退", "P2 Raptor Knuckles (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }
}
