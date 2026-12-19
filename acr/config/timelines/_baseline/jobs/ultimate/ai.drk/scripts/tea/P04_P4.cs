using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.DarkKnight;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 83430);

        plan.OnMechanic("p4_19080_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 结晶破碎（魔力充足时开启黑盾）", "P4 Tetrashatter (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_18531_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 誓约神判（魔力充足时开启黑盾）", "P4 Plaint of Surety (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 神罚射线（魔法死刑开奉献）", "P4 Chastening Heat (Magical Tankbuster / Lethal) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P4 神罚射线（魔力充足时叠加黑盾）", "P4 Chastening Heat (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_19074_1", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P4 圣炎（提前开铁壁覆盖后续平A）", "P4 Divine Spear (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_19074_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 圣炎（魔法死刑叠加弃明投暗）", "P4 Divine Spear (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_18517_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 激光战轮（断绝击退前开亲疏自行）", "P4 Eye of the Chakram (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p4_18506_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 超级跳跃（上天阶段开暗影墙）", "P4 Super Jump (Physical Tankbuster / Low) - Shadowed Vigil (major personal mitigation)")
            .UseCommand("mit.self.shadow_wall");
        plan.OnMechanic("p4_18535_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 罪恶感（魔力充足时开启黑盾）", "P4 Repentance (Magical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_19025_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 净化射线（断绝结束魔法AOE交暗黑布道）", "P4 Incinerating Heat (Magical Raidwide / High) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary");
        plan.OnMechanic("p4_18812_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 攻击（平A开奉献）", "P4 Attack (Physical Tankbuster / Low) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 百万神圣（连续致命AOE交雪仇覆盖两波）", "P4 Mega Holy (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_18812_6", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 攻击（魔力充足时开启黑盾）", "P4 Attack (Physical Tankbuster / Low) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
