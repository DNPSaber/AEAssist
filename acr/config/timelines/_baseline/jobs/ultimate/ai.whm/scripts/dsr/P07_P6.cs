using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.WhiteMage;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TemperanceKey = new("temperance");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31927, 46927);
        plan.AllowBurstWindow("p6", 151927, 166927);

        plan.OnMechanic("p6_27970_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 双龙无尽轮回1（全屏致命AOE交全大赦）", "P6 Akh Afah (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p6_27953_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 灭杀的誓言（传毒期死刑交神祝祷）", "P6 Mortal Vow (Magical Tankbuster / Medium) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 交错吐息（双龙致命死刑交水流幕）", "P6 Staggering Breath (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p6_27970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 双龙无尽轮回2（全屏致命AOE交节制）", "P6 Akh Afah (Magical Raidwide / Lethal) - Temperance if ready")
            .Run(TryUseTemperanceIfReady);
        plan.OnMechanic("p6_27945_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 神圣之羽（致命死刑交神祝祷）", "P6 Hallowed Plume (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p6_27946_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 真龙爪击（冰火俯冲前死刑交水流幕）", "P6 Wyrmclaw (Physical Tankbuster / Low) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p6_27967_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 圣力俯冲（双龙俯冲致命AOE交全大赦）", "P6 Cauterize (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p6_29752_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 异史终结（转P7致命AOE交全大赦）", "P6 Alternative End (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
    }

    private static void TryUseTemperanceIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(frame, TemperanceKey) is { IsUnlocked: true, IsOffCooldown: true })
            ctx.InvokeCommand("mit.party.temperance");
    }
}
