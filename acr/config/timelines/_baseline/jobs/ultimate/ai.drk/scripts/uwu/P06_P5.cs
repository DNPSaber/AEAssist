using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.DarkKnight;

public sealed class P06_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82235, 97235);

        plan.OnMechanic("p5_11143_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 魔导核爆（开场全屏AOE交雪仇）", "P5 Tank Purge (Magical Raidwide / High) - Reprisal (party mitigation) [opener]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11129_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 吸附式以太炸弹（魔法死刑开弃明投暗）", "P5 Viscous Aetheroplasm (Magical Tankbuster / High) - Dark Mind (personal magic mitigation) [tank swap]")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11131_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 追踪射线（死刑光束开奉献）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11131_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P5 追踪射线（魔力充足时叠加黑盾）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_11289_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 火狱之锁（魔力充足时开启黑盾）", "P5 Infernal Fetters (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_11129_2", TimelineAnchor.Impact, leadMs: 6000, windowMs: 2000)
            .Note("P5 吸附式以太炸弹（提前开铁壁覆盖一运末尾连续死刑）", "P5 Viscous Aetheroplasm (Magical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11129_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 吸附式以太炸弹（叠加暗影墙覆盖高伤死刑）", "P5 Viscous Aetheroplasm (Magical Tankbuster / High) - Shadowed Vigil (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.shadow_wall")
            .RetryUntilWindowEnd()
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 寒风之啸（致命AOE交雪仇）", "P5 Mistral Shriek (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11131_2", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P5 追踪射线（一运末尾致命死刑开奉献）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [tank swap]")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_11131_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 追踪射线（魔力充足时叠加黑盾）", "P5 Homing Lasers (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_11130_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P5 引爆吸附式炸弹（魔法死刑开弃明投暗）", "P5 Viscous Aetheroplasm (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [tank swap]")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
