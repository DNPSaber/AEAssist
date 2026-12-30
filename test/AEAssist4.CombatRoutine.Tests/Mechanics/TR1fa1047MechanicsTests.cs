using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

public sealed class TR1fa1047MechanicsTests
{
    private const uint TerritoryId = 1047u;
    private const uint OidGaruda = 0xEFu;
    private const uint OidMonolith = 0xEDu;
    private const uint OidRazorPlume = 0xEEu;
    private const uint OidEyeHelper = 0x622u;

    private const ulong BossEntityId = 0x40000100UL;
    private const ulong MonolithEntityId = 0x40000101UL;
    private const ulong PlumeEntityId = 0x40000102UL;
    private const ulong EyeEntityId = 0x40000103UL;
    private const ulong SelfPlayerId = 0x10000001UL;
    private const ulong Ally1Id = 0x10000002UL;

    private const uint AidFrictionAlt = 656u;
    private const uint AidDownburst = 657u;
    private const uint AidFriction = 658u;
    private const uint AidSlipstream = 659u;
    private const uint AidMistralCone = 660u;
    private const uint AidMistralShriek = 661u;
    private const uint AidAerialBlast = 662u;
    private const uint AidGreatWhirlwindSensor = 663u;
    private const uint AidEyeOfTheStorm = 664u;
    private const uint AidFeatherlance = 665u;
    private const uint AidThermalTumult = 666u;
    private const uint AidMistralLoS = 667u;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_tr1fa1047_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t_r1fa_1047", "scripts", "TR1fa1047EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, loaded.ErrorSummary);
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

    private static bool ContainsId(ReadOnlySpan<uint> span, uint value)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == value)
                return true;
        }
        return false;
    }

    private static EntitySnapshot MakeNpc(
        ulong id,
        uint dataId,
        Vector2 posXZ,
        ulong targetId = Ally1Id,
        bool isCasting = false,
        uint castActionId = 0u,
        long? castRemainingMs = null,
        bool isHostile = true) =>
        new(
            ObjectId: id,
            DataId: dataId,
            Category: isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
            PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
            HitboxRadiusYalms: 1.7f,
            FacingRadians: 0f,
            IsMoving: false,
            IsCasting: isCasting,
            CastActionId: isCasting ? castActionId : null,
            CastRemainingMs: castRemainingMs,
            IsTargetable: isHostile,
            IsHostile: isHostile,
            IsDead: false,
            InCombat: true,
            CurrentHp: 200_000u,
            MaxHp: 200_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: targetId)
        {
            ObjectKind = EntityObjectKind.BattleNpc
        };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 selfPosXZ,
        Vector2 allyPosXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 44,
                new Vector3(selfPosXZ.X, 0f, selfPosXZ.Y),
                0f, 8_000u, 8_000u, 10_000u, 10_000u,
                false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 44, 8_000u, 8_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(selfPosXZ.X, 0f, selfPosXZ.Y) },
                new(1, Ally1Id, JobId.Bard, 44, 6_000u, 6_000u, 10_000u, 10_000u, false)
                { Role = JobRole.RangedDps, PositionYalms = new Vector3(allyPosXZ.X, 0f, allyPosXZ.Y) }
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
    public void OwnershipBounds_AndDurations_IsolateFromHardAndEx2()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var bossPos = new Vector2(3f, -2f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidGaruda, bossPos, targetId: Ally1Id),
                MakeNpc(PlumeEntityId, OidRazorPlume, new Vector2(-8f, 4f), targetId: Ally1Id)
            };
            var startEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidSlipstream, 2000L, 0, 1UL, null, ErrorCode.None, 0u)
                { EffectPositionYalms = new Vector3(12f, 0f, 12f) },
                new(CombatEventKind.CastStarted, BossEntityId, AidMistralShriek, 2000L, 1, 2UL, null, ErrorCode.None, 0u)
                { EffectPositionYalms = new Vector3(12f, 0f, 12f) }
            };
            var nowSec = Step(module, tracker, sink, 2000L, ref frameIdx, new Vector2(0f, 8f), new Vector2(8f, 0f), entities, startEvents);

            uint[] expected = [
                AidFrictionAlt, AidDownburst, AidFriction, AidSlipstream, AidMistralCone,
                AidMistralShriek, AidAerialBlast, AidEyeOfTheStorm, AidFeatherlance, AidThermalTumult, AidMistralLoS
            ];
            for (var i = 0; i < expected.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expected[i]), $"Missing ActionId {expected[i]}");

            // Clean Omen 23 action 663u intentionally left unowned for AutoHazardSensor
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidGreatWhirlwindSensor));

            // Strictly absent 8p t06garudah (1379..1390) and ex2garuda (1549..1777) IDs
            uint[] forbidden = [1379u, 1380u, 1382u, 1383u, 1384u, 1386u, 1387u, 1390u, 1549u, 1550u];
            for (var i = 0; i < forbidden.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, forbidden[i]), $"Cross-difficulty ID leaked: {forbidden[i]}");

            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(20.5f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(21.5f, 0f)));

            var foundSlip = false;
            var foundShriek = false;
            var downburstCount = 0;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var h = sink.Hazards[i];
                if (aid == AidSlipstream)
                {
                    foundSlip = true;
                    Assert.Equal(bossPos, h.Origin); // SourceActor origin
                    Assert.InRange(h.EndSec - nowSec, 2.35f, 2.65f);
                }
                else if (aid == AidMistralShriek)
                {
                    foundShriek = true;
                    Assert.Equal(bossPos, h.Origin);
                    Assert.InRange(h.EndSec - nowSec, 3.85f, 4.15f);
                }
                else if (aid == AidDownburst)
                {
                    downburstCount++;
                }
            }
            Assert.True(foundSlip);
            Assert.True(foundShriek);
            Assert.Equal(1, downburstCount); // Scoped to Garuda only, ignores Razor Plume

            // Razor Plume prioritized
            Assert.Equal(1, sink.PriorityTargets.Length);
            Assert.Equal(OidRazorPlume, sink.PriorityTargets[0].DataId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void FrictionProtection_AndEyeOfTheStormDonut_EmitAndClear()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var monolithPos = new Vector2(6f, 0f);

            var entities = new EntitySnapshot[]
            {
                MakeNpc(BossEntityId, OidGaruda, Vector2.Zero, targetId: Ally1Id),
                MakeNpc(MonolithEntityId, OidMonolith, monolithPos, targetId: 0UL, isHostile: false),
                MakeNpc(EyeEntityId, OidEyeHelper, Vector2.Zero, targetId: 0UL, isCasting: true, castActionId: AidEyeOfTheStorm, castRemainingMs: 3000L, isHostile: false)
            };

            Step(module, tracker, sink, 5000L, ref frameIdx, new Vector2(0f, 8f), new Vector2(8f, 0f), entities,
                [
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidFriction, 5000L, 0, 1UL, null, ErrorCode.None, 0u),
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidAerialBlast, 5000L, 1, 2UL, null, ErrorCode.None, 0u)
                ]);

            var foundMono = false;
            var foundEye = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var h = sink.Hazards[i];
                if (aid == AidFriction)
                {
                    foundMono = true;
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(monolithPos, h.Origin);
                }
                else if (aid == AidEyeOfTheStorm)
                {
                    foundEye = true;
                    Assert.Equal(HazardKind.Donut, h.Kind);
                    Assert.Equal(25f, h.Param1, 1);
                    Assert.Equal(12f, h.Param2, 1);
                }
            }
            Assert.True(foundMono);
            Assert.True(foundEye);

            // Friction expires after 4s window; ResetRun clears Eye of the Storm
            Step(module, tracker, sink, 10000L, ref frameIdx, new Vector2(0f, 8f), new Vector2(8f, 0f), entities, Array.Empty<CombatEvent>());
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(AidFriction, sink.HazardMeta[i].ActionId);

            module.ResetRun();
            Step(module, tracker, sink, 11000L, ref frameIdx, new Vector2(0f, 8f), new Vector2(8f, 0f), entities, Array.Empty<CombatEvent>());
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(AidEyeOfTheStorm, sink.HazardMeta[i].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
