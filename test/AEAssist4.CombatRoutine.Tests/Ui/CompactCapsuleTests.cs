using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>Compact HUD data must follow frame lifetime, job, phase and rotation identity.</summary>
public sealed class CompactCapsuleTests
{
    private sealed class Clock : IClock
    {
        public long ElapsedMs { get; set; }
        public long ElapsedMicroseconds => ElapsedMs * 1000;
    }

    private sealed class Selector : ICombatFrameTargetSelector
    {
        public ulong PendingForcedTargetId { get; set; } = 42;
        public bool IsDamageExcluded(in CombatFrame frame, in EntitySnapshot entity) => entity.ObjectId == 4;
        public bool TrySelectTarget(in CombatFrame frame, out ulong selectedObjectId)
            => throw new InvalidOperationException("HUD must never select a target.");
    }

    private static TimelineEncounterEvent Mechanic(string id, long offset, string? phase = null) =>
        new(id, offset, 123, id, 1500, 2200, TimelineEncounterEventKind.Stack,
            TimelineDamageType.Magical, TimelineEventSeverity.High, phase);

    private static CombatFrame Frame() => new()
    {
        Header = new CombatFrameHeader(5000, 101, 1),
        Player = new PlayerSnapshot { ObjectId = 1, JobId = JobId.Warrior },
        CurrentTarget = new CurrentTargetSnapshot(2),
        Encounter = new EncounterSnapshot { InCombat = true, CombatElapsedMs = 5000 },
        JobGauge = new JobGaugePayload(JobGaugeKind.Warrior, 1, null) { Warrior = new WarriorGauge(70) },
        Entities = new EntitySnapshot[]
        {
            new() { ObjectId = 2, IsHostile = true, IsInvincible = true },
            new() { ObjectId = 3, IsHostile = true, IsInvincible = true },
            new() { ObjectId = 4, IsHostile = true },
            new() { ObjectId = 5, IsHostile = true, IsInvincible = true, IsDead = true },
            new() { ObjectId = 6, IsHostile = true, IsInvincible = true, IsTargetable = false },
            new() { ObjectId = 7, IsHostile = false, IsInvincible = true },
            new() { ObjectId = 42, IsHostile = true, IsTargetable = true, IsDead = false }
        }
    };

