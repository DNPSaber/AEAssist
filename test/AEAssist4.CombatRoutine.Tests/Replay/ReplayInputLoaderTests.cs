using System.Numerics;
using AEAssist4.CombatReplay;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Replay;

/// <summary>
/// CRC-005 回归测试：覆盖 <see cref="ReplayInputLoader"/> 畸形 JSONL 恢复、显式 JSON <c>null</c> 默认值保护、
/// 非有限坐标防护、UTF-8 BOM 剥离、<c>BST</c> 职业角色映射，以及 <see cref="ReplayActorTrack.SamplePoseAt"/> 边界采样。
/// </summary>
public sealed class ReplayInputLoaderTests
{
    [Fact]
    public void LoadFromCombatLogJsonlRecoversFromMalformedAndNonObjectLines()
    {
        const string jsonl = """
            {"t":0,"ev":"combat.start","d":{"schemaVersion":1,"fightId":"recover-test","durationMs":10000}}
            {not-valid-json
            [1,2,3]
            {"t":100,"ev":"enc.target_seen","d":{"actorId":10,"dataId":100,"entityKind":"boss","name":"Boss","x":10,"z":20,"isTargetable":true}}
            {"t":500,"ev":"enc.target_seen","d":{"actorId":20,"entityKind":"player","jobId":"BST","partyPos":"D1","name":"Beast","x":0,"z":0}}
            """;

        var timeline = ReplayInputLoader.LoadFromCombatLogJsonl(jsonl);

        Assert.Equal("recover-test", timeline.FightKey);
        Assert.Equal(10_000L, timeline.DurationMs);
        Assert.Equal(2, timeline.Actors.Count);

        var beast = Assert.Single(timeline.Actors, static a => a.ActorId == 20);
        Assert.Equal(JobId.Beastmaster, beast.JobId);
        Assert.Equal(JobRole.MeleeDps, beast.Role);
    }

    [Fact]
    public void LoadFromFflogsJsonHandlesExplicitNullCollectionsAndEntryFields()
    {
        const string fflogsJson = """
            {
              "reportCode": "ABC123",
              "fightId": 1,
              "startTime": 0,
              "endTime": 10000,
              "events": null,
              "actors": null
            }
            """;
        const string augmentJson = """
            {
              "initialEntities": null,
              "events": null,
              "hitRules": null
            }
            """;

        var timeline = ReplayInputLoader.LoadFromFflogsJson(fflogsJson, augmentJson);
        Assert.NotNull(timeline);
        Assert.Empty(timeline.Events);

        const string nullTypeEventJson = """
            {
              "reportCode": "ABC123",
              "fightId": 2,
              "startTime": 0,
              "endTime": 10000,
              "events": [ { "timestamp": 100, "type": null } ],
              "actors": []
            }
            """;
        var timelineNullType = ReplayInputLoader.LoadFromFflogsJson(nullTypeEventJson);
        Assert.NotNull(timelineNullType);
    }

    [Fact]
    public void LoadFromFflogsJsonAndJsonlStripLeadingUtf8Bom()
    {
        const string fflogsJson = "\uFEFF" + """
            {
              "reportCode": "BOMTEST",
              "fightId": 3,
              "startTime": 0,
              "endTime": 5000,
              "events": [],
              "actors": []
            }
            """;
        var fromFflogs = ReplayInputLoader.LoadFromFflogsJson(fflogsJson);
        Assert.NotNull(fromFflogs);

        const string jsonl = "\uFEFF" + """
            {"t":0,"ev":"combat.start","d":{"schemaVersion":1,"fightId":"bom-jsonl","durationMs":4000}}
            """;
        var fromJsonl = ReplayInputLoader.LoadFromCombatLogJsonl(jsonl);
        Assert.Equal("bom-jsonl", fromJsonl.FightKey);
        Assert.Equal(4_000L, fromJsonl.DurationMs);
    }

    [Fact]
    public void BuildFromFflogsAndSamplePoseAtGuardNonFiniteCoordinates()
    {
        var bundle = new FflogsCachedFightBundle
        {
            ReportCode = "NAN123",
            FightId = 1,
            StartTime = 0,
            EndTime = 10_000,
            Actors = [],
            Events =
            [
                new FflogsEncounterEvent
                {
                    Timestamp = 1_000,
                    Type = "cast",
                    SourceId = 1,
                    X = float.NaN,
                    Y = float.PositiveInfinity,
                    Facing = float.NegativeInfinity,
                },
            ],
        };

        var timeline = ReplayInputLoader.BuildFromFflogs(bundle);
        Assert.NotNull(timeline);

        var track = new ReplayActorTrack
        {
            ActorId = 1,
            ObjectId = 1UL,
            Kind = ReplayEntityKind.Player,
            Waypoints =
            [
                new ReplayActorWaypoint(0, float.NaN, float.PositiveInfinity, float.NegativeInfinity, IsTargetable: true),
                new ReplayActorWaypoint(1_000, 10f, 20f, 0f, IsTargetable: false),
            ],
        };

        track.SamplePoseAt(0, out var posStart, out var facingStart, out var movingStart, out var targetableStart);
        Assert.Equal(Vector2.Zero, posStart);
        Assert.Equal(0f, facingStart);
        Assert.False(movingStart);
        Assert.True(targetableStart);

        track.SamplePoseAt(500, out var posMid, out var facingMid, out var movingMid, out _);
        Assert.True(float.IsFinite(posMid.X) && float.IsFinite(posMid.Y));
        Assert.True(float.IsFinite(facingMid));
        Assert.True(movingMid);
        Assert.Equal(new Vector2(5f, 10f), posMid);

        track.SamplePoseAt(2_000, out var posEnd, out _, out var movingEnd, out var targetableEnd);
        Assert.Equal(new Vector2(10f, 20f), posEnd);
        Assert.False(movingEnd);
        Assert.False(targetableEnd);
    }

    [Fact]
    public void ResolveJobRoleMapsBeastmasterToMeleeDps()
    {
        Assert.Equal(JobRole.MeleeDps, ReplayInputLoader.ResolveJobRole(JobId.Beastmaster));
    }
}
