using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline behavioral regression tests for M10S The Xtremes (m10s, Territory 1323, CFC 1071):
/// verifies Icon 660 ownership, Lumina SimpleAoe durations, Insane Air 60y cone shape &amp; P4 Xtreme cleanse-swap
/// &amp; 46568/46569 promotion, Bailout 15y defamation avoidance, Blue Xtreme Wave 30y stretch chord math,
/// Cutback Blaze post-cast expiry window, Deep Varial 47249/46547 race guard, unified Hot Impact Icon 259,
/// Deep Aerial dead-healer flex, Awesome Slab 6y radius, Arena donut zero actionId, and strategies.json alignment.
/// </summary>
public sealed class M10sMechanicsTests
{
    private const uint TerritoryId = 1323u;
    private const uint OidRedHot = 0x4B57u;
    private const uint OidDeepBlue = 0x4B58u;
    private const uint OidWateryGrave = 0x4B5Cu;

    private const uint AidHotImpact = 46518u;
    private const uint AidHotImpact2 = 46464u;
    private const uint AidSickestTakeOff = 46542u;
    private const uint AidXtremeSpectacular = 46500u;
    private const uint AidSteamBurst = 46587u;
    private const uint AidCutbackBlazeCast = 46537u;
    private const uint AidCutbackBlaze = 46538u;
    private const uint AidAwesomeSplash = 46543u;
    private const uint AidAwesomeSlab = 46544u;
    private const uint AidDeepVarialCast = 47249u;
    private const uint AidDeepVarial = 46547u;
    private const uint AidDeepAerial = 46564u;
    private const uint AidDeepImpactCast = 46519u;
    private const uint AidReEntryBlast = 46581u;
    private const uint AidReEntryPlunge = 46582u;
    private const uint AidXtremeInsaneAirRed = 46566u;
    private const uint AidXtremeInsaneAirRedRest = 46568u;
    private const uint AidBailout1 = 46512u;
    private const uint AidBailout2 = 46513u;

    private const uint SidAwesomeSignal = 2056u;
    private const uint SidXtremeFiresnaking = 4827u;
    private const uint SidXtremeWatersnaking = 4828u;

    private const uint IconSharedTankbuster = 259u;
    private const uint IconAlleyOopInferno = 660u;
    private const uint IconPyrorotationStack = 666u;
    private const uint IconTetherBlue = 635u;
    private const uint IconTetherRed = 636u;
    private const uint IconFreakyPyrotation = 659u;

    private const ulong RedBossId = 0x4000_0101UL;
    private const ulong BlueBossId = 0x4000_0102UL;
    private const ulong BasePlayerId = 0x1000_0001UL;

    private static readonly PartyPosition[] StandardPositions =
    [
        PartyPosition.MT, PartyPosition.ST, PartyPosition.H1, PartyPosition.H2,
        PartyPosition.D1, PartyPosition.D2, PartyPosition.D3, PartyPosition.D4
    ];

    private static readonly JobRole[] StandardRoles =
    [
        JobRole.Tank, JobRole.Tank, JobRole.Healer, JobRole.Healer,
        JobRole.MeleeDps, JobRole.MeleeDps, JobRole.RangedDps, JobRole.RangedDps
    ];

