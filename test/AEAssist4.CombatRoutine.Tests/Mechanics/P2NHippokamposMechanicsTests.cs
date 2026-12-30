using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Full-pipeline tests for Asphodelos: The Second Circle Normal (p2nhippokampos, Territory 1004):
/// verifies three-bucket ownership (24 non-auto actions and all 4 headmarkers 55/87/259/310),
/// zero Savage-only ID leaks, Spoken Cataract cone/rect origins, Doubled Impact shared tankbuster
/// paired with HM 259, Tainted Flood spread paired with HM 310, Shockwave radial knockback,
/// and clean teardown on CastFinished.
/// </summary>
public sealed class P2NHippokamposMechanicsTests
{
    private const uint TerritoryP2N = 1004u;
    private const uint OidBody = 0x3599u;
    private const uint OidHead = 0x359Au;
    private const uint OidDetachedHead = 0x3869u;

    private const uint AidSewageDeluge = 26614u;
    private const uint AidSpokenCataractCone1 = 26615u;
    private const uint AidSpokenCataractCone2 = 26616u;
    private const uint AidSpokenCataractCone3 = 26617u;
    private const uint AidSpokenCataractRect1 = 26621u;
    private const uint AidSpokenCataractRect2 = 26622u;
    private const uint AidCoherenceProximity = 26624u;
    private const uint AidCoherenceCast = 26625u;
    private const uint AidCoherenceLineStack = 26626u;
    private const uint AidUnknown6803 = 26627u;
    private const uint AidDissociationCast = 26628u;
    private const uint AidUnknown6805 = 26629u;
    private const uint AidDissociationRect = 26630u;
    private const uint AidShockwaveKb = 26631u;
    private const uint AidTaintedFloodCast = 26632u;
    private const uint AidTaintedFloodSpread = 26633u;
    private const uint AidPredatorySightCast = 26634u;
    private const uint AidPredatorySightHelper = 26635u;
    private const uint AidSewageEruptionCast = 26636u;
    private const uint AidSewageEruptionAoe = 26637u;
    private const uint AidDoubledImpact = 26638u;
    private const uint AidMurkyDepths = 26639u;
    private const uint AidUnknown6835 = 26677u;
    private const uint AidCoherenceLineCue = 27924u;

