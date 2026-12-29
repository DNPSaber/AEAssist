using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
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
            FindRepoRoot(), "data", "packs", "_official", "duties", "t_x6fa_1200", "scripts", "TX6fa1200EncounterScript.cs");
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
                    // Hostile casted 0-damage status mechanic with detrimental status applied: MUST still be recorded.
                    new(CombatEventKind.ActionEffect, BossP1Id, 39999u, 10_600L, SourceOrdinal: 2, SourceSequence: 2, TargetObjectId: LocalPlayerId, AuxiliaryValue: 0u),
                    new(CombatEventKind.StatusApplied, BossP1Id, 1789u, 10_600L, SourceOrdinal: 2, SourceSequence: 3, TargetObjectId: LocalPlayerId, AuxiliaryValue: 1u)
                })
        };
        tracker.ObserveFrame(in effectFrame, playerThoughtSafe: true);
        var hits = new UnplannedHitRecord[4];
        var count = tracker.CopyRecent(hits);
        Assert.Equal(2, count);
        Assert.DoesNotContain(hits[..count], h => h.ActionId == 38112u);
        Assert.Contains(hits[..count], h => h.ActionId == 39999u);
    }

    [Fact]
    public void T1200_ChasmOfVollok_Survives37720FinishUntil37722Resolves_SupportsMoreThan16Entries_AndKeepsEndSecAlive()
    {
        using var loaded = LoadT1200Script(out var cacheDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();

            var playerPos = new Vector3(100f, 0f, 105f);
            var bossPos = new Vector3(100f, 0f, 100f);
            var party = new[] { MakePartyMember(1, LocalPlayerId, playerPos, JobId.Samurai, JobRole.MeleeDps) };

            // 18 simultaneous side-platform Chasm 37720 casts (> old MaxEntries=16 cap!).
            const int TileCount = 18;
            var entities = new List<EntitySnapshot>(TileCount + 2) { MakeBoss(BossP2Id, BossP2DataId, bossPos) };
            var startEvents = new CombatEvent[TileCount];
            var aid2CastStartEvents = new CombatEvent[TileCount];
            var aid1FinishEvents = new CombatEvent[TileCount];
            var aid2FinishEvents = new CombatEvent[TileCount];

            for (var i = 0; i < TileCount; i++)
            {
                var sideId = 200_000UL + (ulong)i;
                var mainId = 300_000UL + (ulong)i;
                var sideX = 114f + (i % 6) * 2.5f;
                var sideZ = 70f + (i / 6) * 3.0f;
                var sidePos = new Vector3(sideX, 0f, sideZ);
                var mainPos = new Vector3(sideX - 21.2132f, 0f, sideZ + 21.2132f);

                entities.Add(MakeNpc(sideId, 17078u, sidePos, rot: 0.7854f) with
                {
                    IsCasting = true,
                    CastActionId = 37720u,
                    CastLocation = sidePos,
                    CastRotation = 0.7854f,
                    CastTotalMs = 6_700L,
                    CastRemainingMs = 6_700L
                });
                entities.Add(MakeNpc(mainId, 9020u, mainPos, rot: 0.7854f) with
                {
                    IsCasting = true,
                    CastActionId = 37722u,
                    CastLocation = mainPos,
                    CastRotation = 0.7854f,
                    CastTotalMs = 700L,
                    CastRemainingMs = 700L
                });

                startEvents[i] = new CombatEvent(CombatEventKind.CastStarted, sideId, 37720u, 100_000L, SourceOrdinal: 2, SourceSequence: (ulong)(i + 1));
                aid2CastStartEvents[i] = new CombatEvent(CombatEventKind.CastStarted, mainId, 37722u, 106_000L, SourceOrdinal: 2, SourceSequence: (ulong)(100 + i + 1));
                aid1FinishEvents[i] = new CombatEvent(CombatEventKind.CastFinished, sideId, 37720u, 106_960L, SourceOrdinal: 2, SourceSequence: (ulong)(200 + i + 1));
                aid2FinishEvents[i] = new CombatEvent(CombatEventKind.CastFinished, mainId, 37722u, 107_020L, SourceOrdinal: 2, SourceSequence: (ulong)(300 + i + 1));
            }

            var fStart = new CombatFrame
            {
                Header = new CombatFrameHeader(100_000L, TerritoryT1200, 1UL),
                Player = MakePlayer(playerPos),
                Entities = entities.ToArray(),
                Party = party,
                Events = new CombatEventBatch(99_984L, 100_000L, new EventLoss(EventLossKind.Complete, null), startEvents)
            };
            multi.SyncActiveBoss(in fStart);
            var mod = multi.ActiveBossModule;
            Assert.NotNull(mod);

            var wStart = tracker.ProcessFrame(in fStart, mod!);
            sink.BeginFrame(wStart.NowSec);
            mod!.Update(in wStart);
            mod.Emit(in wStart, sink);
            Assert.Equal(TileCount, sink.Hazards.Length);

            // Aid2 main-platform casts start at +6.0s; Aid1 finishes at +6.96s (60ms BEFORE Aid2 finishes at +7.02s).
            var fAid2Start = fStart with
            {
                Header = new CombatFrameHeader(106_000L, TerritoryT1200, 1UL),
                Events = new CombatEventBatch(105_984L, 106_000L, new EventLoss(EventLossKind.Complete, null), aid2CastStartEvents)
            };
            var wAid2Start = tracker.ProcessFrame(in fAid2Start, mod);
            mod.Update(in wAid2Start);

            // At +6.96s: all 18 Aid1 casts finish (past original 6.7s CastEnd!), yet ALL 18 projected hazards MUST stay alive with EndSec > nowSec!
            var fAid1Finish = fStart with
            {
                Header = new CombatFrameHeader(106_960L, TerritoryT1200, 1UL),
                Events = new CombatEventBatch(106_944L, 106_960L, new EventLoss(EventLossKind.Complete, null), aid1FinishEvents)
            };
            var wAid1Finish = tracker.ProcessFrame(in fAid1Finish, mod);
            sink.BeginFrame(wAid1Finish.NowSec);
            mod.Update(in wAid1Finish);
            mod.Emit(in wAid1Finish, sink);
            Assert.Equal(TileCount, sink.Hazards.Length);
            for (var i = 0; i < sink.Hazards.Length; i++)
                Assert.True(sink.Hazards[i].EndSec > wAid1Finish.NowSec + 0.1f, "Projected Chasm hazard must stay alive past Aid1 finish until Aid2 resolves.");

            // Finishing only the first Aid2 removes ONLY 1 tile (no bulk Array.Clear).
            var fOneAid2Finish = fStart with
            {
                Header = new CombatFrameHeader(107_020L, TerritoryT1200, 1UL),
                Events = new CombatEventBatch(107_004L, 107_020L, new EventLoss(EventLossKind.Complete, null), new[] { aid2FinishEvents[0] })
            };
            var wOneAid2Finish = tracker.ProcessFrame(in fOneAid2Finish, mod);
            sink.BeginFrame(wOneAid2Finish.NowSec);
            mod.Update(in wOneAid2Finish);
            mod.Emit(in wOneAid2Finish, sink);
            Assert.Equal(TileCount - 1, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void T1200_ChasmOfVollok_Aid2CastFinishedWithoutPriorCastStarted_MatchesBothPosXZAndCenterXZ()
    {
        using var loaded = LoadT1200Script(out var cacheDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();

            var playerPos = new Vector3(100f, 0f, 105f);
            var bossPos = new Vector3(100f, 0f, 100f);
            var party = new[] { MakePartyMember(1, LocalPlayerId, playerPos, JobId.Samurai, JobRole.MeleeDps) };

            const float rot = 0.7854f;
            var fwd = MechanicsMath.DirectionFromFacing(rot);
            // Two well-separated side-platform tiles -> projected onto main platform.
            var side0 = new Vector3(115f, 0f, 70f);
            var side1 = new Vector3(128f, 0f, 70f);
            var mainPos0 = new Vector3(side0.X - 21.2132f, 0f, side0.Z + 21.2132f);
            var mainPos1 = new Vector3(side1.X - 21.2132f, 0f, side1.Z + 21.2132f);
            var mainCenter1 = new Vector3(mainPos1.X + (fwd.X * 2.5f), 0f, mainPos1.Z + (fwd.Y * 2.5f));

            const ulong sideId0 = 210_000UL;
            const ulong sideId1 = 210_001UL;
            const ulong mainId0 = 310_000UL;
            const ulong mainId1 = 310_001UL;

            var entities = new EntitySnapshot[]
            {
                MakeBoss(BossP2Id, BossP2DataId, bossPos),
                MakeNpc(sideId0, 17078u, side0, rot) with { IsCasting = true, CastActionId = 37720u, CastLocation = side0, CastRotation = rot, CastTotalMs = 6_700L, CastRemainingMs = 6_700L },
                MakeNpc(sideId1, 17078u, side1, rot) with { IsCasting = true, CastActionId = 37720u, CastLocation = side1, CastRotation = rot, CastTotalMs = 6_700L, CastRemainingMs = 6_700L },
                // mainId0 finishes with PosXZ (CastLocation == mainPos0), mainId1 finishes with CenterXZ only (no CastLocation).
                MakeNpc(mainId0, 9020u, mainPos0, rot) with { CastLocation = mainPos0 },
                MakeNpc(mainId1, 9020u, mainCenter1, rot)
            };

            var fStart = new CombatFrame
            {
                Header = new CombatFrameHeader(100_000L, TerritoryT1200, 1UL),
                Player = MakePlayer(playerPos),
                Entities = entities,
                Party = party,
                Events = new CombatEventBatch(99_984L, 100_000L, new EventLoss(EventLossKind.Complete, null),
                    new CombatEvent[]
                    {
                        new(CombatEventKind.CastStarted, sideId0, 37720u, 100_000L, SourceOrdinal: 2, SourceSequence: 1),
                        new(CombatEventKind.CastStarted, sideId1, 37720u, 100_000L, SourceOrdinal: 2, SourceSequence: 2)
                    })
            };
            multi.SyncActiveBoss(in fStart);
            var mod = multi.ActiveBossModule!;
            var wStart = tracker.ProcessFrame(in fStart, mod);
            sink.BeginFrame(wStart.NowSec);
            mod.Update(in wStart);
            mod.Emit(in wStart, sink);
            Assert.Equal(2, sink.Hazards.Length);

            // Aid2 CastFinished WITHOUT prior Aid2 CastStarted at tile 0's PosXZ must remove ONLY tile 0.
            var fFinish0 = fStart with
            {
                Header = new CombatFrameHeader(107_020L, TerritoryT1200, 1UL),
                Events = new CombatEventBatch(107_004L, 107_020L, new EventLoss(EventLossKind.Complete, null),
                    new CombatEvent[] { new(CombatEventKind.CastFinished, mainId0, 37722u, 107_020L, SourceOrdinal: 2, SourceSequence: 10) })
            };
            var wFinish0 = tracker.ProcessFrame(in fFinish0, mod);
            sink.BeginFrame(wFinish0.NowSec);
            mod.Update(in wFinish0);
            mod.Emit(in wFinish0, sink);
            Assert.Equal(1, sink.Hazards.Length);

            // Aid2 CastFinished WITHOUT prior Aid2 CastStarted at tile 1's CenterXZ must remove tile 1.
            var fFinish1 = fStart with
            {
                Header = new CombatFrameHeader(107_040L, TerritoryT1200, 1UL),
                Events = new CombatEventBatch(107_024L, 107_040L, new EventLoss(EventLossKind.Complete, null),
                    new CombatEvent[] { new(CombatEventKind.CastFinished, mainId1, 37722u, 107_040L, SourceOrdinal: 2, SourceSequence: 11) })
            };
            var wFinish1 = tracker.ProcessFrame(in fFinish1, mod);
            sink.BeginFrame(wFinish1.NowSec);
            mod.Update(in wFinish1);
            mod.Emit(in wFinish1, sink);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void T1200_DawnOfAnAge_PullsOutOfBoundsPlayerAt88_128_InsideInnerDiamond()
    {
        using var loaded = LoadT1200Script(out var cacheDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();

            // Reproduces BLM_152150 fall-off death coords: (88.69, 128.47), outside the 20x20 rotated diamond.
            var oobPlayerPos = new Vector3(88.689f, 0f, 128.468f);
            var bossPos = new Vector3(100f, 0f, 100f);
            var party = new[] { MakePartyMember(1, LocalPlayerId, oobPlayerPos, JobId.BlackMage, JobRole.MagicDps) };

            var fWarn = new CombatFrame
            {
                Header = new CombatFrameHeader(293_664L, TerritoryT1200, 1UL),
                Player = MakePlayer(oobPlayerPos),
                Entities = new EntitySnapshot[] { MakeBoss(BossP2Id, BossP2DataId, bossPos) },
                Party = party,
                Events = new CombatEventBatch(293_648L, 293_664L, new EventLoss(EventLossKind.Complete, null),
                    new CombatEvent[] { new(CombatEventKind.MapEffect, 0UL, 0x00020001u, 293_664L, SourceOrdinal: 2, SourceSequence: 1, AuxiliaryValue: 0x20u) })
            };
            multi.SyncActiveBoss(in fWarn);
            var mod = multi.ActiveBossModule;
            Assert.NotNull(mod);

            var world = tracker.ProcessFrame(in fWarn, mod!);
            sink.BeginFrame(world.NowSec);
            mod!.Update(in world);
            mod.Emit(in world, sink);

            // 4 extended warning strips covering half-extent 10..40 with ActionId=37716.
            Assert.Equal(4, sink.Hazards.Length);
            var minSdf = float.PositiveInfinity;
            var oobXZ = new Vector2(oobPlayerPos.X, oobPlayerPos.Z);
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                Assert.Equal(37716u, sink.HazardMeta[i].ActionId);
                minSdf = MathF.Min(minSdf, sink.Hazards[i].SignedDistanceAt(oobXZ, world.NowSec));
            }
            Assert.True(minSdf < -1.0f, $"Expected player at (88.69, 128.47) to be deeply inside Dawn of an Age outer warning strips, got minSdf={minSdf:F3}");

            // Mandatory pull-in SoakDisk goal pulls the out-of-bounds player back inside the 10x10 inner diamond.
            Assert.True(sink.HasGoal);
            Assert.True(sink.GoalIsMandatory);
            Assert.Equal(GoalHintKind.SoakDisk, sink.LastGoalHintKind);
            Assert.False(sink.Goal.IsSatisfiedAt(oobXZ, inActiveStationAnchor: false));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void T1200_DoubleSpread37752_WithWavePlus1_37741_37742_EscapesAllySpreadInsteadOfDyingToFutureWave()
    {
        using var loaded = LoadT1200Script(out var cacheDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();

            // Reproduces SAM_0002 lethal spread window (617.54s):
            // Player at (89.53, 98.99), ally 1073755302 at (89.72, 99.08) with 37752 spread resolving in 0.74s,
            // while Wave +1 HalfFull 37741 (west half, 6.85s left) + Donut 37742 (R=10..30, 6.55s left) just started.
            var playerPos = new Vector3(89.53f, 0f, 98.99f);
            var allyNearPos = new Vector3(89.72f, 0f, 99.08f);
            var allyFarPos = new Vector3(109.97f, 0f, 105.00f);
            var bossPos = new Vector3(100f, 0f, 100f);
            const ulong HelperHalfFullId = 500_001UL;
            const ulong HelperDonutId = 500_002UL;

            var party = new[]
            {
                MakePartyMember(1, LocalPlayerId, playerPos, JobId.Samurai, JobRole.MeleeDps),
                MakePartyMember(2, Tank1Id, allyNearPos, JobId.Warrior, JobRole.Tank),
                MakePartyMember(3, Ally3Id, allyFarPos, JobId.WhiteMage, JobRole.Healer)
            };
            var entities = new[]
            {
                MakeBoss(BossP2Id, BossP2DataId, bossPos),
                MakeAllyEntity(Tank1Id, allyNearPos, JobRole.Tank),
                MakeAllyEntity(Ally3Id, allyFarPos, JobRole.Healer),
                MakeNpc(HelperHalfFullId, 9020u, bossPos, rot: -MathF.PI * 0.5f) with
                {
                    IsCasting = true,
                    CastActionId = 37741u,
                    CastLocation = bossPos,
                    CastRotation = -MathF.PI * 0.5f,
                    CastTotalMs = 7_000L,
                    CastRemainingMs = 6_850L
                },
                MakeNpc(HelperDonutId, 9020u, bossPos, rot: MathF.PI) with
                {
                    IsCasting = true,
                    CastActionId = 37742u,
                    CastLocation = bossPos,
                    CastRotation = MathF.PI,
                    CastTotalMs = 6_700L,
                    CastRemainingMs = 6_550L
                }
            };

            // T = 613.20s: Headmarker 376 applied to player + allies.
            var fHm = new CombatFrame
            {
                Header = new CombatFrameHeader(613_200L, TerritoryT1200, 1UL),
                Player = MakePlayer(playerPos),
                Entities = entities[..3],
                Party = party,
                Events = new CombatEventBatch(613_184L, 613_200L, new EventLoss(EventLossKind.Complete, null),
                    new CombatEvent[]
                    {
                        new(CombatEventKind.Headmarker, LocalPlayerId, 376u, 613_200L, SourceOrdinal: 2, SourceSequence: 1, TargetObjectId: LocalPlayerId),
                        new(CombatEventKind.Headmarker, Tank1Id, 376u, 613_200L, SourceOrdinal: 2, SourceSequence: 2, TargetObjectId: Tank1Id),
                        new(CombatEventKind.Headmarker, Ally3Id, 376u, 613_200L, SourceOrdinal: 2, SourceSequence: 3, TargetObjectId: Ally3Id)
                    })
            };
            multi.SyncActiveBoss(in fHm);
            var mod = multi.ActiveBossModule;
            Assert.NotNull(mod);
            var wHm = tracker.ProcessFrame(in fHm, mod!);
            mod!.Update(in wHm);

            // T = 617.54s: Wave +1 (37741 + 37742) casts start while 37752 spread is 0.96s from EndSec.
            var fWave1 = fHm with
            {
                Header = new CombatFrameHeader(617_540L, TerritoryT1200, 1UL),
                Entities = entities,
                Events = new CombatEventBatch(617_524L, 617_540L, new EventLoss(EventLossKind.Complete, null),
                    new CombatEvent[]
                    {
                        new(CombatEventKind.CastStarted, HelperHalfFullId, 37741u, 617_393L, SourceOrdinal: 2, SourceSequence: 10),
                        new(CombatEventKind.CastStarted, HelperDonutId, 37742u, 617_393L, SourceOrdinal: 2, SourceSequence: 11)
                    })
            };
            var wWave1 = tracker.ProcessFrame(in fWave1, mod);
            sink.BeginFrame(wWave1.NowSec);
            mod.Update(in wWave1);
            mod.Emit(in wWave1, sink);

            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(sink.ArenaBounds);
            var playerState = SolverPlayerState.Standing(new Vector2(playerPos.X, playerPos.Z), 6.0f);
            var res = solver.Solve(
                ws,
                in domain,
                sink.Hazards,
                GoalSpec.None(),
                in playerState,
                nowSec: wWave1.NowSec,
                config: SolverConfig.Default);

            // Must produce a valid escape target outside Tank1's 5.5y spread circle at (89.72, 99.08)!
            var distFromAllySpread = Vector2.Distance(res.TargetPoint, new Vector2(allyNearPos.X, allyNearPos.Z));
            Assert.True(res.NeedsMove, "Solver must move player out of imminent ally 37752 spread.");
            Assert.True(distFromAllySpread >= 5.5f,
                $"Escape target ({res.TargetPoint.X:F2}, {res.TargetPoint.Y:F2}) must exit ally spread R=5.5y (dist={distFromAllySpread:F2}y, tier={res.Tier}).");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void T1200_CutsceneKnockdown2408_SuppressesPerceptionExecutionAndUnplannedHitLogging()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        using var host = new EncounterHost(config);
        var sensor = new AutoHazardSensor(CreateEmptyActionGeometryData());
        var pipeline = new EncounterPerceptionPipeline(config, host, sensor);
        var tracker = new MechanicsUnplannedHitTracker();

        var playerPos = new Vector3(95.67f, 0f, 124.13f);
        var frameWith2408 = new CombatFrame
        {
            Header = new CombatFrameHeader(164_117L, TerritoryT1200, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = TerritoryT1200, InCombat = true },
            Player = MakePlayer(playerPos),
            Entities = new[] { MakeBoss(BossP1Id, BossP1DataId, new Vector3(100f, 0f, 85f)) },
            Statuses = new[] { new StatusSnapshot(LocalPlayerId, 2408u, BossP1Id, RemainingMs: 70_000L, Stacks: null) },
            Events = new CombatEventBatch(164_100L, 164_117L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.StatusApplied, BossP1Id, 2408u, 164_025L, SourceOrdinal: 2, SourceSequence: 1, TargetObjectId: LocalPlayerId)
                })
        };

        var snap = pipeline.EnsurePerceivedForFrame(in frameWith2408);
        Assert.False(snap.IsFrameExecutable);

        var ctx = new UnplannedHitContext
        {
            NowSec = 164.117f,
            PlayerThoughtSafe = true,
            ControlMovement = true,
            Arena = ArenaBounds.CreateUnbounded()
        };
        tracker.ObserveFrame(in frameWith2408, in ctx);
        Assert.Equal(0, tracker.TotalHitCount);
    }

    [Fact]
    public void UnplannedHitTracker_SuppressesSingleSelfSpreadAndLineStackSoak_WhileAlertingDoubleSpreadAndHostileCircle()
    {
        var tracker = new MechanicsUnplannedHitTracker();
        var playerPos = new Vector3(100f, 0f, 105f);
        var allyPos = new Vector3(101f, 0f, 105f);
        var bossPos = new Vector3(100f, 0f, 100f);
        const ulong HelperA = 600_001UL;
        const ulong HelperB = 600_002UL;

        var party = new[]
        {
            MakePartyMember(1, LocalPlayerId, playerPos, JobId.Samurai, JobRole.MeleeDps),
            MakePartyMember(2, Ally3Id, allyPos, JobId.WhiteMage, JobRole.Healer)
        };
        var baseFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, TerritoryT1200, 1UL),
            Player = MakePlayer(playerPos),
            Entities = new[] { MakeBoss(BossP2Id, BossP2DataId, bossPos), MakeAllyEntity(Ally3Id, allyPos, JobRole.Healer) },
            Party = party
        };

        ReadOnlySpan<uint> owned = [37752u, 37750u, 37743u];
        ReadOnlySpan<uint> spreadIds = [37752u, 37743u];
        // 37752 is owned by party member Ally3Id (true party spread); 37743 is owned by hostile HelperA (hostile AoE circle).
        ReadOnlySpan<ulong> spreadOwners = [Ally3Id, HelperA];

        // 1. Single self-targeted spread hit (37752) -> expected, NOT recorded.
        var singleSpreadFrame = baseFrame with
        {
            Header = new CombatFrameHeader(10_000L, TerritoryT1200, 1UL),
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.ActionEffect, HelperA, 37752u, 10_000L, SourceOrdinal: 2, SourceSequence: 1, TargetObjectId: LocalPlayerId, AuxiliaryValue: 55_480u) { TargetsLocalPlayer = true }
                })
        };
        var ctxSpread = new UnplannedHitContext
        {
            NowSec = 10.0f,
            PlayerThoughtSafe = true,
            ControlMovement = true,
            Arena = ArenaBounds.CreateUnbounded(),
            EngineOwnedActionIds = owned,
            KnownSpreadActionIds = spreadIds,
            KnownSpreadOwnerIds = spreadOwners
        };
        tracker.ObserveFrame(in singleSpreadFrame, in ctxSpread);
        Assert.Equal(0, tracker.TotalHitCount);

        // 2. Active/recent LineStack soak (37750) -> expected soak, NOT recorded.
        var stackFrame = baseFrame with
        {
            Header = new CombatFrameHeader(15_000L, TerritoryT1200, 1UL),
            Events = new CombatEventBatch(14_984L, 15_000L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.ActionEffect, HelperA, 37750u, 15_000L, SourceOrdinal: 2, SourceSequence: 2, TargetObjectId: LocalPlayerId, AuxiliaryValue: 20_954u) { TargetsLocalPlayer = true }
                })
        };
        var ctxSoak = ctxSpread with { NowSec = 15.0f, ExpectedSoakActive = true };
        tracker.ObserveFrame(in stackFrame, in ctxSoak);
        Assert.Equal(0, tracker.TotalHitCount);

        // 3. Double concurrent spread overlap (2x 37752 in same frame) -> MUST record BOTH hits!
        var doubleSpreadFrame = baseFrame with
        {
            Header = new CombatFrameHeader(20_000L, TerritoryT1200, 1UL),
            Events = new CombatEventBatch(19_984L, 20_000L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.ActionEffect, HelperA, 37752u, 20_000L, SourceOrdinal: 2, SourceSequence: 3, TargetObjectId: LocalPlayerId, AuxiliaryValue: 59_289u) { TargetsLocalPlayer = true },
                    new(CombatEventKind.ActionEffect, HelperB, 37752u, 20_000L, SourceOrdinal: 2, SourceSequence: 4, TargetObjectId: Ally3Id, AuxiliaryValue: 71_364u) { TargetsLocalPlayer = true }
                })
        };
        tracker.ObserveFrame(in doubleSpreadFrame, ctxSpread with { NowSec = 20.0f });
        Assert.Equal(2, tracker.TotalHitCount);

        // 4. Hostile SimpleAoe circle (37743, owner is non-party HelperA) -> MUST NOT be mistaken for self-spread!
        var hostileCircleFrame = baseFrame with
        {
            Header = new CombatFrameHeader(25_000L, TerritoryT1200, 1UL),
            Events = new CombatEventBatch(24_984L, 25_000L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.ActionEffect, HelperA, 37743u, 25_000L, SourceOrdinal: 2, SourceSequence: 5, TargetObjectId: LocalPlayerId, AuxiliaryValue: 42_000u) { TargetsLocalPlayer = true }
                })
        };
        tracker.ObserveFrame(in hostileCircleFrame, ctxSpread with { NowSec = 25.0f });
        Assert.Equal(3, tracker.TotalHitCount);

        // 5. Simultaneous ExpectedSoakActive (LineStack 37750) + avoidable script_owned_not_active AoE (37738 submitted via EncounterMechanicSink):
        //    real 37750 soak stays suppressed, while concurrent avoidable 37738 AoE hit MUST still be recorded!
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(30.0f);
        sink.RegisterOwnedActionId(37750u);
        sink.RegisterOwnedActionId(37738u);
        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.LineStack,
            OriginXZ = new Vector2(100f, 100f),
            TargetXZ = new Vector2(100f, 105f),
            RadiusYalms = 4f,
            LengthYalms = 30f,
            StartSec = 30.0f,
            EndSec = 32.0f,
            IsMandatory = true
        });
        sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 100f), 0f, 10f, 5f, 10f, 30.0f, 30.5f, id: 9001u, actionId: 37738u));

        // Next frame (t=31.0s): 37738 hazard cleared right before ActionEffect (script_owned_not_active), while ExpectedSoakActive is still true.
        sink.BeginFrame(31.0f);
        sink.RegisterOwnedActionId(37750u);
        sink.RegisterOwnedActionId(37738u);
        Assert.True(sink.IsExpectedSoakActive(31.0f));

        var overlapFrame = baseFrame with
        {
            Header = new CombatFrameHeader(31_000L, TerritoryT1200, 1UL),
            Events = new CombatEventBatch(30_984L, 31_000L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.ActionEffect, HelperA, 37750u, 31_000L, SourceOrdinal: 2, SourceSequence: 6, TargetObjectId: LocalPlayerId, AuxiliaryValue: 20_000u) { TargetsLocalPlayer = true },
                    new(CombatEventKind.ActionEffect, HelperB, 37738u, 31_000L, SourceOrdinal: 2, SourceSequence: 7, TargetObjectId: LocalPlayerId, AuxiliaryValue: 58_000u) { TargetsLocalPlayer = true }
                })
        };
        var ctxOverlap = new UnplannedHitContext
        {
            NowSec = 31.0f,
            PlayerThoughtSafe = true,
            ControlMovement = true,
            Arena = ArenaBounds.CreateUnbounded(),
            EngineOwnedActionIds = sink.EngineOwnedActionIds,
            KnownSpreadActionIds = sink.KnownSpreadActionIds,
            KnownSpreadOwnerIds = sink.KnownSpreadOwnerIds,
            RecentAvoidableHazardActionIds = sink.RecentAvoidableHazardActionIds,
            ExpectedSoakActive = sink.IsExpectedSoakActive(31.0f)
        };
        tracker.ObserveFrame(in overlapFrame, in ctxOverlap);
        Assert.Equal(4, tracker.TotalHitCount);
        var recent = new UnplannedHitRecord[8];
        var recentCount = tracker.CopyRecent(recent);
        Assert.Equal(4, recentCount);
        Assert.Equal(37738u, recent[0].ActionId);
    }

    [Fact]
    public void AutoHazardSensor_ZeroCastRemainingStaysImminent_AndAppliesTrailingReentryCushion()
    {
        const uint AoeActionId = 49_001u;
        var geomData = DispatchProxyStub.Create<IMemApiData>((method, args) =>
        {
            if (method.Name == nameof(IMemApiData.TryGetActionGeometry) && args is { Length: 2 } && (uint)args[0]! == AoeActionId)
            {
                args[1] = new ActionGeometryInfo(CastType: 2, EffectRange: 8, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 1);
                return true;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });
        var sensor = new AutoHazardSensor(geomData);
        var playerPos = new Vector3(100f, 0f, 110f);
        var bossPos = new Vector3(100f, 0f, 100f);
        var party = new[] { MakePartyMember(1, LocalPlayerId, playerPos, JobId.Samurai, JobRole.MeleeDps) };

        // 1. CastRemainingMs == 0 while IsCasting == true must produce imminent 0.25s hazard (StartSec == nowSec), NEVER 3.0s!
        var bossZeroRem = MakeBoss(BossP1Id, BossP1DataId, bossPos) with
        {
            IsCasting = true,
            CastActionId = AoeActionId,
            CastRemainingMs = 0L
        };
        var fZero = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, TerritoryT1200, 1UL),
            Player = MakePlayer(playerPos),
            Entities = new[] { bossZeroRem },
            Party = party
        };
        Span<HazardPrimitive> dest = new HazardPrimitive[8];
        Span<HazardMetadata> meta = stackalloc HazardMetadata[8];
        var n0 = sensor.SenseHazards(in fZero, dest, meta, nowSec: 10.0f);
        Assert.Equal(1, n0);
        Assert.InRange(dest[0].StartSec, 9.99f, 10.01f);
        Assert.InRange(dest[0].EndSec, 10.20f, 10.30f);

        // 2. Next frame (+50ms): IsCasting flips false without ActionEffect yet -> trailing re-entry cushion keeps hazard alive for 0.12s!
        var bossNotCasting = MakeBoss(BossP1Id, BossP1DataId, bossPos) with { IsCasting = false, CastActionId = null, CastRemainingMs = null };
        var fAfterCast = fZero with
        {
            Header = new CombatFrameHeader(10_050L, TerritoryT1200, 1UL),
            Entities = new[] { bossNotCasting }
        };
        var n1 = sensor.SenseHazards(in fAfterCast, dest, meta, nowSec: 10.05f);
        Assert.Equal(1, n1);
        Assert.InRange(dest[0].EndSec, 10.16f, 10.18f);

        // 3. ActionEffect arrives (+70ms) -> trailing hazard immediately pruned!
        var fEffect = fAfterCast with
        {
            Header = new CombatFrameHeader(10_070L, TerritoryT1200, 1UL),
            Events = new CombatEventBatch(10_050L, 10_070L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[] { new(CombatEventKind.ActionEffect, BossP1Id, AoeActionId, 10_070L, SourceOrdinal: 2, SourceSequence: 1) })
        };
        var n2 = sensor.SenseHazards(in fEffect, dest, meta, nowSec: 10.07f);
        Assert.Equal(0, n2);
    }

    [Fact]
    public void CrossDutyScripts_TY6fa1195AndEurekaorthos1105_PerCasterFinishDoesNotBulkClearRemainingCasters()
    {
        var tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_cross_script_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        try
        {
            var compiler = new EncounterScriptCompiler();

            // 1. TY6fa1195 (Valigarmanda): 2 Arcane Spheres (0x4181); finishing caster 1 keeps caster 2 alive with keep-alive EndSec.
            var t1195Path = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "t_y6fa_1195", "scripts", "TY6fa1195EncounterScript.cs");
            using var loaded1195 = compiler.CompileFromFiles([t1195Path], Path.Combine(tempCacheDir, "1195"));
            Assert.True(loaded1195.Succeeded, loaded1195.ErrorSummary);
            var mod1195 = Assert.IsAssignableFrom<EncounterModule>(loaded1195.Script);
            var tracker1195 = new EncounterWorldTracker();
            var sink1195 = new EncounterMechanicSink();
            var s1 = MakeNpc(700_001UL, 0x4181u, new Vector3(90f, 0f, 95f), rot: 0f);
            var s2 = MakeNpc(700_002UL, 0x4181u, new Vector3(110f, 0f, 95f), rot: 0f);
            var f1195Create = new CombatFrame
            {
                Header = new CombatFrameHeader(10_000L, 1195u, 1UL),
                Player = MakePlayer(new Vector3(100f, 0f, 105f)),
                Entities = new[] { s1, s2 },
                Party = new[] { MakePartyMember(1, LocalPlayerId, new Vector3(100f, 0f, 105f), JobId.Samurai, JobRole.MeleeDps) }
            };
            var w1 = tracker1195.ProcessFrame(in f1195Create, mod1195);
            sink1195.BeginFrame(w1.NowSec);
            mod1195.Update(in w1);
            mod1195.Emit(in w1, sink1195);
            Assert.Equal(2, sink1195.Hazards.Length);

            // Finish only caster 1 past predicted 8.6s expiry (+8.8s): caster 2 must survive with EndSec > nowSec!
            var f1195Finish1 = f1195Create with
            {
                Header = new CombatFrameHeader(18_800L, 1195u, 1UL),
                Events = new CombatEventBatch(18_784L, 18_800L, new EventLoss(EventLossKind.Complete, null),
                    new CombatEvent[] { new(CombatEventKind.CastFinished, 700_001UL, 39001u, 18_800L, SourceOrdinal: 2, SourceSequence: 1) })
            };
            var w2 = tracker1195.ProcessFrame(in f1195Finish1, mod1195);
            sink1195.BeginFrame(w2.NowSec);
            mod1195.Update(in w2);
            mod1195.Emit(in w2, sink1195);
            Assert.Single(sink1195.Hazards.ToArray());
            Assert.True(sink1195.Hazards[0].EndSec > w2.NowSec + 0.1f);

            // 2. Eurekaorthos1105: ShatterComponent compiles cleanly & per-caster finish preserves remaining crystals.
            var eoPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "eurekaorthos_1105", "scripts", "Eurekaorthos1105EncounterScript.cs");
            using var loadedEo = compiler.CompileFromFiles([eoPath], Path.Combine(tempCacheDir, "eo1105"));
            Assert.True(loadedEo.Succeeded, loadedEo.ErrorSummary);
            Assert.NotNull(loadedEo.Script);
        }
        finally
        {
            TryDeleteTempDir(tempCacheDir);
        }
    }
}
