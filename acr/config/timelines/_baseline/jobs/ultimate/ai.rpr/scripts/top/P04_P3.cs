using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Reaper;

public sealed class P04_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey FeintKey = new("feint");

    private static readonly ActionCatalogKey ArcaneCrestKey = new("arcane-crest");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 0, 4_071);
        plan.AllowBurstWindow("p3", 41_977, 49_977);
        plan.AllowBurstWindow("p3", 104_071, 124_071);

        plan.OnMechanic("p3_31573_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 你好，世界（Magical/Raidwide/Lethal） · 牵制(魔法5% · 错峰条件触发)", "[D2] P3 Hello, World (Magical Raidwide / Lethal) - Feint (5% Magical - conditional stagger)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 严重错误（Magical/Raidwide/Lethal） · 牵制(魔法5% · 错峰条件触发)", "[D1] P3 Critical Error (Magical Raidwide / Lethal) - Feint (5% Magical - conditional stagger)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p3_31573_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 你好，世界（Magical/Raidwide/Lethal） · 神秘纹", "[D1] P3 Hello, World (Magical Raidwide / Lethal) - Arcane Crest")
            .Poll(TryArcaneCrest);

        plan.OnMechanic("p3_31573_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 你好，世界（Magical/Raidwide/Lethal） · 神秘纹", "[D2] P3 Hello, World (Magical Raidwide / Lethal) - Arcane Crest")
            .Poll(TryArcaneCrest);

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 严重错误（Magical/Raidwide/Lethal） · 神秘纹", "[D1] P3 Critical Error (Magical Raidwide / Lethal) - Arcane Crest")
            .Poll(TryArcaneCrest);

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 严重错误（Magical/Raidwide/Lethal） · 神秘纹", "[D2] P3 Critical Error (Magical Raidwide / Lethal) - Arcane Crest")
            .Poll(TryArcaneCrest);
    }

    private static bool TryUseFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!FrameQuery.HasAttackableTarget(in frame)
            || FrameQuery.ActionOffCooldown(in frame, FeintKey) != true)
            return false;
        ctx.InvokeCommand("mit.party.feint");
        return true;
    }

    private static bool TryArcaneCrest(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionOffCooldown(in frame, ArcaneCrestKey) != true)
            return false;
        ctx.InvokeCommand("mit.self.arcane_crest");
        return true;
    }
}
