using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>p12nathena</c> (Anabaseios: The Twelfth Circle Normal, T1153 / C942):
/// verifies 3-bucket ownership, zero P12S Savage ID contamination, Superchain Burst/Coil remaining unowned,
/// Trinity of Souls 3-hit left/right cone sequencing &amp; future hazards, Palladion HM 139 dash circle+line,
/// Dialogos stack/spread, and Glaukopis tankbuster line bait.
/// </summary>
public sealed class P12NAthenaMechanicsTests
{
    private const uint TerritoryP12N = 1153u;
    private const uint OidBoss = 0x3F23u;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong SelfPlayerId = 0x10000011UL;
    private const ulong OtherPlayerId = 0x10000012UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_p12n_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "p12nathena", "scripts", "P12nathenaEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"p12nathena compile failed: {loaded.ErrorSummary}");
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
            // Ignore transient cleanup failures.
        }
    }

    private static EntitySnapshot MakeBoss(Vector2 posXZ, float facingRad = 0f, bool isTargetable = true) => new(
        BossEntityId, OidBoss, CombatEntityCategory.Hostile,
        new Vector3(posXZ.X, 0f, posXZ.Y), 6f, facingRad,
        false, false, null, null, isTargetable, true, false, true,
        10_000_000u, 10_000_000u, 0u, 0u, SelfPlayerId)
    { ObjectKind = EntityObjectKind.BattleNpc };

    private static EntitySnapshot MakePlayerEntity(ulong id, Vector2 posXZ) => new(
        id, 0u, CombatEntityCategory.Friendly,
        new Vector3(posXZ.X, 0f, posXZ.Y), 0.5f, 0f,
        false, false, null, null, true, true, false, true,
        120_000u, 120_000u, 10_000u, 10_000u, 0UL)
    { ObjectKind = EntityObjectKind.Player };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 selfXZ,
        Vector2 otherXZ,
        float bossFacingRad,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryP12N, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 90, new Vector3(selfXZ.X, 0f, selfXZ.Y), 0f,
                120_000u, 120_000u, 10_000u, 10_000u, false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = new EntitySnapshot[]
            {
                MakeBoss(new Vector2(100f, 100f), bossFacingRad),
                MakePlayerEntity(OtherPlayerId, otherXZ)
            },
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 90, 120_000u, 120_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(selfXZ.X, 0f, selfXZ.Y) },
                new(1, OtherPlayerId, JobId.WhiteMage, 90, 100_000u, 100_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Healer, PositionYalms = new Vector3(otherXZ.X, 0f, otherXZ.Y) }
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
    public void RegisterOwnedIds_CoversNormalMechanicsAndExcludesSavageIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(104f, 108f), 0f, []);

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
            var ownedTethers = sink.EngineOwnedTetherIds.ToArray();

            uint[] expectedActions =
            [
                33468u, 33471u, 33472u,
                33473u, 33474u, 33475u, 33476u, 33477u, 33478u,
                33479u, 33480u, 33481u, 33482u,
                33483u, 33484u, 33485u, 33486u, 33487u, 33488u,
                33489u, 33490u, 33491u, 33492u,
                33493u, 33494u, 33495u, 33496u, 33497u,
                33556u, 33557u
            ];
            foreach (var id in expectedActions)
                Assert.Contains(id, ownedActions);

            // AutoHazardSensor must retain Omen-backed Superchain Burst/Coil.
            Assert.DoesNotContain(33469u, ownedActions);
            Assert.DoesNotContain(33470u, ownedActions);

            // P12S Savage IDs must never leak into P12N.
            uint[] forbiddenSavageActions =
            [
                33518u, 33526u, 33539u, 33546u, 33547u, 33554u,
                33569u, 33576u, 33584u, 33587u, 33596u, 33613u, 34435u
            ];
            foreach (var id in forbiddenSavageActions)
                Assert.DoesNotContain(id, ownedActions);

            uint[] expectedIcons = [62u, 139u, 421u, 422u, 423u, 424u, 433u, 434u, 471u];
            foreach (var hm in expectedIcons)
                Assert.Contains(hm, ownedIcons);

            Assert.Contains(17u, ownedTethers);
            Assert.Contains(232u, ownedTethers);
            Assert.DoesNotContain(9u, ownedTethers);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void TrinityOfSouls_RightLeftRight_EmitsCorrectHalfRoomConesAndAdvancesOnResolve()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var seq = 1UL;

            // Boss faces South (facingRad = 0 -> forward +Z, right = -X, left = +X).
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(105f, 105f), new Vector2(104f, 106f), 0f, []);

            // CastStarted 33473 (hit 1 RIGHT = -pi/2) with 10s cast.
            Step(module, tracker, sink, 2_000L, ref frameIdx, new Vector2(105f, 105f), new Vector2(104f, 106f), 0f,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 33473u, 2_000L, 0, seq++, TargetObjectId: BossEntityId)
            ]);

            Assert.Single(sink.Hazards.ToArray());
            var h1 = sink.Hazards[0];
            Assert.Equal(HazardKind.Cone, h1.Kind);
            Assert.Equal(33473u, sink.HazardMeta[0].ActionId);
            Assert.Equal(60f, h1.Param1, 2);
            Assert.Equal(MathF.PI * 0.5f, h1.Param2, 3);
            Assert.Equal(-MathF.PI * 0.5f, h1.FacingRadians, 3);

            // Follow-up markers: HM 423 (hit 2 LEFT = +pi/2), HM 434 (hit 3 RIGHT = -pi/2).
            Step(module, tracker, sink, 5_000L, ref frameIdx, new Vector2(105f, 105f), new Vector2(104f, 106f), 0f,
            [
                new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 423u, 5_000L, 0, seq++, TargetObjectId: BossEntityId)
            ]);
            Step(module, tracker, sink, 8_000L, ref frameIdx, new Vector2(105f, 105f), new Vector2(104f, 106f), 0f,
            [
                new CombatEvent(CombatEventKind.Headmarker, BossEntityId, 434u, 8_000L, 0, seq++, TargetObjectId: BossEntityId)
            ]);

            // Hit 1 finishes -> advances to step 2 (33476, LEFT = +pi/2).
            Step(module, tracker, sink, 12_000L, ref frameIdx, new Vector2(95f, 105f), new Vector2(96f, 106f), 0f,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 33473u, 12_000L, 0, seq++, TargetObjectId: 0UL),
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 33473u, 12_000L, 0, seq++, TargetObjectId: 0UL)
            ]);
            Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(33476u, sink.HazardMeta[0].ActionId);
            Assert.Equal(MathF.PI * 0.5f, sink.Hazards[0].FacingRadians, 3);

            // Hit 2 resolves -> advances to step 3 (33477, RIGHT = -pi/2).
            Step(module, tracker, sink, 14_600L, ref frameIdx, new Vector2(105f, 105f), new Vector2(104f, 106f), 0f,
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 33476u, 14_600L, 0, seq++, TargetObjectId: 0UL)
            ]);
            Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(33477u, sink.HazardMeta[0].ActionId);
            Assert.Equal(-MathF.PI * 0.5f, sink.Hazards[0].FacingRadians, 3);

            // Hit 3 resolves -> sequence clears.
            Step(module, tracker, sink, 17_200L, ref frameIdx, new Vector2(105f, 105f), new Vector2(104f, 106f), 0f,
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 33477u, 17_200L, 0, seq++, TargetObjectId: 0UL)
            ]);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Palladion_Hm139DuringCast_EmitsCircleAndDashLineAndClearsOnResolve()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var seq = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 104f), 0f, []);

            // Palladion begins (33485), then HM 139 marks the other player.
            Step(module, tracker, sink, 2_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 104f), 0f,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 33485u, 2_000L, 0, seq++, TargetObjectId: BossEntityId)
            ]);
            Step(module, tracker, sink, 4_900L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 104f), 0f,
            [
                new CombatEvent(CombatEventKind.Headmarker, OtherPlayerId, 139u, 4_900L, 0, seq++, TargetObjectId: OtherPlayerId)
            ]);

            Assert.Equal(2, sink.Hazards.Length);
            var hasCircle = false;
            var hasDash = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                var h = sink.Hazards[i];
                var aid = sink.HazardMeta[i].ActionId;
                if (h.Kind == HazardKind.Circle && aid == 33486u && MathF.Abs(h.Param1 - 6f) < 0.01f)
                    hasCircle = true;
                if (h.Kind == HazardKind.Rect && aid == 33487u && MathF.Abs(h.Param2 - 2f) < 0.01f)
                    hasDash = true;
            }
            Assert.True(hasCircle);
            Assert.True(hasDash);

            // Resolve dash circle (33486) -> clears active dash until next HM 139.
            Step(module, tracker, sink, 10_100L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 104f), 0f,
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 33486u, 10_100L, 0, seq++, TargetObjectId: OtherPlayerId)
            ]);
            Assert.Empty(sink.Hazards.ToArray());

            // Palladion end clears state; subsequent Dialogos HM 139 must not trigger Palladion dash hazards.
            Step(module, tracker, sink, 11_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 104f), 0f,
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 33488u, 11_000L, 0, seq++, TargetObjectId: BossEntityId)
            ]);
            Step(module, tracker, sink, 12_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(110f, 104f), 0f,
            [
                new CombatEvent(CombatEventKind.Headmarker, OtherPlayerId, 139u, 12_000L, 0, seq++, TargetObjectId: OtherPlayerId)
            ]);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void GlaukopisAndDialogos_EmitTankBusterLineAndStackSpread()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var seq = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(108f, 108f), 0f, []);

            // Glaukopis line TB (33493) on self marks live TB target.
            Step(module, tracker, sink, 2_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(108f, 108f), 0f,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 33493u, 2_000L, 0, seq++, TargetObjectId: SelfPlayerId),
                new CombatEvent(CombatEventKind.Headmarker, SelfPlayerId, 471u, 2_000L, 0, seq++, TargetObjectId: SelfPlayerId)
            ]);
            Assert.Contains(SelfPlayerId, sink.LiveTankBusterTargetIds.ToArray());

            Step(module, tracker, sink, 7_100L, ref frameIdx, new Vector2(100f, 108f), new Vector2(108f, 108f), 0f,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 33493u, 7_100L, 0, seq++, TargetObjectId: SelfPlayerId)
            ]);
            Assert.DoesNotContain(SelfPlayerId, sink.LiveTankBusterTargetIds.ToArray());

            // Dialogos Stack (33494) emits StackDisk goal; Dialogos Spread (33495) emits circle hazard on other player.
            Step(module, tracker, sink, 9_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(108f, 108f), 0f,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 33494u, 9_000L, 0, seq++, TargetObjectId: OtherPlayerId)
            ]);
            Assert.NotEqual(GoalKind.None, sink.Goal.Kind);

            Step(module, tracker, sink, 14_100L, ref frameIdx, new Vector2(100f, 108f), new Vector2(108f, 108f), 0f,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 33494u, 14_100L, 0, seq++, TargetObjectId: OtherPlayerId),
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 33494u, 14_100L, 0, seq++, TargetObjectId: OtherPlayerId)
            ]);
            Step(module, tracker, sink, 14_500L, ref frameIdx, new Vector2(100f, 108f), new Vector2(108f, 108f), 0f,
            [
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 33495u, 14_500L, 0, seq++, TargetObjectId: OtherPlayerId)
            ]);
            var hasSpread = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.Hazards[i].Kind == HazardKind.Circle && sink.HazardMeta[i].ActionId == 33495u)
                    hasSpread = true;
            }
            Assert.True(hasSpread);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ArenaTiles_GluttonyAndPalladionCarveCutouts_AndOnTheSoulOrBossDeathRestores()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var seq = 1UL;

            // 1. Gluttony tile (33472) breaks NW tile (90, 85).
            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(104f, 108f), 0f,
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, 33472u, 1_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(90f, 0f, 85f)
                }
            ]);
            Assert.Equal(ArenaShape.CustomDiff, module.CurrentBounds.Shape);
            Assert.Equal(1, module.CurrentBounds.CutoutCount);
            var afterGluttony = module.CurrentBounds.ToArenaBounds();
            Assert.False(afterGluttony.ContainsRawPoint(new Vector2(90f, 85f)));
            Assert.True(afterGluttony.ContainsRawPoint(new Vector2(110f, 115f)));

            // 2. On the Soul (33497) restores full 40x40 Rect.
            Step(module, tracker, sink, 2_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(104f, 108f), 0f,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 33497u, 2_000L, 0, seq++, TargetObjectId: BossEntityId)
            ]);
            Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);

            // 3. Palladion Half Slam (33489) breaks north half (4 tiles: Z < 100).
            Step(module, tracker, sink, 3_000L, ref frameIdx, new Vector2(100f, 108f), new Vector2(104f, 108f), 0f,
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, 33489u, 3_000L, 0, seq++, TargetObjectId: BossEntityId)
                {
                    EffectPositionYalms = new Vector3(100f, 0f, 90f)
                }
            ]);
            Assert.Equal(ArenaShape.CustomDiff, module.CurrentBounds.Shape);
            Assert.Equal(4, module.CurrentBounds.CutoutCount);
            var afterSlam = module.CurrentBounds.ToArenaBounds();
            Assert.False(afterSlam.ContainsRawPoint(new Vector2(90f, 85f)));
            Assert.True(afterSlam.ContainsRawPoint(new Vector2(110f, 115f)));

            // 4. Leaving combat / boss dead automatically restores full 40x40 Rect via Update fallback.
            var deadFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(4_000L, TerritoryP12N, frameIdx++),
                Player = new PlayerSnapshot(
                    SelfPlayerId, JobId.Paladin, 90, new Vector3(100f, 0f, 108f), 0f,
                    120_000u, 120_000u, 10_000u, 10_000u, false, false, null, null, false, false, null)
                { Role = JobRole.Tank },
                Entities = Array.Empty<EntitySnapshot>(),
                Party = Array.Empty<PartyMemberSnapshot>(),
                Statuses = Array.Empty<StatusSnapshot>(),
                Events = new CombatEventBatch(3_984L, 4_000L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
            };
            var deadWorld = tracker.ProcessFrame(in deadFrame, activeModule: module);
            sink.BeginFrame(deadWorld.NowSec);
            module.Update(in deadWorld);
            Assert.Equal(ArenaShape.Rect, module.CurrentBounds.Shape);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
