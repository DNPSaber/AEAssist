using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs;

/// <summary>
/// 定时爆发增伤窗口事实：各职业的定时爆发技与对应的玩家侧定时增伤状态。
/// 职业事实归本层统一维护，Automation 层只按 JobId 查询。
/// 常驻维护增益（战士战场风暴、武士风月、龙骑巨龙冲刺等）与减伤姿态（青魔超力守护等）不是定时爆发窗，不收录；
/// 目标侧易伤（忍者夺命之术等）不是玩家增伤窗口，也不收录。
/// </summary>
public static class BurstWindowFacts
{
    /// <summary>职业的爆发窗口事实：<see cref="BurstActionId"/> 是定时爆发技，<see cref="BurstStatusIds"/> 是对应增伤状态。</summary>
    public readonly record struct BurstWindow(uint BurstActionId, ReadOnlyMemory<uint> BurstStatusIds);

    private static readonly IReadOnlyDictionary<JobId, BurstWindow> Facts = new Dictionary<JobId, BurstWindow>
    {
        [JobId.Paladin] = new(Paladin.PaladinActions.FightOrFlight.CanonicalId,
            new uint[] { Paladin.PaladinJobFacts.FightOrFlightStatus }),
        [JobId.Gunbreaker] = new(Gunbreaker.GunbreakerActions.NoMercy.CanonicalId,
            new uint[] { Gunbreaker.GunbreakerJobFacts.NoMercyStatus }),
        [JobId.Monk] = new(Monk.MonkActions.RiddleOfFire.CanonicalId,
            new uint[] { Monk.MonkJobFacts.RiddleOfFireStatus, Monk.MonkJobFacts.BrotherhoodStatus }),
        [JobId.Dragoon] = new(Dragoon.DragoonActions.LanceCharge.CanonicalId,
            new uint[] { Dragoon.DragoonJobFacts.LanceChargeStatus, Dragoon.DragoonJobFacts.BattleLitanyStatus }),
        [JobId.Reaper] = new(Reaper.ReaperActions.ArcaneCircle.CanonicalId,
            new uint[] { Reaper.ReaperJobFacts.ArcaneCircleStatus }),
        [JobId.Bard] = new(Bard.BardActionIds.RagingStrikes,
            new uint[] { Bard.BardJobStatusIds.RagingStrikes, Bard.BardJobStatusIds.RadiantFinale }),
        [JobId.Dancer] = new(Dancer.DancerActions.TechnicalStep.CanonicalId,
            new uint[] { Dancer.DancerJobFacts.TechnicalFinishStatus, Dancer.DancerJobFacts.DevilmentStatus }),
        [JobId.Summoner] = new(Summoner.SummonerActions.SearingLight.CanonicalId,
            new uint[] { Summoner.SummonerJobFacts.SearingLightStatus }),
        [JobId.RedMage] = new(RedMage.RedMageActions.Embolden.CanonicalId,
            new uint[] { RedMage.RedMageJobFacts.EmboldenSelfStatus, RedMage.RedMageJobFacts.EmboldenPartyStatus }),
        [JobId.Pictomancer] = new(Pictomancer.PictomancerActions.StarryMuse.CanonicalId,
            new uint[] { Pictomancer.PictomancerJobFacts.Starry }),
        [JobId.Astrologian] = new(Astrologian.AstrologianActions.Divination.CanonicalId,
            new uint[] { Astrologian.AstrologianJobFacts.DivinationStatus }),
    };

    /// <summary>查询职业的定时爆发增伤窗口事实；没有定时爆发窗的职业（常驻增益、治疗等）返回 false。</summary>
    public static bool TryGet(JobId? job, out BurstWindow window)
    {
        if (job is { } id && Facts.TryGetValue(id, out window))
            return true;
        window = default;
        return false;
    }
}
