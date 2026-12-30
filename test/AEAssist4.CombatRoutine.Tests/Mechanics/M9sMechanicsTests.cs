using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline behavioral regression tests for M9S Vamp Fatale (m9s, Territory 1321, CFC 1069):
/// verifies Lumina-backed SimpleAoe durations, 8th Charnel Cell (4738->4746), Wave 2 Ultrasonic Amp
/// with overlapping 4730, Curse of the Bombpyre ring timing &amp; 45942 cleanup, Hector/Game8 Aetherletting
/// &amp; CN Moogle strategy options, BreakdownWing cast upsert / CoupledBand leash / Tether 353 filter,
/// Hell in a Cell dynamic tower rebind, multi-wave Electrocution, Gravegrazer Lumina lengths, and Sanguine Scratch Round 2.
/// </summary>
public sealed class M9sMechanicsTests
{
    private const uint TerritoryId = 1321u;
    private const uint OidVampFatale = 0x4ADFu;
    private const uint OidVampetteFatale = 0x4C2Fu;
    private const uint OidDeadlyDoornail = 0x4AE2u;
    private const uint OidCharnelCell = 0x4AF3u;
    private const uint OidNeckbiter = 0x4AF5u;
    private const uint OidCoffinmakerSmall = 0x4AF6u;

    private const uint AidVampStomp = 45940u;
    private const uint AidBlastBeatPlayer = 45942u;
    private const uint AidDeadWake = 45927u;
    private const uint AidPulpingPulse = 45939u;
    private const uint AidBarbedBurst = 45965u;
    private const uint AidAetherlettingPuddle = 45970u;
    private const uint AidAetherlettingCross = 45971u;
    private const uint AidElectrocution = 46857u;
    private const uint AidGravegrazerBig = 45931u;
    private const uint AidGravegrazerSmall = 45932u;
    private const uint AidBloodyBondage = 45974u;
    private const uint AidUltrasonicAmpCast = 45981u;
    private const uint AidSanguineScratchFirst = 45989u;
    private const uint AidBreakdownDrop1 = 45992u;

    private const uint SidCurseOfTheBombpyre = 4729u;
    private const uint SidHellAwaits = 4730u;
    private const uint SidHellInACell8 = 4738u;
    private const uint SidHeelOfTheCell5 = 4743u;
    private const uint SidHeelOfTheCell6 = 4744u;
    private const uint SidHeelOfTheCell7 = 4745u;
    private const uint SidHeelOfTheCell8 = 4746u;

    private const uint IconShareMulti = 305u;
    private const uint IconHardcore = 468u;
    private const uint IconAetherletting = 652u;
    private const uint TetherChains = 353u;

