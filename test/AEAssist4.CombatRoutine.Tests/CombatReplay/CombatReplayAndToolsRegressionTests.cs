using AEAssist4.CombatReplay;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatReplay.Waymarks;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.CombatReplay;

/// <summary>
/// TLS-027 回归测试：覆盖 <see cref="FflogsV2Client.ValidateReportCode"/> 报告码校验、
/// <see cref="RaidBuffCatalog.ExtractPartyRaidBuffs"/> 多目标键隔离，
/// 以及 <see cref="WaymarkSlotJson.ToFieldMarkerState"/> 非有限坐标防护。
/// （注：<c>DutyDataValidator</c> 所在的 <c>AEAssist4.DutyDataGen</c> 暂未由本测试工程引用，后续独立测试工程覆盖。）
/// </summary>
public sealed class CombatReplayAndToolsRegressionTests
{
    [Theory]
    [InlineData("abcXYZ012-34_56")]
    [InlineData("R")]
    public void ValidateReportCodeAcceptsSafeAsciiCodes(string code)
    {
        FflogsV2Client.ValidateReportCode(code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("../escape")]
    [InlineData("bad/code")]
    [InlineData("bad\\code")]
    [InlineData("bad..code")]
    [InlineData("bad code")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void ValidateReportCodeRejectsUnsafeOrOversizedCodes(string? code)
    {
        Assert.Throws<FormatException>(() => FflogsV2Client.ValidateReportCode(code));
    }

    [Fact]
    public void RaidBuffCatalogTracksOpenWindowsPerTargetSeparately()
    {
        var timeline = new ReplayFightTimeline
        {
            FightKey = "raid-buff-multi-target",
            DurationMs = 30_000,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 1,
                    ObjectId = 1UL,
                    Kind = ReplayEntityKind.Player,
                    JobId = JobId.Scholar,
                    Role = JobRole.Healer,
                    PartyPosition = PartyPosition.H2,
                },
                new ReplayActorTrack
                {
                    ActorId = 10,
                    ObjectId = 10UL,
                    Kind = ReplayEntityKind.Boss,
                },
                new ReplayActorTrack
                {
                    ActorId = 11,
                    ObjectId = 11UL,
                    Kind = ReplayEntityKind.Boss,
                },
            ],
            Events =
            [
                // 同一学者对两个目标施加连环计（1221），仅移除目标 10 时不得提前关闭目标 11。
                new ReplayTimelineEvent
                {
                    Sequence = 1,
                    AtMs = 1_000,
                    Kind = ReplayTimelineEventKind.StatusApplied,
                    SourceActorId = 1,
                    TargetActorId = 10,
                    ActionId = 1221u,
                },
                new ReplayTimelineEvent
                {
                    Sequence = 2,
                    AtMs = 1_000,
                    Kind = ReplayTimelineEventKind.StatusApplied,
                    SourceActorId = 1,
                    TargetActorId = 11,
                    ActionId = 1221u,
                },
                new ReplayTimelineEvent
                {
                    Sequence = 3,
                    AtMs = 5_000,
                    Kind = ReplayTimelineEventKind.StatusRemoved,
                    SourceActorId = 1,
                    TargetActorId = 10,
                    ActionId = 1221u,
                },
            ],
        };

        var windows = RaidBuffCatalog.ExtractPartyRaidBuffs(timeline);
        Assert.NotEmpty(windows);
        // 目标 11 未被提前关闭，其默认 20s 窗口持续至 21_000ms。
        Assert.Contains(windows, static w => w.StatusId == 1221u && w.StartMs == 1_000L && w.EndMs == 21_000L);
    }

    [Theory]
    [InlineData(float.NaN, 0f, 0f)]
    [InlineData(0f, float.PositiveInfinity, 0f)]
    [InlineData(0f, 0f, float.NegativeInfinity)]
    public void WaymarkSlotJsonRejectsNonFiniteCoordinates(float x, float y, float z)
    {
        var slot = new WaymarkSlotJson { Id = 0, Active = true, X = x, Y = y, Z = z };
        var marker = slot.ToFieldMarkerState();
        Assert.False(marker.Active);
        Assert.Equal(0, marker.XMm);
        Assert.Equal(0, marker.YMm);
        Assert.Equal(0, marker.ZMm);
    }

    [Fact]
    public void WaymarkSlotJsonConvertsFiniteCoordinatesToMillimeters()
    {
        var slot = new WaymarkSlotJson { Id = 0, Active = true, X = 12.345f, Y = -1.5f, Z = 0.25f };
        var marker = slot.ToFieldMarkerState();
        Assert.True(marker.Active);
        Assert.Equal(12_345, marker.XMm);
        Assert.Equal(-1_500, marker.YMm);
        Assert.Equal(250, marker.ZMm);
    }
}
