using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.DarkKnight;

public sealed class P05_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73898, 88898);
        plan.AllowBurstWindow("p4", 133898, 141898);
        plan.AllowBurstWindow("p4", 193898, 208898);
        plan.AllowBurstWindow("p4", 253898, 261898);

        plan.OnMechanic("p4_49744_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (平A死刑/物理) · 至黑之夜", "P4 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [4 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_47858_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("双Boss全屏AOE (魔法) · 雪仇", "P4 _rsv_47858_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_49744_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (平A死刑/物理) · 至黑之夜", "P4 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [6 hits]")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("死刑1 (魔法) · 奉献", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("死刑1 (魔法) · 至黑之夜", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_47884_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("死刑2 (魔法) · 铁壁", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47884_2", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("死刑2 (魔法) · 弃明投暗", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47861_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("强化死刑 (魔法) · 暗影墙", "P4 _rsv_47861_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Shadowed Vigil (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47861_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("强化死刑 (魔法) · 至黑之夜", "P4 _rsv_47861_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p4_49746_9", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (平A死刑/物理) · 至黑之夜", "P4 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("多段AOE (魔法) · 雪仇", "P4 _rsv_47864_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Reprisal (party mitigation) [8 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("死刑3 (魔法) · 至黑之夜", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("死刑3 (魔法) · 行尸走肉", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Living Dead (invuln)")
            .UseCommand("mit.self.living_dead");
        plan.OnMechanic("p4_47884_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("死刑4 (魔法) · 奉献", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_49744_10", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (平A死刑/物理) · 至黑之夜", "P4 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [3 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_47850_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("双Boss全屏大AOE (魔法) · 暗黑布道", "P4 _rsv_47850_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_49746_15", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (平A死刑/物理) · 至黑之夜", "P4 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("死刑7 (魔法) · 弃明投暗", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("死刑7 (魔法) · 至黑之夜", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_47884_8", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("死刑8 (魔法) · 铁壁", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("多段AOE (魔法) · 雪仇", "P4 _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Reprisal (party mitigation) [3 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("死刑9 (魔法) · 奉献", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("死刑9 (魔法) · 至黑之夜", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_47884_10", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("死刑10 (魔法) · 暗影墙", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Shadowed Vigil (major personal mitigation)")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_49744_17", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (平A死刑/物理) · 至黑之夜", "P4 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("强化魔法死刑 (魔法) · 弃明投暗", "P4 _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("强化魔法死刑 (魔法) · 至黑之夜", "P4 _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p4_47856_1", TimelineAnchor.Impact, leadMs: 9000, windowMs: 2000)
            .Note("终盘连击死刑 (魔法) · 提前开启铁壁", "P4 _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [finale]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47856_1", TimelineAnchor.Impact, leadMs: 6000, windowMs: 2000)
            .Note("终盘连击死刑 (魔法) · 奉献", "P4 _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [finale]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47875_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("终盘全屏AOE (魔法) · 雪仇", "P4 _rsv_47875_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Reprisal (party mitigation) [finale]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47856_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("终盘连击死刑2 (魔法) · 至黑之夜", "P4 _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [finale]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_47856_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("终盘连击全屏AOE (魔法) · 暗黑布道兼顾后续AOE", "P4 _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation) [finale, 2 hits]")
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