    private const uint IconPredatorySight = 55u;
    private const uint IconCoherenceFlare = 87u;
    private const uint IconDoubledImpact = 259u;
    private const uint IconTaintedFlood = 310u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyId = 0x1000_0002UL;
    private const ulong BodyId = 0x4000_0100UL;
    private const ulong HeadId = 0x4000_0101UL;
    private const ulong DetachedHeadId = 0x4000_0102UL;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("AEAssist4.sln not found.");
    }

    private static EncounterScriptLoadResult LoadScript(out string tempDir)
    {
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_p2n_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "p2nhippokampos", "scripts", "P2nhippokamposEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempDir);
        Assert.True(loaded.Succeeded, $"P2N compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeBoss(ulong id, uint dataId, Vector2 posXZ) => new(
        id, dataId, CombatEntityCategory.Hostile, new Vector3(posXZ.X, 0f, posXZ.Y), 3f, 0f,
        false, false, null, null, true, true, false, true, 10_000_000u, 10_000_000u, 0u, 0u, null)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static EntitySnapshot MakePlayerEntity(ulong id, Vector2 posXZ) => new(
        id, 0u, CombatEntityCategory.PartyMember, new Vector3(posXZ.X, 0f, posXZ.Y), 0.5f, 0f,
        false, false, null, null, true, false, false, true, 150_000u, 150_000u, 10_000u, 10_000u, null)
    {
        ObjectKind = EntityObjectKind.Player
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 selfXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryP2N, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 90, new Vector3(selfXZ.X, 0f, selfXZ.Y), 0f,
                100_000u, 100_000u, 10_000u, 10_000u, false, false, null, null, false, true, BodyId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 90, 100_000u, 100_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(selfXZ.X, 0f, selfXZ.Y) },
                new(1, AllyId, JobId.Warrior, 90, 100_000u, 100_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(106f, 0f, 100f) }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(
                Math.Max(0L, nowMs - 16L),
                nowMs,
                new EventLoss(EventLossKind.Complete, null),
                events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void Ownership_RegistersAll24VerifiedActionsAnd4Headmarkers_ZeroSavageLeaks()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            EntitySnapshot[] entities =
            [
                MakePlayerEntity(SelfPlayerId, new Vector2(100f, 104f)),
                MakePlayerEntity(AllyId, new Vector2(106f, 100f)),
                MakeBoss(BodyId, OidBody, new Vector2(100f, 100f))
            ];

            Step(module, tracker, sink, 10_000L, ref frameIdx, new Vector2(100f, 104f), entities, Array.Empty<CombatEvent>());

            Assert.True(sink.HasArenaBounds);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            Assert.Equal(17.5f, sink.ArenaBounds.Param1, 2);
            Assert.Equal(22.5f, sink.ArenaBounds.Param2, 2);

            uint[] requiredActions =
            [
                AidSewageDeluge, AidSpokenCataractCone1, AidSpokenCataractCone2, AidSpokenCataractCone3,
                AidSpokenCataractRect1, AidSpokenCataractRect2, AidCoherenceProximity, AidCoherenceCast,
                AidCoherenceLineStack, AidUnknown6803, AidDissociationCast, AidUnknown6805, AidDissociationRect,
                AidShockwaveKb, AidTaintedFloodCast, AidTaintedFloodSpread, AidPredatorySightCast,
                AidPredatorySightHelper, AidSewageEruptionCast, AidSewageEruptionAoe, AidDoubledImpact,
                AidMurkyDepths, AidUnknown6835, AidCoherenceLineCue
            ];
            for (var i = 0; i < requiredActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, requiredActions[i]), $"Missing owned action {requiredActions[i]}");

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconPredatorySight));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconCoherenceFlare));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconDoubledImpact));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconTaintedFlood));

            // Zero Savage-only IDs leaked.
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 26640u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 26663u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 26674u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 26676u));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SpokenCataractAndDissociation_UseSourceActorOrigin_AndClearOnFinish()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            EntitySnapshot[] entities =
            [
                MakePlayerEntity(SelfPlayerId, new Vector2(100f, 100f)),
                MakeBoss(BodyId, OidBody, new Vector2(100f, 95f)),
                MakeBoss(HeadId, OidHead, new Vector2(100f, 88f)),
                MakeBoss(DetachedHeadId, OidDetachedHead, new Vector2(90f, 78f))
            ];

            Step(module, tracker, sink, 20_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, HeadId, AidSpokenCataractCone2, 20_000L, 1, 1UL, AuxiliaryValue: 6700u),
                new CombatEvent(CombatEventKind.CastStarted, DetachedHeadId, AidDissociationRect, 20_000L, 2, 2UL, AuxiliaryValue: 7700u)
            ]);

            var foundCone = false;
            var foundRect = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidSpokenCataractCone2 && sink.Hazards[i].Kind == HazardKind.Cone)
                {
                    foundCone = true;
                    Assert.Equal(100f, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(88f, sink.Hazards[i].Origin.Y, 1);
                }
                if (sink.HazardMeta[i].ActionId == AidDissociationRect && sink.Hazards[i].Kind == HazardKind.Rect)
                {
                    foundRect = true;
                    Assert.Equal(90f, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(78f, sink.Hazards[i].Origin.Y, 1);
                    Assert.Equal(50f, sink.Hazards[i].Param1, 2);
                    Assert.Equal(10f, sink.Hazards[i].Param2, 2);
                }
            }
            Assert.True(foundCone);
            Assert.True(foundRect);

            Step(module, tracker, sink, 27_800L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.CastFinished, HeadId, AidSpokenCataractCone2, 27_800L, 1, 3UL),
                new CombatEvent(CombatEventKind.CastFinished, DetachedHeadId, AidDissociationRect, 27_800L, 2, 4UL)
            ]);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void DoubledImpactSharedTankbuster_AndTaintedFloodSpread_EmitAndClear()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            EntitySnapshot[] entities =
            [
                MakePlayerEntity(SelfPlayerId, new Vector2(100f, 100f)),
                MakePlayerEntity(AllyId, new Vector2(106f, 100f)),
                MakeBoss(BodyId, OidBody, new Vector2(100f, 95f))
            ];

            Step(module, tracker, sink, 30_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BodyId, AidDoubledImpact, 30_000L, 1, 1UL, TargetObjectId: AllyId, AuxiliaryValue: 4700u),
                new CombatEvent(CombatEventKind.CastStarted, BodyId, AidTaintedFloodSpread, 30_000L, 2, 2UL, TargetObjectId: AllyId, AuxiliaryValue: 4900u)
            ]);

            Assert.Contains(AllyId, sink.LiveTankBusterTargetIds.ToArray());
            var foundSpread = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidTaintedFloodSpread && sink.Hazards[i].Kind == HazardKind.Circle)
                {
                    foundSpread = true;
                    Assert.Equal(6.5f, sink.Hazards[i].Param1, 2);
                }
            }
            Assert.True(foundSpread);

            Step(module, tracker, sink, 35_000L, ref frameIdx, new Vector2(100f, 100f), entities,
            [
                new CombatEvent(CombatEventKind.CastFinished, BodyId, AidDoubledImpact, 35_000L, 1, 3UL, TargetObjectId: AllyId),
                new CombatEvent(CombatEventKind.CastFinished, BodyId, AidTaintedFloodSpread, 35_000L, 2, 4UL, TargetObjectId: AllyId)
            ]);
            Assert.DoesNotContain(AllyId, sink.LiveTankBusterTargetIds.ToArray());
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ShockwaveKnockback_Emits15yRadialKnockback_AndClearsOnFinish()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            EntitySnapshot[] entities =
            [
                MakePlayerEntity(SelfPlayerId, new Vector2(100f, 104f)),
                MakeBoss(BodyId, OidBody, new Vector2(100f, 100f))
            ];

            Step(module, tracker, sink, 40_000L, ref frameIdx, new Vector2(100f, 104f), entities,
            [
                new CombatEvent(CombatEventKind.CastStarted, BodyId, AidShockwaveKb, 40_000L, 1, 1UL, AuxiliaryValue: 5700u)
            ]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.Equal(15f, sink.Knockbacks[0].DistanceYalms, 2);

            Step(module, tracker, sink, 45_800L, ref frameIdx, new Vector2(100f, 104f), entities,
            [
                new CombatEvent(CombatEventKind.CastFinished, BodyId, AidShockwaveKb, 45_800L, 1, 2UL)
            ]);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
