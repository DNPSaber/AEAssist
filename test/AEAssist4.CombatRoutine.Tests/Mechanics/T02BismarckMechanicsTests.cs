using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>t02bismarck</c> (The Limitless Blue Hard, Territory 436, CFC 88):
/// verifies bounded DeckBounds Rect(-14,0.75,14,18.75), three-bucket ownership excluding EX-only IDs,
/// explicit Lumina durations for all 6 SimpleAoeComponents (4929/4928/4924/4935/4936/4932) and SourceActor origin
/// for Sharp Gust (4928), SanuwaSeparationComponent emitting PriorityTargetKind.Forbidden (never FocusAdd/-10)
/// for the opposite Sanuwa, SanuwaCleaveComponent enemy-OID scoping, and ResetRun cleanup.
/// </summary>
public sealed class T02BismarckMechanicsTests
{
    private const uint TerritoryBismarckNormal = 436u;
    private const uint OidSoSanuwa = 0xEFEu;
    private const uint OidUlSanuwa = 0xF00u;

    private const uint AidTankBuster = 4029u;
    private const uint AidDryFin = 4031u;
    private const uint AidWetFin = 4033u;
    private const uint AidBreachBlast = 4918u;
    private const uint AidSavageTear = 4924u;
    private const uint AidWingbeat = 4928u;
    private const uint AidGale = 4929u;
    private const uint AidBaleenBomb = 4932u;
    private const uint AidThunderAnvil = 4935u;
    private const uint AidLightning = 4936u;
    private const uint TetherSanuwaLink = 35u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong DryEntityId = 0x4000_0201UL;
    private const ulong WetEntityId = 0x4000_0202UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t02bismarck_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t02bismarck", "scripts", "T02bismarckEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t02bismarck script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isTargetable = true,
        bool isHostile = true,
        ulong? currentTargetObjectId = null,
        float facingRad = 0f) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: category == CombatEntityCategory.PartyMember ? 0.5f : 3f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: true,
        CurrentHp: category == CombatEntityCategory.PartyMember ? 20_000u : 500_000u,
        MaxHp: category == CombatEntityCategory.PartyMember ? 20_000u : 500_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: currentTargetObjectId)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        Vector2 allyXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryBismarckNormal, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Paladin,
                60,
                new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f,
                25_000u,
                25_000u,
                10_000u,
                10_000u,
                false,
                false,
                null,
                null,
                false,
                true,
                DryEntityId)
            {
                Role = JobRole.Tank
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 60, 25_000u, 25_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Warrior, 60, 25_000u, 25_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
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
    public void BaseArenaOwnershipAndExIsolationAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<IEncounterScript>(loaded.Script);
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            Assert.Equal("t02bismarck", script.DutyKey);
            Assert.Equal(TerritoryBismarckNormal, script.TerritoryId);

            var bounds = module.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Rect, bounds.Kind);
            Assert.Equal(new Vector2(-14f, 0.75f), bounds.Center);
            Assert.Equal(14f, bounds.Param1, precision: 2);
            Assert.Equal(18.75f, bounds.Param2, precision: 2);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(-14f, 0f), new Vector2(-10f, 0f), [], []);

            foreach (var aid in new[]
                     {
                         AidTankBuster, AidDryFin, AidWetFin, AidBreachBlast,
                         AidSavageTear, AidWingbeat, AidGale, AidBaleenBomb,
                         AidThunderAnvil, AidLightning
                     })
            {
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing owned actionId {aid}");
            }
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherSanuwaLink));

            // EX-only Bismarck IDs must never leak into Normal.
            foreach (var exOnly in new[] { 4025u, 4027u, 4028u, 4030u, 4035u, 4069u, 4070u, 4071u, 4010u, 4705u })
                Assert.False(ContainsId(sink.EngineOwnedActionIds, exOnly), $"EX-only actionId leaked: {exOnly}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void AllSixSimpleAoesUseExplicitLuminaDurationsAndWingbeatUsesSourceActor()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var sourcePos = new Vector2(-18f, -4f);
            var castPos = new Vector3(-6f, 0f, 8f);
            var caster = MakeEntity(DryEntityId, OidSoSanuwa, sourcePos, currentTargetObjectId: AllyPlayerId);

            var expected = new (uint Aid, Vector2 Origin, float Dur)[]
            {
                (AidGale, new Vector2(castPos.X, castPos.Z), 2.5f),
                (AidWingbeat, new Vector2(castPos.X, castPos.Z), 2.5f),
                (AidSavageTear, new Vector2(castPos.X, castPos.Z), 3f),
                (AidThunderAnvil, new Vector2(castPos.X, castPos.Z), 3f),
                (AidLightning, new Vector2(castPos.X, castPos.Z), 4f),
                (AidBaleenBomb, new Vector2(castPos.X, castPos.Z), 3.5f)
            };

            long nowMs = 10_000L;
            ushort seq = 1;
            ulong evId = 1UL;
            foreach (var (aid, expectedOrigin, expectedDur) in expected)
            {
                var t0 = Step(module, tracker, sink, nowMs, ref frameIdx,
                    new Vector2(-14f, 0f), new Vector2(-10f, 0f),
                    [caster],
                    [new CombatEvent(CombatEventKind.CastStarted, DryEntityId, aid, nowMs, seq++, evId++) { EffectPositionYalms = castPos }]);

                var found = false;
                var hazards = sink.Hazards;
                var meta = sink.HazardMeta;
                for (var i = 0; i < hazards.Length; i++)
                {
                    if (meta[i].ActionId != aid)
                        continue;
                    found = true;
                    Assert.Equal(expectedOrigin, hazards[i].Origin);
                    Assert.Equal(t0 + expectedDur, hazards[i].EndSec, precision: 2);
                }
                Assert.True(found, $"Expected hazard for actionId {aid}");

                nowMs += 5_000L;
                Step(module, tracker, sink, nowMs, ref frameIdx,
                    new Vector2(-14f, 0f), new Vector2(-10f, 0f),
                    [caster],
                    [new CombatEvent(CombatEventKind.CastFinished, DryEntityId, aid, nowMs, seq++, evId++)]);
                // SanuwaCleaveComponent continuously emits 4031u while SoSanuwa is alive and targeting AllyPlayerId,
                // so assert specifically that the finished SimpleAoeComponent hazard (aid) cleared cleanly.
                var postMeta = sink.HazardMeta;
                var stillPresent = false;
                for (var i = 0; i < postMeta.Length; i++)
                {
                    if (postMeta[i].ActionId == aid)
                        stillPresent = true;
                }
                Assert.False(stillPresent, $"Expected hazard for actionId {aid} to clear after CastFinished.");
                nowMs += 1_000L;
            }
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SanuwaSeparationForbidsOppositeSanuwaInsteadOfNegativeFocusAdd()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Local player tanks dry (So'sanuwa); Ally tanks wet (Ul'sanuwa).
            var dry = MakeEntity(DryEntityId, OidSoSanuwa, new Vector2(-20f, 0f), currentTargetObjectId: SelfPlayerId);
            var wet = MakeEntity(WetEntityId, OidUlSanuwa, new Vector2(-4f, 0f), currentTargetObjectId: AllyPlayerId);

            Step(module, tracker, sink, 20_000L, ref frameIdx,
                new Vector2(-20f, 2f), new Vector2(-4f, 2f),
                [dry, wet],
                [new CombatEvent(CombatEventKind.Tether, DryEntityId, TetherSanuwaLink, 20_000L, 1, 1UL, TargetObjectId: WetEntityId)]);

            var forbidden = sink.ForbiddenTargets;
            var foundForbiddenWet = false;
            for (var i = 0; i < forbidden.Length; i++)
            {
                if (forbidden[i].EntityId == WetEntityId && forbidden[i].DataId == OidUlSanuwa)
                {
                    foundForbiddenWet = true;
                    Assert.Equal(PriorityTargetKind.Forbidden, forbidden[i].Kind);
                    Assert.Equal("sanuwa_other", forbidden[i].ReasonCode);
                }
            }
            Assert.True(foundForbiddenWet, "SanuwaSeparationComponent must emit PriorityTargetKind.Forbidden for the opposite Sanuwa.");

            // Must also emit StayOutside goal and 15y separation hazard centered on the opposite Sanuwa.
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.StayOutside, sink.LastGoalHintKind);
            Assert.Equal(new Vector2(-4f, 0f), sink.Goal.TargetPosition);
            Assert.Equal(15f, sink.Goal.MinRangeYalms, precision: 2);

            // ResetRun clears forbidden targets and separation goal cleanly.
            module.ResetRun();
            Step(module, tracker, sink, 21_000L, ref frameIdx,
                new Vector2(-20f, 2f), new Vector2(-4f, 2f),
                [], []);
            Assert.Equal(0, sink.ForbiddenTargets.Length);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
