using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// CON-018 回归测试：覆盖 <see cref="TimelineResponseWindows.Bind"/> 信封校验、
/// <see cref="TimelineScheduleReader"/> 对抗性 JSON 拒绝、<see cref="TimelineScheduleHash"/> 语义指纹与分隔符转义、
/// <see cref="CombatTimeline"/> 窗口与爆发判定，以及 <see cref="Rotation.ClearDelegates"/> 清理 Plan 回调。
/// </summary>
public sealed class TimelineResponseWindowsTests
{
    [Fact]
    public void BindValidEnvelopePopulatesBurstWindowsAndResponsePayload()
    {
        var schedule = CreateSampleSchedule();
        var hash = TimelineScheduleHash.Of(schedule);
        var json = $$"""
            {
              "schemaVersion": 1,
              "scheduleHash": "{{hash}}",
              "lengthMs": {{schedule.LengthMs}},
              "burstWindows": [
                { "startMs": 0, "endMs": 20000 },
                { "startMs": 120000, "endMs": 140000 }
              ]
            }
            """;

        var bound = TimelineResponseWindows.Bind(schedule, json, "<inline>");

        Assert.Equal(2, bound.BurstWindows.Count);
        Assert.Equal(0L, bound.BurstWindows[0].StartMs);
        Assert.Equal(20_000L, bound.BurstWindows[0].EndMs);
        Assert.Equal(TimelineBurstMode.Allowed, bound.BurstWindows[0].Mode);
        Assert.NotNull(bound.ResponsePayload);
        Assert.Equal(hash, bound.ResponsePayload!.ScheduleHash);
    }

    [Theory]
    [InlineData("not-json")]
    [InlineData("[]")]
    [InlineData("""{"schemaVersion":2,"scheduleHash":"0000000000000000","lengthMs":180000}""")]
    [InlineData("""{"schemaVersion":1,"scheduleHash":"deadbeefdeadbeef","lengthMs":180000}""")]
    public void BindRejectsMalformedOrMismatchedEnvelope(string json)
    {
        var schedule = CreateSampleSchedule();
        Assert.Throws<FormatException>(() => TimelineResponseWindows.Bind(schedule, json, "<inline>"));
    }

    [Fact]
    public void BindRejectsDuplicateJsonKeysAndLengthMismatch()
    {
        var schedule = CreateSampleSchedule();
        var hash = TimelineScheduleHash.Of(schedule);

        var dupJson = $$"""
            {
              "schemaVersion": 1,
              "schemaVersion": 1,
              "scheduleHash": "{{hash}}",
              "lengthMs": {{schedule.LengthMs}}
            }
            """;
        Assert.Throws<FormatException>(() => TimelineResponseWindows.Bind(schedule, dupJson, "<dup>"));

        var wrongLengthJson = $$"""
            {
              "schemaVersion": 1,
              "scheduleHash": "{{hash}}",
              "lengthMs": {{schedule.LengthMs + 1000}}
            }
            """;
        Assert.Throws<FormatException>(() => TimelineResponseWindows.Bind(schedule, wrongLengthJson, "<len>"));
    }

    [Theory]
    [InlineData("""[{ "startMs": -10, "endMs": 1000 }]""")]
    [InlineData("""[{ "startMs": 5000, "endMs": 5000 }]""")]
    [InlineData("""[{ "startMs": 6000, "endMs": 5000 }]""")]
    [InlineData("""[{ "startMs": 1000, "endMs": 5000 }, { "startMs": 4000, "endMs": 8000 }]""")]
    [InlineData("""[{ "startMs": 170000, "endMs": 190000 }]""")]
    public void BindRejectsInvalidBurstWindowIntervals(string windowsJson)
    {
        var schedule = CreateSampleSchedule();
        var hash = TimelineScheduleHash.Of(schedule);
        var json = $$"""
            {
              "schemaVersion": 1,
              "scheduleHash": "{{hash}}",
              "lengthMs": {{schedule.LengthMs}},
              "burstWindows": {{windowsJson}}
            }
            """;

        Assert.Throws<FormatException>(() => TimelineResponseWindows.Bind(schedule, json, "<win>"));
    }

    [Theory]
    [InlineData("""["0", 1000]""")]
    [InlineData("""[0, true]""")]
    [InlineData("""[null, 1000]""")]
    [InlineData("""[1.5, 1000]""")]
    public void ReadTargetableRejectsNonIntegerEntries(string pairJson)
    {
        var scheduleJson = $$"""
            {
              "lengthMs": 60000,
              "targets": [
                {
                  "id": "boss",
                  "dataId": 100,
                  "role": "focus",
                  "spawnMs": 0,
                  "targetable": [ {{pairJson}} ]
                }
              ]
            }
            """;

        using var doc = JsonDocument.Parse(scheduleJson);
        Assert.Throws<FormatException>(() => TimelineScheduleReader.Read(doc.RootElement, "<targetable>"));
    }

