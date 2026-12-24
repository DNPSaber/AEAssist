using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.HoldBurstWindow("p1", 125000, 132344);
        plan.HoldBurstWindow("wind-end", 0, 6331);

        plan.OnMechanic("p1_11074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 寒风之歌（起手致命AOE交坚角清汁）", "P1 Mistral Song (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen) [opener]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_11077_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 气旋（高伤死刑交白牛清汁）", "P1 Cyclone (Magical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_11077_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 气旋（上天死刑交输血）", "P1 Cyclone (Magical Tankbuster / High) - Haima (multi-stack single-target shield)")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 寒风之啸（高伤AOE交坚角清汁）", "P1 Mistral Shriek (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_11080_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 烈风刃（连续烈风刃与超级气旋交泛输血）", "P1 Friction (Magical Raidwide / High) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 大气爆发（觉醒致命AOE交坚角清汁）", "P1 Aerial Blast (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_11083_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 寒风之歌（高伤AOE交整体论）", "P1 Mistral Song (Magical Raidwide / High) - Holos (party heal, shield & 10% mitigation) [2 hits]")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11088_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 下行突风（慢轴高伤死刑交白牛清汁）", "P1 Downburst (Physical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_11189_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 超级气旋（慢轴高伤AOE交坚角清汁）", "P1 Super Cyclone (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
    }
}
