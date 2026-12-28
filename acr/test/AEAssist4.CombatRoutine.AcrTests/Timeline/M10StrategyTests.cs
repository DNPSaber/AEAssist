using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests;
using AEAssist4.Jobs.Bard;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Scripting;
using AEAssist4.Timeline.Validator.Generation.Job;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests.Timeline;

/// <summary>从独立击杀时间戳驱动编译后的双轴（multi-.cs ITimelineJobScript）。动作日志只提供时间，状态与实体为测试输入。</summary>
public sealed class M10StrategyTests
{
    // 回放清单只记到超荷施放；机工爆发由开启蓄能器（Barrel，StartsBurst）起手，Hypercharged 在超荷消耗前
    // 约一个 GCD 内可见。测试按施放前 1 秒存在该状态建模，不伪造执行历史。
    private const int HyperchargedLeadMs = 1_000;

    private static readonly string Root = Path.Combine(RepositoryRoots.Find(), "config/timelines");
    private static readonly Sample[] Samples = JsonSerializer.Deserialize<Sample[]>(File.ReadAllText(Path.Combine(
        RepositoryRoots.Find(), "test/AEAssist4.CombatRoutine.AcrTests/Assets/m10s-strategy.json")), JsonSerializerOptions.Web)!;

    [Theory]
    [InlineData(true, "ai.mch", "tactician")]
    [InlineData(false, "ai.bard", "troubadour")]
    public void StrategyCompilesIntoARunnableProgramAndOnlyConfirmsOwnCommands(bool mch, string acrId, string mitigationKey)
    {
        var (jobDoc, publication, cacheDir) = Compose(mch);
        try
        {
            Assert.Equal(acrId, publication.OwnerSessionKey.FolderName);
            Assert.NotNull(publication.Schedule?.PhaseGraph);
            Assert.NotNull(publication.JobPlan);
            Assert.Equal(2, jobDoc.Scripts.Count);

            // confirmed 只允许确认本时间轴刚派发的命令；职业循环自行启动的爆发改用玩家状态轮询，不能写成 confirmed。
            var confirmedWatch = Assert.Single(publication.JobPlan!.Watches, static w => w.ConfirmActionKey is not null);
            Assert.Equal(mitigationKey, confirmedWatch.ConfirmActionKey);
        }
        finally
        {
            publication.CompiledScript?.Dispose();
            TryDeleteDir(cacheDir);
        }
    }

    [Theory]
    [InlineData(true, MachinistJobFacts.Hypercharged)]
    [InlineData(false, BardJobStatusIds.ArmysPaeon)]
    public void StrategyWaitsForTheJobsOwnObservableBurstStatus(bool mch, uint statusId)
    {
        // 机工 Hypercharged = 3864（蓄能器起手，超荷消耗）；诗人军神歌 = 2218（自身增益）。
        var (jobDoc, publication, cacheDir) = Compose(mch);
        try
        {
            var jobDir = Path.Combine(Root, "tools/specs/savage", mch ? "m10s.mch" : "m10s.bard");
            var scriptText = File.ReadAllText(Path.Combine(jobDir, jobDoc.Scripts[1]));
            Assert.Contains(statusId.ToString(System.Globalization.CultureInfo.InvariantCulture), scriptText, StringComparison.Ordinal);

            var waitWatch = Assert.Single(
                publication.JobPlan!.Watches,
                static w => w.Kind == TimelineWatchKind.Mechanic
                    && w.ActionKind == TimelineWatchActionKind.Poll
                    && w.PollingCallback?.Method.Name == "WaitForJobBurstStatus");
            Assert.Equal("p3", waitWatch.ResolvedPhaseId);
        }
        finally
        {
            publication.CompiledScript?.Dispose();
            TryDeleteDir(cacheDir);
        }
    }

