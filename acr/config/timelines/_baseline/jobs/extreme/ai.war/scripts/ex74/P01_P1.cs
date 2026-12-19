using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Warrior;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 67148);

        plan.OnMechanic("p1_45716_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("开场平A三连击 (TankBuster/Low) - 原初的血气覆盾减伤", "P1 unknown_b294 (Magical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal) [opener, 3 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45716_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("急行前平A (TankBuster/Low) - 战栗抬升血线", "P1 unknown_b294 (Magical Tankbuster / Low) - Thrill of Battle (max HP & healing boost)")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45670_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("超增压急行 (Knockback/Medium) - 亲疏自行防击退", "P1 Dead Man's Express (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45716_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("抽雾前平A (TankBuster/Low) - 原初的血气自保", "P1 unknown_b294 (Magical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无控急行 (Raidwide/Lethal) - 上天前雪仇团减", "P1 Unlimited Express (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45716_6", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("落地后平A三连击 (TankBuster/Low) - 原初的血气回血减伤", "P1 unknown_b294 (Magical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal) [post-retarget, 3 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
