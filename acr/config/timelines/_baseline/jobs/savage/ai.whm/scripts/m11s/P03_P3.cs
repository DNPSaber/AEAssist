using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.WhiteMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    private const string CmdLiturgy = "mit.party.liturgy";

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 19312, 34312);
        plan.AllowBurstWindow("p3", 139312, 154312);
        plan.AllowBurstWindow("p3", 259312, 274312);
        plan.AllowBurstWindow("p3", 379312, 394312);

        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 举世无双的霸王 · 副位节制团减", "[H2] P3 One and Only - Alt Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 举世无双的霸王 · 全大赦", "[H1] P3 One and Only - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46124_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 火焰流 #1 · 水流幕给 ST", "[H1/H2] P3 Great Wall of Fire #1 - Aquaveil on ST")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 大火 #2 · 若礼仪之铃就绪则离体群抬覆盖连炸", "[H1] P3 Fearsome Fireball #2 - Liturgy of the Bell fallback if ready")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 大火 #2 · 副位全大赦", "[H2] P3 Fearsome Fireball #2 - Alt Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46134_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 夺命链 #1 · 水流幕给 ST", "[H1/H2] P3 Foregone Fatality #1 - Aquaveil on ST")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46134_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 夺命链 #2 · 神祝祷给 ST", "[H1/H2] P3 Foregone Fatality #2 - Divine Benison on ST")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_47760_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 绝命分断击 · 节制团减", "[H1] P3 Flatliner - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 重陨石 · 副位礼仪之铃兜底", "[H2] P3 Massive Meteor - Alt Liturgy of the Bell fallback if ready")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 重陨石 · 全大赦", "[H1] P3 Massive Meteor - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 天顶的主宰 #1 · 副位节制团减", "[H2] P3 Crown of Arcadia #1 - Alt Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 天顶的主宰 #1 · 节制团减", "[H1] P3 Crown of Arcadia #1 - Temperance")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46124_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 火焰流 #2 · 水流幕给 MT", "[H1/H2] P3 Great Wall of Fire #2 - Aquaveil on MT")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46086_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 天顶的主宰 #2 · 若礼仪之铃就绪则离体群抬保命", "[H1] P3 Crown of Arcadia #2 - Liturgy of the Bell fallback if ready")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p3_46164_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 融解轰击 #2 · 神祝祷给 MT", "[H1/H2] P3 Atomic Impact #2 - Divine Benison on MT")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46166_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 轰击 · 水流幕给 MT", "[H1/H2] P3 Cosmic Kiss - Aquaveil on MT")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P3 天顶的主宰 #3 · 全大赦", "[H1] P3 Crown of Arcadia #3 - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P3 天顶的主宰 #3 · 副位全大赦", "[H2] P3 Crown of Arcadia #3 - Alt Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_46174_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1, PartyPosition.H2)
            .Note("[H1/H2] P3 碎心踢 #2 · 神祝祷给 ST", "[H1/H2] P3 Heartbreak Kick #2 - Divine Benison on ST")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(CmdLiturgy);
    }
}
