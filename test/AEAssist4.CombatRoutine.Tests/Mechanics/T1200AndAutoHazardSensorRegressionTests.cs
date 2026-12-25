using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 佐拉加歼灭战（T1200）脚本机制与 AutoHazardSensor 连线/受击过滤回归测试：
/// 覆盖 218 单体死刑头标抑制、376/37752 分散全程可见与时长覆写、86 连线认领与 TetherBroken 清理、
/// 37730 利刃冲 13.5s 时长、37750 直线分摊走廊目标与 2.3s 多段间隔，以及队友零伤治疗不误报。
/// </summary>
public sealed class T1200AndAutoHazardSensorRegressionTests
{
    private const uint TerritoryT1200 = 1200u;
    private const uint BossP1DataId = 0x42A9u;
    private const uint BossP2DataId = 0x42B4u;
    private const uint FangDataId = 0x42AAu;
    private const ulong LocalPlayerId = 268637223UL;
    private const ulong Tank1Id = 1073749629UL;
    private const ulong Tank2Id = 1073749628UL;
    private const ulong Ally3Id = 1073749627UL;
    private const ulong BossP1Id = 1073749638UL;
    private const ulong BossP2Id = 1073750053UL;
    private const ulong Fang1Id = 1073750640UL;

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

    private static EncounterScriptLoadResult LoadT1200Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t1200_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "duties", "scripts", "t_x6fa_1200", "TX6fa1200EncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"T1200 script compile failed: {loaded.ErrorSummary}");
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
            // Ignore transient cleanup failures in temp directory.
        }
    }

    private static IMemApiData CreateEmptyActionGeometryData() =>
        DispatchProxyStub.Create<IMemApiData>((method, args) =>
        {
            if (method.Name == nameof(IMemApiData.TryGetActionGeometry) && args is { Length: 2 })
            {
                args[1] = default(ActionGeometryInfo);
                return false;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });

    private static PlayerSnapshot MakePlayer(Vector3 pos) =>
        new(LocalPlayerId, JobId.BlackMage, 100, pos, 0f, 101_061u, 101_061u, 10_000u, 10_000u, InCombat: true)
        {
            Role = JobRole.MagicDps
        };

    private static EntitySnapshot MakeBoss(ulong id, uint dataId, Vector3 pos) =>
        new(id, dataId, CombatEntityCategory.Hostile, pos, 5f, MathF.PI, false, false, null, null,
            true, true, false, true, 20_000_000u, 20_000_000u, 0u, 0u, Tank1Id)
        {
            IsBoss = true,
            ObjectKind = EntityObjectKind.BattleNpc
        };

    private static EntitySnapshot MakeNpc(ulong id, uint dataId, Vector3 pos, float rot = 0f, bool isTargetable = false) =>
        new(id, dataId, CombatEntityCategory.Friendly, pos, 1f, rot, false, false, null, null,
            isTargetable, false, false, false, 100u, 100u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.BattleNpc
        };

    private static EntitySnapshot MakeAllyEntity(ulong id, Vector3 pos, JobRole role = JobRole.Tank) =>
        new(id, 0u, CombatEntityCategory.PartyMember, pos, 0.5f, 0f, false, false, null, null,
            true, false, false, true, 150_000u, 150_000u, 10_000u, 10_000u, null)
        {
            Role = role,
            ObjectKind = EntityObjectKind.BattleNpc
        };

    private static PartyMemberSnapshot MakePartyMember(byte slot, ulong id, Vector3 pos, JobId job, JobRole role) =>
        new(slot, id, job, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = pos,
            IsTargetable = true,
            Role = role
        };

    [Fact]
    public void AutoHazardSensorRemovesTetherOnTetherBrokenAndSuppressesOwnedTetherIds()
    {
        var sensor = new AutoHazardSensor(CreateEmptyActionGeometryData());
        var playerPos = new Vector3(101f, 0f, 100f);
        var bossPos = new Vector3(100f, 0f, 100f);
        var swordPos = new Vector3(122.98f, 0f, 66.41f);
        var allyPos = new Vector3(110f, 0f, 100f);
        var entities = new[]
        {
            MakeBoss(BossP2Id, BossP2DataId, bossPos),
            MakeNpc(Fang1Id, FangDataId, swordPos, rot: -0.785f),
            MakeAllyEntity(Ally3Id, allyPos, JobRole.Healer)
        };
        var party = new[]
        {
            MakePartyMember(1, LocalPlayerId, playerPos, JobId.BlackMage, JobRole.MagicDps),
            MakePartyMember(2, Ally3Id, allyPos, JobId.WhiteMage, JobRole.Healer)
        };

        // 1. Non-party NPC-to-NPC telegraph tether (Fang -> Boss) is never materialized as a phantom arena wall.
        var f0 = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, TerritoryT1200, 1UL),
            Player = MakePlayer(playerPos),
            Entities = entities,
            Party = party,
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[] { new(CombatEventKind.Tether, Fang1Id, 86u, 10_000L, SourceOrdinal: 2, SourceSequence: 1, TargetObjectId: BossP2Id) })
        };
        Span<HazardPrimitive> dest = new HazardPrimitive[8];
        Span<HazardMetadata> meta = stackalloc HazardMetadata[8];
        Assert.Equal(0, sensor.SenseHazards(in f0, dest, meta, nowSec: 10.0f));

        // 2. Unowned Boss-to-Ally tether materializes as AllyOwnedDynamic capsule with snapshot StartSec (not TTI=0).
        var f1 = f0 with
        {
            Header = new CombatFrameHeader(11_000L, TerritoryT1200, 1UL),
            Events = new CombatEventBatch(10_984L, 11_000L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[] { new(CombatEventKind.Tether, BossP2Id, 86u, 11_000L, SourceOrdinal: 2, SourceSequence: 2, TargetObjectId: Ally3Id) })
        };
        var n1 = sensor.SenseHazards(in f1, dest, meta, nowSec: 11.0f);
        Assert.Equal(1, n1);
        Assert.Equal(HazardKind.Capsule, dest[0].Kind);
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, dest[0].Certainty);
        Assert.Equal(Ally3Id, dest[0].OwnerEntityId);
        Assert.True(dest[0].StartSec > 16.0f && dest[0].EndSec > dest[0].StartSec);

        // 3. TetherBroken with ActionId=0 immediately prunes the tracked tether (no 6s ghost capsule!).
        var f2 = f1 with
        {
            Header = new CombatFrameHeader(14_000L, TerritoryT1200, 1UL),
            Events = new CombatEventBatch(13_984L, 14_000L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[] { new(CombatEventKind.TetherBroken, BossP2Id, 0u, 14_000L, SourceOrdinal: 2, SourceSequence: 3) })
        };
        var n2 = sensor.SenseHazards(in f2, dest, meta, nowSec: 14.0f);
        Assert.Equal(0, n2);
        Assert.Equal(0, sensor.TrackedEventHazardCount);

        // 4. engineOwnedTetherIds suppresses owned party tether 86 while keeping unowned party tether 99 active.
        var f3 = f1 with
        {
            Header = new CombatFrameHeader(15_000L, TerritoryT1200, 1UL),
            Events = new CombatEventBatch(14_984L, 15_000L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.Tether, BossP2Id, 86u, 15_000L, SourceOrdinal: 2, SourceSequence: 4, TargetObjectId: Ally3Id),
                    new(CombatEventKind.Tether, BossP2Id, 99u, 15_000L, SourceOrdinal: 2, SourceSequence: 5, TargetObjectId: Ally3Id)
                })
        };
        ReadOnlySpan<uint> ownedTethers = [86u];
        var n3 = sensor.SenseHazards(in f3, dest, meta, nowSec: 15.0f, engineOwnedTetherIds: ownedTethers);
        Assert.Equal(1, n3);
        Assert.Equal(99u, meta[0].ActionId);
    }

    [Fact]
    public void TX6fa1200SuppressesSingleTargetTankbusterHeadmarker218AndTether86AndTracksFullDurations()
    {
        using var loaded = LoadT1200Script(out var cacheDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var sensor = new AutoHazardSensor(CreateEmptyActionGeometryData());

            var playerPos = new Vector3(101.19f, 0f, 110.64f);
            var tank1Pos = new Vector3(99.99f, 0f, 95.99f);
            var tank2Pos = new Vector3(101.00f, 0f, 110.98f);
            var ally3Pos = new Vector3(105.97f, 0f, 109.97f);
            var bossPos = new Vector3(100f, 0f, 100f);
            var fangPos = new Vector3(122.98f, 0f, 66.41f);

            var party = new[]
            {
                MakePartyMember(1, LocalPlayerId, playerPos, JobId.BlackMage, JobRole.MagicDps),
                MakePartyMember(2, Tank1Id, tank1Pos, JobId.Warrior, JobRole.Tank),
                MakePartyMember(3, Tank2Id, tank2Pos, JobId.Paladin, JobRole.Tank),
                MakePartyMember(4, Ally3Id, ally3Pos, JobId.WhiteMage, JobRole.Healer)
            };

            // --- P1: Headmarker 218 on Tank1 must be claimed and produce ZERO AutoHazardSensor AoEs ---
            var p1Frame = new CombatFrame
            {
                Header = new CombatFrameHeader(10_000L, TerritoryT1200, 1UL),
                Player = MakePlayer(playerPos),
                Entities = new EntitySnapshot[] { MakeBoss(BossP1Id, BossP1DataId, bossPos), MakeAllyEntity(Tank1Id, tank1Pos) },
                Party = party,
                Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                    new CombatEvent[] { new(CombatEventKind.Headmarker, Tank1Id, 218u, 10_000L, SourceOrdinal: 2, SourceSequence: 1, TargetObjectId: Tank1Id) })
            };
            multi.SyncActiveBoss(in p1Frame);
            var p1Mod = multi.ActiveBossModule;
            Assert.NotNull(p1Mod);
            var p1World = tracker.ProcessFrame(in p1Frame, p1Mod);
            sink.BeginFrame(p1World.NowSec);
            p1Mod!.Update(in p1World);
            p1Mod.Emit(in p1World, sink);

            Assert.Contains(218u, sink.EngineOwnedHeadmarkerIds.ToArray());
            Span<HazardPrimitive> sensed = new HazardPrimitive[16];
            Span<HazardMetadata> meta = stackalloc HazardMetadata[16];
            Assert.Equal(0, sensor.SenseHazards(in p1Frame, sensed, meta, nowSec: 10.0f,
                engineOwnedActionIds: sink.EngineOwnedActionIds,
                engineOwnedHeadmarkerIds: sink.EngineOwnedHeadmarkerIds,
                engineOwnedTetherIds: sink.EngineOwnedTetherIds));

            // --- P2: Switch to P2, verify 218/37753/Tether 86 suppression, Spread 376 > 5.13s, ForgedTrack > 13.35s, DutysEdge LineStack > 2.12s ---
            tracker.Reset();
            var p2Entities = new[]
            {
                MakeBoss(BossP2Id, BossP2DataId, bossPos),
                MakeNpc(Fang1Id, FangDataId, fangPos, rot: -0.785f),
                MakeAllyEntity(Tank1Id, tank1Pos, JobRole.Tank),
                MakeAllyEntity(Tank2Id, tank2Pos, JobRole.Tank),
                MakeAllyEntity(Ally3Id, ally3Pos, JobRole.Healer)
            };
            var p2StartFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(100_000L, TerritoryT1200, 1UL),
                Player = MakePlayer(playerPos),
                Entities = p2Entities,
                Party = party,
                Events = new CombatEventBatch(99_984L, 100_000L, new EventLoss(EventLossKind.Complete, null),
                    new CombatEvent[]
                    {
                        new(CombatEventKind.Headmarker, Tank1Id, 218u, 100_000L, SourceOrdinal: 2, SourceSequence: 10, TargetObjectId: Tank1Id),
                        new(CombatEventKind.Headmarker, LocalPlayerId, 376u, 100_000L, SourceOrdinal: 2, SourceSequence: 11, TargetObjectId: LocalPlayerId),
                        new(CombatEventKind.Headmarker, Tank1Id, 376u, 100_000L, SourceOrdinal: 2, SourceSequence: 12, TargetObjectId: Tank1Id),
                        new(CombatEventKind.Headmarker, Tank2Id, 376u, 100_000L, SourceOrdinal: 2, SourceSequence: 13, TargetObjectId: Tank2Id),
                        new(CombatEventKind.Headmarker, Ally3Id, 376u, 100_000L, SourceOrdinal: 2, SourceSequence: 14, TargetObjectId: Ally3Id),
                        new(CombatEventKind.Tether, Fang1Id, 86u, 100_000L, SourceOrdinal: 2, SourceSequence: 15, TargetObjectId: BossP2Id)
                    })
            };
            multi.SyncActiveBoss(in p2StartFrame);
            var p2Mod = multi.ActiveBossModule;
            Assert.NotNull(p2Mod);
            Assert.Equal("T02ZoraalJaP2Module", p2Mod!.GetType().Name);

            var w0 = tracker.ProcessFrame(in p2StartFrame, p2Mod);
            sink.BeginFrame(w0.NowSec);
            p2Mod.Update(in w0);
            p2Mod.Emit(in w0, sink);

            Assert.Contains(218u, sink.EngineOwnedHeadmarkerIds.ToArray());
            Assert.Contains(37753u, sink.EngineOwnedActionIds.ToArray());
            Assert.Contains(86u, sink.EngineOwnedTetherIds.ToArray());
            Assert.Equal(0, sensor.SenseHazards(in p2StartFrame, sensed, meta, nowSec: 100.0f,
                engineOwnedActionIds: sink.EngineOwnedActionIds,
                engineOwnedHeadmarkerIds: sink.EngineOwnedHeadmarkerIds,
                engineOwnedTetherIds: sink.EngineOwnedTetherIds));

            // 3 ally spread circles (DeterministicStatic, StartSec > nowSec) + 1 ForgedTrack rect = 4 hazards.
            Assert.Equal(4, sink.Hazards.Length);
            var spreadCountAtStart = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 37752u)
                {
                    spreadCountAtStart++;
                    Assert.Equal(HazardCertainty.DeterministicStatic, sink.Hazards[i].Certainty);
                    Assert.True(sink.Hazards[i].StartSec > w0.NowSec);
                }
            }
            Assert.Equal(3, spreadCountAtStart);

            // At +5.13s (actual live 37752 resolve time), all 3 spread hazards MUST still be active (EndSec > 5.13s).
            var p2At5130 = p2StartFrame with
            {
                Header = new CombatFrameHeader(105_130L, TerritoryT1200, 1UL),
                Events = new CombatEventBatch(105_114L, 105_130L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
            };
            var w5130 = tracker.ProcessFrame(in p2At5130, p2Mod);
            sink.BeginFrame(w5130.NowSec);
            p2Mod.Update(in w5130);
            p2Mod.Emit(in w5130, sink);
            var spreadAliveAt5130 = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
                if (sink.HazardMeta[i].ActionId == 37752u && sink.Hazards[i].EndSec > w5130.NowSec)
                    spreadAliveAt5130++;
            Assert.Equal(3, spreadAliveAt5130);

            // ActionEffect 37752 clears all spread hazards immediately.
            var p2SpreadHit = p2At5130 with
            {
                Header = new CombatFrameHeader(105_140L, TerritoryT1200, 1UL),
                Events = new CombatEventBatch(105_124L, 105_140L, new EventLoss(EventLossKind.Complete, null),
                    new CombatEvent[] { new(CombatEventKind.ActionEffect, BossP2Id, 37752u, 105_140L, SourceOrdinal: 2, SourceSequence: 20, TargetObjectId: LocalPlayerId) })
            };
            var wSpreadHit = tracker.ProcessFrame(in p2SpreadHit, p2Mod);
            sink.BeginFrame(wSpreadHit.NowSec);
            p2Mod.Update(in wSpreadHit);
            p2Mod.Emit(in wSpreadHit, sink);
            Assert.Single(sink.Hazards.ToArray()); // Only ForgedTrack remains.

            // At +13.35s (actual live ForgedTrack 37730 resolve time), ForgedTrack MUST still be active (EndSec = 13.5s).
            var p2At13350 = p2StartFrame with
            {
                Header = new CombatFrameHeader(113_350L, TerritoryT1200, 1UL),
                Events = new CombatEventBatch(113_334L, 113_350L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
            };
            var w13350 = tracker.ProcessFrame(in p2At13350, p2Mod);
            sink.BeginFrame(w13350.NowSec);
            p2Mod.Update(in w13350);
            p2Mod.Emit(in w13350, sink);
            Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(37730u, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].EndSec > w13350.NowSec);

            // DutysEdge LineStack (35567 -> 4x 37750 at +5.39s, +2.12s, +2.12s, +2.12s): emits SoakCorridor and survives across 2.12s gaps!
            var p2StackStart = p2StartFrame with
            {
                Header = new CombatFrameHeader(120_000L, TerritoryT1200, 1UL),
                Events = new CombatEventBatch(119_984L, 120_000L, new EventLoss(EventLossKind.Complete, null),
                    new CombatEvent[] { new(CombatEventKind.ActionEffect, BossP2Id, 35567u, 120_000L, SourceOrdinal: 2, SourceSequence: 30, TargetObjectId: Ally3Id) })
            };
            var wStack0 = tracker.ProcessFrame(in p2StackStart, p2Mod);
            sink.BeginFrame(wStack0.NowSec);
            p2Mod.Update(in wStack0);
            p2Mod.Emit(in wStack0, sink);
            Assert.True(sink.HasGoal);
            Assert.Equal(GoalHintKind.LineStack, sink.LastGoalHintKind);
            Assert.Equal(GoalKind.SoakCorridor, sink.Goal.Kind);

            // Hit 1 at +5.39s, then check at +7.51s (+2.12s after Hit 1) — must STILL be active!
            var p2Hit1 = p2StartFrame with
            {
                Header = new CombatFrameHeader(125_390L, TerritoryT1200, 1UL),
                Events = new CombatEventBatch(125_374L, 125_390L, new EventLoss(EventLossKind.Complete, null),
                    new CombatEvent[] { new(CombatEventKind.ActionEffect, BossP2Id, 37750u, 125_390L, SourceOrdinal: 2, SourceSequence: 31, TargetObjectId: LocalPlayerId) })
            };
            var wHit1 = tracker.ProcessFrame(in p2Hit1, p2Mod);
            p2Mod.Update(in wHit1);

            var p2BeforeHit2 = p2StartFrame with
            {
                Header = new CombatFrameHeader(127_510L, TerritoryT1200, 1UL),
                Events = new CombatEventBatch(127_494L, 127_510L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
            };
            var wBeforeHit2 = tracker.ProcessFrame(in p2BeforeHit2, p2Mod);
            sink.BeginFrame(wBeforeHit2.NowSec);
            p2Mod.Update(in wBeforeHit2);
            p2Mod.Emit(in wBeforeHit2, sink);
            Assert.True(sink.HasGoal, "DutysEdge line stack must stay active across the real 2.12s interval before Hit 2.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void UnplannedHitTrackerIgnoresZeroDamagePartyHealerCastsWhileKeepingEnemyStatusOnlyHits()
    {
        var tracker = new MechanicsUnplannedHitTracker();
        var playerPos = new Vector3(100f, 0f, 105f);
        var healerPos = new Vector3(100f, 0f, 104f);
        var bossPos = new Vector3(100f, 0f, 100f);

        var party = new[]
        {
            MakePartyMember(1, LocalPlayerId, playerPos, JobId.BlackMage, JobRole.MagicDps),
            MakePartyMember(2, Ally3Id, healerPos, JobId.WhiteMage, JobRole.Healer)
        };
        var healerCasting = MakeAllyEntity(Ally3Id, healerPos, JobRole.Healer) with
        {
            IsCasting = true,
            CastActionId = 38112u,
            CastRemainingMs = 500L
        };
        var bossCasting = MakeBoss(BossP1Id, BossP1DataId, bossPos) with
        {
            IsCasting = true,
            CastActionId = 39999u,
            CastRemainingMs = 500L
        };

        var castFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, TerritoryT1200, 1UL),
            Player = MakePlayer(playerPos),
            Entities = new EntitySnapshot[] { healerCasting, bossCasting },
            Party = party
        };
        tracker.ObserveFrame(in castFrame, playerThoughtSafe: true);
        Assert.Equal(0, tracker.TotalHitCount);

        var effectFrame = castFrame with
        {
            Header = new CombatFrameHeader(10_600L, TerritoryT1200, 1UL),
            Events = new CombatEventBatch(10_584L, 10_600L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    // Party healer AoE heal (0 damage): MUST be ignored.
                    new(CombatEventKind.ActionEffect, Ally3Id, 38112u, 10_600L, SourceOrdinal: 2, SourceSequence: 1, TargetObjectId: LocalPlayerId, AuxiliaryValue: 0u),
                    // Hostile casted 0-damage status mechanic: MUST still be recorded.
                    new(CombatEventKind.ActionEffect, BossP1Id, 39999u, 10_600L, SourceOrdinal: 2, SourceSequence: 2, TargetObjectId: LocalPlayerId, AuxiliaryValue: 0u)
                })
        };
        tracker.ObserveFrame(in effectFrame, playerThoughtSafe: true);
        Assert.Equal(1, tracker.TotalHitCount);
        var hits = new UnplannedHitRecord[4];
        Assert.Equal(1, tracker.CopyRecent(hits));
        Assert.Equal(39999u, hits[0].ActionId);
    }
}