    private static readonly JobId[] StandardJobs =
    [
        JobId.Paladin, JobId.Warrior, JobId.WhiteMage, JobId.Scholar,
        JobId.Dragoon, JobId.Monk, JobId.Bard, JobId.Pictomancer
    ];

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Unable to locate repository root (AEAssist4.sln).");
    }

    private static EncounterScriptLoadResult LoadScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m10s_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "m10s", "scripts", "M10sEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"m10s script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static DutyStrategiesDocument LoadStrategiesDoc()
    {
        var path = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "m10s", "strategies.json");
        var doc = JsonSerializer.Deserialize<DutyStrategiesDocument>(File.ReadAllText(path));
        Assert.NotNull(doc);
        return doc!;
    }

    private static void TryDeleteTempDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // Ignore transient cleanup failures.
        }
    }

    private static bool ContainsId(ReadOnlySpan<uint> span, uint target)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == target)
                return true;
        }
        return false;
    }

    private static EntitySnapshot MakeNpc(ulong id, uint dataId, Vector2 posXZ, float facingRad = 0f) => new(
        ObjectId: id,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 3f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 5_000_000u,
        MaxHp: 5_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static PartyMemberSnapshot[] MakeParty(Vector2[]? positions = null, bool[]? dead = null)
    {
        var party = new PartyMemberSnapshot[8];
        for (var i = 0; i < 8; i++)
        {
            var pos = positions is not null && i < positions.Length
                ? positions[i]
                : new Vector2(100f + (i - 3.5f) * 2f, 105f);
            var isDead = dead is not null && i < dead.Length && dead[i];
            party[i] = new PartyMemberSnapshot(
                (byte)i, BasePlayerId + (ulong)i, StandardJobs[i], 100,
                isDead ? 0u : 150_000u, 150_000u, 10_000u, 10_000u, isDead)
            {
                Role = StandardRoles[i],
                ResolvedPartyPosition = StandardPositions[i],
                PositionYalms = new Vector3(pos.X, 0f, pos.Y)
            };
        }
        return party;
    }

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        int selfSlot,
        PartyMemberSnapshot[] party,
        EntitySnapshot[] entities,
        StatusSnapshot[]? statuses = null,
        CombatEvent[]? events = null)
    {
        var self = party[selfSlot];
        var player = new PlayerSnapshot(
            ObjectId: self.ObjectId,
            JobId: self.JobId,
            Level: 100,
            PositionYalms: self.PositionYalms,
            FacingRadians: 0f,
            CurrentHp: self.CurrentHp,
            MaxHp: self.MaxHp,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsDead: self.IsDead,
            InCombat: true,
            CurrentTargetObjectId: RedBossId)
        {
            Role = self.Role,
            PartyPosition = self.ResolvedPartyPosition
        };

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = player,
            Entities = entities,
            Party = party,
            Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(
                Math.Max(0L, nowMs - 16L),
                nowMs,
                new EventLoss(EventLossKind.Complete, null),
                events ?? Array.Empty<CombatEvent>())
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    private static EncounterActor MakeActor(ulong id, uint dataId, Vector2 posXZ, int partySlot = -1) => new()
    {
        EntityId = id,
        DataId = dataId,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
        PartySlot = partySlot
    };

    [Fact]
    public void OwnedIds_AndSimpleAoeLuminaDurations_CoverIcon660AndVerifiedDurations()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            Assert.Equal("m10s", module.DutyKey);
            Assert.Equal(TerritoryId, module.TerritoryId);

            var actionDurs = new Dictionary<uint, float>();
            foreach (var fact in module.Blueprint.Actions)
                actionDurs[fact.ActionId] = fact.DefaultDurationSec;
            Assert.Equal(7.0f, actionDurs[AidSickestTakeOff]);
            Assert.Equal(7.4f, actionDurs[AidXtremeSpectacular]);
            Assert.Equal(3.0f, actionDurs[AidSteamBurst]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var party = MakeParty();
            EntitySnapshot[] entities =
            [
                MakeNpc(RedBossId, OidRedHot, new Vector2(100f, 95f)),
                MakeNpc(BlueBossId, OidDeepBlue, new Vector2(100f, 105f))
            ];
            Step(module, tracker, sink, 10_000L, ref frameIdx, 0, party, entities);

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconAlleyOopInferno));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconSharedTankbuster));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconPyrorotationStack));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconFreakyPyrotation));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconTetherBlue));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconTetherRed));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void InsaneAir_P4XtremeSwapClearsOppositeBoss_ReEntryIs60yCone_And46568Promotes()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // LP1 (0,2,4,6) have Xtreme Firesnaking (4827) -> must take BLUE surfboard to cleanse and dodge RED 60y cone!
            // LP2 (1,3,5,7) have Xtreme Watersnaking (4828) -> must take RED surfboard to cleanse!
            Vector2[] pos =
            [
                new(92f, 92f), new(108f, 92f), new(90f, 94f), new(110f, 94f),
                new(93f, 96f), new(107f, 96f), new(91f, 98f), new(109f, 98f)
            ];
            var party = MakeParty(pos);
            EntitySnapshot[] entities =
            [
                MakeNpc(RedBossId, OidRedHot, new Vector2(113f, 87f)),
                MakeNpc(BlueBossId, OidDeepBlue, new Vector2(87f, 87f))
            ];
            StatusSnapshot[] statuses =
            [
                new(party[0].ObjectId, SidXtremeFiresnaking, RedBossId, 25_000L, null),
                new(party[2].ObjectId, SidXtremeFiresnaking, RedBossId, 25_000L, null),
                new(party[4].ObjectId, SidXtremeFiresnaking, RedBossId, 25_000L, null),
                new(party[6].ObjectId, SidXtremeFiresnaking, RedBossId, 25_000L, null),
                new(party[1].ObjectId, SidXtremeWatersnaking, BlueBossId, 25_000L, null),
                new(party[3].ObjectId, SidXtremeWatersnaking, BlueBossId, 25_000L, null),
                new(party[5].ObjectId, SidXtremeWatersnaking, BlueBossId, 25_000L, null),
                new(party[7].ObjectId, SidXtremeWatersnaking, BlueBossId, 25_000L, null)
            ];

            var redBoss = MakeActor(RedBossId, OidRedHot, new Vector2(113f, 87f));
            module.DispatchCastStarted(in redBoss, new ActorCastInfo { ActionId = AidXtremeInsaneAirRed, EndSec = 407f }, 400f);
            // Index 0x0E=(87,87) Blue Stack (0x00200010), Index 0x10=(113,87) Red Stack (0x08000400), Index 0x14=(87,113) Blue TB queued.
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x0E, State = 0x00200010u, ObservedAtSec = 400.5f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x10, State = 0x08000400u, ObservedAtSec = 400.5f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x14, State = 0x00800040u, ObservedAtSec = 400.5f });

            // Local player is slot 4 (D1, Xtreme Firesnaking) -> must stack with Blue group (West) and avoid Red Re-Entry Blast as 60y Cone!
            Step(module, tracker, sink, 401_000L, ref frameIdx, 4, party, entities, statuses);

            Assert.True(sink.HasGoal, "Xtreme Firesnaking player must receive Blue stack goal to cleanse.");
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.True(sink.Goal.TargetPosition.X < 100f, $"Xtreme Fire cleanse stack should be on Blue (West) side, got {sink.Goal.TargetPosition}");

            var redStackIdx = -1;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidReEntryBlast)
                {
                    redStackIdx = i;
                    break;
                }
            }
            Assert.True(redStackIdx >= 0, "Expected Red Re-Entry Blast (46581) avoidance hazard for Blue-cleansing player.");
            Assert.Equal(HazardKind.Cone, sink.Hazards[redStackIdx].Kind);
            Assert.Equal(60f, sink.Hazards[redStackIdx].Param1);

            // Resolve Red stack (46581) and trigger P4 repeat cast 46568 -> queued 3rd surfboard (Blue TB at 0x14) must promote!
            module.DispatchEventCast(in redBoss, new ActorCastInfo { ActionId = AidReEntryBlast }, 408f);
            module.DispatchCastStarted(in redBoss, new ActorCastInfo { ActionId = AidXtremeInsaneAirRedRest, EndSec = 415f }, 408.2f);
            Step(module, tracker, sink, 408_500L, ref frameIdx, 4, party, entities, statuses);
            Assert.NotNull(sink.NextTankBusterInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Bailout_Is15yDefamationAvoidance_NeverStackOnAlly_WithImmediateStart()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Vector2[] pos =
            [
                new(92f, 100f), new(108f, 100f), new(98f, 100f), new(102f, 100f),
                new(99f, 102f), new(101f, 102f), new(99f, 98f), new(101f, 98f)
            ];
            var party = MakeParty(pos);
            EntitySnapshot[] entities =
            [
                MakeNpc(RedBossId, OidRedHot, new Vector2(100f, 95f)),
                MakeNpc(BlueBossId, OidDeepBlue, new Vector2(100f, 105f))
            ];
            var redBoss = MakeActor(RedBossId, OidRedHot, new Vector2(100f, 95f));
            var blueBoss = MakeActor(BlueBossId, OidDeepBlue, new Vector2(100f, 105f));

            // Bailout1 on slot 0 (MT), Bailout2 on slot 1 (ST), 1.0s cast.
            module.DispatchCastStarted(in redBoss, new ActorCastInfo { ActionId = AidBailout1, TargetEntityId = party[0].ObjectId, EndSec = 421.0f }, 420.0f);
            module.DispatchCastStarted(in blueBoss, new ActorCastInfo { ActionId = AidBailout2, TargetEntityId = party[1].ObjectId, EndSec = 421.0f }, 420.0f);

            // 1. Non-carrier (slot 4 = D1): MUST get TWO 15y circle hazards starting IMMEDIATELY at nowSec and NO StackOnAlly goal!
            var nowSec = Step(module, tracker, sink, 420_100L, ref frameIdx, 4, party, entities);
            Assert.False(sink.HasGoal, "Bailout non-carrier must NEVER receive a StackOnAlly goal.");
            var bailoutHazards = 0;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId is AidBailout1 or AidBailout2)
                {
                    bailoutHazards++;
                    Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                    Assert.Equal(15f, sink.Hazards[i].Param1);
                    Assert.InRange(sink.Hazards[i].StartSec, nowSec - 0.05f, nowSec + 0.05f);
                }
            }
            Assert.Equal(2, bailoutHazards);

            // 2. Carrier (slot 0 = MT): receives PointAnchor spreading away (NOT StackOnAlly) + 15y hazard on opposite carrier (slot 1).
            Step(module, tracker, sink, 420_200L, ref frameIdx, 0, party, entities);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.PointAnchor, sink.LastGoalHintKind);
            Assert.True(sink.Goal.TargetPosition.X < 92f, $"West carrier should spread further West away from party/ST, got {sink.Goal.TargetPosition}");
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(15f, sink.Hazards[0].Param1);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BlueXtremeWaveTether_AnchorChordExceeds30YalmsAndClearsCenterOrb()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Transition to Circle Arena (R=20 around 100,100).
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x01, State = 0x00800040u, ObservedAtSec = 100f });
            Assert.Equal(ArenaShape.Circle, module.CurrentBounds.Shape);

            var bluePos = new Vector2(100f, 80f);
            var orbPos = new Vector2(100f, 100f);
            var party = MakeParty();
            EntitySnapshot[] entities =
            [
                MakeNpc(RedBossId, OidRedHot, new Vector2(100f, 120f)),
                MakeNpc(BlueBossId, OidDeepBlue, bluePos),
                MakeNpc(0x4000_0200UL, OidWateryGrave, orbPos)
            ];

            var selfActor = MakeActor(party[4].ObjectId, 0u, new Vector2(100f, 105f), partySlot: 4);
            module.DispatchEventIcon(in selfActor, IconTetherBlue, party[4].ObjectId, 110f);

            Step(module, tracker, sink, 110_200L, ref frameIdx, 4, party, entities);
            Assert.True(sink.HasGoal);
            var anchor = sink.Goal.TargetPosition;
            var stretchDist = Vector2.Distance(bluePos, anchor);
            Assert.True(stretchDist >= 30f, $"Blue Xtreme Wave anchor must stretch >= 30y from boss, got {stretchDist:F2}y at {anchor}");

            // Perpendicular distance from central Watery Grave orb (100,100) to segment bluePos -> anchor must exceed R=4y.
            var seg = anchor - bluePos;
            var segLenSq = seg.LengthSquared();
            var t = Math.Clamp(Vector2.Dot(orbPos - bluePos, seg) / segLenSq, 0f, 1f);
            var closest = bluePos + (seg * t);
            var orbClearance = Vector2.Distance(orbPos, closest);
            Assert.True(orbClearance > 4.5f, $"Blue tether line must clear R=4y orb, got clearance {orbClearance:F2}y");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CutbackBlaze_SurvivesPostCastImpactDelay_AndDeepVarialIgnores47249Overwrite()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Vector2[] pos =
            [
                new(100f, 105f), new(100f, 105f), new(100f, 105f), new(100f, 105f),
                new(100f, 105f), new(100f, 105f), new(100f, 82f), new(100f, 105f)
            ];
            var party = MakeParty(pos);
            EntitySnapshot[] entities =
            [
                MakeNpc(RedBossId, OidRedHot, new Vector2(100f, 100f)),
                MakeNpc(BlueBossId, OidDeepBlue, new Vector2(100f, 115f))
            ];
            var redBoss = MakeActor(RedBossId, OidRedHot, new Vector2(100f, 100f));
            var blueBoss = MakeActor(BlueBossId, OidDeepBlue, new Vector2(100f, 115f));

            // 1. Cutback Blaze cast 58.5..62.5s; impact 46538 hits at 63.7s (+1.2s after cast end).
            module.DispatchCastStarted(in redBoss, new ActorCastInfo { ActionId = AidCutbackBlazeCast, EndSec = 62.5f }, 58.5f);
            Step(module, tracker, sink, 63_400L, ref frameIdx, 0, party, entities);

            var cbIdx = -1;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidCutbackBlaze)
                {
                    cbIdx = i;
                    break;
                }
            }
            Assert.True(cbIdx >= 0, "Cutback Blaze 330-deg cone must remain active during +0.9..1.2s post-cast impact delay.");
            Assert.True(sink.Hazards[cbIdx].StartSec > 63.4f, "Cutback Blaze hazard should use delayed StartSec.");

            // Clears immediately on EventCast 46538.
            module.DispatchEventCast(in redBoss, new ActorCastInfo { ActionId = AidCutbackBlaze }, 63.7f);
            Step(module, tracker, sink, 63_800L, ref frameIdx, 0, party, entities);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(AidCutbackBlaze, sink.HazardMeta[i].ActionId);

            // 2. Deep Varial cast race: 46547 (6.8s -> 277.8s) arrives first, then shorter 47249 (5.0s -> 276.0s).
            module.DispatchCastStarted(in blueBoss, new ActorCastInfo
            {
                ActionId = AidDeepVarial,
                HasLocation = true,
                LocationXZ = new Vector2(100f, 80f),
                RotationRad = 0f,
                EndSec = 277.8f
            }, 271.0f);
            module.DispatchCastStarted(in blueBoss, new ActorCastInfo
            {
                ActionId = AidDeepVarialCast,
                HasLocation = true,
                LocationXZ = new Vector2(100f, 100f),
                RotationRad = 1.5f,
                EndSec = 276.0f
            }, 271.05f);

            // At 277.2s (after 47249 would have expired), 46547 cone must STILL be active with EndSec=277.8s and delayed StartSec.
            Step(module, tracker, sink, 277_200L, ref frameIdx, 0, party, entities);
            var dvIdx = -1;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidDeepVarial)
                {
                    dvIdx = i;
                    break;
                }
            }
            Assert.True(dvIdx >= 0, "47249 cast wrapper must not overwrite authoritative 46547 cast.");
            Assert.InRange(sink.Hazards[dvIdx].EndSec, 277.7f, 277.9f);
            Assert.InRange(sink.Hazards[dvIdx].StartSec, 277.4f, 277.5f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void HotImpact2_ClearsIcon259Cleanly_AndDeepAerialTowerAllowsDeadHealerDpsFlex()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var party = MakeParty();
            EntitySnapshot[] entities =
            [
                MakeNpc(RedBossId, OidRedHot, new Vector2(100f, 95f)),
                MakeNpc(BlueBossId, OidDeepBlue, new Vector2(100f, 105f))
            ];
            var redBoss = MakeActor(RedBossId, OidRedHot, new Vector2(100f, 95f));
            var mtActor = MakeActor(party[0].ObjectId, 0u, new Vector2(100f, 105f), partySlot: 0);

            // 1. HotImpact2 (46464) with Icon 259 clears immediately on CastFinished with zero ghost hazard.
            module.DispatchEventIcon(in mtActor, IconSharedTankbuster, party[0].ObjectId, 265.0f);
            module.DispatchCastStarted(in redBoss, new ActorCastInfo { ActionId = AidHotImpact2, TargetEntityId = party[0].ObjectId, EndSec = 270.0f }, 265.1f);
            Step(module, tracker, sink, 265_500L, ref frameIdx, 4, party, entities);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.InRange(sink.Hazards[0].StartSec, 269.6f, 269.7f);

            module.DispatchCastFinished(in redBoss, new ActorCastInfo { ActionId = AidHotImpact2 }, 270.0f);
            Step(module, tracker, sink, 270_100L, ref frameIdx, 4, party, entities);
            Assert.Equal(0, sink.Hazards.Length);

            // 2. Deep Aerial tower (46564) with 1 dead healer (slot 3 = H2) must allow non-Fire DPS (slot 4 = D1) to flex-soak.
            var deadMask = new bool[8];
            deadMask[3] = true; // H2 dead
            var partyOneDeadHealer = MakeParty(dead: deadMask);
            var blueBoss = MakeActor(BlueBossId, OidDeepBlue, new Vector2(100f, 105f));
            module.DispatchCastStarted(in blueBoss, new ActorCastInfo
            {
                ActionId = AidDeepAerial,
                HasLocation = true,
                LocationXZ = new Vector2(100f, 100f),
                EndSec = 285.0f
            }, 280.0f);

            Step(module, tracker, sink, 280_500L, ref frameIdx, 4, partyOneDeadHealer, entities);
            Assert.True(sink.HasGoal, "Alive non-Fire DPS must be allowed to flex-soak Deep Aerial when a healer is dead.");
            Assert.Equal(GoalHintKind.SoakDisk, sink.LastGoalHintKind);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AwesomeSlab6yRadius_ArenaDonutZeroActionId_AndStrategiesJsonAlignment()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var doc = LoadStrategiesDoc();
            module.AttachStrategyCatalog(new DutyStrategyCatalog(doc.Strategies));
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var party = MakeParty();
            EntitySnapshot[] entities =
            [
                MakeNpc(RedBossId, OidRedHot, new Vector2(100f, 95f)),
                MakeNpc(BlueBossId, OidDeepBlue, new Vector2(100f, 105f))
            ];

            // 1. Arena donut telegraph uses actionId=0 and delayed StartSec.
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x01, State = 0x00200010u, ObservedAtSec = 50f });
            Step(module, tracker, sink, 50_500L, ref frameIdx, 0, party, entities);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Donut, sink.Hazards[0].Kind);
            Assert.Equal(0u, sink.HazardMeta[0].ActionId);
            Assert.InRange(sink.Hazards[0].StartSec, 54.6f, 54.7f);

            // 2. Awesome Slab (status 2056 extra 0x3ED) uses 6y radius; Awesome Splash (0x3EE) uses delayed StartSec.
            module.ResetRun();
            var blueBoss = MakeActor(BlueBossId, OidDeepBlue, new Vector2(100f, 105f));
            module.DispatchStatusGain(in blueBoss, new ActorStatusEvent { StatusId = SidAwesomeSignal, ExtraParam = (ushort)0x3EDu }, 60f);
            // Local player slot 0 (MT, LP1) avoids H2 (LP2) Slab at 6y radius.
            Step(module, tracker, sink, 61_000L, ref frameIdx, 0, party, entities);
            var slabIdx = -1;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidAwesomeSlab)
                {
                    slabIdx = i;
                    break;
                }
            }
            Assert.True(slabIdx >= 0);
            Assert.Equal(6f, sink.Hazards[slabIdx].Param1);

            module.ResetRun();
            module.DispatchStatusGain(in blueBoss, new ActorStatusEvent { StatusId = SidAwesomeSignal, ExtraParam = (ushort)0x3EEu }, 70f);
            Step(module, tracker, sink, 71_000L, ref frameIdx, 0, party, entities);
            var splashIdx = -1;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidAwesomeSplash)
                {
                    splashIdx = i;
                    break;
                }
            }
            Assert.True(splashIdx >= 0);
            Assert.InRange(sink.Hazards[splashIdx].StartSec, 85.4f, 85.6f);

            // 3. cn_moogle p2.sick_swell=cn_center_kb routes ST Deep Impact to SW rim (X<95, Z>105).
            module.ResetRun();
            module.ApplyStrategy(new DutyStrategySelection { StrategyId = "cn_moogle" });
            module.DispatchCastStarted(in blueBoss, new ActorCastInfo { ActionId = AidDeepImpactCast, EndSec = 95f }, 90f);
            Step(module, tracker, sink, 90_500L, ref frameIdx, 1, party, entities);
            Assert.True(sink.HasGoal);
            Assert.True(sink.Goal.TargetPosition.X < 92f && sink.Goal.TargetPosition.Y > 108f, $"cn_center_kb should bait SW, got {sink.Goal.TargetPosition}");

            // 4. Verify all 3 presets in strategies.json have fixed choreography cues.
            Assert.Equal(3, doc.Strategies.Count);
            foreach (var profile in doc.Strategies)
            {
                var pyro = Assert.Single(profile.Choreography, c => c.Id == "m10s_p1_pyrotation_pairs");
                Assert.Single(pyro.Assignments);

                var xspec = Assert.Single(profile.Choreography, c => c.Id == "m10s_p2_xtreme_spectacular");
                Assert.Equal(2, xspec.Assignments.Count);
                foreach (var a in xspec.Assignments)
                {
                    Assert.NotNull(a.Anchor);
                    Assert.True(MathF.Abs(a.Anchor!.X) > 18f, $"{profile.StrategyId} xtreme spectacular must stay outside halfWidth=18 center laser.");
                }

                var slab = Assert.Single(profile.Choreography, c => c.Id == "m10s_p4_awesome_slab_clock");
                Assert.Equal(2, slab.Assignments.Count);

                var xsnake = Assert.Single(profile.Choreography, c => c.Id == "m10s_p4_xtreme_snaking_split");
                Assert.Equal(2, xsnake.Assignments.Count);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