    [Fact]
    public void ExtraFieldsAreOptInAndStaleFramesAreHidden()
    {
        var clock = new Clock();
        var schedule = new CombatTimelineService();
        schedule.Set(new TimelineSchedule(60000, [], [], [], [], [Mechanic("stack", 6000)]));
        var config = new Configuration { StatusCapsule = new StatusCapsuleSettings { Compact = true } };
        var state = new CompactCapsuleFrameState(config, clock, schedule, new Selector());
        state.OnCombatFrame(Frame(), false, false);
        Assert.Null(state.Fields.Toggle);
        Assert.Null(state.Gauge);
        Assert.Null(state.Next);
        Assert.Equal(default, state.Targets);

        config.StatusCapsule = config.StatusCapsule with
        {
            CompactFields = new CompactCapsuleSettings { ShowGauge = true, ShowNextMechanic = true, ShowTargetHints = true }
        };
        state.OnCombatFrame(Frame(), false, false);
        Assert.True(state.IsFresh);
        Assert.Equal(70, state.Gauge?.Value);
        Assert.Equal(100, state.Gauge?.Maximum);
        Assert.Equal(1000, state.Next?.RemainingMs);
        Assert.Equal(2, state.Targets.ExcludedSecondaries);
        Assert.Equal(42ul, state.Targets.ForcedTargetId);
        clock.ElapsedMs = 2000;
        Assert.False(state.IsFresh);
        state.OnFrameUnavailable();
        Assert.Null(state.Gauge);
        Assert.Null(state.Next);
        Assert.Equal(default, state.Targets);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void ExpandedHiddenOrPvpCapsulePublishesNoFrame(bool visible, bool compact, bool pvpAllowed)
    {
        var config = new Configuration
        {
            StatusCapsule = new StatusCapsuleSettings
            {
                Visible = visible,
                Compact = compact,
                CompactFields = new CompactCapsuleSettings { ShowGauge = true, ShowTargetHints = true }
            }
        };
        var state = new CompactCapsuleFrameState(config, new Clock(), selector: new Selector());
        var frame = Frame();
        state.OnCombatFrame(frame with { Encounter = frame.Encounter with { IsPvp = !pvpAllowed } }, false, false);
        Assert.False(state.IsFresh);
        Assert.Null(state.Gauge);
        Assert.Equal(default, state.Targets);
    }

    [Fact]
    public void MissingOrMismatchedJobGaugeHasNoBar()
    {
        var frame = Frame();
        Assert.Null(CompactCapsuleFrameState.ReadGauge(frame with { JobGauge = null }));
        Assert.Null(CompactCapsuleFrameState.ReadGauge(frame with { Player = frame.Player with { JobId = JobId.Bard } }));
        Assert.Null(CompactCapsuleFrameState.ReadGauge(frame with { JobGauge = new JobGaugePayload(JobGaugeKind.Warrior, 1, null) }));
    }

    [Fact]
    public void CountdownUsesTheCurrentPhaseClockAcrossTransitionsAndRecalibration()
    {
        using var json = System.Text.Json.JsonDocument.Parse("""
            {"lengthMs":60000,"segments":[],"targets":[],"phaseGraph":{"initialPhaseId":"p1","phases":[{"id":"p1","events":[{"id":"one","offsetMs":1950,"actionId":123,"kind":"Stack","castMs":1500,"impactOffsetMs":2200}]},{"id":"p2","events":[{"id":"two","offsetMs":1200,"actionId":124,"kind":"Stack"}]}]}}
            """);
        var timeline = new CombatTimelineService();
        timeline.Set(TimelineScheduleReader.Read(json.RootElement, "encounter.json"));
        var config = new Configuration
        {
            StatusCapsule = new StatusCapsuleSettings
            {
                Visible = true, Compact = true,
                CompactFields = new CompactCapsuleSettings { ShowNextMechanic = true }
            }
        };
        var state = new CompactCapsuleFrameState(config, new Clock(), timeline);
        var frame = Frame();
        timeline.SetPhaseState(new TimelinePhaseState("p1", 1100, 0));
        state.OnCombatFrame(in frame, false, false);
        Assert.Equal("one", state.Next?.Event.Id);
        Assert.Equal(850, state.Next?.RemainingMs);
        timeline.SetPhaseState(new TimelinePhaseState("p2", 1000, 1));
        frame = frame with { Encounter = frame.Encounter with { CombatElapsedMs = null } };
        state.OnCombatFrame(in frame, false, false);
        Assert.Equal("two", state.Next?.Event.Id);
        Assert.Equal(200, state.Next?.RemainingMs);
        state.OnCombatFrame(in frame, true, false);
        Assert.Null(state.Next);
        timeline.SetPhaseState(new TimelinePhaseState("p2", 1200, 1));
        state.OnCombatFrame(in frame, false, false);
        Assert.Null(state.Next);
        timeline.SetPhaseState(new TimelinePhaseState("p2", 20, 1));
        state.OnCombatFrame(in frame, false, false);
        Assert.Equal(1180, state.Next?.RemainingMs);
        timeline.BeginFrame();
        state.OnCombatFrame(in frame, false, false);
        Assert.Null(state.Next);
        var next = new TimelineSchedule(60_000, [], [], [], [], [Mechanic("global", 5_300)],
            new TimelinePhaseGraph("p2", [new TimelinePhase("p2", null, null, [],
                [Mechanic("local", 1200)], [], [])]));
        timeline.SetPhaseState(new TimelinePhaseState("p2", 1150, 1));
        timeline.Set(next);
        frame = Frame();
        state.OnCombatFrame(in frame, false, false);
        Assert.Equal("global", state.Next?.Event.Id);
        timeline.SetPhaseState(new TimelinePhaseState("p2", 1000, 1));
        state.OnCombatFrame(in frame, false, false);
        Assert.Equal("local", state.Next?.Event.Id);
        Assert.Equal(200, state.Next?.RemainingMs);
        timeline.SetPhaseState(new TimelinePhaseState("p2", 10, 1));
        state.OnCombatFrame(in frame, false, false);
        Assert.Equal("global", state.Next?.Event.Id);
        Assert.Equal(300, state.Next?.RemainingMs);
        timeline.Set(null);
        state.OnCombatFrame(in frame, false, false);
        Assert.Null(state.Next);
    }

    [Theory]
    [InlineData(3ul)]
    [InlineData(4ul)]
    [InlineData(5ul)]
    [InlineData(6ul)]
    [InlineData(7ul)]
    [InlineData(999ul)]
    public void ForcedHintIgnoresInvalidOrMissingEnemies(ulong target)
    {
        var selector = new Selector { PendingForcedTargetId = target };
        var hints = CompactCapsuleFrameState.ReadTargetHints(Frame(), selector);
        Assert.Equal(0ul, hints.ForcedTargetId);
    }

    [Fact]
    public void CountdownRespectsAbsoluteAndPhaseOffsetsInUnsortedSchedule()
    {
        TimelineEncounterEvent[] events =
        [
            Mechanic("later", 12_000), Mechanic("different", 1200, "phase-2"),
            Mechanic("soon", 1950, "phase-1"), Mechanic("past", 8000), Mechanic("ready", 9000)
        ];
        var schedule = new TimelineSchedule(60_000, [], [], [], [], events);
        var first = CompactCapsuleFrameState.NextMechanic(schedule, new TimelinePhaseState("phase-1", 1100, 0), 9000);
        Assert.Equal("soon", first?.Event.Id);
        Assert.Equal(850, first?.RemainingMs);
        var second = CompactCapsuleFrameState.NextMechanic(schedule, new TimelinePhaseState("phase-2", 1000, 1), 9000);
        Assert.Equal("different", second?.Event.Id);
        Assert.Equal(200, second?.RemainingMs);
        Assert.Null(CompactCapsuleFrameState.NextMechanic(schedule, default, 12000));
    }

    [Fact]
    public void CurrentOrUnavailableTargetDoesNotTriggerForcedSwitchOrExtraBlocks()
    {
        var selector = new Selector { PendingForcedTargetId = 2 };
        var state = CompactCapsuleFrameState.ReadTargetHints(Frame(), selector);
        Assert.Equal(0ul, state.ForcedTargetId);
        Assert.Equal(2, state.ExcludedSecondaries);
        state = CompactCapsuleFrameState.ReadTargetHints(Frame(), null);
        Assert.Equal(1, state.ExcludedSecondaries);
    }

    [Fact]
    public void RotationToggleCannotBindAnotherRotationOrAHostToggleWithTheSameKey()
    {
        var owner = new SettingsOwner(new RotationIdentity(new PackageId("pkg"), new RotationId("first")));
        var other = new SettingsOwner(new RotationIdentity(new PackageId("pkg"), new RotationId("other")));
        var toggle = new UiControl(FrameworkCombatToggle.Burst.Key, "burst", UiControlKind.Toggle);
        var choice = CompactCapsuleToggle.ForControl(owner, toggle);
        Assert.Same(toggle, CompactCapsuleToggle.Rotation(choice, owner, [toggle]));
        Assert.Null(CompactCapsuleToggle.Framework(choice));
        Assert.Null(CompactCapsuleToggle.Rotation(choice, other, [toggle]));
        Assert.Null(CompactCapsuleToggle.Rotation(choice, owner, [toggle with { Kind = UiControlKind.Button }]));
        var host = new CapsuleToggleChoice(toggle.Key);
        Assert.Same(FrameworkCombatToggle.Burst, CompactCapsuleToggle.Framework(host));
        Assert.Null(CompactCapsuleToggle.Rotation(host, owner, [toggle]));
    }
}