    [Theory]
    [InlineData(true, 4)]
    [InlineData(false, 6)]
    public void ActualTimingRequiresBothFreshBurstStatusAndVisiblePrison(bool mch, int expectedHolds)
    {
        var (_, publication, cacheDir) = Compose(mch);
        try
        {
            Assert.Equal(24, Samples.Length);
            var held = 0;
            foreach (var sample in Samples)
            {
                var casts = mch ? sample.Hypercharge : sample.Paeon;
                var eligible = casts.Where(t => t - sample.P3 > (mch ? 140000 : 130000)).ToArray();
                var result = Replay(publication, sample, mch);
                Assert.Equal(eligible.Length != 0, result.Begin.HasValue);
                if (result.Begin is null)
                    continue;
                held++;
                var statusOn = mch ? eligible[0] - HyperchargedLeadMs : eligible[0];
                Assert.Equal(Math.Max(statusOn, sample.PrisonOn), result.Begin);
                Assert.Equal(mch ? sample.PrisonOff : sample.P4 + 47396, result.End);
                Assert.Equal(0, result.Timeouts);
            }
            Assert.Equal(expectedHolds, held);
        }
        finally
        {
            publication.CompiledScript?.Dispose();
            TryDeleteDir(cacheDir);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MissingBurstStatusDisabledStrategyOrEarlyTransitionCannotStartAHold(bool mch)
    {
        var (_, publication, cacheDir) = Compose(mch);
        var (_, disabledPub, disabledCacheDir) = Compose(mch, disableDelayPrison: true);
        try
        {
            var s = Samples[0];
            int[] casts = [s.P3 + 144000];
            Assert.Null(Replay(publication, s, mch, casts: []).Begin);
            Assert.Null(Replay(publication, s, mch, casts: casts, observe: false).Begin);
            Assert.Null(Replay(disabledPub, s, mch, casts: casts).Begin);
            Assert.Null(Replay(publication, s with { P4 = s.P4 - 20000 }, mch, casts: casts).Begin);
            Assert.Null(Replay(publication, s with { PrisonOn = s.P3 + 144100, PrisonOff = s.P3 + 144400 }, mch, casts: casts).Begin);

            var shifted = s with
            {
                P2 = s.P2 - 20000,
                P3 = s.P3 - 20000,
                P4 = s.P4 - 20000,
                PrisonOn = s.PrisonOn - 20000,
                PrisonOff = s.PrisonOff - 20000,
            };
            var result = Replay(publication, shifted, mch, casts: [casts[0] - 20000]);
            Assert.Equal(shifted.PrisonOn, result.Begin);
            Assert.Equal(mch ? shifted.PrisonOff : shifted.P4 + 47396, result.End);

            var lost = Replay(publication, s with { PrisonOff = s.P3 + 230000, P4 = s.P3 + 225000 }, mch, casts: casts);
            Assert.Equal(s.PrisonOn + 56000, lost.End);
            Assert.Equal(1, lost.Timeouts);
        }
        finally
        {
            publication.CompiledScript?.Dispose();
            disabledPub.CompiledScript?.Dispose();
            TryDeleteDir(cacheDir);
            TryDeleteDir(disabledCacheDir);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BurstStatusOnAnotherActorCannotStartAHold(bool mch)
    {
        var (_, publication, cacheDir) = Compose(mch);
        try
        {
            var s = Samples[0];
            int[] casts = [s.P3 + 144000];
            // 条件固定 player 作用域：状态挂在别的角色上不算职业循环已启动爆发。
            Assert.Null(Replay(publication, s, mch, casts: casts, statusOnPlayer: false).Begin);
            var result = Replay(publication, s, mch, casts: casts);
            Assert.Equal(s.PrisonOn, result.Begin);
            Assert.Equal(mch ? s.PrisonOff : s.P4 + 47396, result.End);
        }
        finally
        {
            publication.CompiledScript?.Dispose();
            TryDeleteDir(cacheDir);
        }
    }

    [Fact]
    public void MitigationWindowIsHalfOpenAndDoesNotReplayWhenLate()
    {
        foreach (var mch in new[] { true, false })
        {
            var (_, publication, cacheDir) = Compose(mch);
            try
            {
                foreach (var at in new[] { 77132, 77133, 78632, 78633, 90000 })
                {
                    var timeline = Start(publication);
                    using var scriptHost = CreateScriptHost(publication);
                    timeline.Tick(Frame(0), scriptHost: scriptHost);
                    timeline.Tick(Frame(at), scriptHost: scriptHost);
                    var dispatch = timeline.DrainDispatched().ToArray();
                    if (at is >= 77133 and < 78633)
                    {
                        Assert.Equal(mch ? "mit.party.tactician" : "mit.party.troubadour",
                            Assert.IsType<NamedCommandInvocationAction>(Assert.Single(dispatch)).Name);
                        timeline.ReportDispatchedCommandResult(timeline.GetDispatchedWatchIndex(0), accepted: true);
                        timeline.Tick(Frame(at + 4000), scriptHost: scriptHost);
                        Assert.Equal(1, timeline.UnconfirmedCommands);
                        Assert.Empty(timeline.DrainDispatched().ToArray());
                    }
                    else
                    {
                        Assert.Empty(dispatch);
                    }
                }
            }
            finally
            {
                publication.CompiledScript?.Dispose();
                TryDeleteDir(cacheDir);
            }
        }
    }

    private static (JobTimelineDocument JobDoc, TimelinePublication Publication, string CacheDir) Compose(
        bool mch,
        bool disableDelayPrison = false)
    {
        using var encounter = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoots.PackTimelineRoot, "encounters/savage/m10s.encounter.json")));
        var schedule = TimelineScheduleReader.Read(encounter.RootElement.GetProperty("schedule"), "m10s");
        var job = mch ? "mch" : "bard";
        var jobDir = Path.Combine(Root, "tools/specs/savage", $"m10s.{job}");
        var jobJson = File.ReadAllText(Path.Combine(jobDir, "m10s.job.json"));
        TimelineDocumentValidator.Validate(jobJson, Path.Combine(jobDir, "m10s.job.json"), requireAcrId: true);
        var jobDoc = JobTimelineSerializer.Deserialize(jobJson);
        Assert.Equal(TimelineScheduleHash.Of(schedule), jobDoc.EncounterHash);

        var sources = new List<TimelineScriptSource>(jobDoc.Scripts.Count);
        foreach (var relPath in jobDoc.Scripts)
        {
            var fullPath = Path.Combine(jobDir, relPath);
            var text = File.ReadAllText(fullPath);
            if (disableDelayPrison)
                text = text.Replace("plan.DeclareFlag(\"delayPrison\", true);", "plan.DeclareFlag(\"delayPrison\", false);", StringComparison.Ordinal);
            sources.Add(new TimelineScriptSource(relPath, fullPath, text));
        }

        var cacheDir = Path.Combine(Path.GetTempPath(), "ae-m10s-cache-" + Guid.NewGuid().ToString("N"));
        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(sources, cacheDir);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        var extraction = TimelineScriptPlanExtractor.Extract(compile.Compiled!, schedule);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));

