using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Ninja;

public sealed class P01_P1Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496u;
    private const uint TenChiJinStatusId = 1186u;
    private static readonly ActionCatalogKey FeintKey = new("feint");
    private static readonly ActionCatalogKey ShadeShiftKey = new("shade-shift");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "p1-end");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.HoldBurstWindow("p1-end", 0, 3_384);
        plan.AllowBurstWindow("p1-end", 3_384, 4_586);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 大功率波动炮P（Magical/Raidwide/High） · 牵制(魔法5% · 错峰条件触发)", "[D1] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Feint (5% Magical - conditional stagger)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p1_31503_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 大功率波动炮P（Magical/Raidwide/High） · 牵制(魔法5% · 错峰条件触发)", "[D2] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Feint (5% Magical - conditional stagger)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 大功率波动炮P（Magical/Raidwide/High） · 残影(避开结印)", "[D1] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Shade Shift (avoid Mudra)")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p1_31503_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 大功率波动炮P（Magical/Raidwide/High） · 残影(避开结印)", "[D2] P1 Condensed Wave Cannon Kyrios (Magical Raidwide / High) - Shade Shift (avoid Mudra)")
            .Poll(TryUseShadeShift);
    }

    private static bool TryUseFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId)
            || frame.HasPlayerStatus(TenChiJinStatusId)
            || !FrameQuery.HasAttackableTarget(in frame)
            || FrameQuery.ActionOffCooldown(in frame, FeintKey) != true)
            return false;
        ctx.InvokeCommand("mit.party.feint");
        return true;
    }

    private static bool TryUseShadeShift(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId)
            || frame.HasPlayerStatus(TenChiJinStatusId)
            || FrameQuery.ActionOffCooldown(in frame, ShadeShiftKey) != true)
            return false;
        ctx.InvokeCommand("mit.self.shade_shift");
        return true;
    }
}
