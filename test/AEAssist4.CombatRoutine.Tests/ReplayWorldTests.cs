using System.Text.Json;
using AEAssist4.CombatReplay;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Simulation;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 上游 ReplayFightTimeline 驱动模拟世界时间轴阶段图：读条/状态/血量/可选中/入场与天气触发。
public sealed class ReplayWorldTests
{
    [Fact]
    public void ReplayTimelineDrivesWorldPhaseGraphAndStripsScheduleTargets()
    {
        var schedule = ReadSchedule(ReplayWorldFixtures.EncounterJson);
        var timeline = ReplayInputLoader.LoadFromFflogsJson(
            ReplayWorldFixtures.FightJson(castTime: 6_000, fallbackCast: false));

        var first = Run(schedule, timeline, dropFirstCast: 0);
        var second = Run(schedule, timeline, dropFirstCast: 0);

        Assert.Equal(5, first.Visits.Count);
        Assert.Equal(new ReplayWorldPhaseVisit("p1", 0, 0), first.Visits[0]);
        Assert.Equal(new ReplayWorldPhaseVisit("p2", 1_000, 0), first.Visits[1]);
        Assert.Equal(new ReplayWorldPhaseVisit("p3", 5_000, 0), first.Visits[2]);
        Assert.Equal(new ReplayWorldPhaseVisit("p4", 7_900, 0), first.Visits[3]);
        Assert.Equal(new ReplayWorldPhaseVisit("p5", 9_000, 0), first.Visits[4]);
        Assert.Equal(timeline.Events.Count, first.AppliedEvents);
        Assert.Equal(timeline.DurationMs, first.ElapsedMs);
        // 目标表已剥离：世界只剩玩家与回放演员，回放记录的可选中边沿没有被时间轴目标表覆盖。
        Assert.Equal(0, first.TimelineTargetCount);
        Assert.Equal(first.Visits, second.Visits);
        Assert.Equal(first.AppliedEvents, second.AppliedEvents);
    }

    [Fact]
    public void DropFirstCastFallsBackToRecoveryEdgeAndKeepsEntryClockOffset()
    {
        var schedule = ReadSchedule(ReplayWorldFixtures.EncounterWithFallbackJson);
        var timeline = ReplayInputLoader.LoadFromFflogsJson(
            ReplayWorldFixtures.FightJson(castTime: 6_000, fallbackCast: true));

        var normal = Run(schedule, timeline, dropFirstCast: 0);
        var dropped = Run(schedule, timeline, dropFirstCast: 101);

        Assert.Equal(new ReplayWorldPhaseVisit("p3", 5_000, 0), normal.Visits[2]);
        Assert.Equal(new ReplayWorldPhaseVisit("p3", 5_400, 400), dropped.Visits[2]);
        Assert.Equal(new ReplayWorldPhaseVisit("p4", 7_900, 0), dropped.Visits[3]);
        Assert.Equal(new ReplayWorldPhaseVisit("p5", 9_000, 0), dropped.Visits[4]);
    }

