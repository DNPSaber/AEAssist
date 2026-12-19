using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Warrior;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.HoldBurstWindow("p1", 125000, 132344);
        plan.HoldBurstWindow("wind-end", 0, 6331);

        plan.OnMechanic("p1_11074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 寒风之歌（开场致命AOE交雪仇）", "P1 Mistral Song (Magical Raidwide / Lethal) - Reprisal (party mitigation) [opener]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11088_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 下行突风（双重死刑开死斗硬吃）", "P1 Downburst (Physical Tankbuster / Medium) - Holmgang (invuln)")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p1_11077_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 气旋（高伤死刑开原初的直觉）", "P1 Cyclone (Magical Tankbuster / High) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11077_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 气旋（上天落地高伤死刑开铁壁）", "P1 Cyclone (Magical Tankbuster / High) - Rampart (20% personal mitigation) [post-retarget]")
            .UseCommand("mit.self.rampart");
        plan.OnMechanic("p1_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 寒风之啸（高伤全团AOE交摆脱护盾）", "P1 Mistral Shriek (Magical Raidwide / High) - Shake It Off (party shield)")
            .UseCommand("mit.party.shake_it_off")
            .Confirm("shake-it-off", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 大气爆发（觉醒致命AOE交雪仇）", "P1 Aerial Blast (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11088_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 下行突风（转场前高伤死刑开原初的直觉）", "P1 Downburst (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [pre-intermission]")
            .UseCommand("mit.self.bloodwhetting");
    }
}