        var pub = new TimelinePublication(
            PackageSessionKey.Create("ai." + job),
            schedule,
            jobDoc.Scripts.ToArray(),
            extraction.Plan,
            compile.Compiled);
        return (jobDoc, pub, cacheDir);
    }

    private static TimelineScriptHost CreateScriptHost(TimelinePublication publication) =>
        new(
            publication.CompiledScript!,
            publication.JobPlan!,
            publication.Schedule,
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(["mit.party.troubadour", "mit.party.tactician"], StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal));

    private static TimelineInterpreter Start(TimelinePublication publication)
    {
        var timeline = new TimelineInterpreter();
        Assert.Equal(TimelineRejectionReason.None, timeline.Publish(publication, publication.OwnerSessionKey));
        return timeline;
    }

    private static CombatFrame Frame(int t) => new()
    {
        Header = new(t + 1000, 1, 1),
        Encounter = new() { InCombat = true },
        Player = new() { ObjectId = 1, InCombat = true },
    };

    private static (int? Begin, int? End, int Timeouts) Replay(TimelinePublication publication, Sample s,
        bool mch, int[]? casts = null, bool observe = true, bool statusOnPlayer = true)
    {
        var timeline = Start(publication);
        using var scriptHost = CreateScriptHost(publication);
        int[] burst = casts ?? (mch ? s.Hypercharge : s.Paeon);
        var at = new SortedSet<int> { 0, s.P2, s.P3, s.P4, s.PrisonOn, s.PrisonOff, s.P4 + 47396,
            s.P3 + 130131, s.P3 + 140131, s.P3 + 145131, s.P3 + 210131, s.PrisonOn + 56000 };
        at.UnionWith(burst);
        if (mch)
            at.UnionWith(burst.Select(cast => cast - HyperchargedLeadMs));
        int? begin = null, end = null;
        foreach (var t in at)
        {
            uint cast = t == s.P2 ? 46539u : t == s.P3 ? 47256u : t == s.P4 ? 46533u : 0u;
            var boss = new EntitySnapshot { ObjectId = 2, IsBoss = true, IsHostile = true, IsCasting = cast != 0, CastActionId = cast };
            var prison = new EntitySnapshot { ObjectId = 3, DataId = 19292, IsHostile = true, IsTargetable = t < s.PrisonOff };
            var frame = Frame(t) with
            {
                Entities = observe && t >= s.PrisonOn ? new[] { boss, prison } : new[] { boss },
                Statuses = BurstStatuses(burst, t, mch, statusOnPlayer ? 1UL : 99UL),
            };
            timeline.Tick(frame, scriptHost: scriptHost);
            Assert.Empty(timeline.DrainDispatched().ToArray());
            if (timeline.ScopeHoldsBurst)
            {
                Assert.Null(end);
                begin ??= t;
            }
            else if (begin.HasValue)
                end ??= t;
        }
        Assert.False(timeline.ScopeHoldsBurst);
        return (begin, end, timeline.ScopeTimeouts);
    }

    // 用回放清单里真实观测到的爆发施放时间合成玩家状态快照：诗人是战歌，机工是蓄能器给的 Hypercharged。
    private static ReadOnlyMemory<StatusSnapshot> BurstStatuses(int[] casts, int t, bool mch, ulong target)
    {
        var statusId = mch ? MachinistJobFacts.Hypercharged : BardJobStatusIds.ArmysPaeon;
        var remaining = -1L;
        foreach (var cast in casts)
        {
            var begins = mch ? cast - HyperchargedLeadMs : cast;
            var ends = mch ? cast : cast + BardGaugeFacts.SongDurationMs;
            if (t < begins || t > ends)
                continue;
            remaining = ends - t;
        }
        if (remaining < 0)
            return ReadOnlyMemory<StatusSnapshot>.Empty;
        return new[]
        {
            new StatusSnapshot(target, statusId, target, Math.Max(0, remaining), 1),
        };
    }

    private static void TryDeleteDir(string path)
    {
        if (!Directory.Exists(path))
            return;
        try { Directory.Delete(path, recursive: true); }
        catch { }
    }

    // 只含开怪相对毫秒，不含玩家/队伍身份或原始战斗事件。
    private sealed record Sample(int P2, int P3, int P4, int PrisonOn, int PrisonOff, int[] Hypercharge, int[] Paeon);
}