    [Fact]
    public void ReadRejectsDuplicateTargetIds()
    {
        const string scheduleJson = """
            {
              "lengthMs": 60000,
              "targets": [
                { "id": "boss", "dataId": 100, "role": "focus", "spawnMs": 0 },
                { "id": "boss", "dataId": 101, "role": "aoe", "spawnMs": 0 }
              ]
            }
            """;

        using var doc = JsonDocument.Parse(scheduleJson);
        Assert.Throws<FormatException>(() => TimelineScheduleReader.Read(doc.RootElement, "<dup-target>"));
    }

    [Fact]
    public void ScheduleHashCapturesTargetableBnpcNameIdAndLengthPrefixedDelimiters()
    {
        var baseTarget = new TimelineTarget("boss", 100u, TimelineTargetRole.Focus, 0L, 60_000L, []);
        var withTargetable = new TimelineTarget("boss", 100u, TimelineTargetRole.Focus, 0L, 60_000L, [new TimelineInterval(0L, 30_000L)]);
        var withBnpc = new TimelineTarget("boss", 100u, TimelineTargetRole.Focus, 0L, 60_000L, [], bnpcNameId: 9001u);

        var hashBase = TimelineScheduleHash.Of(new TimelineSchedule(60_000, [], [], [baseTarget], []));
        var hashTargetable = TimelineScheduleHash.Of(new TimelineSchedule(60_000, [], [], [withTargetable], []));
        var hashBnpc = TimelineScheduleHash.Of(new TimelineSchedule(60_000, [], [], [withBnpc], []));

        Assert.NotEqual(hashBase, hashTargetable);
        Assert.NotEqual(hashBase, hashBnpc);
        Assert.NotEqual(hashTargetable, hashBnpc);

        // 长度前缀编码必须区分包含逗号/冒号的标识符边界，避免分隔符注入碰撞。
        var targetDelimA = new TimelineTarget("a,100", 1u, TimelineTargetRole.Focus, 0L, null, []);
        var targetDelimB = new TimelineTarget("a", 100u, TimelineTargetRole.Focus, 0L, null, []);
        var hashDelimA = TimelineScheduleHash.Of(new TimelineSchedule(60_000, [], [], [targetDelimA], []));
        var hashDelimB = TimelineScheduleHash.Of(new TimelineSchedule(60_000, [], [], [targetDelimB], []));
        Assert.NotEqual(hashDelimA, hashDelimB);
    }

    [Fact]
    public void CombatTimelineBurstAllowancePrecedenceAndPlayerDeadFold()
    {
        var schedule = new TimelineSchedule(
            60_000,
            [new TimelineSegment(10_000, 15_000, TimelineWindowFlags.PlayerDead)],
            [],
            [],
            [
                new TimelineBurstWindow(0, 20_000, TimelineBurstMode.Allowed),
                new TimelineBurstWindow(10_000, 15_000, TimelineBurstMode.Forbidden),
            ]);
        var timeline = CombatTimeline.FromSchedule(schedule);

        Assert.True(timeline.BurstAllowanceAt(5_000));
        // Forbidden 必须压过 Allowed；仅存在 Allowed 时窗外返回 false。
        Assert.False(timeline.BurstAllowanceAt(12_000));
        Assert.False(timeline.BurstAllowanceAt(30_000));
        Assert.True(timeline.IsInside(12_000, TimelineWindowFlags.ActionLocked));

        var forbiddenOnly = CombatTimeline.FromSchedule(new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [new TimelineBurstWindow(10_000, 15_000, TimelineBurstMode.Forbidden)]));
        Assert.False(forbiddenOnly.BurstAllowanceAt(12_000));
        Assert.Null(forbiddenOnly.BurstAllowanceAt(25_000));
    }

    [Fact]
    public void RotationClearDelegatesClearsPlanCallback()
    {
        var invoked = false;
        var plan = PlanDefinition.Create("opener", PlanKind.Opener, PlanActivationPolicy.Explicit)
            .WithSteps([new PlanStepDeclaration("s1")])
            .WithCallback((_, _) =>
            {
                invoked = true;
                return PlanStepResult.Complete;
            });

        var rotation = Rotation.Create()
            .Plans([plan]);

        Assert.NotNull(plan.Callback);
        rotation.ClearDelegates();
        Assert.Null(plan.Callback);
        Assert.False(invoked);
    }

    private static TimelineSchedule CreateSampleSchedule() =>
        new(
            180_000,
            [new TimelineSegment(30_000, 40_000, TimelineWindowFlags.Untargetable)],
            [],
            [new TimelineTarget("boss", 12345u, TimelineTargetRole.Focus, 0L, null, [])],
            []);
}
