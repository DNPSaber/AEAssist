using System.Text.Json;
using AEAssist4.CombatReplay;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests;
using AEAssist4.Simulation;
using AEAssist4.Timeline.Validator.Generation.Encounter;
using AEAssist4.Timeline.Validator.Validation;
using Xunit;
using ReplayFightTimeline = AEAssist4.CombatReplay.ReplayFightTimeline;
using ReplayInputLoader = AEAssist4.CombatReplay.ReplayInputLoader;
using ValidatorFflogsBundle = AEAssist4.Timeline.Validator.Generation.Encounter.FflogsCachedFightBundle;

namespace AEAssist4.CombatRoutine.AcrTests.Timeline;

// 回放模式（replay-simulator）：用模拟世界阶段图重放上游 ReplayFightTimeline，并与独立判据逐段对时。
public sealed class SimulatorReplayTests
{
    [Fact]
    public void SimulatorReplayMatchesOracleOnNormalAndRecoveryPaths()
    {
        var schedule = ReadSchedule(EncounterJson);
        var fight = JsonSerializer.Deserialize<ValidatorFflogsBundle>(FightJson)!;
        var replay = ReplayInputLoader.LoadFromFflogsJson(FightJson);
        var oracle = new ReplayOracle(101, ["TEST_1"], new(), [
            new("p1"),
            new("p2", Cast: 100),
            new("p3", Cast: 101, Recovery: 104),
            new("p4", Cast: 103, Retirement: 9001),
            new("p5", Effect: 102),
        ]);

        var normal = SimulatorReplay.Run(schedule, oracle, fight, replay);
        Assert.True(normal.Passed);
        Assert.Equal(5, normal.Actual.Length);
        Assert.Equal(new ReplayVisit("p3", 5_000, 0), normal.Actual[2]);
        Assert.Equal(replay.Events.Count, normal.AppliedEvents);

        var dropped = SimulatorReplay.Run(schedule, oracle, fight, replay, drop: 101);
        Assert.True(dropped.Passed);
        Assert.Equal(new ReplayVisit("p3", 5_400, 400), dropped.Actual[2]);

        var mismatched = oracle with
        {
            Boundaries =
            [
                new("p1"),
                new("p2", Cast: 100),
                new("p3", Cast: 103),
                new("p5", Effect: 102),
            ],
        };
        Assert.False(SimulatorReplay.Run(schedule, mismatched, fight, replay).Passed);
    }

    [Fact]
    public void SimulatorReplayCommandWritesReportAndSignalsMismatch()
    {
        using var directory = new TemporaryDirectory();
        var encounterPath = Path.Combine(directory.Path, "test.encounter.json");
        var fightPath = Path.Combine(directory.Path, "TEST_1.json");
        var oraclePath = Path.Combine(directory.Path, "test.replay.json");
        var reportPath = Path.Combine(directory.Path, "report.json");
        File.WriteAllText(encounterPath, EncounterJson);
        File.WriteAllText(fightPath, FightJson);
        var oracle = new ReplayOracle(101, ["TEST_1"], new(), [
            new("p1"),
            new("p2", Cast: 100),
            new("p3", Cast: 101, Recovery: 104),
            new("p4", Cast: 103, Retirement: 9001),
            new("p5", Effect: 102),
        ]);
        File.WriteAllText(oraclePath, EncounterAuthoringJson.Serialize(oracle));

        var passed = SimulatorReplay.RunCommand(encounterPath, oraclePath, directory.Path, reportPath, 0, "training", 100);

        Assert.Equal(0, passed);
        Assert.True(File.Exists(reportPath));
        var report = File.ReadAllText(reportPath);
        Assert.Contains("\"passed\": true", report);
        Assert.Contains("\"phase\": \"p5\"", report);

        var badOracle = oracle with { Boundaries = [new("p1"), new("p2", Cast: 100), new("p3", Cast: 103)] };
        File.WriteAllText(oraclePath, EncounterAuthoringJson.Serialize(badOracle));
        Assert.Equal(1, SimulatorReplay.RunCommand(encounterPath, oraclePath, directory.Path, null, 0, "training", 100));
    }

