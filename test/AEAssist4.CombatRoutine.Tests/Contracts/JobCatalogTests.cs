using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 内置职业的双向查询、切换与世界间的量谱隔离。
public sealed class JobCatalogTests
{
    [Fact]
    public void EveryCombatJobResolvesByBothKeys()
    {
        var kinds = Enum.GetValues<JobGaugeKind>();
        Assert.Equal(kinds.Order(), JobCatalog.All.Select(job => job.GaugeKind).Order());
        foreach (var kind in kinds)
        {
            var job = Enum.Parse<JobId>(kind.ToString());
            Assert.True(JobCatalog.Has(job));
            var definition = JobCatalog.For(job);
            Assert.NotNull(definition);
            Assert.Equal(job, definition.Job);
            Assert.Equal(kind, definition.GaugeKind);
            Assert.Same(definition, JobCatalog.ForGauge(kind));
            Assert.Contains(definition, JobCatalog.All);
            Assert.Equal(kind, definition.World.CreateGaugeModel().Kind);
        }
    }

    [Fact]
    public void UnknownKeysDoNotResolve()
    {
        Assert.False(JobCatalog.Has(JobId.Pugilist));
        Assert.Null(JobCatalog.For(JobId.Pugilist));
        Assert.Null(JobCatalog.For((JobId)240));
        Assert.Null(JobCatalog.ForGauge((JobGaugeKind)240));
    }