    private const ulong BossId = 0x4000_0100UL;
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m9s_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "m9s", "scripts", "M9sEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"m9s script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static DutyStrategyCatalog LoadStrategiesCatalog()
    {
        var path = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "m9s", "strategies.json");
        var json = File.ReadAllText(path);
        var doc = JsonSerializer.Deserialize<DutyStrategiesDocument>(json);
        Assert.NotNull(doc);
        return new DutyStrategyCatalog(doc!.Strategies);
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
            CurrentTargetObjectId: BossId)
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
    public void OwnedIds_SimpleAoeLuminaDurations_AndBarbedBurstHint_AreVerified()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            Assert.Equal("m9s", module.DutyKey);
            Assert.Equal(TerritoryId, module.TerritoryId);

            // Verify explicit Lumina durations on all 3 SimpleAoe declarations.
            var actionDurs = new Dictionary<uint, float>();
            foreach (var fact in module.Blueprint.Actions)
                actionDurs[fact.ActionId] = fact.DefaultDurationSec;
            Assert.Equal(5.0f, actionDurs[AidVampStomp]);
            Assert.Equal(5.0f, actionDurs[AidDeadWake]);
            Assert.Equal(4.0f, actionDurs[AidPulpingPulse]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var party = MakeParty();
            EntitySnapshot[] entities = [MakeNpc(BossId, OidVampFatale, new Vector2(100f, 100f))];
            Step(module, tracker, sink, 10_000L, ref frameIdx, 0, party, entities);

            // Verify newly owned headmarkers 468 (Hardcore) and 652 (Aetherletting) alongside 305.
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconShareMulti));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconHardcore));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconAetherletting));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherChains));

            // Verify Barbed Burst (45965) enrage CombatHint fires on cast.
            Step(module, tracker, sink, 20_000L, ref frameIdx, 0, party, entities, events:
            [
                new CombatEvent(CombatEventKind.CastStarted, BossId, AidBarbedBurst, 20_000L, 1, 1UL)
            ]);
            Assert.NotNull(sink.NextRaidwideInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CharnelCells_EighthCell4738_MapsTo4746FocusAndForbidsOtherThreeCells()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var party = MakeParty();

            const ulong cell5 = 0x4000_0205UL;
            const ulong cell6 = 0x4000_0206UL;
            const ulong cell7 = 0x4000_0207UL;
            const ulong cell8 = 0x4000_0208UL;
            EntitySnapshot[] entities =
            [
                MakeNpc(BossId, OidVampFatale, new Vector2(100f, 100f)),
                MakeNpc(cell5, OidCharnelCell, new Vector2(92f, 92f)),
                MakeNpc(cell6, OidCharnelCell, new Vector2(108f, 92f)),
                MakeNpc(cell7, OidCharnelCell, new Vector2(108f, 108f)),
                MakeNpc(cell8, OidCharnelCell, new Vector2(92f, 108f))
            ];

            // Local player (slot 7 = D4) has Wave 2 4th cell status SID 4738 -> must match cell8 (SID 4746).
            var selfId = party[7].ObjectId;
            StatusSnapshot[] statuses =
            [
                new(selfId, SidHellInACell8, BossId, 20_000L, null),
                new(cell5, SidHeelOfTheCell5, BossId, 20_000L, null),
                new(cell6, SidHeelOfTheCell6, BossId, 20_000L, null),
                new(cell7, SidHeelOfTheCell7, BossId, 20_000L, null),
                new(cell8, SidHeelOfTheCell8, BossId, 20_000L, null)
            ];

            Step(module, tracker, sink, 430_000L, ref frameIdx, 7, party, entities, statuses);

            Assert.Equal(1, sink.PriorityTargetCount);
            Assert.Equal(cell8, sink.PriorityTargets[0].EntityId);
            Assert.Equal(PriorityTargetKind.FocusAdd, sink.PriorityTargets[0].Kind);
            Assert.Equal(25, sink.PriorityTargets[0].Priority);
            Assert.Equal(3, sink.ForbiddenTargets.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Wave2_UltrasonicAmp_WithOverlapping4730OnAll8_AnchorsOutsideGroupInSafeCellGap()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Place LP1 outside (slots 0,2,4,6) near north/west; LP2 jailed (slots 1,3,5,7) in 4 cells on East/South-East.
            Vector2[] pos =
            [
                new(100f, 95f), new(112f, 100f), new(102f, 95f), new(108f, 108f),
                new(98f, 95f), new(100f, 112f), new(104f, 97f), new(108f, 92f)
            ];
            var party = MakeParty(pos);
            EntitySnapshot[] entities =
            [
                MakeNpc(BossId, OidVampFatale, new Vector2(100f, 100f)),
                MakeNpc(0x4000_0211UL, OidCharnelCell, new Vector2(112f, 100f)),
                MakeNpc(0x4000_0212UL, OidCharnelCell, new Vector2(108f, 108f)),
                MakeNpc(0x4000_0213UL, OidCharnelCell, new Vector2(100f, 112f)),
                MakeNpc(0x4000_0214UL, OidCharnelCell, new Vector2(108f, 92f))
            ];

            // All 8 players carry overlapping SID 4730 (Wave 1 + Wave 2), while only LP2 carry 4735..4738.
            var statusList = new List<StatusSnapshot>();
            for (var i = 0; i < 8; i++)
                statusList.Add(new StatusSnapshot(party[i].ObjectId, SidHellAwaits, BossId, 15_000L, null));
            statusList.Add(new StatusSnapshot(party[1].ObjectId, 4735u, BossId, 15_000L, null));
            statusList.Add(new StatusSnapshot(party[3].ObjectId, 4736u, BossId, 15_000L, null));
            statusList.Add(new StatusSnapshot(party[5].ObjectId, 4737u, BossId, 15_000L, null));
            statusList.Add(new StatusSnapshot(party[7].ObjectId, SidHellInACell8, BossId, 15_000L, null));
            var statuses = statusList.ToArray();

            // Cast 45981 Ultrasonic Amp at 427.2s; local player is slot 2 (H1, outside LP1).
            Step(module, tracker, sink, 427_200L, ref frameIdx, 2, party, entities, statuses,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossId, AidUltrasonicAmpCast, 427_200L, 1, 1UL)
            ]);

            Assert.True(sink.HasGoal, "Wave 2 Ultrasonic Amp must NOT be dropped when all 8 players have overlapping 4730.");
            Assert.True(sink.GoalIsMandatory);
            // Wide safe gap is in the West/NW quadrant (X < 100), clear of the 4 East/South-East cells.
            Assert.True(sink.Goal.TargetPosition.X < 100f, $"Expected safe gap anchor in West hemisphere (X<100), got {sink.Goal.TargetPosition}");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void CurseOfTheBombpyre_Nominal9999sStatus_CapsHorizonDelaysStartAndClearsOn45942()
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
                new(100f, 88f), new(100f, 112f), new(88f, 100f), new(112f, 100f),
                new(92f, 108f), new(108f, 108f), new(92f, 92f), new(108f, 92f)
            ];
            var party = MakeParty(pos);
            EntitySnapshot[] entities = [MakeNpc(BossId, OidVampFatale, new Vector2(100f, 100f))];

            // Seed actors then dispatch SID 4729 with 9999s duration at t=26.7s (before Vamp Stomp resolves).
            var nowSec = Step(module, tracker, sink, 26_700L, ref frameIdx, 0, party, entities);
            var allyActor = MakeActor(party[1].ObjectId, 0u, pos[1], partySlot: 1);
            module.DispatchStatusGain(in allyActor, new ActorStatusEvent { StatusId = SidCurseOfTheBombpyre, RemainingSec = 9999f }, nowSec);

            nowSec = Step(module, tracker, sink, 27_000L, ref frameIdx, 0, party, entities);
            var foundIdx = -1;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidBlastBeatPlayer)
                {
                    foundIdx = i;
                    break;
                }
            }
            Assert.True(foundIdx >= 0, "Expected Curse of the Bombpyre spread hazard for ally.");
            var h = sink.Hazards[foundIdx];
            Assert.True(h.EndSec <= nowSec + 20.1f, $"EndSec must be capped <= now+20s, got {h.EndSec - nowSec}s");
            Assert.True(h.StartSec > nowSec + 1f, $"Hazard must be delayed before Vamp Stomp resolves, got lead {h.StartSec - nowSec}s");

            // Vamp Stomp (45940) resolves at +4.8s (nowMs=31_500 -> nowSec=4.8s); ally at dist=12y -> estEnd = 4.8 + 12/2 = 10.8s, StartSec = 9.3s.
            var stompSec = Step(module, tracker, sink, 31_500L, ref frameIdx, 0, party, entities);
            var bossActor = MakeActor(BossId, OidVampFatale, new Vector2(100f, 100f));
            module.DispatchEventCast(in bossActor, new ActorCastInfo { ActionId = AidVampStomp }, stompSec);
            Step(module, tracker, sink, 32_000L, ref frameIdx, 0, party, entities);
            foundIdx = -1;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidBlastBeatPlayer)
                {
                    foundIdx = i;
                    break;
                }
            }
            Assert.True(foundIdx >= 0);
            Assert.InRange(sink.Hazards[foundIdx].EndSec, stompSec + 5.8f, stompSec + 6.2f);
            Assert.InRange(sink.Hazards[foundIdx].StartSec, stompSec + 4.3f, stompSec + 4.7f);

            // EventCast 45942 clears the ally's spread immediately.
            var detSec = Step(module, tracker, sink, 37_500L, ref frameIdx, 0, party, entities);
            module.DispatchEventCast(in bossActor, new ActorCastInfo { ActionId = AidBlastBeatPlayer, TargetEntityId = party[1].ObjectId }, detSec);
            Step(module, tracker, sink, 37_600L, ref frameIdx, 0, party, entities);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(AidBlastBeatPlayer, sink.HazardMeta[i].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Aetherletting_HectorWestHalf_Game8Outer_AndCnMoogleHemi_AreAligned()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            module.AttachStrategyCatalog(LoadStrategiesCatalog());
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var party = MakeParty();
            EntitySnapshot[] entities = [MakeNpc(BossId, OidVampFatale, new Vector2(100f, 100f))];
            var bossActor = MakeActor(BossId, OidVampFatale, new Vector2(100f, 100f));

            // 1. cn_moogle (Hector outer): MT must go NNW (X<100, Z<100), D1 must go SSW (X<100, Z>100).
            module.ApplyStrategy(new DutyStrategySelection { StrategyId = "cn_moogle" });
            module.DispatchCastStarted(in bossActor, new ActorCastInfo { ActionId = AidAetherlettingPuddle, TargetEntityId = party[0].ObjectId, EndSec = 25f }, 20f);
            Step(module, tracker, sink, 20_100L, ref frameIdx, 0, party, entities);
            Assert.True(sink.HasGoal);
            Assert.True(sink.Goal.TargetPosition.X < 98f && sink.Goal.TargetPosition.Y < 90f, $"MT Hector anchor should be NNW, got {sink.Goal.TargetPosition}");

            module.ResetRun();
            module.ApplyStrategy(new DutyStrategySelection { StrategyId = "cn_moogle" });
            module.DispatchCastStarted(in bossActor, new ActorCastInfo { ActionId = AidAetherlettingPuddle, TargetEntityId = party[4].ObjectId, EndSec = 35f }, 30f);
            Step(module, tracker, sink, 30_100L, ref frameIdx, 4, party, entities);
            Assert.True(sink.HasGoal);
            Assert.True(sink.Goal.TargetPosition.X < 98f && sink.Goal.TargetPosition.Y > 110f, $"D1 Hector anchor should be SSW, got {sink.Goal.TargetPosition}");

            // 2. game8 (jp_outer): D2 (slot 5) must go ENE (X>110, Z<100) matching strategies.json clockwiseDeg=67.5.
            module.ResetRun();
            module.ApplyStrategy(new DutyStrategySelection { StrategyId = "game8" });
            module.DispatchCastStarted(in bossActor, new ActorCastInfo { ActionId = AidAetherlettingPuddle, TargetEntityId = party[5].ObjectId, EndSec = 45f }, 40f);
            Step(module, tracker, sink, 40_100L, ref frameIdx, 5, party, entities);
            Assert.True(sink.HasGoal);
            Assert.True(sink.Goal.TargetPosition.X > 110f && sink.Goal.TargetPosition.Y < 98f, $"D2 Game8 anchor should be ENE, got {sink.Goal.TargetPosition}");

            // 3. cn_moogle p1.blast_beat=cn_moogle_hemi places MT in NNW (X<99, Z<90), distinct from default due North (X==100).
            module.ResetRun();
            module.ApplyStrategy(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var mtActor = MakeActor(party[0].ObjectId, 0u, new Vector2(100f, 95f), partySlot: 0);
            module.DispatchStatusGain(in mtActor, new ActorStatusEvent { StatusId = SidCurseOfTheBombpyre, RemainingSec = 9999f }, 50f);
            Step(module, tracker, sink, 50_100L, ref frameIdx, 0, party, entities);
            Assert.True(sink.HasGoal);
            Assert.True(sink.Goal.TargetPosition.X < 98f && sink.Goal.TargetPosition.Y < 92f, $"MT cn_moogle_hemi should be NNW, got {sink.Goal.TargetPosition}");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BreakdownWing_OnCastStartedUpsert_CoupledBandLeash_AndTether353CellFilter()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var party = MakeParty();

            const ulong batId = 0x4000_0301UL;
            const ulong cellId = 0x4000_0302UL;
            EntitySnapshot[] entities =
            [
                MakeNpc(BossId, OidVampFatale, new Vector2(100f, 100f)),
                MakeNpc(batId, OidVampetteFatale, new Vector2(106f, 100f)),
                MakeNpc(cellId, OidCharnelCell, new Vector2(90f, 100f))
            ];

            // 1. Tether 353 from Charnel Cell must NOT create a BreakdownWing CoupledBand.
            var cellActor = MakeActor(cellId, OidCharnelCell, new Vector2(90f, 100f));
            module.DispatchTethered(in cellActor, new ActorTetherEvent { TetherId = TetherChains, TargetEntityId = party[0].ObjectId }, 10f);
            Step(module, tracker, sink, 10_100L, ref frameIdx, 0, party, entities);
            Assert.Equal(0, sink.CoupledBands.Length);

            // 2. Direct OnCastStarted(45992) without prior StatusGain(2056/1957) must emit 7y circle with delayed StartSec.
            var batActor = MakeActor(batId, OidVampetteFatale, new Vector2(106f, 100f));
            module.DispatchTethered(in batActor, new ActorTetherEvent { TetherId = TetherChains, TargetEntityId = party[0].ObjectId }, 20f);
            module.DispatchCastStarted(in batActor, new ActorCastInfo
            {
                ActionId = AidBreakdownDrop1,
                HasLocation = true,
                LocationXZ = new Vector2(106f, 100f),
                EndSec = 25.0f
            }, 20f);

            Step(module, tracker, sink, 20_500L, ref frameIdx, 0, party, entities);

            // Verify 7y circle with delayed StartSec (25.0 - 0.35 = 24.65s).
            var blastIdx = -1;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidBreakdownDrop1)
                {
                    blastIdx = i;
                    break;
                }
            }
            Assert.True(blastIdx >= 0, "Expected BreakdownDrop1 hazard from direct OnCastStarted.");
            Assert.Equal(7f, sink.Hazards[blastIdx].Param1);
            Assert.InRange(sink.Hazards[blastIdx].StartSec, 24.6f, 24.7f);

            // Verify CoupledBand PairDistanceBand(maxDist=10, IsContinuous=true) synthesizes 10y SoakDisk leash (NOT 7y PointAnchor).
            Assert.Equal(1, sink.CoupledBands.Length);
            Assert.Equal(CoupledBandKind.PairDistanceBand, sink.CoupledBands[0].Kind);
            Assert.Equal(10f, sink.CoupledBands[0].MaxDistanceYalms);
            Assert.True(sink.CoupledBands[0].IsContinuous);
            Assert.Equal(GoalHintKind.SoakDisk, sink.LastGoalHintKind);
            Assert.InRange(sink.Goal.MaxRangeYalms, 8.5f, 10.0f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void HellInACell_Wave2Towers_DeriveActiveLpFrom4730_AndUseDynamicSlotAssignmentOnly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var party = MakeParty();
            EntitySnapshot[] entities = [MakeNpc(BossId, OidVampFatale, new Vector2(100f, 100f))];

            // LP1 (slots 0,2,4,6) already have SID 4730 from Wave 1, even though _towerCastsResolved == 0.
            StatusSnapshot[] statuses =
            [
                new(party[0].ObjectId, SidHellAwaits, BossId, 15_000L, null),
                new(party[2].ObjectId, SidHellAwaits, BossId, 15_000L, null),
                new(party[4].ObjectId, SidHellAwaits, BossId, 15_000L, null),
                new(party[6].ObjectId, SidHellAwaits, BossId, 15_000L, null)
            ];

            Vector2[] towerPos = [new(100f, 88f), new(112f, 100f), new(100f, 112f), new(88f, 100f)];
            for (var i = 0; i < 4; i++)
            {
                var c = MakeActor(0x4000_0400UL + (ulong)i, 0u, towerPos[i]);
                module.DispatchCastStarted(in c, new ActorCastInfo
                {
                    ActionId = AidBloodyBondage,
                    HasLocation = true,
                    LocationXZ = towerPos[i],
                    EndSec = 35f
                }, 30f);
            }

            // Local player is slot 1 (ST, LP2) -> must get Wave 2 SlotAssignment (StageIndex=1) with NO redundant SubmitGoal.
            Step(module, tracker, sink, 30_500L, ref frameIdx, 1, party, entities, statuses);
            Assert.Equal(1, sink.SlotAssignments.Length);
            Assert.Equal((byte)1, sink.SlotAssignments[0].StageIndex);
            Assert.Equal(4, sink.SlotAssignments[0].SlotCount);
            Assert.Equal(ChoreographyParsing.Group2Mask, sink.SlotAssignments[0].Slots[0].AllowedPositions);
            Assert.Equal(PartyPosition.ST, sink.SlotAssignments[0].Slots[0].PreferredPosition);
            Assert.False(sink.HasGoal, "Must not submit redundant mandatory SubmitGoal alongside 4-tower SlotAssignment.");

            // Local player is slot 0 (MT, LP1 already soaked) -> gets 4 delayed-snapshot avoid hazards.
            Step(module, tracker, sink, 30_600L, ref frameIdx, 0, party, entities, statuses);
            var avoidCount = 0;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidBloodyBondage)
                {
                    avoidCount++;
                    Assert.InRange(sink.Hazards[i].StartSec, 34.6f, 34.7f);
                }
            }
            Assert.Equal(4, avoidCount);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void DelayedSnapshot_MultiWaveElectrocution_GravegrazerLengths_AndSanguineScratchRound2()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var party = MakeParty();

            // 1. AetherlettingCross (14s cast) delays StartSec to EndSec - 0.35f once gate opens (within 6s of resolve).
            EntitySnapshot[] entities =
            [
                MakeNpc(BossId, OidVampFatale, new Vector2(100f, 100f)),
                MakeNpc(0x4000_0501UL, OidNeckbiter, new Vector2(95f, 100f)),
                MakeNpc(0x4000_0502UL, OidCoffinmakerSmall, new Vector2(105f, 100f))
            ];
            var t0 = Step(module, tracker, sink, 100_000L, ref frameIdx, 0, party, entities);
            var bossActor = MakeActor(BossId, OidVampFatale, new Vector2(100f, 100f));
            module.DispatchCastStarted(in bossActor, new ActorCastInfo
            {
                ActionId = AidAetherlettingCross,
                HasLocation = true,
                LocationXZ = new Vector2(100f, 100f),
                EndSec = t0 + 14f
            }, t0);
            Step(module, tracker, sink, 109_000L, ref frameIdx, 0, party, entities);

            var crossIdx = -1;
            var smallIdx = -1;
            var bigIdx = -1;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                if (aid == AidAetherlettingCross) crossIdx = i;
                else if (aid == AidGravegrazerSmall) smallIdx = i;
                else if (aid == AidGravegrazerBig) bigIdx = i;
            }
            Assert.True(crossIdx >= 0);
            Assert.InRange(sink.Hazards[crossIdx].StartSec, t0 + 13.6f, t0 + 13.7f);
            // 2. Gravegrazer scans world.Actors directly (no MapEffect 0x00 dependency) with Lumina 5f / 10f lengths.
            Assert.True(smallIdx >= 0);
            Assert.Equal(5f, sink.Hazards[smallIdx].Param1);
            Assert.True(bigIdx >= 0);
            Assert.Equal(10f, sink.Hazards[bigIdx].Param1);

            // 3. Electrocution multi-wave: clearing Wave 1 (0x12) must preserve Wave 2 (0x13).
            module.ResetRun();
            EntitySnapshot[] bossOnly = [MakeNpc(BossId, OidVampFatale, new Vector2(100f, 100f))];
            var t1 = Step(module, tracker, sink, 200_000L, ref frameIdx, 0, party, bossOnly);
            var d1 = MakeActor(0x4000_0601UL, OidDeadlyDoornail, new Vector2(90f, 95f));
            var d2 = MakeActor(0x4000_0602UL, OidDeadlyDoornail, new Vector2(110f, 105f));
            module.DispatchCastStarted(in d1, new ActorCastInfo { ActionId = AidElectrocution, EndSec = t1 + 7f }, t1);
            module.DispatchCastFinished(in d1, new ActorCastInfo { ActionId = AidElectrocution }, t1 + 7f);
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x12, State = 0x00200010u, ObservedAtSec = t1 + 7.1f });
            module.DispatchCastStarted(in d2, new ActorCastInfo { ActionId = AidElectrocution, EndSec = t1 + 25f }, t1 + 18f);
            module.DispatchCastFinished(in d2, new ActorCastInfo { ActionId = AidElectrocution }, t1 + 25f);
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x13, State = 0x00200010u, ObservedAtSec = t1 + 25.1f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x12, State = 0x00080004u, ObservedAtSec = t1 + 26f });

            Step(module, tracker, sink, 226_500L, ref frameIdx, 0, party, bossOnly);
            var electroCount = 0;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidElectrocution)
                {
                    electroCount++;
                    Assert.Equal(d2.PosXZ, sink.Hazards[i].Origin);
                }
            }
            Assert.Equal(1, electroCount);

            // 4. SanguineScratch: Round-2 stale guard clears leftover Round-1 cones & emits all 8 future cones.
            module.ResetRun();
            var t2 = Step(module, tracker, sink, 300_000L, ref frameIdx, 0, party, bossOnly);
            for (var k = 0; k < 8; k++)
            {
                module.DispatchCastStarted(in bossActor, new ActorCastInfo
                {
                    ActionId = AidSanguineScratchFirst,
                    HasLocation = true,
                    LocationXZ = new Vector2(100f, 100f),
                    RotationRad = k * (MathF.PI / 4f),
                    EndSec = t2 + 3f
                }, t2);
            }
            // Start Round 2 at +40s without ever firing the 40 Round-1 EventCasts.
            var t3 = Step(module, tracker, sink, 340_000L, ref frameIdx, 0, party, bossOnly);
            for (var k = 0; k < 8; k++)
            {
                module.DispatchCastStarted(in bossActor, new ActorCastInfo
                {
                    ActionId = AidSanguineScratchFirst,
                    HasLocation = true,
                    LocationXZ = new Vector2(100f, 100f),
                    RotationRad = k * (MathF.PI / 4f),
                    EndSec = t3 + 3f
                }, t3);
            }
            Step(module, tracker, sink, 340_500L, ref frameIdx, 0, party, bossOnly);
            Assert.Equal(8, sink.Hazards.Length);
            Assert.InRange(sink.Hazards[0].StartSec, t3 + 2.6f, t3 + 2.7f);
            Assert.Equal(8, sink.FutureHazardCount);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
