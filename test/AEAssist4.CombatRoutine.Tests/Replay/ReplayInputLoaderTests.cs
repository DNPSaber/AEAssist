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

    [Fact]
    public void BuildFromFflogsNormalizesStatusIdsAndUsesStackField()
    {
        const string json = """
            {
              "reportCode": "STAT1",
              "fightId": 1,
              "startTime": 0,
              "endTime": 10000,
              "actors": [
                { "id": 1, "gameID": 0, "name": "Hero", "type": "Player", "subType": "Samurai" },
                { "id": 10, "gameID": 17822, "name": "Boss", "type": "NPC", "subType": "Boss" }
              ],
              "events": [
                { "timestamp": 1000, "type": "applybuff", "sourceID": 10, "targetID": 1, "abilityGameID": 1002273, "stack": 3, "duration": 12000 },
                { "timestamp": 1500, "type": "applydebuff", "sourceID": 10, "targetID": 1, "abilityGameID": 1001234 },
                { "timestamp": 2000, "type": "applybuffstack", "sourceID": 10, "targetID": 1, "abilityGameID": 1002273, "stack": 4 },
                { "timestamp": 2500, "type": "applydebuffstack", "sourceID": 10, "targetID": 1, "abilityGameID": 1001234, "stack": 0 },
                { "timestamp": 3000, "type": "removebuff", "sourceID": 10, "targetID": 1, "abilityGameID": 1002273 },
                { "timestamp": 3500, "type": "removedebuff", "sourceID": 10, "targetID": 1, "abilityGameID": 1001234 },
                { "timestamp": 4000, "type": "applybuff", "sourceID": 10, "targetID": 1, "abilityGameID": 2273, "stack": 2 }
              ]
            }
            """;

        var timeline = ReplayInputLoader.LoadFromFflogsJson(json);

        Assert.Equal(7, timeline.Events.Count);
        Assert.Equal(2_273u, timeline.Events[0].ActionId);
        Assert.Equal(3u, timeline.Events[0].AuxValue);
        Assert.Equal(12_000L, timeline.Events[0].DurationMs);

        Assert.Equal(1_234u, timeline.Events[1].ActionId);
        Assert.Equal(1u, timeline.Events[1].AuxValue);

        Assert.Equal(2_273u, timeline.Events[2].ActionId);
        Assert.Equal(4u, timeline.Events[2].AuxValue);

        Assert.Equal(1_234u, timeline.Events[3].ActionId);
        Assert.Equal(1u, timeline.Events[3].AuxValue);

        Assert.Equal(ReplayTimelineEventKind.StatusRemoved, timeline.Events[4].Kind);
        Assert.Equal(2_273u, timeline.Events[4].ActionId);

        Assert.Equal(ReplayTimelineEventKind.StatusRemoved, timeline.Events[5].Kind);
        Assert.Equal(1_234u, timeline.Events[5].ActionId);

        // 无 +1M 偏移的状态 ID 保持不变。
        Assert.Equal(2_273u, timeline.Events[6].ActionId);
        Assert.Equal(2u, timeline.Events[6].AuxValue);
    }

    [Theory]
    [InlineData(0f, 1.5707964f)]         // East (+X): 0 -> +PI/2
    [InlineData(1.5707964f, 0f)]         // South (+Z): +PI/2 -> 0
    [InlineData(3.1415927f, -1.5707964f)] // West (-X): PI -> -PI/2
    [InlineData(-1.5707964f, 3.1415927f)] // North (-Z): -PI/2 -> +-PI
    [InlineData(0.7853982f, 0.7853982f)]  // SE (+X, +Z): +PI/4 -> +PI/4
    [InlineData(2.3561945f, -0.7853982f)] // SW (-X, +Z): +3PI/4 -> -PI/4
    [InlineData(-0.7853982f, 2.3561945f)] // NE (+X, -Z): -PI/4 -> +3PI/4
    [InlineData(-2.3561945f, -2.3561945f)] // NW (-X, -Z): -3PI/4 -> -3PI/4
    public void BuildFromFflogsConvertsFacingFromMathPolarToFfxivRadians(float rawPolarRad, float expectedFfxivRad)
    {
        var bundle = new FflogsCachedFightBundle
        {
            ReportCode = "FACE",
            FightId = 1,
            StartTime = 0,
            EndTime = 10_000,
            Actors =
            [
                new FflogsEncounterActor(10, 17822, "Boss", "NPC", "Boss"),
            ],
            Events =
            [
                new FflogsEncounterEvent
                {
                    Timestamp = 1_000,
                    Type = "cast",
                    SourceId = 10,
                    AbilityGameId = 40001u,
                    X = 100f,
                    Y = 100f,
                    Facing = rawPolarRad,
                },
            ],
        };

        var timeline = ReplayInputLoader.BuildFromFflogs(bundle);
        var ev = Assert.Single(timeline.Events);
        Assert.True(ev.FacingRad.HasValue);

        var angularErr = MathF.Abs(MathF.IEEERemainder(ev.FacingRad.Value - expectedFfxivRad, MathF.Tau));
        Assert.True(angularErr < 0.001f, $"raw={rawPolarRad} got={ev.FacingRad.Value} expected={expectedFfxivRad} err={angularErr}");
    }

    [Fact]
    public void BuildFromFflogsConvertsScaled100xResourceFacing()
    {
        var bundle = new FflogsCachedFightBundle
        {
            ReportCode = "FACE100",
            FightId = 1,
            StartTime = 0,
            EndTime = 10_000,
            Actors =
            [
                new FflogsEncounterActor(1, 0, "Hero", "Player", "Bard"),
                new FflogsEncounterActor(10, 17822, "Boss", "NPC", "Boss"),
            ],
            Events =
            [
                new FflogsEncounterEvent
                {
                    Timestamp = 1_000,
                    Type = "cast",
                    SourceId = 10,
                    TargetId = 1,
                    AbilityGameId = 40001u,
                    SourceResources = new FflogsResourceSnapshot(100, 100, 10000f, 10000f, -157f),
                    TargetResources = new FflogsResourceSnapshot(100, 100, 10000f, 11000f, 157f),
                },
            ],
        };

        var timeline = ReplayInputLoader.BuildFromFflogs(bundle);
        var ev = Assert.Single(timeline.Events);
        Assert.NotNull(ev.FacingRad);
        var bossErr = MathF.Abs(MathF.IEEERemainder(ev.FacingRad!.Value - MathF.PI, MathF.Tau));
        Assert.True(bossErr < 0.01f, $"bossErr={bossErr}");

        var hero = Assert.Single(timeline.Actors, a => a.ActorId == 1);
        hero.SamplePoseAt(1_000, out _, out var heroFacing, out _, out _);
        var heroErr = MathF.Abs(MathF.IEEERemainder(heroFacing - 0f, MathF.Tau));
        Assert.True(heroErr < 0.01f, $"heroErr={heroErr}");
    }

    [Fact]
    public void BuildFromFflogsSplitsMultiInstanceNonPlayerActorsAndKeepsPlayersMerged()
    {
        var bundle = new FflogsCachedFightBundle
        {
            ReportCode = "INST",
            FightId = 1,
            StartTime = 0,
            EndTime = 15_000,
            Actors =
            [
                new FflogsEncounterActor(1, 0, "Hero", "Player", "Paladin"),
                new FflogsEncounterActor(10, 17825, "Mirror", "NPC", "NPC"),
            ],
            Events =
            [
                new FflogsEncounterEvent
                {
                    Timestamp = 1_000,
                    Type = "begincast",
                    SourceId = 10,
                    SourceInstance = 1,
                    AbilityGameId = 40100u,
                    Duration = 2_000L,
                },
                new FflogsEncounterEvent
                {
                    Timestamp = 1_000,
                    Type = "begincast",
                    SourceId = 10,
                    SourceInstance = 2,
                    AbilityGameId = 40100u,
                    Duration = 2_000L,
                },
                new FflogsEncounterEvent
                {
                    Timestamp = 3_000,
                    Type = "cast",
                    SourceId = 10,
                    SourceInstance = 1,
                    TargetId = 1,
                    TargetInstance = 2,
                    AbilityGameId = 40100u,
                    X = 80f,
                    Y = 100f,
                },
                new FflogsEncounterEvent
                {
                    Timestamp = 3_000,
                    Type = "cast",
                    SourceId = 10,
                    SourceInstance = 2,
                    TargetId = 1,
                    AbilityGameId = 40100u,
                    X = 120f,
                    Y = 100f,
                },
                new FflogsEncounterEvent
                {
                    Timestamp = 4_000,
                    Type = "targetabilityupdate",
                    SourceId = 10,
                    TargetId = 10,
                    TargetInstance = 2,
                    Targetable = 0,
                },
            ],
        };

        var timeline = ReplayInputLoader.BuildFromFflogs(bundle);

        // 玩家不拆分，镜像 #2 拆分为独立轨道。
        var players = timeline.Actors.Where(a => a.Kind == ReplayEntityKind.Player).ToArray();
        Assert.Single(players);

        var mirror1 = Assert.Single(timeline.Actors, a => a.ActorId == 10);
        var mirror2 = Assert.Single(timeline.Actors, a => a.DataId == 17825u && a.ActorId != 10);
        Assert.NotEqual(mirror1.ObjectId, mirror2.ObjectId);
        Assert.Equal("Mirror #2", mirror2.Name);
        Assert.Equal(mirror1.HitboxRadiusYalms, mirror2.HitboxRadiusYalms);

        var begins = timeline.Events.Where(e => e.Kind == ReplayTimelineEventKind.CastStarted).OrderBy(e => e.X).ToArray();
        Assert.Equal(2, begins.Length);
        Assert.Equal(80f, begins[0].X);
        Assert.Equal(mirror1.ActorId, begins[0].SourceActorId);
        Assert.Equal(120f, begins[1].X);
        Assert.Equal(mirror2.ActorId, begins[1].SourceActorId);

        mirror1.SamplePoseAt(4_000, out var m1Pos, out _, out _, out var m1Tgt);
        mirror2.SamplePoseAt(4_000, out var m2Pos, out _, out _, out var m2Tgt);
        Assert.Equal(new Vector2(80f, 100f), m1Pos);
        Assert.Equal(new Vector2(120f, 100f), m2Pos);
        Assert.False(m1Tgt); // NPC Helper defaults false and stays false.
        Assert.False(m2Tgt);

        var tu = Assert.Single(timeline.Events, e => e.Kind == ReplayTimelineEventKind.TargetabilityChanged);
        Assert.Equal(mirror2.ActorId, tu.TargetActorId);
    }

    [Theory]
    [InlineData(1039, 733u)]
    [InlineData(1047, 733u)]
    [InlineData(1060, 733u)]
    [InlineData(1073, 733u)]
    [InlineData(1042, 777u)]
    [InlineData(1050, 887u)]
    [InlineData(1065, 968u)]
    [InlineData(1068, 1122u)]
    [InlineData(1079, 1238u)]
    [InlineData(1085, 1363u)]
    [InlineData(93, 1226u)]
    [InlineData(100, 1263u)]
    [InlineData(104, 1327u)]
    [InlineData(105, 1327u)]
    [InlineData(1071, 1196u)]
    [InlineData(1082, 1306u)]
    [InlineData(1084, 1362u)]
    [InlineData(2061, 1241u)]
    [InlineData(4548, 1311u)]
    [InlineData(3013, 1372u)]
    public void BuildFromFflogsResolvesVerifiedTerritoryIds(int encounterId, uint expectedTerritoryId)
    {
        var bundle = new FflogsCachedFightBundle
        {
            ReportCode = "TERR",
            FightId = 1,
            EncounterId = encounterId,
            StartTime = 0,
            EndTime = 5_000,
        };

        var timeline = ReplayInputLoader.BuildFromFflogs(bundle);
        Assert.Equal(expectedTerritoryId, timeline.TerritoryId);
    }

    [Fact]
    public void LoadFromCombatLogJsonlSupportsRealGameSchemaAndLazyUpgrade()
    {
        const string jsonl = """
            {"t":0,"ev":"combat.start","d":{"schemaVersion":1,"fightId":"real_t995","territoryId":995,"dutyName":"Hydaelyn","jobId":"Samurai","partyPosition":"D1","weatherId":151}}
            {"t":100,"ev":"enc.event","d":{"kind":"ActionEffect","actorId":1073762431,"actionId":870,"targetId":1073762430,"aux":5998,"actorDataId":13546,"actorHitbox":5.04,"actorX":99.992,"actorZ":89.982,"actorRot":3.133,"effectX":0,"effectZ":0,"targetX":100.022,"targetZ":83.733,"targetRot":-0.008}}
            {"t":200,"ev":"enc.target_seen","d":{"dataId":13546,"name":"Hydaelyn","objectId":1073762431,"x":99.992,"z":89.982,"rot":3.14,"hitbox":5.04,"isBoss":true,"maxHp":13065478}}
            {"t":1000,"ev":"enc.event","d":{"kind":"CastStarted","actorId":1073762431,"actionId":27660,"targetId":1073762431,"actorDataId":13546,"actorX":100.0,"actorZ":90.0,"actorRot":0.5,"castX":100.0,"castZ":100.0,"castRot":-3.142,"castTotalMs":4600,"castRemMs":4880,"effectX":99.0,"effectZ":99.0}}
            {"t":2000,"ev":"enc.event","d":{"kind":"ActionEffect","actorId":1073762431,"actionId":26025,"actorDataId":13546,"actorX":100.0,"actorZ":90.0,"actorRot":3.079,"effectX":105.0,"effectZ":106.0}}
            {"t":3000,"ev":"enc.event","d":{"kind":"StatusApplied","actorId":1073762431,"actionId":2273,"targetId":1073762431,"aux":255,"extraParam":436,"stacks":2,"durationMs":15000}}
            {"t":3500,"ev":"enc.event","d":{"kind":"StatusApplied","actorId":1073762431,"actionId":2877,"targetId":1073762431,"aux":3}}
            {"t":4000,"ev":"enc.event","d":{"kind":"MapEffect","actorId":0,"actionId":131073,"aux":10}}
            {"t":4500,"ev":"frame.actors","d":{"actors":[{"id":1073762430,"x":100.5,"z":84.0,"f":-0.1,"tgt":true,"hp":95000,"kind":"player","jobId":"PLD","pos":"MT","name":"Tank","hitbox":0.5}]}}
            """;

        var timeline = ReplayInputLoader.LoadFromCombatLogJsonl(jsonl);

        Assert.Equal(995u, timeline.TerritoryId);
        Assert.Equal("Hydaelyn", timeline.DutyName);
        Assert.Equal((byte)151, timeline.InitialWeatherId);

        // enc.event 先创建 lazy stub，随后 enc.target_seen 通过 objectId 升级为 Boss。
        var boss = Assert.Single(timeline.Actors, a => a.ActorId == 1073762431L);
        Assert.Equal(ReplayEntityKind.Boss, boss.Kind);
        Assert.Equal("Hydaelyn", boss.Name);
        Assert.Equal(13546u, boss.DataId);
        Assert.Equal(5.04f, boss.HitboxRadiusYalms);
        Assert.Equal(13_065_478u, boss.MaxHp);
        Assert.True(boss.Waypoints.Count >= 3);

        // frame.actors 元数据创建完整的玩家轨道并合并早前缓存的 targetX/targetZ。
        var tank = Assert.Single(timeline.Actors, a => a.ActorId == 1073762430L);
        Assert.Equal(ReplayEntityKind.Player, tank.Kind);
        Assert.Equal(JobId.Paladin, tank.JobId);
        Assert.Equal(JobRole.Tank, tank.Role);
        Assert.Equal(PartyPosition.MT, tank.PartyPosition);
        Assert.Equal("Tank", tank.Name);
        Assert.True(tank.Waypoints.Count >= 2);

        // ActionEffect effectX=0, effectZ=0 -> 回退 actorX/actorZ/actorRot。
        var autoAtk = Assert.Single(timeline.Events, e => e.ActionId == 870u);
        Assert.Equal(13546u, autoAtk.SourceDataId);
        Assert.Equal(99.992f, autoAtk.X);
        Assert.Equal(89.982f, autoAtk.Z);
        Assert.Equal(3.133f, autoAtk.FacingRad);

        // CastStarted 优先 castX/castZ/castRot 与 castTotalMs。
        var cast = Assert.Single(timeline.Events, e => e.Kind == ReplayTimelineEventKind.CastStarted);
        Assert.Equal(100.0f, cast.X);
        Assert.Equal(100.0f, cast.Z);
        Assert.Equal(-3.142f, cast.FacingRad);
        Assert.Equal(4_600L, cast.CastDurationMs);

        // ActionEffect 非零 effectX/effectZ 优先。
        var aoe = Assert.Single(timeline.Events, e => e.ActionId == 26025u);
        Assert.Equal(105.0f, aoe.X);
        Assert.Equal(106.0f, aoe.Z);
        Assert.Equal(3.079f, aoe.FacingRad);

        // StatusApplied extraParam / stacks / aux fallback。
        var s1 = Assert.Single(timeline.Events, e => e.ActionId == 2273u);
        Assert.Equal((ushort)436, s1.ExtraParam);
        Assert.Equal(2u, s1.AuxValue);
        Assert.Equal(15_000L, s1.DurationMs);

        var s2 = Assert.Single(timeline.Events, e => e.ActionId == 2877u);
        Assert.Equal(3u, s2.AuxValue);

        // MapEffect 回退 aux -> MapEffectIndex, actionId -> MapEffectState。
        var mapEff = Assert.Single(timeline.Events, e => e.Kind == ReplayTimelineEventKind.MapEffect);
        Assert.Equal((byte)10, mapEff.MapEffectIndex);
        Assert.Equal(131073u, mapEff.MapEffectState);
    }

    [Fact]
    public void LoadFromCombatLogJsonlPreservesExporterBackwardsCompatibility()
    {
        const string jsonl = """
            {"t":0,"ev":"combat.start","d":{"schemaVersion":1,"fightId":"exp_1","territoryId":1238,"durationMs":5000}}
            {"t":0,"ev":"frame.actors","d":{"actors":[{"id":10,"x":100.0,"z":90.0,"f":0.25,"tgt":true,"hp":5000000}]}}
            {"t":0,"ev":"enc.target_seen","d":{"actorId":10,"objectId":1073741825,"dataId":17822,"name":"Fatebreaker","entityKind":"Boss","hitboxRadius":4.5,"maxHp":10000000,"isTargetable":true,"x":100.0,"z":90.0,"facing":0.25}}
            {"t":1000,"ev":"enc.event","d":{"kind":"CastStarted","sourceActorId":10,"sourceDataId":17822,"actionId":40144,"x":101.0,"z":102.0,"facing":1.2,"castDurationMs":3200}}
            {"t":2000,"ev":"enc.event","d":{"kind":"MapEffect","sourceActorId":0,"mapEffectIndex":4,"mapEffectState":131073}}
            """;

        var timeline = ReplayInputLoader.LoadFromCombatLogJsonl(jsonl);
        var boss = Assert.Single(timeline.Actors);
        Assert.Equal(10L, boss.ActorId);
        Assert.Equal(1073741825UL, boss.ObjectId);
        Assert.Equal(ReplayEntityKind.Boss, boss.Kind);
        Assert.Equal(4.5f, boss.HitboxRadiusYalms);
        Assert.Equal(5000000L, boss.Waypoints[0].CurrentHp);

        var cast = Assert.Single(timeline.Events, e => e.Kind == ReplayTimelineEventKind.CastStarted);
        Assert.Equal(10L, cast.SourceActorId);
        Assert.Equal(17822u, cast.SourceDataId);
        Assert.Equal(101.0f, cast.X);
        Assert.Equal(102.0f, cast.Z);
        Assert.Equal(1.2f, cast.FacingRad);
        Assert.Equal(3_200L, cast.CastDurationMs);

        var mapEff = Assert.Single(timeline.Events, e => e.Kind == ReplayTimelineEventKind.MapEffect);
        Assert.Equal((byte)4, mapEff.MapEffectIndex);
        Assert.Equal(131073u, mapEff.MapEffectState);
    }

    [Fact]
    public void LoadFromCombatLogJsonlSynthesizesFallbackLocalPlayerForLegacyLogs()
    {
        const string jsonl = """
            {"t":0,"ev":"combat.start","d":{"schemaVersion":1,"fightId":"legacy_t995","territoryId":995,"jobId":"Samurai","partyPosition":"D1"}}
            {"t":0,"ev":"enc.target_seen","d":{"dataId":13546,"name":"Hydaelyn","objectId":1073762431,"x":100.0,"z":90.0,"hitbox":5.04,"isBoss":true,"maxHp":13065478}}
            {"t":15000,"ev":"enc.event","d":{"kind":"ActionEffect","actorId":1073762431,"actionId":26071,"targetId":1073762429,"hitsPlayer":true,"targetX":100.4,"targetZ":95.5}}
            {"t":64000,"ev":"enc.event","d":{"kind":"ActionEffect","actorId":1073762431,"actionId":26055,"targetId":268637223,"hitsPlayer":true,"targetX":101.6,"targetZ":101.8,"targetRot":-2.4}}
            """;

        var timeline = ReplayInputLoader.LoadFromCombatLogJsonl(jsonl);

        // 优先选用 0x1000_0000..0x1FFF_FFFF 范围内的真实玩家 ObjectId（268637223），跳过 Trust NPC（1073762429）。
        var player = Assert.Single(timeline.Actors, a => a.Kind == ReplayEntityKind.Player);
        Assert.Equal(268637223L, player.ActorId);
        Assert.Equal(268637223UL, player.ObjectId);
        Assert.Equal(JobId.Samurai, player.JobId);
        Assert.Equal(JobRole.MeleeDps, player.Role);
        Assert.Equal(PartyPosition.D1, player.PartyPosition);
        player.SamplePoseAt(0, out var pos, out _, out _, out var tgt);
        Assert.Equal(new Vector2(101.6f, 101.8f), pos);
        Assert.True(tgt);

        // 无 hitsPlayer 事件时，仍基于 combat.start jobId 补全本地玩家并借用首个 Boss 坐标作为起点。
        const string noHitsJsonl = """
            {"t":0,"ev":"combat.start","d":{"schemaVersion":1,"fightId":"legacy_no_hits","territoryId":995,"jobId":"Reaper","partyPos":"D2"}}
            {"t":0,"ev":"enc.target_seen","d":{"dataId":13546,"name":"Hydaelyn","objectId":1073762431,"x":100.0,"z":90.0,"hitbox":5.04,"isBoss":true}}
            """;

        var noHitsTimeline = ReplayInputLoader.LoadFromCombatLogJsonl(noHitsJsonl);
        var noHitsPlayer = Assert.Single(noHitsTimeline.Actors, a => a.Kind == ReplayEntityKind.Player);
        Assert.Equal(JobId.Reaper, noHitsPlayer.JobId);
        Assert.Equal(PartyPosition.D2, noHitsPlayer.PartyPosition);
        noHitsPlayer.SamplePoseAt(0, out var seedPos, out _, out _, out _);
        Assert.Equal(new Vector2(100.0f, 90.0f), seedPos);
    }

    [Fact]
    public void BuildFromFflogsDefersSpawnForLateHelpersAndPreservesExplicitOrEarlyActors()
    {
        var bundle = new FflogsCachedFightBundle
        {
            ReportCode = "defer_spawn_test",
            FightId = 1,
            StartTime = 1_000L,
            EndTime = 60_000L,
            Actors =
            [
                new FflogsEncounterActor(1, 0L, "Sam", "Player", "Samurai"),
                new FflogsEncounterActor(10, 0x459Bu, "MainBoss", "NPC", "Boss"),
                new FflogsEncounterActor(20, 0x459Cu, "LateHelper", "NPC", "NPC"),
                new FflogsEncounterActor(21, 0x459Du, "EarlyHelper", "NPC", "NPC"),
                new FflogsEncounterActor(22, 0x459Eu, "NoCoordHelper", "NPC", "NPC"),
                new FflogsEncounterActor(23, 0x459Fu, "AugmentStartHelper", "NPC", "NPC"),
            ],
            Events =
            [
                // 主 Boss 与玩家开场即活动，Boss 即使晚出现也不推迟 SpawnAtMs。
                new FflogsEncounterEvent { Timestamp = 31_000L, Type = "begincast", SourceId = 10, TargetId = 1, AbilityGameId = 100u, X = 10000f, Y = 10000f },
                // 晚生成 Helper（首次观测于 t=30s）：应推迟至 29s。
                new FflogsEncounterEvent { Timestamp = 31_000L, Type = "begincast", SourceId = 20, TargetId = 1, AbilityGameId = 200u, X = 11000f, Y = 10000f },
                // 晚生成多实例 Helper #2（首次观测于 t=40s）：应推迟至 39s。
                new FflogsEncounterEvent { Timestamp = 41_000L, Type = "cast", SourceId = 20, SourceInstance = 2, TargetId = 1, AbilityGameId = 201u, X = 9000f, Y = 10000f },
                // 早生成 Helper（首次观测于 t=1.5s <= 2s）：保持 0s。
                new FflogsEncounterEvent { Timestamp = 2_500L, Type = "begincast", SourceId = 21, TargetId = 1, AbilityGameId = 202u, X = 10000f, Y = 9500f },
                // 无坐标事件引用的晚生成 Helper（首次观测于 t=18s）：应推迟至 17s。
                new FflogsEncounterEvent { Timestamp = 19_000L, Type = "tether", SourceId = 22, TargetId = 1, AbilityGameId = 203u },
                // 标记为 PresentAtStart 的增补 Helper 即使事件在 t=25s 也保持 0s。
                new FflogsEncounterEvent { Timestamp = 26_000L, Type = "cast", SourceId = 23, TargetId = 1, AbilityGameId = 204u, X = 10000f, Y = 10500f },
            ],
        };

        var augment = new ReplayAugmentDocument
        {
            InitialEntities =
            [
                new ReplayAugmentEntitySpec
                {
                    ActorId = 23,
                    Kind = "Helper",
                    DataId = 0x459Fu,
                    SpawnAtMs = 0L,
                    IsTargetable = false,
                    X = 100f,
                    Z = 105f,
                },
            ],
            Events =
            [
                new ReplayAugmentEventSpec
                {
                    AtMs = 25_000L,
                    Kind = "EventObjSpawn",
                    SourceActorId = 999L,
                    SourceDataId = 20001u,
                    X = 100f,
                    Z = 100f,
                    Label = "LateObj",
                },
            ],
        };

        var timeline = ReplayInputLoader.BuildFromFflogs(bundle, augment);

        var player = Assert.Single(timeline.Actors, a => a.ActorId == 1L);
        Assert.Equal(0L, player.SpawnAtMs);

        var boss = Assert.Single(timeline.Actors, a => a.ActorId == 10L);
        Assert.Equal(0L, boss.SpawnAtMs);

        var lateHelper = Assert.Single(timeline.Actors, a => a.ActorId == 20L);
        Assert.Equal(29_000L, lateHelper.SpawnAtMs);

        var lateHelperInst2 = Assert.Single(timeline.Actors, a => a.Name == "LateHelper #2");
        Assert.Equal(39_000L, lateHelperInst2.SpawnAtMs);

        var earlyHelper = Assert.Single(timeline.Actors, a => a.ActorId == 21L);
        Assert.Equal(0L, earlyHelper.SpawnAtMs);

        var noCoordHelper = Assert.Single(timeline.Actors, a => a.ActorId == 22L);
        Assert.Equal(17_000L, noCoordHelper.SpawnAtMs);

        var augmentStartHelper = Assert.Single(timeline.Actors, a => a.ActorId == 23L);
        Assert.True(augmentStartHelper.PresentAtStart);
        Assert.Equal(0L, augmentStartHelper.SpawnAtMs);

        var lateObj = Assert.Single(timeline.Actors, a => a.ActorId == 999L);
        Assert.Equal(25_000L, lateObj.SpawnAtMs);
    }
}
