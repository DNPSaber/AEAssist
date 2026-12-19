using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Sage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53172, 73172);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 时间压缩·绝（一运致命AOE交坚角清汁）", "P3 Ultimate Relativity (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_40277_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 黑暗神圣（一运分摊连击交泛输血）", "P3 Unholy Darkness (Magical Raidwide / High) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40276_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 黑暗爆炎（一运分散点名交白牛清汁）", "P3 Dark Fire III (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_40277_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 黑暗神圣（一运末尾分摊致命AOE交整体论）", "P3 Unholy Darkness (Magical Raidwide / Lethal) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos")
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40264_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击（脉冲星前普攻死刑交输血）", "P3 Attack (Magical Tankbuster / Medium) - Haima (multi-stack single-target shield)")
            .UseCommand("mit.ally.haima")
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40282_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 脉冲星震波（第1次脉冲星致命AOE交坚角清汁）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 黑色光环（换坦致命死刑交白牛清汁）", "P3 Black Halo (Physical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_40182_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 暗夜舞蹈（二运引导致命死刑交白牛清汁）", "P3 Darkest Dance (Physical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 脉冲星震波（第2次脉冲星致命AOE交坚角清汁）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_40335_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 记忆终结（进P4转场致命AOE交泛输血）", "P3 Memory's End (Magical Raidwide / Lethal) - Panhaima (party multi-stack shield) [intermission]")
            .UseCommand("mit.party.panhaima")
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
    }
}