    [Fact]
    public void SwitchingJobsRebuildsTheGaugeModel()
    {
        var world = new SimulatedCombatWorld();
        Assert.True(world.TryReadGauge(out var before));
        Assert.NotNull(before.Bard);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Machinist });
        Assert.True(world.TryReadGauge(out var after));
        Assert.Equal(JobGaugeKind.Machinist, after.Kind);
        Assert.NotNull(after.Machinist);
        Assert.Null(after.Bard);
        Assert.False(world.TryReadGaugeField(SimulatedGaugeFieldId.Repertoire, out _));
    }

    [Fact]
    public void SwitchingToABaseClassClearsOnlyTheCurrentWorld()
    {
        var world = new SimulatedCombatWorld();
        var other = new SimulatedCombatWorld();
        Assert.True(world.TryReadGaugeField(SimulatedGaugeFieldId.Repertoire, out _));
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Pugilist });
        Assert.True(world.TryReadGauge(out var empty));
        Assert.Null(empty.Bard);
        Assert.False(world.TryReadGaugeField(SimulatedGaugeFieldId.Repertoire, out _));
        Assert.True(other.TryReadGaugeField(SimulatedGaugeFieldId.Repertoire, out _));
        world.Reset();
        Assert.True(world.TryReadGaugeField(SimulatedGaugeFieldId.Repertoire, out _));
    }

    [Fact]
    public void BlackMageProbeTrackerSuppressesEnochianCountdownSpam()
    {
        var tracker = JobCatalog.For(JobId.BlackMage)!.Client.CreateProbeTracker();
        var sink = new RecordingProbeSink();

        JobProbeContext ContextAt(long nowMs, BlackMageGauge gauge) => new()
        {
            Trigger = JobProbeTrigger.Frame,
            NowMs = nowMs,
            HasGauge = true,
            Gauge = new(JobGaugeKind.BlackMage, 1, null) { BlackMage = gauge }
        };

        tracker.Observe(ContextAt(100, new(0, 0, 3, 0, 0, 29_000, false, false, true, true)), sink);
        tracker.Observe(ContextAt(200, new(0, 0, 3, 0, 0, 28_900, false, false, true, true)), sink);
        tracker.Observe(ContextAt(300, new(0, 0, 3, 0, 0, 28_800, false, false, true, true)), sink);
        Assert.Single(sink.Lines);

        // 星极魂变化应重新记录一次，天语刷新（剩余时间回升）也应记录一次。
        tracker.Observe(ContextAt(400, new(0, 0, 3, 0, 1, 28_800, false, false, true, true)), sink);
        tracker.Observe(ContextAt(500, new(0, 0, 3, 0, 1, 30_000, false, false, true, true)), sink);
        Assert.Equal(3, sink.Lines.Count);
    }

    [Fact]
    public void MachinistProbeTrackerDeduplicatesPairedRequestAcceptedAndActionEffect()
    {
        var tracker = JobCatalog.For(JobId.Machinist)!.Client.CreateProbeTracker();
        var sink = new RecordingProbeSink();
        var frame = default(CombatFrame) with
        {
            Header = new(5_100, 1, 1),
            Player = new(1, JobId.Machinist, 100, default, 0, 100, 100, 10_000, 10_000)
        };

        // 1) 同一次施放产生的 RequestAccepted 与 ActionEffect（同帧或延迟 <= 1200ms）：仅发射一条 source=observed。
        tracker.Observe(new JobProbeContext
        {
            Trigger = JobProbeTrigger.Event,
            NowMs = 5_100,
            Verbose = true,
            Frame = frame,
            Event = new CombatEvent(CombatEventKind.RequestAccepted, 1, AEAssist4.Jobs.Machinist.MachinistJobFacts.SpreadShot, 5_100, 1, 1)
        }, sink);
        tracker.Observe(new JobProbeContext
        {
            Trigger = JobProbeTrigger.Event,
            NowMs = 5_750,
            Verbose = true,
            Frame = frame with { Header = new(5_750, 1, 1) },
            Event = new CombatEvent(CombatEventKind.ActionEffect, 1, AEAssist4.Jobs.Machinist.MachinistJobFacts.SpreadShot, 5_750, 2, 1)
        }, sink);
        Assert.Single(sink.Lines);

        // 2) 下一轮 GCD 重新施放（或仅有 ActionEffect）时，仍可正常再次记录。
        tracker.Observe(new JobProbeContext
        {
            Trigger = JobProbeTrigger.Event,
            NowMs = 7_600,
            Verbose = true,
            Frame = frame with { Header = new(7_600, 1, 1) },
            Event = new CombatEvent(CombatEventKind.RequestAccepted, 1, AEAssist4.Jobs.Machinist.MachinistJobFacts.SpreadShot, 7_600, 1, 2)
        }, sink);
        tracker.Observe(new JobProbeContext
        {
            Trigger = JobProbeTrigger.Event,
            NowMs = 7_600,
            Verbose = true,
            Frame = frame with { Header = new(7_600, 1, 1) },
            Event = new CombatEvent(CombatEventKind.ActionEffect, 1, AEAssist4.Jobs.Machinist.MachinistJobFacts.SpreadShot, 7_600, 2, 2)
        }, sink);
        Assert.Equal(2, sink.Lines.Count);

        // 3) 独立合成的 ActionEffect（无前置 RequestAccepted）也照常记录，且若随后同窗补到 RequestAccepted 亦能去重。
        tracker.Observe(new JobProbeContext
        {
            Trigger = JobProbeTrigger.Event,
            NowMs = 10_000,
            Verbose = true,
            Frame = frame with { Header = new(10_000, 1, 1) },
            Event = new CombatEvent(CombatEventKind.ActionEffect, 1, AEAssist4.Jobs.Machinist.MachinistJobFacts.Bioblaster, 10_000, 2, 3)
        }, sink);
        tracker.Observe(new JobProbeContext
        {
            Trigger = JobProbeTrigger.Event,
            NowMs = 10_100,
            Verbose = true,
            Frame = frame with { Header = new(10_100, 1, 1) },
            Event = new CombatEvent(CombatEventKind.RequestAccepted, 1, AEAssist4.Jobs.Machinist.MachinistJobFacts.Bioblaster, 10_100, 1, 3)
        }, sink);
        Assert.Equal(3, sink.Lines.Count);

        // 4) RequestAccepted (ObservedAtMs = 5100) 先于同窗更早时间戳的 ActionEffect (ObservedAtMs = 5000) 到达（模拟器帧末推进形态）。
        var simTracker = JobCatalog.For(JobId.Machinist)!.Client.CreateProbeTracker();
        var simSink = new RecordingProbeSink();
        simTracker.Observe(new JobProbeContext
        {
            Trigger = JobProbeTrigger.Event,
            NowMs = 5_100,
            Verbose = true,
            Frame = frame with { Header = new(5_100, 1, 1) },
            Event = new CombatEvent(CombatEventKind.RequestAccepted, 1, AEAssist4.Jobs.Machinist.MachinistJobFacts.SpreadShot, 5_100, 1, 10)
        }, simSink);
        simTracker.Observe(new JobProbeContext
        {
            Trigger = JobProbeTrigger.Event,
            NowMs = 5_100,
            Verbose = true,
            Frame = frame with { Header = new(5_100, 1, 1) },
            Event = new CombatEvent(CombatEventKind.ActionEffect, 1, AEAssist4.Jobs.Machinist.MachinistJobFacts.SpreadShot, 5_000, 2, 10)
        }, simSink);
        Assert.Single(simSink.Lines);
    }

    private sealed class RecordingProbeSink : IJobProbeSink
    {
        public List<(string Channel, string Line)> Lines { get; } = [];
        public void Append(string channel, string line) => Lines.Add((channel, line));
    }
}
