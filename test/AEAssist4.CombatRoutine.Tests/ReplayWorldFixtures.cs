namespace AEAssist4.CombatRoutine.Tests;

// 模拟世界回放测试共用的合成 FFLogs 缓存与副本轴（宿主测试与模拟器 CLI 测试共用）。
internal static class ReplayWorldFixtures
{
    public const string EncounterJson = """
        {
          "schedule": {
            "lengthMs": 12000,
            "segments": [],
            "dotBlacklist": [],
            "targets": [
              { "id": "boss", "dataId": 9001, "name": "Boss", "role": "focus", "spawnMs": 0 }
            ],
            "phaseGraph": {
              "initialPhaseId": "p1",
              "phases": [
                { "id": "p1", "transitions": [ { "targetPhaseId": "p2", "priority": 2, "trigger": { "kind": "ability-cast", "actionId": 100 } } ] },
                { "id": "p2", "transitions": [ { "targetPhaseId": "p3", "priority": 2, "trigger": { "kind": "ability-cast", "actionId": 101 } } ] },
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

    public const string EncounterWithFallbackJson = """
        {
          "schedule": {
            "lengthMs": 12000,
            "segments": [],
            "dotBlacklist": [],
            "targets": [
              { "id": "boss", "dataId": 9001, "name": "Boss", "role": "focus", "spawnMs": 0 }
            ],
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

    public const string WeatherEncounterJson = """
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

    public const string WeatherFightJson = """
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

    public static string FightJson(long castTime, bool fallbackCast)
    {
        var fallback = fallbackCast
            ? """{ "timestamp": 105400, "type": "begincast", "sourceID": 10, "targetID": 1, "abilityGameID": 104 },"""
            : string.Empty;
        return $$"""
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
                {{fallback}}
                { "timestamp": {{100000 + castTime}}, "type": "cast", "sourceID": 10, "targetID": 1, "abilityGameID": 101 },
                { "timestamp": 107000, "type": "damage", "sourceID": 1, "targetID": 10, "abilityGameID": 999,
                  "targetHitPoints": 400000, "targetMaxHitPoints": 1000000 },
                { "timestamp": 107900, "type": "targetabilityupdate", "targetID": 10, "targetable": 0 },
                { "timestamp": 109000, "type": "cast", "sourceID": 10, "targetID": 1, "abilityGameID": 102 },
                { "timestamp": 109000, "type": "applybuff", "sourceID": 10, "targetID": 10, "abilityGameID": 200 },
                { "timestamp": 111000, "type": "targetabilityupdate", "targetID": 10, "targetable": 1 },
                { "timestamp": 112000, "type": "death", "sourceID": 10 }
              ]
            }
            """;
    }
}
