using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Samurai;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 14607, 22607);
        plan.AllowBurstWindow("p4", 74607, 89607);
        plan.AllowBurstWindow("p4", 134607, 142607);
        plan.AllowBurstWindow("p4", 194607, 209607);

        plan.OnMechanic("p4_45956_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("全场AOE · 魅亡之音 (Raidwide/Magical/High) - 天眼通", "P4 Killer Voice (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45956_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("全场AOE · 魅亡之音 (Raidwide/Magical/High) - 天眼通", "P4 Killer Voice (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45926_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("全场AOE · 施虐的尖啸 (Raidwide/Magical/High) - 天眼通", "P4 Sadistic Screech (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_48039_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/Low) - 牵制", "P4 Attack (Physical Tankbuster / Low) - Feint (party physical mitigation) [3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45936_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命AOE · 致命的闭幕曲 (Raidwide/Magical/Lethal) - 天眼通", "P4 Finale Fatale (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45982_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("分散AOE · 音速流散 (Raidwide/Magical/High) - 天眼通", "P4 Ultrasonic Spread (Magical Raidwide / High) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45983_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("分摊AOE · 音速集聚 (Raidwide/Magical/High) - 天眼通", "P4 Ultrasonic Amp (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45985_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("连续AOE · 血锁牢狱 (Raidwide/Magical/High) - 天眼通", "P4 Bloody Bondage (Magical Raidwide / High) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45987_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("终盘死刑 · 爆炸 (TankBuster/Magical/High) - 天眼通", "P4 Explosion (Magical Tankbuster / High) - Tengentsu (personal mitigation) [finale]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_48039_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("终盘物理死刑 · 攻击 (TankBuster/Physical/Low) - 牵制", "P4 Attack (Physical Tankbuster / Low) - Feint (party physical mitigation) [finale]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
