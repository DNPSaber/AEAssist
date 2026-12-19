using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.DarkKnight;

public sealed class P03_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53172, 68172);
        plan.AllowBurstWindow("p3", 105432, 113432);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 时间压缩·绝（开场致命AOE交暗黑布道）", "P3 Ultimate Relativity (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation) [opener]")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40276_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 黑暗爆炎（死刑开奉献）", "P3 Dark Fire III (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40276_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 黑暗爆炎（魔力充足时叠加黑盾）", "P3 Dark Fire III (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_40277_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 黑暗神圣（压缩结束致命AOE交雪仇）", "P3 Unholy Darkness (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40235_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 罪熔毁（魔力充足时开启黑盾）", "P3 Sinbound Meltdown (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_40278_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 暗影之眼（必要时交行尸走肉）", "P3 Shadoweye (Magical Tankbuster / Low) - Living Dead (invuln)")
            .UseCommand("mit.self.living_dead");
        plan.OnMechanic("p3_40264_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("P3 攻击（提前开铁壁覆盖二运前平A）", "P3 Attack (Magical Tankbuster / Medium) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40282_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 脉冲星震波（第1次震波致命魔法AOE开弃明投暗自保）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 黑色光环（物理死刑魔力充足时开启黑盾）", "P3 Black Halo (Physical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_40264_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击（开暗影墙覆盖后续平A）", "P3 Attack (Magical Tankbuster / Medium) - Shadowed Vigil (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40289_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 碎灵一击（魔力充足时开启黑盾）", "P3 Spirit Taker (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_40182_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 暗夜舞蹈（引导跳跃死刑开奉献）", "P3 Darkest Dance (Physical Tankbuster / Lethal) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40182_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 暗夜舞蹈（魔力充足时叠加黑盾）", "P3 Darkest Dance (Physical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 脉冲星震波（第2次致命AOE交雪仇）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40264_8", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 攻击（魔法平A开弃明投暗）", "P3 Attack (Magical Tankbuster / Medium) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40335_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 记忆终结（转P4致命AOE交暗黑布道）", "P3 Memory's End (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
