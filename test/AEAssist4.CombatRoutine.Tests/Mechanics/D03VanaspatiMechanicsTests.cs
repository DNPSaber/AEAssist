using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Offline regression tests for Vanaspati (d03vanaspati, Territory 970, CFC 789):
/// exercises all 3 bosses (Terminus Snatcher, Terminus Wrecker, Svarbhanu) via SyncActiveBoss,
/// verifies manual ActionId ownership for Mitigation hint 25143 (Lost Hope), SourceActor origin
/// and 9.0s duration on 25138, Boss 2 arena shrink and Withdraw/Stack ownership, Boss 3
/// CastLocation 3.0s on 25167 and CosmicKiss/ChaoticUndercurrent ownership, and clean ResetRun teardown.
/// </summary>
public sealed class D03VanaspatiMechanicsTests
{
    private const uint TerritoryId = 970u;
    private const uint OidSnatcher = 0x33E8u;
    private const uint OidWrecker = 0x33E9u;
    private const uint OidSvarbhanu = 0x33EBu;

    private const uint AidLostHope = 25143u;
    private const uint AidNoteOfDespair = 25138u;
    private const uint AidFoulMouthR = 25139u;
    private const uint AidFoulMouthL = 25140u;
    private const uint AidCrumblingSky = 25167u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Boss1EntityId = 0x4000_0100UL;
    private const ulong Boss2EntityId = 0x4000_0200UL;
    private const ulong Boss3EntityId = 0x4000_0300UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d03vanaspati_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d03vanaspati", "scripts", "D03vanaspatiEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d03vanaspati script compile failed: {loaded.ErrorSummary}");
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

