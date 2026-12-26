using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Ninja;

public sealed class P04_P4Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496u;
    private const uint TenChiJinStatusId = 1186u;
    private static readonly ActionCatalogKey FeintKey = new("feint");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11_808, 26_808);
        plan.AllowBurstWindow("p4", 64_068, 72_068);
        plan.HoldBurstWindow("p4", 104_891, 153_733);
        plan.AllowBurstWindow("p4", 153_733, 160_516);

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P4 真夜舞蹈（Physical/TankBuster/Lethal）· 牵制 · 错峰牵制(物理)", "[D1] P4 Somber Dance (Physical TankBuster / Lethal) - Feint - staggered Feint (Physical)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P4 神圣之翼（Magical/Raidwide/Medium）· 防击退 · 时间结晶风击退可选防击退（按团队L形/正攻时机微调）", "[D1] P4 Hallowed Wings (Magical Raidwide / Medium) - Anti-KB - Optional CT wind knockback immunity (adjust per strat timing)")
            .Poll(TryUseAntiKb);

        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P4 神圣之翼（Magical/Raidwide/Medium）· 防击退 · 时间结晶风击退可选防击退（按团队L形/正攻时机微调）", "[D2] P4 Hallowed Wings (Magical Raidwide / Medium) - Anti-KB - Optional CT wind knockback immunity (adjust per strat timing)")
            .Poll(TryUseAntiKb);

        plan.OnMechanic("p4_40332_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P4 神圣之翼（Magical/Raidwide/Lethal）· 残影", "[D1] P4 Hallowed Wings (Magical Raidwide / Lethal) - Shade Shift")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p4_40332_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P4 神圣之翼（Magical/Raidwide/Lethal）· 残影", "[D2] P4 Hallowed Wings (Magical Raidwide / Lethal) - Shade Shift")
            .Poll(TryUseShadeShift);
    }

    private static bool TryUseFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId)
            || frame.HasPlayerStatus(TenChiJinStatusId)
            || !FrameQuery.HasAttackableTarget(in frame)
            || FrameQuery.ActionOffCooldown(in frame, FeintKey) != true)
        {
            return false;
        }

        ctx.InvokeCommand("mit.party.feint");
        return true;
    }

    private static bool TryUseShadeShift(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId) || frame.HasPlayerStatus(TenChiJinStatusId))
            return false;

        ctx.InvokeCommand("mit.self.shade_shift");
        return true;
    }

    private static bool TryUseAntiKb(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId) || frame.HasPlayerStatus(TenChiJinStatusId))
            return false;

        ctx.InvokeCommand("util.anti_kb");
        return true;
    }
}
