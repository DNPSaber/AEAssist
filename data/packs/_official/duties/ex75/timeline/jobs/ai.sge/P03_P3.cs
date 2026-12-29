using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Sage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 13125);
        plan.AllowBurstWindow("p3", 113125, 133125);

        plan.OnMechanic("p3", "p3_50030_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 无光的世界 (魔法8连/中伤) · 泛输血全队多层盾", "[H2] P3 Lightless World (Magical MultiHit/Med, 8 hits) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 至高无上1 (魔法全屏/高伤) · 坚角清汁10%团减", "[H2] P3 Almagest 1 (Magical Raidwide/High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50046_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 暗影神圣 (魔法2连全屏/高伤) · 整体论群盾+10%团减", "[H2] P3 Shrouded Holy (Magical Raidwide/High, 2 hits) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 回归重波动 (魔法全屏/致命) · 坚角清汁10%团减", "[H2] P3 Great Return to Nothing (Magical Raidwide/Lethal) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50048_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 零次元 (魔法3连/高伤) · 智慧之爱增疗HoT", "[H2] P3 Dimension Zero (Magical MultiHit/High, 3 hits) - Philosophia")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 核心熔毁 (魔法8连分摊/高伤) · 坚角清汁10%团减", "[H2] P3 Meltdown (Magical MultiHit/High, 8 hits) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50006_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 爆炸1 (魔法3连/高伤) · 泛输血全队多层盾", "[H2] P3 Burst 1 (Magical MultiHit/High, 3 hits) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49972_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 至高无上2 (魔法全屏/高伤) · 坚角清汁10%团减", "[H2] P3 Almagest 2 (Magical Raidwide/High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50030_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 无光的世界 (魔法8连/中伤) · 坚角清汁10%团减", "[H1] P3 Lightless World (Magical MultiHit/Med, 8 hits) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_49972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 至高无上1 (魔法全屏/高伤) · 整体论群盾+10%团减", "[H1] P3 Almagest 1 (Magical Raidwide/High) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50046_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 暗影神圣 (魔法2连全屏/高伤) · 坚角清汁10%团减", "[H1] P3 Shrouded Holy (Magical Raidwide/High, 2 hits) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 回归重波动 (魔法全屏/致命) · 泛输血全队多层盾", "[H1] P3 Great Return to Nothing (Magical Raidwide/Lethal) - Panhaima")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_50042_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 核心熔毁 (魔法8连分摊/高伤) · 智慧之爱增疗HoT", "[H1] P3 Meltdown (Magical MultiHit/High, 8 hits) - Philosophia")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50006_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 爆炸2 (魔法4连/高伤) · 整体论群盾+10%团减", "[H1] P3 Burst 2 (Magical MultiHit/High, 4 hits) - Holos")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_49972_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 至高无上2 (魔法全屏/高伤) · 坚角清汁10%团减", "[H1] P3 Almagest 2 (Magical Raidwide/High) - Kerachole")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 强爆炸1 (魔法双T死刑/中伤) · 输血单盾(MT)", "[H1] P3 Violent Burst 1 (Magical TB/Med, 2 hits) - Haima (MT)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50007_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 强爆炸2 (魔法双T死刑/中伤) · 白牛清汁10%单减(MT)", "[H1] P3 Violent Burst 2 (Magical TB/Med, 2 hits) - Taurochole (MT)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50007_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 强爆炸1 (魔法双T死刑/中伤) · 输血单盾(ST)", "[H2] P3 Violent Burst 1 (Magical TB/Med, 2 hits) - Haima (ST)")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3", "p3_50007_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 强爆炸2 (魔法双T死刑/中伤) · 白牛清汁10%单减(ST)", "[H2] P3 Violent Burst 2 (Magical TB/Med, 2 hits) - Taurochole (ST)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
    }
}