    [Theory]
    [InlineData(102000, false, 0, 2000)]
    [InlineData(103000, false, 2000, 2000)]
    [InlineData(103000, true, 3000, 3000)]
    public void ActorSpawnRespectsExplicitAndInferredTimingAndUnfinishedCastDoesNotStick(
        long firstCast, bool explicitSpawn, long spawnAtMs, long phaseAtMs)
    {
        var fightJson = $$"""
            {
              "reportCode": "SPAWN",
              "fightId": 2,
              "encounterId": 102,
              "startTime": 100000,
              "endTime": 110000,
              "kill": true,
              "actors": [
                { "id": 10, "gameID": 9001, "name": "Boss", "type": "NPC", "subType": "Boss" },
                { "id": 11, "gameID": 9002, "name": "Add", "type": "NPC" }
              ],
              "events": [
                { "timestamp": 101000, "type": "begincast", "sourceID": 10, "targetID": 1, "abilityGameID": 300 },
                { "timestamp": {{firstCast}}, "type": "begincast", "sourceID": 11, "targetID": 10, "abilityGameID": 400 },
                { "timestamp": 104000, "type": "applybuff", "sourceID": 10, "targetID": 10, "abilityGameID": 500 }
              ]
            }
            """;
        const string encounterJson = """
            {
              "schedule": {
                "lengthMs": 10000,
                "segments": [],
                "dotBlacklist": [],
                "targets": [],
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "transitions": [ { "targetPhaseId": "p2", "priority": 2, "trigger": { "kind": "actor-spawn", "entityDataId": 9002 } } ] },
                    { "id": "p2", "transitions": [] }
                  ]
                }
              }
            }
            """;

        const string augment = """
            { "initialEntities": [ { "actorId": 11, "kind": "Helper", "dataId": 9002, "spawnAtMs": 3000 } ] }
            """;
        var timeline = ReplayInputLoader.LoadFromFflogsJson(fightJson, explicitSpawn ? augment : null);
        Assert.Equal(spawnAtMs, Assert.Single(timeline.Actors, actor => actor.ActorId == 11).SpawnAtMs);
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Level = 100 });
        world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress });
        var player = new ReplayWorldPlayer(world, timeline, new FightSchedule(ReadSchedule(encounterJson)));
        player.RunAll();

        Assert.Equal(
            [new ReplayWorldPhaseVisit("p1", 0, 0), new ReplayWorldPhaseVisit("p2", phaseAtMs, 0)],
            player.PhaseVisits);
        var boss = Assert.Single(world.Entities.ToArray(), entity => entity.Snapshot.DataId == 9001);
        Assert.NotEqual(true, boss.Snapshot.IsCasting);
    }

    [Fact]
    public void WeatherChangedEventDrivesWorldPhaseTransition()
    {
        var schedule = ReadSchedule(ReplayWorldFixtures.WeatherEncounterJson);
        var timeline = ReplayInputLoader.LoadFromFflogsJson(ReplayWorldFixtures.WeatherFightJson);

        var result = Run(schedule, timeline, dropFirstCast: 0);

        Assert.Equal(
            [new ReplayWorldPhaseVisit("p1", 0, 0), new ReplayWorldPhaseVisit("p2", 1_000, 0)],
            result.Visits);
    }

    [Fact]
    public void ReplayFrameEventsKeepReplayEventTimestamp()
    {
        var schedule = ReadSchedule(ReplayWorldFixtures.EncounterJson);
        var timeline = ReplayInputLoader.LoadFromFflogsJson(
            ReplayWorldFixtures.FightJson(castTime: 6_000, fallbackCast: false));
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100 });
        world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress });
        var player = new ReplayWorldPlayer(
            world,
            timeline,
            new FightSchedule(schedule),
            drainUnpublishedEvents: false);
        player.RunTo(1_500);

        var buffer = new CombatEvent[64];
        var written = world.CopyEvents(long.MinValue, 1_500, buffer, out var loss);

        Assert.Equal(EventLossKind.Complete, loss.Kind);
        var events = buffer.AsSpan(0, written).ToArray();
        Assert.Contains(events, ev => ev.Kind == CombatEventKind.CastStarted && ev.ObservedAtMs == 1_000);
        Assert.DoesNotContain(events, ev => ev.ObservedAtMs == 900);
    }

    [Fact]
    public void PlayActionTimelineEventDrivesPhaseTransition()
    {
        const string encounterJson = """
            {
              "schedule": {
                "lengthMs": 2000,
                "segments": [],
                "dotBlacklist": [],
                "targets": [],
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "transitions": [ { "targetPhaseId": "p2", "priority": 2, "trigger": { "kind": "action-timeline", "timelineId": 456, "entityDataId": 9001 } } ] },
                    { "id": "p2", "transitions": [] }
                  ]
                }
              }
            }
            """;
        var timeline = new ReplayFightTimeline
        {
            DurationMs = 2_000,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 10,
                    ObjectId = 0x100,
                    DataId = 9001,
                    Name = "Boss",
                    Kind = ReplayEntityKind.Boss,
                    MaxHp = 100_000,
                },
            ],
            Events =
            [
                new ReplayTimelineEvent
                {
                    Sequence = 1,
                    AtMs = 1_000,
                    Kind = ReplayTimelineEventKind.PlayActionTimeline,
                    SourceActorId = 10,
                    ActionId = 456,
                },
            ],
        };

        var result = Run(ReadSchedule(encounterJson), timeline, dropFirstCast: 0);

        Assert.Equal(
            [new ReplayWorldPhaseVisit("p1", 0, 0), new ReplayWorldPhaseVisit("p2", 1_000, 0)],
            result.Visits);
    }

    [Fact]
    public void NonBossFirstMentionInsideFirstSecondStillProducesActorSpawn()
    {
        const string encounterJson = """
            {
              "schedule": {
                "lengthMs": 1000,
                "segments": [],
                "dotBlacklist": [],
                "targets": [],
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "transitions": [ { "targetPhaseId": "p2", "priority": 2, "trigger": { "kind": "actor-spawn", "entityDataId": 9002 } } ] },
                    { "id": "p2", "transitions": [] }
                  ]
                }
              }
            }
            """;
        var timeline = new ReplayFightTimeline
        {
            DurationMs = 1_000,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 10,
                    ObjectId = 0x100,
                    DataId = 9001,
                    Name = "Boss",
                    Kind = ReplayEntityKind.Boss,
                    MaxHp = 100_000,
                },
                new ReplayActorTrack
                {
                    ActorId = 11,
                    ObjectId = 0x200,
                    DataId = 9002,
                    Name = "Add",
                    Kind = ReplayEntityKind.Helper,
                    MaxHp = 50_000,
                },
            ],
            Events =
            [
                new ReplayTimelineEvent
                {
                    Sequence = 1,
                    AtMs = 500,
                    Kind = ReplayTimelineEventKind.StatusApplied,
                    SourceActorId = 10,
                    TargetActorId = 11,
                    ActionId = 500,
                    AuxValue = 1,
                },
            ],
        };

        var result = Run(ReadSchedule(encounterJson), timeline, dropFirstCast: 0);

        Assert.Equal(
            [new ReplayWorldPhaseVisit("p1", 0, 0), new ReplayWorldPhaseVisit("p2", 500, 0)],
            result.Visits);
    }

    [Fact]
    public void InvertedActorLifecycleStaysAbsent()
    {
        const string encounterJson = """
            {
              "schedule": {
                "lengthMs": 3000,
                "segments": [],
                "dotBlacklist": [],
                "targets": [],
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "transitions": [ { "targetPhaseId": "p2", "priority": 2, "trigger": { "kind": "actor-spawn", "entityDataId": 9002 } } ] },
                    { "id": "p2", "transitions": [] }
                  ]
                }
              }
            }
            """;
        var timeline = new ReplayFightTimeline
        {
            DurationMs = 3_000,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 10,
                    ObjectId = 0x100,
                    DataId = 9001,
                    Name = "Boss",
                    Kind = ReplayEntityKind.Boss,
                    MaxHp = 100_000,
                },
                new ReplayActorTrack
                {
                    ActorId = 11,
                    ObjectId = 0x200,
                    DataId = 9002,
                    Name = "Invalid Add",
                    Kind = ReplayEntityKind.Helper,
                    SpawnAtMs = 2_000,
                    DespawnAtMs = 1_000,
                },
            ],
            Events = [],
        };

        var result = Run(ReadSchedule(encounterJson), timeline, dropFirstCast: 0);

        Assert.Equal([new ReplayWorldPhaseVisit("p1", 0, 0)], result.Visits);
        Assert.DoesNotContain(9002u, result.EntityDataIds);
    }

    [Fact]
    public void CombatLogEventHpFieldsDriveHpBelowPhase()
    {
        const string jsonl = """
            {"t":0,"ev":"combat.start","d":{"territoryId":1,"fightId":"CLHP","reportCode":"CLHP","encounterId":1,"weatherId":1}}
            {"t":0,"ev":"enc.target_seen","d":{"actorId":10,"dataId":9001,"name":"Boss","entityKind":"Boss","maxHp":100000,"isTargetable":true}}
            {"t":1000,"ev":"enc.event","d":{"kind":"StatusApplied","sourceActorId":10,"targetActorId":10,"actionId":1,"targetHp":40000,"targetMaxHp":100000}}
            {"t":2000,"ev":"combat.end","d":{"durationMs":2000}}
            """;
        const string encounterJson = """
            {
              "schedule": {
                "lengthMs": 2000,
                "segments": [],
                "dotBlacklist": [],
                "targets": [],
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "transitions": [ { "targetPhaseId": "p2", "priority": 2, "trigger": { "kind": "hp-below", "hpPercent": 50, "entityDataId": 9001 } } ] },
                    { "id": "p2", "transitions": [] }
                  ]
                }
              }
            }
            """;

        var timeline = ReplayInputLoader.LoadFromCombatLogJsonl(jsonl, "CLHP");
        var result = Run(ReadSchedule(encounterJson), timeline, dropFirstCast: 0);

        Assert.Equal(
            [new ReplayWorldPhaseVisit("p1", 0, 0), new ReplayWorldPhaseVisit("p2", 1_000, 0)],
            result.Visits);
    }

    [Fact]
    public void EventAtZeroIsEvaluatedAtZero()
    {
        const string encounterJson = """
            {
              "schedule": {
                "lengthMs": 1000,
                "segments": [],
                "dotBlacklist": [],
                "targets": [],
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "transitions": [ { "targetPhaseId": "p2", "priority": 2, "trigger": { "kind": "ability-cast", "actionId": 100 } } ] },
                    { "id": "p2", "transitions": [] }
                  ]
                }
              }
            }
            """;
        var timeline = new ReplayFightTimeline
        {
            DurationMs = 1_000,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 10,
                    ObjectId = 0x100,
                    DataId = 9001,
                    Name = "Boss",
                    Kind = ReplayEntityKind.Boss,
                    MaxHp = 100_000,
                },
            ],
            Events =
            [
                new ReplayTimelineEvent
                {
                    Sequence = 1,
                    AtMs = 0,
                    Kind = ReplayTimelineEventKind.CastStarted,
                    SourceActorId = 10,
                    ActionId = 100,
                },
            ],
        };

        var result = Run(ReadSchedule(encounterJson), timeline, dropFirstCast: 0);

        Assert.Equal(
            [new ReplayWorldPhaseVisit("p1", 0, 0), new ReplayWorldPhaseVisit("p2", 0, 0)],
            result.Visits);
    }

    [Fact]
    public void ExplicitInitialNonBossTrackIsPresentAtStart()
    {
        var timeline = new ReplayFightTimeline
        {
            DurationMs = 1_000,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 10,
                    ObjectId = 0x100,
                    DataId = 9001,
                    Name = "Boss",
                    Kind = ReplayEntityKind.Boss,
                    MaxHp = 100_000,
                },
                new ReplayActorTrack
                {
                    ActorId = 11,
                    ObjectId = 0x200,
                    DataId = 9002,
                    Name = "Initial Helper",
                    Kind = ReplayEntityKind.Helper,
                    PresentAtStart = true,
                    Waypoints =
                    [
                        new ReplayActorWaypoint(0, 1f, 2f, 0f, true),
                    ],
                },
            ],
            Events = [],
        };

        var result = Run(ReadSchedule(ReplayWorldFixtures.EncounterJson), timeline, dropFirstCast: 0);

        Assert.Contains(9002u, result.EntityDataIds);
    }

    [Fact]
    public void WaypointHpDrivesHpBelowPhase()
    {
        const string encounterJson = """
            {
              "schedule": {
                "lengthMs": 1000,
                "segments": [],
                "dotBlacklist": [],
                "targets": [],
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "transitions": [ { "targetPhaseId": "p2", "priority": 2, "trigger": { "kind": "hp-below", "hpPercent": 50, "entityDataId": 9001 } } ] },
                    { "id": "p2", "transitions": [] }
                  ]
                }
              }
            }
            """;
        var timeline = new ReplayFightTimeline
        {
            DurationMs = 1_000,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 10,
                    ObjectId = 0x100,
                    DataId = 9001,
                    Name = "Boss",
                    Kind = ReplayEntityKind.Boss,
                    MaxHp = 100_000,
                    Waypoints =
                    [
                        new ReplayActorWaypoint(1_000, 0f, 0f, 0f, true, 40_000),
                    ],
                },
            ],
            Events = [],
        };

        var result = Run(ReadSchedule(encounterJson), timeline, dropFirstCast: 0);

        Assert.Equal(
            [new ReplayWorldPhaseVisit("p1", 0, 0), new ReplayWorldPhaseVisit("p2", 1_000, 0)],
            result.Visits);
    }

    [Fact]
    public void EventObjSpawnResetsLifecycleAfterDespawn()
    {
        const string encounterJson = """
            {
              "schedule": {
                "lengthMs": 3000,
                "segments": [],
                "dotBlacklist": [],
                "targets": [],
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "transitions": [ { "targetPhaseId": "p2", "priority": 2, "trigger": { "kind": "actor-spawn", "entityDataId": 9002 } } ] },
                    { "id": "p2", "transitions": [ { "targetPhaseId": "p3", "priority": 2, "trigger": { "kind": "actor-despawn", "entityDataId": 9002 } } ] },
                    { "id": "p3", "transitions": [ { "targetPhaseId": "p4", "priority": 2, "trigger": { "kind": "actor-spawn", "entityDataId": 9002 } } ] },
                    { "id": "p4", "transitions": [ { "targetPhaseId": "p5", "priority": 2, "trigger": { "kind": "actor-despawn", "entityDataId": 9002 } } ] },
                    { "id": "p5", "transitions": [] }
                  ]
                }
              }
            }
            """;
        var timeline = new ReplayFightTimeline
        {
            DurationMs = 3_000,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 10,
                    ObjectId = 0x100,
                    DataId = 9001,
                    Name = "Boss",
                    Kind = ReplayEntityKind.Boss,
                    MaxHp = 100_000,
                },
                new ReplayActorTrack
                {
                    ActorId = 11,
                    ObjectId = 0x200,
                    DataId = 9002,
                    Name = "Tower",
                    Kind = ReplayEntityKind.EventObj,
                    SpawnAtMs = 1_000,
                    DespawnAtMs = 2_500,
                },
            ],
            Events =
            [
                new ReplayTimelineEvent { Sequence = 1, AtMs = 1_000, Kind = ReplayTimelineEventKind.EventObjSpawn, SourceActorId = 11 },
                new ReplayTimelineEvent { Sequence = 2, AtMs = 1_500, Kind = ReplayTimelineEventKind.EventObjDespawn, SourceActorId = 11 },
                new ReplayTimelineEvent { Sequence = 3, AtMs = 2_000, Kind = ReplayTimelineEventKind.EventObjSpawn, SourceActorId = 11 },
                new ReplayTimelineEvent { Sequence = 4, AtMs = 2_500, Kind = ReplayTimelineEventKind.EventObjDespawn, SourceActorId = 11 },
            ],
        };

        var result = Run(ReadSchedule(encounterJson), timeline, dropFirstCast: 0);

        Assert.Equal(
            [
                new ReplayWorldPhaseVisit("p1", 0, 0),
                new ReplayWorldPhaseVisit("p2", 1_000, 0),
                new ReplayWorldPhaseVisit("p3", 1_500, 0),
                new ReplayWorldPhaseVisit("p4", 2_000, 0),
                new ReplayWorldPhaseVisit("p5", 2_500, 0),
            ],
            result.Visits);
    }

    [Fact]
    public void UntargetableWindowSurvivesReplayEntityUpdates()
    {
        var schedule = new TimelineSchedule(
            1_000,
            [new TimelineSegment(0, 1_000, TimelineWindowFlags.Untargetable)],
            [],
            [],
            []);
        var timeline = new ReplayFightTimeline
        {
            DurationMs = 1_000,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 10,
                    ObjectId = 0x100,
                    DataId = 9001,
                    Name = "Boss",
                    Kind = ReplayEntityKind.Boss,
                    MaxHp = 100_000,
                },
            ],
            Events =
            [
                new ReplayTimelineEvent
                {
                    Sequence = 1,
                    AtMs = 500,
                    Kind = ReplayTimelineEventKind.StatusApplied,
                    SourceActorId = 10,
                    TargetActorId = 10,
                    ActionId = 500,
                    TargetHp = 40_000,
                    TargetMaxHp = 100_000,
                },
            ],
        };
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100 });
        world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress });
        var player = new ReplayWorldPlayer(world, timeline, new FightSchedule(schedule));
        player.RunTo(600);

        var boss = Assert.Single(world.Entities.ToArray(), entity => entity.Snapshot.DataId == 9001);
        Assert.NotEqual(true, boss.Snapshot.IsTargetable);
    }

    [Fact]
    public void ZeroActionIdStateEventsAreSkipped()
    {
        const string encounterJson = """
            {
              "schedule": {
                "lengthMs": 2000,
                "segments": [],
                "dotBlacklist": [],
                "targets": [],
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "transitions": [ { "targetPhaseId": "p2", "priority": 2, "trigger": { "kind": "ability-cast", "actionId": 100 } } ] },
                    { "id": "p2", "transitions": [] }
                  ]
                }
              }
            }
            """;
        var timeline = new ReplayFightTimeline
        {
            DurationMs = 2_000,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 10,
                    ObjectId = 0x100,
                    DataId = 9001,
                    Name = "Boss",
                    Kind = ReplayEntityKind.Boss,
                    MaxHp = 100_000,
                },
            ],
            Events =
            [
                new ReplayTimelineEvent { Sequence = 1, AtMs = 500, Kind = ReplayTimelineEventKind.StatusApplied, SourceActorId = 10, TargetActorId = 10 },
                new ReplayTimelineEvent { Sequence = 2, AtMs = 1_000, Kind = ReplayTimelineEventKind.CastStarted, SourceActorId = 10 },
            ],
        };

        var result = Run(ReadSchedule(encounterJson), timeline, dropFirstCast: 0);

        Assert.Equal([new ReplayWorldPhaseVisit("p1", 0, 0)], result.Visits);
    }

    [Fact]
    public void ActorTrackSpawnAndDespawnDrivePhaseTransitionsWithoutEventEdges()
    {
        const string encounterJson = """
            {
              "schedule": {
                "lengthMs": 3000,
                "segments": [],
                "dotBlacklist": [],
                "targets": [],
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "transitions": [ { "targetPhaseId": "p2", "priority": 2, "trigger": { "kind": "actor-spawn", "entityDataId": 9002 } } ] },
                    { "id": "p2", "transitions": [ { "targetPhaseId": "p3", "priority": 2, "trigger": { "kind": "actor-despawn", "entityDataId": 9002 } } ] },
                    { "id": "p3", "transitions": [] }
                  ]
                }
              }
            }
            """;
        var timeline = new ReplayFightTimeline
        {
            DurationMs = 3_000,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 10,
                    ObjectId = 0x100,
                    DataId = 9001,
                    Name = "Boss",
                    Kind = ReplayEntityKind.Boss,
                    MaxHp = 100_000,
                },
                new ReplayActorTrack
                {
                    ActorId = 11,
                    ObjectId = 0x200,
                    DataId = 9002,
                    Name = "Add",
                    Kind = ReplayEntityKind.Helper,
                    MaxHp = 50_000,
                    SpawnAtMs = 1_000,
                    DespawnAtMs = 2_000,
                },
            ],
            Events =
            [
                new ReplayTimelineEvent
                {
                    Sequence = 1,
                    AtMs = 2_500,
                    Kind = ReplayTimelineEventKind.StatusApplied,
                    SourceActorId = 10,
                    TargetActorId = 11,
                    ActionId = 500,
                    AuxValue = 1,
                },
            ],
        };

        var result = Run(ReadSchedule(encounterJson), timeline, dropFirstCast: 0);

        Assert.Equal(
            [new ReplayWorldPhaseVisit("p1", 0, 0), new ReplayWorldPhaseVisit("p2", 1_000, 0), new ReplayWorldPhaseVisit("p3", 2_000, 0)],
            result.Visits);
        // 销毁后迟到的事件不能再把已离场实体加回实体表。
        Assert.DoesNotContain(9002u, result.EntityDataIds);
    }

    [Fact]
    public void InitialUntargetableEntityDoesNotEmitTargetableChange()
    {
        const string encounterJson = """
            {
              "schedule": {
                "lengthMs": 1000,
                "segments": [],
                "dotBlacklist": [],
                "targets": [],
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "transitions": [ { "targetPhaseId": "p2", "priority": 2, "trigger": { "kind": "targetable-changed", "targetable": true, "entityDataId": 9001 } } ] },
                    { "id": "p2", "transitions": [] }
                  ]
                }
              }
            }
            """;
        var timeline = new ReplayFightTimeline
        {
            DurationMs = 1_000,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 10,
                    ObjectId = 0x100,
                    DataId = 9001,
                    Name = "Dormant Boss",
                    Kind = ReplayEntityKind.Boss,
                    MaxHp = 100_000,
                    InitialTargetable = false,
                },
            ],
        };

        var result = Run(ReadSchedule(encounterJson), timeline, dropFirstCast: 0);

        Assert.Equal([new ReplayWorldPhaseVisit("p1", 0, 0)], result.Visits);
    }

    [Fact]
    public void LogTargetabilityFalseSurvivesGlobalWindowEnd()
    {
        const string encounterJson = """
            {
              "schedule": {
                "lengthMs": 1500,
                "segments": [
                  { "startMs": 0, "endMs": 1000, "window": "untargetable" }
                ],
                "dotBlacklist": [],
                "targets": [],
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "transitions": [ { "targetPhaseId": "p2", "priority": 2, "trigger": { "kind": "targetable-changed", "targetable": true, "entityDataId": 9001 } } ] },
                    { "id": "p2", "transitions": [] }
                  ]
                }
              }
            }
            """;
        var timeline = new ReplayFightTimeline
        {
            DurationMs = 1_500,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 10,
                    ObjectId = 0x100,
                    DataId = 9001,
                    Name = "Boss",
                    Kind = ReplayEntityKind.Boss,
                    MaxHp = 100_000,
                },
            ],
            Events =
            [
                new ReplayTimelineEvent
                {
                    Sequence = 1,
                    AtMs = 500,
                    Kind = ReplayTimelineEventKind.TargetabilityChanged,
                    SourceActorId = 10,
                    TargetActorId = 10,
                    AuxValue = 0,
                },
            ],
        };

        var result = Run(ReadSchedule(encounterJson), timeline, dropFirstCast: 0);

        Assert.Equal([new ReplayWorldPhaseVisit("p1", 0, 0)], result.Visits);
    }

    [Fact]
    public void SameTimeWaypointHpDoesNotOverrideLaterEventHp()
    {
        const string encounterJson = """
            {
              "schedule": {
                "lengthMs": 1500,
                "segments": [],
                "dotBlacklist": [],
                "targets": [],
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "transitions": [ { "targetPhaseId": "p2", "priority": 2, "trigger": { "kind": "hp-below", "hpPercent": 50, "entityDataId": 9001 } } ] },
                    { "id": "p2", "transitions": [] }
                  ]
                }
              }
            }
            """;
        var timeline = new ReplayFightTimeline
        {
            DurationMs = 1_500,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 10,
                    ObjectId = 0x100,
                    DataId = 9001,
                    Name = "Boss",
                    Kind = ReplayEntityKind.Boss,
                    MaxHp = 100_000,
                    Waypoints =
                    [
                        new ReplayActorWaypoint(1_000, 0f, 0f, 0f, true, 80_000),
                    ],
                },
            ],
            Events =
            [
                new ReplayTimelineEvent
                {
                    Sequence = 1,
                    AtMs = 1_000,
                    Kind = ReplayTimelineEventKind.StatusApplied,
                    SourceActorId = 10,
                    TargetActorId = 10,
                    ActionId = 1,
                    TargetHp = 40_000,
                    TargetMaxHp = 100_000,
                },
            ],
        };

        var result = Run(ReadSchedule(encounterJson), timeline, dropFirstCast: 0);

        Assert.Equal(
            [new ReplayWorldPhaseVisit("p1", 0, 0), new ReplayWorldPhaseVisit("p2", 1_000, 0)],
            result.Visits);
    }

    [Fact]
    public void SameTimeActorSpawnKeepsDeathEvent()
    {
        const string encounterJson = """
            {
              "schedule": {
                "lengthMs": 1500,
                "segments": [],
                "dotBlacklist": [],
                "targets": [],
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "transitions": [] }
                  ]
                }
              }
            }
            """;
        var timeline = new ReplayFightTimeline
        {
            DurationMs = 1_500,
            Actors =
            [
                new ReplayActorTrack
                {
                    ActorId = 10,
                    ObjectId = 0x100,
                    DataId = 9001,
                    Name = "Boss",
                    Kind = ReplayEntityKind.Boss,
                    MaxHp = 100_000,
                },
                new ReplayActorTrack
                {
                    ActorId = 11,
                    ObjectId = 0x200,
                    DataId = 9002,
                    Name = "Add",
                    Kind = ReplayEntityKind.Helper,
                    MaxHp = 100_000,
                    SpawnAtMs = 1_000,
                },
            ],
            Events =
            [
                new ReplayTimelineEvent
                {
                    Sequence = 1,
                    AtMs = 1_000,
                    Kind = ReplayTimelineEventKind.Death,
                    SourceActorId = 10,
                    TargetActorId = 11,
                },
            ],
        };
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100 });
        world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress });
        var player = new ReplayWorldPlayer(world, timeline, new FightSchedule(ReadSchedule(encounterJson)));
        player.RunTo(1_000);

        var add = Assert.Single(world.Entities.ToArray(), entity => entity.Snapshot.DataId == 9002);
        Assert.True(add.Snapshot.IsDead);
    }

    private static TimelineSchedule ReadSchedule(string json)
    {
        using var document = JsonDocument.Parse(json);
        return TimelineScheduleReader.Read(document.RootElement.GetProperty("schedule"), "encounter.json");
    }

    private static RunResult Run(TimelineSchedule schedule, ReplayFightTimeline timeline, uint dropFirstCast)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100 });
        world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress });
        var player = new ReplayWorldPlayer(world, timeline, new FightSchedule(schedule), ReplayWorldPlayer.DefaultStepMs, dropFirstCast);
        player.RunAll();
        var entityDataIds = world.Entities.ToArray().Select(entity => entity.Snapshot.DataId).ToArray();
        return new RunResult(player.PhaseVisits, player.AppliedEvents, player.ElapsedMs, world.TimelineTargets.Length, entityDataIds);
    }

    private sealed record RunResult(
        IReadOnlyList<ReplayWorldPhaseVisit> Visits,
        int AppliedEvents,
        long ElapsedMs,
        int TimelineTargetCount,
        IReadOnlyList<uint> EntityDataIds);
}
