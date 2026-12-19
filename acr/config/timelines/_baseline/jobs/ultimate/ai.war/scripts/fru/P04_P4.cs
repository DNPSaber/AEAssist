using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Warrior;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11808, 26808);
        plan.AllowBurstWindow("p4", 64068, 72068);
        plan.HoldBurstWindow("p4", 104891, 153733);
        plan.AllowBurstWindow("p4", 153733, 160516);
        plan.AllowBurstWindow("p4-end", 0, 8217);

        plan.OnMechanic("p4_40178_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 攻撃（双体开场高伤平A给搭档原初的闪光，避开摆脱互斥）", "P4 Attack (Magical Tankbuster / High) - Nascent Flash (co-tank mitigation) [opener, tank swap]")
            .UseCommand("mit.ally.nascent_flash")
            .Confirm("nascent-flash", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 真夜舞蹈（一运前致命死刑开原初的血气）", "P4 Somber Dance (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_40250_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 无尽顿悟（双体致命分摊AOE交雪仇）", "P4 Morn Afah (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_40241_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 圣龙气息（二运圣龙吐息死刑开铁壁）", "P4 Longing of the Lost (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart");
        plan.OnMechanic("p4_40241_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 圣龙气息（二运圣龙吐息死刑补原初的血气）", "P4 Longing of the Lost (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting");
        plan.OnMechanic("p4_40289_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 碎灵一击（二运中段开战栗抬血线）", "P4 Spirit Taker (Physical Tankbuster / Medium) - Thrill of Battle (max HP & healing boost)")
            .UseCommand("mit.self.thrill");
        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 神圣之翼（二运击退前开亲疏自行防击退）", "P4 Hallowed Wings (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p4_40248_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 死亡轮回（二运收尾连续分摊交摆脱护盾）", "P4 Akh Morn (Magical Multi-Hit / High) - Shake It Off (party shield) [finale, 4 hits]")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_40250_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 无尽顿悟（转场前致命AOE交雪仇）", "P4 Morn Afah (Magical Raidwide / Lethal) - Reprisal (party mitigation) [pre-intermission]")
            .UseCommand("mit.party.reprisal");
    }
}
