using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Warrior;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58324);
        plan.AllowBurstWindow("p7", 58324, 73324);
        plan.AllowBurstWindow("p7", 92403, 100403);
        plan.AllowBurstWindow("p7", 152403, 160403);
        plan.AllowBurstWindow("p7", 178324, 193324);
        plan.AllowBurstWindow("p7", 212403, 220403);
        plan.AllowBurstWindow("p7", 272403, 280403);
        plan.AllowBurstWindow("p7", 298324, 313324);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 宇宙记忆（终极阶段开场致命AOE交雪仇）", "P7 Cosmo Memory (Magical Raidwide / Lethal) - Reprisal (party mitigation) [opener]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_32223_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 闪光风（开场双T平A死刑开原初的血气）", "P7 Flash Gale (Magical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal) [opener]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 宇宙龙炎（首轮分摊死刑开铁壁）", "P7 Cosmo Dive (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 宇宙龙炎（首轮分摊死刑补原初的血气）", "P7 Cosmo Dive (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 波动炮（首轮地火分摊致命AOE交雪仇）", "P7 Wave Cannon (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_32223_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 闪光风（二轮平A死刑开原初的血气）", "P7 Flash Gale (Magical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_32223_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 闪光风（三轮平A死刑开原初的血气）", "P7 Flash Gale (Magical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 宇宙龙炎（二轮致命全团AOE交雪仇）", "P7 Cosmo Dive (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_32223_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 闪光风（宇宙流星前平A开原初的血气）", "P7 Flash Gale (Magical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31670_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 魔数（首轮狂暴致命AOE交摆脱护盾）", "P7 Magic Number (Magical Raidwide / Lethal) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 魔数（二轮狂暴致命AOE交雪仇）", "P7 Magic Number (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 代码：＊能＊（狂暴收尾死刑开铁壁）", "P7 Run: ****mi* (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [finale]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 代码：＊能＊（狂暴收尾死刑补原初的血气）", "P7 Run: ****mi* (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [finale]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
