using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t05yojimbo</c> (Kugane Ohashi, Territory 806, CFC 595):
/// verifies Rect(100,100,20,20) bounds, three-bucket ownership (15 CT=1 shells, Omen actions left to AutoHazardSensor,
/// zero unrelated adjacent IDs), fixed Lumina SimpleAoe radii/durations (14400 8f/2.0s, 14403 2.5s, 14386 3.0s),
/// Bitter End cone cleave, Raidwide hints, Icon 87/55 components, and ResetRun cleanup.
/// </summary>
public sealed class T05YojimboMechanicsTests
{
    private const uint TerritoryYojimbo = 806u;
    private const uint OidYojimbo = 0x25FDu;
    private const uint OidGilgamesh = 0x25FFu;

    private const uint AidGekkoComboRaidwide = 14376u;
    private const uint AidBitterEnd = 14382u;
    private const uint AidYukikaze = 14386u;
    private const uint AidAmeNoMurakumo = 14397u;
    private const uint AidElectrocute = 14400u;
    private const uint AidMasamune = 14403u;
    private const uint AidZanmato = 14404u;

    private const uint AidKashaAuto = 14388u;
    private const uint AidWaveAuto = 14405u;
    private const uint AidEpicStormsplitterAuto = 14409u;

    private const uint IconTinySongStack = 55u;
    private const uint IconGigaJumpFlare = 87u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t05yojimbo_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t05yojimbo", "scripts", "T05yojimboEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t05yojimbo script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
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
            // Ignore transient temp cleanup failures.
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

    private static EntitySnapshot MakeBoss(
        uint dataId,
        Vector2 posXZ,
        bool isCasting = false,
        uint? castActionId = null,
        long? castRemainingMs = null,
        ulong? currentTargetObjectId = null) => new(
        ObjectId: BossEntityId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 3f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 5_000_000u,
        MaxHp: 5_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: currentTargetObjectId ?? SelfPlayerId)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        Vector2 allyXZ,
        EntitySnapshot boss,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryYojimbo, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 100,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 120_000u,
                MaxHp: 120_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                IsMoving: false,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsDead: false,
                InCombat: true,
                CurrentTargetObjectId: BossEntityId)
            {
                Role = JobRole.Tank
            },
            Entities = new EntitySnapshot[] { boss },
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void OwnedIds_AndBounds_LeaveOmenActionsUnowned_ExcludeAdjacentIds()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx,
                new Vector2(100f, 106f), new Vector2(108f, 100f),
                MakeBoss(OidYojimbo, new Vector2(100f, 100f)), Array.Empty<CombatEvent>());

            var bounds = sink.ArenaBounds;
            Assert.Equal(ArenaBoundsKind.Rect, bounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), bounds.Center);
            Assert.Equal(20f, bounds.Param1, 2);
            Assert.Equal(20f, bounds.Param2, 2);
            Assert.True(bounds.ContainsRawPoint(new Vector2(119f, 119f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(121f, 100f)));

            uint[] expectedOwned =
            [
                AidGekkoComboRaidwide, AidBitterEnd, AidYukikaze, AidAmeNoMurakumo,
                AidElectrocute, AidMasamune, AidZanmato,
                14375u, 14377u, 14379u, 14380u, 14381u, 14383u, 14384u, 14385u,
                14390u, 14391u, 14393u, 14394u, 14395u, 14399u, 14402u
            ];
            for (var i = 0; i < expectedOwned.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedOwned[i]), $"Missing owned ActionId {expectedOwned[i]}");

            // Clean Omen-backed actions remain unowned for AutoHazardSensor.
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 14378u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidKashaAuto));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidWaveAuto));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidEpicStormsplitterAuto));

            // Unrelated adjacent action ranges excluded.
            uint[] unrelatedIds = [14365u, 14368u, 14374u, 14411u, 14414u, 14418u];
            for (var i = 0; i < unrelatedIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, unrelatedIds[i]), $"Unrelated ID {unrelatedIds[i]} leaked");

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconTinySongStack));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconGigaJumpFlare));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SimpleAoeBlueprint_UsesFixedLuminaRadiiAndDurations()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var actions = module.Blueprint.Actions;
            var checkedCount = 0;

            for (var i = 0; i < actions.Count; i++)
            {
                switch (actions[i].ActionId)
                {
                    case AidElectrocute:
                        Assert.Equal(8f, actions[i].Param1, 2);
                        Assert.Equal(2.0f, actions[i].DefaultDurationSec, 2);
                        checkedCount++;
                        break;
                    case AidMasamune:
                        Assert.Equal(20f, actions[i].Param1, 2);
                        Assert.Equal(4f, actions[i].Param2, 2);
                        Assert.Equal(2.5f, actions[i].DefaultDurationSec, 2);
                        checkedCount++;
                        break;
                    case AidYukikaze:
                        Assert.Equal(44.5f, actions[i].Param1, 2);
                        Assert.Equal(2f, actions[i].Param2, 2);
                        Assert.Equal(3.0f, actions[i].DefaultDurationSec, 2);
                        checkedCount++;
                        break;
                }
            }

            Assert.Equal(3, checkedCount);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Cleave_Raidwide_Icons_AndResetRun_WorkCleanly()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Gilgamesh phase targeting ally emits Bitter End cone cleave (self-target skips cleave cone by design).
            Step(module, tracker, sink, 1_000L, ref frameIdx,
                new Vector2(100f, 106f), new Vector2(108f, 100f),
                MakeBoss(OidGilgamesh, new Vector2(100f, 100f), isCasting: true, castActionId: AidZanmato, castRemainingMs: 3_000L, currentTargetObjectId: Ally1Id),
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidZanmato, 1_000L, 0, seq++, TargetObjectId: BossEntityId),
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconGigaJumpFlare, 1_000L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconTinySongStack, 1_000L, 0, seq++, TargetObjectId: SelfPlayerId),
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconTinySongStack, 1_000L, 0, seq++, TargetObjectId: Ally1Id)
                ]);

            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.True(float.IsFinite(sink.NextRaidwideInSec.Value));
            Assert.Contains(AidZanmato, sink.KnownRaidwideActionIds.ToArray());
            Assert.True(sink.Hazards.Length >= 2);
            var hasBitterEndCone = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.Hazards[i].Kind == HazardKind.Cone
                    && MathF.Abs(sink.Hazards[i].Param1 - 10f) < 0.01f
                    && MathF.Abs(sink.Hazards[i].Param2 - 0.785f) < 0.01f)
                    hasBitterEndCone = true;
            }
            Assert.True(hasBitterEndCone);
            Assert.True(sink.HasGoal);
            Assert.Equal(new Vector2(104f, 103f), sink.Goal.TargetPosition);

            module.ResetRun();
            Step(module, tracker, sink, 2_000L, ref frameIdx,
                new Vector2(100f, 106f), new Vector2(108f, 100f),
                MakeBoss(OidYojimbo, new Vector2(100f, 100f)), Array.Empty<CombatEvent>());
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