    [Fact]
    public void SimulatorReplaySupportsWeatherBoundaryAndRejectsOversizedStep()
    {
        var schedule = ReadSchedule(WeatherEncounterJson);
        var fight = JsonSerializer.Deserialize<ValidatorFflogsBundle>(WeatherFightJson)!;
        var replay = ReplayInputLoader.LoadFromFflogsJson(WeatherFightJson);
        var oracle = new ReplayOracle(103, ["WEATHER_3"], new(), [
            new("p1"),
            new("p2", Weather: 105),
        ]);

        var result = SimulatorReplay.Run(schedule, oracle, fight, replay);

        Assert.True(result.Passed);
        Assert.Equal([new ReplayVisit("p1", 0, 0), new ReplayVisit("p2", 1_000, 0)], result.Actual);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SimulatorReplay.Run(schedule, oracle, fight, replay, stepMs: SimulatorReplay.ToleranceMs + 1));
    }

    private static TimelineSchedule ReadSchedule(string json)
    {
        using var document = JsonDocument.Parse(json);
        return TimelineScheduleReader.Read(document.RootElement.GetProperty("schedule"), "test.encounter.json");
    }

    private const string WeatherEncounterJson = """
        {
          "schedule": {
            "lengthMs": 5000,
            "segments": [],
            "dotBlacklist": [],
            "targets": [],
            "phaseGraph": {
              "initialPhaseId": "p1",
              "phases": [
                { "id": "p1", "transitions": [ { "targetPhaseId": "p2", "priority": 2, "trigger": { "kind": "weather-changed", "weatherId": 105 } } ] },
                { "id": "p2", "transitions": [] }
              ]
            }
          }
        }
        """;

    private const string WeatherFightJson = """
        {
          "reportCode": "WEATHER",
          "fightId": 3,
          "encounterId": 103,
          "startTime": 100000,
          "endTime": 105000,
          "kill": true,
          "actors": [
            { "id": 10, "gameID": 9001, "name": "Boss", "type": "NPC", "subType": "Boss" }
          ],
          "events": [
            { "timestamp": 101000, "type": "weather", "weatherID": 105 }
          ]
        }
        """;

    private const string EncounterJson = """
        {
          "schedule": {
            "lengthMs": 12000,
            "segments": [],
            "dotBlacklist": [],
            "targets": [],
            "phaseGraph": {
              "initialPhaseId": "p1",
              "phases": [
                { "id": "p1", "transitions": [ { "targetPhaseId": "p2", "priority": 2, "trigger": { "kind": "ability-cast", "actionId": 100 } } ] },
                { "id": "p2", "transitions": [
                  { "targetPhaseId": "p3", "priority": 2, "trigger": { "kind": "ability-cast", "actionId": 101 } },
                  { "targetPhaseId": "p3", "priority": 0, "entryOffsetMs": 400, "trigger": { "kind": "ability-cast", "actionId": 104 } }
                ] },
                { "id": "p3", "transitions": [ { "targetPhaseId": "p4", "priority": 2, "trigger": { "kind": "all", "children": [
                    { "kind": "hp-below", "hpPercent": 50, "entityDataId": 9001 },
                    { "kind": "targetable-changed", "targetable": false, "entityDataId": 9001 } ] } } ] },
                { "id": "p4", "transitions": [ { "targetPhaseId": "p5", "priority": 2, "trigger": { "kind": "status-changed", "statusId": 200, "gained": true, "entityDataId": 9001 } } ] },
                { "id": "p5", "transitions": [] }
              ]
            }
          }
        }
        """;

    private const string FightJson = """
        {
          "reportCode": "TEST",
          "fightId": 1,
          "encounterId": 101,
          "startTime": 100000,
          "endTime": 112000,
          "kill": true,
          "actors": [
            { "id": 1, "gameID": 0, "name": "Player", "type": "Player" },
            { "id": 10, "gameID": 9001, "name": "Boss", "type": "NPC", "subType": "Boss" }
          ],
          "events": [
            { "timestamp": 101000, "type": "begincast", "sourceID": 10, "targetID": 1, "abilityGameID": 100 },
            { "timestamp": 103000, "type": "cast", "sourceID": 10, "targetID": 1, "abilityGameID": 100 },
            { "timestamp": 105000, "type": "begincast", "sourceID": 10, "targetID": 1, "abilityGameID": 101 },
            { "timestamp": 105400, "type": "begincast", "sourceID": 10, "targetID": 1, "abilityGameID": 104 },
            { "timestamp": 106000, "type": "cast", "sourceID": 10, "targetID": 1, "abilityGameID": 101 },
            { "timestamp": 107000, "type": "damage", "sourceID": 1, "targetID": 10, "abilityGameID": 999,
              "targetHitPoints": 400000, "targetMaxHitPoints": 1000000 },
            { "timestamp": 107900, "type": "targetabilityupdate", "targetID": 10, "targetable": 0 },
            { "timestamp": 108000, "type": "begincast", "sourceID": 10, "targetID": 1, "abilityGameID": 103 },
            { "timestamp": 109000, "type": "cast", "sourceID": 10, "targetID": 1, "abilityGameID": 102 },
            { "timestamp": 109000, "type": "applybuff", "sourceID": 10, "targetID": 10, "abilityGameID": 200 },
            { "timestamp": 111000, "type": "targetabilityupdate", "targetID": 10, "targetable": 1 },
            { "timestamp": 112000, "type": "death", "sourceID": 10 }
          ]
        }
        """;
}