    private static bool ContainsId(ReadOnlySpan<uint> span, uint target)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == target)
                return true;
        }
        return false;
    }

    private static int FindHazardByAction(EncounterMechanicSink sink, uint actionId)
    {
        for (var i = 0; i < sink.HazardMeta.Length; i++)
        {
            if (sink.HazardMeta[i].ActionId == actionId)
                return i;
        }
        return -1;
    }

    private static PlayerSnapshot MakePlayer(Vector2 posXZ, ulong targetId) => new(
        ObjectId: SelfPlayerId,
        JobId: JobId.Bard,
        Level: 90,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 80_000u,
        MaxHp: 80_000u,
        CurrentMp: 10_000u,
        MaxMp: 10_000u,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsDead: false,
        InCombat: true,
        CurrentTargetObjectId: targetId)
    {
        Role = JobRole.RangedDps
    };

    private static EntitySnapshot MakeBoss(ulong objectId, uint dataId, Vector3 pos) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: pos,
        HitboxRadiusYalms: 4f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 1_500_000u,
        MaxHp: 1_500_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static float Step(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        ulong targetId,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = MakePlayer(playerXZ, targetId),
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Bard, 90, 80_000u, 80_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.RangedDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var active = script.SyncActiveBoss(in frame);
        var world = tracker.ProcessFrame(in frame, activeModule: active);
        sink.BeginFrame(world.NowSec);
        if (active is not null)
        {
            active.Update(in world);
            active.Emit(in world, sink);
        }
        return world.NowSec;
    }

    [Fact]
    public void AllThreeBosses_MitigationOwnershipOriginsDurationsAndReset()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;

            // Boss 1: Snatcher (25143 Mitigation must be owned + emit NextMitigationInSec; 25138 SourceActor 9.0s).
            var b1Pos = new Vector3(-375f, 0f, 85f);
            var decoyLoc = new Vector3(-360f, 0f, 95f);
            EntitySnapshot[] b1Entities = [MakeBoss(Boss1EntityId, OidSnatcher, b1Pos)];
            var t1 = Step(script, tracker, sink, 10_000L, ref frameIdx, new Vector2(-375f, 90f), Boss1EntityId, b1Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, AidLostHope, 10_000L, (ushort)1, 1UL),
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, AidNoteOfDespair, 10_000L, (ushort)2, 2UL) { EffectPositionYalms = decoyLoc },
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, AidFoulMouthR, 10_000L, (ushort)3, 3UL) { EffectPositionYalms = decoyLoc },
                new CombatEvent(CombatEventKind.CastStarted, Boss1EntityId, AidFoulMouthL, 10_000L, (ushort)4, 4UL) { EffectPositionYalms = decoyLoc }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidLostHope));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 25141u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 25144u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 25142u));
            Assert.NotNull(sink.NextMitigationInSec);

            var i25138 = FindHazardByAction(sink, AidNoteOfDespair);
            var i25139 = FindHazardByAction(sink, AidFoulMouthR);
            var i25140 = FindHazardByAction(sink, AidFoulMouthL);
            Assert.True(i25138 >= 0 && i25139 >= 0 && i25140 >= 0);
            Assert.Equal(new Vector2(b1Pos.X, b1Pos.Z), sink.Hazards[i25138].Origin);
            Assert.InRange(sink.Hazards[i25138].EndSec - t1, 8.8f, 9.2f);
            Assert.Equal(new Vector2(decoyLoc.X, decoyLoc.Z), sink.Hazards[i25139].Origin);
            Assert.InRange(sink.Hazards[i25139].EndSec - t1, 7.8f, 8.2f);
            Assert.Equal(new Vector2(decoyLoc.X, decoyLoc.Z), sink.Hazards[i25140].Origin);
            Assert.InRange(sink.Hazards[i25140].EndSec - t1, 7.8f, 8.2f);
            script.ActiveBossModule?.ResetRun();

            // Boss 2: Wrecker ownership + shrink on MapEffect 0x06=0x00020001.
            var b2Pos = new Vector3(-295f, 0f, -354f);
            EntitySnapshot[] b2Entities = [MakeBoss(Boss2EntityId, OidWrecker, b2Pos)];
            Step(script, tracker, sink, 30_000L, ref frameIdx, new Vector2(-295f, -350f), Boss2EntityId, b2Entities, Array.Empty<CombatEvent>());
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 27847u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 27851u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 25148u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 25153u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 25154u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 25147u));
            Assert.True(script.ActiveBossModule!.CurrentBounds.HalfWidthOrRadius > 20f);
            Step(script, tracker, sink, 31_000L, ref frameIdx, new Vector2(-295f, -350f), Boss2EntityId, b2Entities,
                [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 31_000L, (ushort)1, 5UL, AuxiliaryValue: 0x06u)]);
            Assert.Equal(20f, script.ActiveBossModule.CurrentBounds.HalfWidthOrRadius);
            script.ActiveBossModule.ResetRun();

            // Boss 3: Svarbhanu (25167 CastLocation 3.0s; ChaoticUndercurrent & CosmicKiss ownership).
            var b3Pos = new Vector3(300f, 0f, -157f);
            var b3Loc = new Vector3(308f, 0f, -149f);
            EntitySnapshot[] b3Entities = [MakeBoss(Boss3EntityId, OidSvarbhanu, b3Pos)];
            var t3 = Step(script, tracker, sink, 60_000L, ref frameIdx, new Vector2(300f, -150f), Boss3EntityId, b3Entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, Boss3EntityId, AidCrumblingSky, 60_000L, (ushort)1, 6UL) { EffectPositionYalms = b3Loc }
            ]);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCrumblingSky));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 25168u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 25169u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 25162u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 25163u));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, 25374u));
            var i25167 = FindHazardByAction(sink, AidCrumblingSky);
            Assert.True(i25167 >= 0);
            Assert.Equal(new Vector2(b3Loc.X, b3Loc.Z), sink.Hazards[i25167].Origin);
            Assert.InRange(sink.Hazards[i25167].EndSec - t3, 2.8f, 3.2f);

            script.ActiveBossModule?.ResetRun();
            Step(script, tracker, sink, 60_100L, ref frameIdx, new Vector2(300f, -150f), Boss3EntityId, b3Entities, Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
