using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Samurai;

public sealed class P06_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey FeintKey = new("feint");

    private static readonly ActionCatalogKey TengentsuKey = new("third-eye");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 19301, 24605);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 牵制(魔法5% · 错峰条件触发)", "[D1] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Feint (5% Magical - conditional stagger)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 心眼(Lv90)", "[D1] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Third Eye (Lv90)")
            .Poll(TryTengentsu);

        plan.OnMechanic("p5_31624_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P5-D 代码：＊能＊（德尔塔）（Magical/Raidwide/Lethal） · 心眼(Lv90)", "[D2] P5-D Run: ****mi* (Delta Version) (Magical Raidwide / Lethal) - Third Eye (Lv90)")
            .Poll(TryTengentsu);
    }

    private static bool TryUseFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!FrameQuery.HasAttackableTarget(in frame)
            || FrameQuery.ActionOffCooldown(in frame, FeintKey) != true)
            return false;
        ctx.InvokeCommand("mit.party.feint");
        return true;
    }

    private static bool TryTengentsu(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionOffCooldown(in frame, TengentsuKey) != true)
            return false;
        ctx.InvokeCommand("mit.self.tengentsu");
        return true;
    }
}
