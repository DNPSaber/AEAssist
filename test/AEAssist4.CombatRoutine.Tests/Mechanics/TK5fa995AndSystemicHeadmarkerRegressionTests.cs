using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 海德林歼灭战（T995）、佐拉加（T1200）补充修复与系统级头标传感去重回归测试：
/// 覆盖 2273 ExtraParam 原位切换与 2876/2877/2878 形态兜底（排除 Echoes 误触发）、
/// 26060 海德林光线核心矩形+全屏提示、26058 光波移动矩形+前瞻车道+过期清理、
/// Echoes/Duty's Edge 自身点名必吃伤害提示、Dawn of an Age 延后快照、
/// 以及通用分摊头标与脚本已认领实体头标抑制（无幽灵复活）。
/// </summary>
public sealed class TK5fa995AndSystemicHeadmarkerRegressionTests
{
    private const uint TerritoryT995 = 995u;
    private const uint TerritoryT1200 = 1200u;
    private const uint HydaelynDataId = 0x34EAu;
    private const uint EchoesDataId = 0x34EBu;
    private const uint ZoraalJaP2DataId = 0x42B4u;

    private const ulong LocalPlayerId = 268637223UL;
    private const ulong AllyId = 1073762425UL;
    private const ulong OtherAllyId = 1073762426UL;
    private const ulong BossId = 1073762431UL;
    private const ulong EchoesId = 1073762478UL;
    private const ulong WaveId = 1073762449UL;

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

    private static EncounterScriptLoadResult LoadScript(string relativeDir, string fileName, out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_duty_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "scripts", relativeDir, fileName);
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Script compile failed ({fileName}): {loaded.ErrorSummary}");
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

    private static PlayerSnapshot MakeSamPlayer(Vector3 pos) =>
        new(LocalPlayerId, JobId.Samurai, 90, pos, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true)
        {
            Role = JobRole.MeleeDps
        };

    private static EntitySnapshot MakeBoss(ulong id, uint dataId, Vector3 pos, float rot = MathF.PI) =>
        new(id, dataId, CombatEntityCategory.Hostile, pos, 5f, rot, false, false, null, null,
            true, true, false, true, 20_000_000u, 20_000_000u, 0u, 0u, AllyId)
        {
            IsBoss = true,
            ObjectKind = EntityObjectKind.BattleNpc
        };

    private static EntitySnapshot MakeNpc(ulong id, uint dataId, Vector3 pos, float rot = 0f) =>
        new(id, dataId, CombatEntityCategory.Friendly, pos, 1f, rot, false, false, null, null,
            false, false, false, false, 100u, 100u, 0u, 0u, null)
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
        new(slot, id, job, 90, 150_000u, 150_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = pos,
            IsTargetable = true,
            Role = role
        };

    [Fact]
    public void T995_WeaponTrackerHandlesInPlace2273FlipAndMantleBuffsWhileIgnoringEchoes()
    {
        using var loaded = LoadScript("t_k5fa_995", "TK5fa995EncounterScript.cs", out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();

            var playerPos = new Vector3(100f, 0f, 106f);
            var boss = MakeBoss(BossId, HydaelynDataId, new Vector3(100f, 0f, 100f));
            var echoes = MakeNpc(EchoesId, EchoesDataId, new Vector3(100f, 0f, 94f));
            var entities = new[] { boss, echoes };

            // 1. Echoes (0x34EB) receives 2876 on pull -> must NOT trigger Cross hazard!
            var f0 = new CombatFrame
            {
                Header = new CombatFrameHeader(565L, TerritoryT995, 1UL),
                Player = MakeSamPlayer(playerPos),
                Entities = entities,
                Events = new CombatEventBatch(549L, 565L, new EventLoss(EventLossKind.Complete, null),
                    new[] { new CombatEvent(CombatEventKind.StatusApplied, 0UL, 2876u, 565L, 1, 1, TargetObjectId: EchoesId) })
            };
            var w0 = tracker.ProcessFrame(in f0, module);
            sink.BeginFrame(w0.NowSec);
            module.Update(in w0);
            module.Emit(in w0, sink);
            Assert.Equal(0, sink.Hazards.Length);

            // 2. Hydaelyn gains 2273 with ExtraParam=0x1B5 -> Donut 26056.
            var f1 = new CombatFrame
            {
                Header = new CombatFrameHeader(29_130L, TerritoryT995, 1UL),
                Player = MakeSamPlayer(playerPos),
                Entities = entities,
                Statuses = new[] { new StatusSnapshot(BossId, 2273u, BossId, 9_999_000L, 255) { ExtraParam = 0x1B5 } },
                Events = new CombatEventBatch(29_114L, 29_130L, new EventLoss(EventLossKind.Complete, null),
                    new[] { new CombatEvent(CombatEventKind.StatusApplied, BossId, 2273u, 29_130L, 1, 2, TargetObjectId: BossId, AuxiliaryValue: 255u) })
            };
            var w1 = tracker.ProcessFrame(in f1, module);
            sink.BeginFrame(w1.NowSec);
            module.Update(in w1);
            module.Emit(in w1, sink);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Donut, sink.Hazards[0].Kind);
            Assert.Equal(26056u, sink.HazardMeta[0].ActionId);

            // Clear Donut via ActionEffect(26056).
            var fClear1 = new CombatFrame
            {
                Header = new CombatFrameHeader(35_230L, TerritoryT995, 1UL),
                Player = MakeSamPlayer(playerPos),
                Entities = entities,
                Statuses = new[] { new StatusSnapshot(BossId, 2273u, BossId, 9_993_000L, 255) { ExtraParam = 0x1B5 } },
                Events = new CombatEventBatch(35_214L, 35_230L, new EventLoss(EventLossKind.Complete, null),
                    new[] { new CombatEvent(CombatEventKind.ActionEffect, BossId, 26056u, 35_230L, 1, 3) })
            };
            var wClear1 = tracker.ProcessFrame(in fClear1, module);
            sink.BeginFrame(wClear1.NowSec);
            module.Update(in wClear1);
            module.Emit(in wClear1, sink);
            Assert.Equal(0, sink.Hazards.Length);

            // 3. In-place 2273 ExtraParam flip 0x1B5 -> 0x1B4 WITHOUT any StatusApplied event -> Circle 26055!
            var f2 = new CombatFrame
            {
                Header = new CombatFrameHeader(58_000L, TerritoryT995, 1UL),
                Player = MakeSamPlayer(playerPos),
                Entities = entities,
                Statuses = new[] { new StatusSnapshot(BossId, 2273u, BossId, 9_970_000L, 255) { ExtraParam = 0x1B4 } }
            };
            var w2 = tracker.ProcessFrame(in f2, module);
            sink.BeginFrame(w2.NowSec);
            module.Update(in w2);
            module.Emit(in w2, sink);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(26055u, sink.HazardMeta[0].ActionId);

            // 4. Explicit mantle status 2876 on Hydaelyn (0x34EA) triggers Cross 26255.
            var f3 = new CombatFrame
            {
                Header = new CombatFrameHeader(87_070L, TerritoryT995, 1UL),
                Player = MakeSamPlayer(playerPos),
                Entities = entities,
                Events = new CombatEventBatch(87_054L, 87_070L, new EventLoss(EventLossKind.Complete, null),
                    new[] { new CombatEvent(CombatEventKind.StatusApplied, 0UL, 2876u, 87_070L, 1, 4, TargetObjectId: BossId) })
            };
            var w3 = tracker.ProcessFrame(in f3, module);
            sink.BeginFrame(w3.NowSec);
            module.Update(in w3);
            module.Emit(in w3, sink);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cross, sink.Hazards[0].Kind);
            Assert.Equal(26255u, sink.HazardMeta[0].ActionId);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void T995_HydaelynRay26060EmitsCoreRectAndRaidwideHintAndRegistersAllHeadmarkers()
    {
        using var loaded = LoadScript("t_k5fa_995", "TK5fa995EncounterScript.cs", out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();

            var boss = new EntitySnapshot(
                BossId, HydaelynDataId, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 80f), 5f, 0f,
                false, true, 26060u, 4500, true, true, false, true, 20_000_000u, 20_000_000u, 0u, 0u, AllyId)
            {
                IsBoss = true,
                ObjectKind = EntityObjectKind.BattleNpc,
                CastTotalMs = 5000,
                CastLocation = new Vector3(100f, 0f, 80f),
                CastRotation = 0f
            };

            var f = new CombatFrame
            {
                Header = new CombatFrameHeader(10_000L, TerritoryT995, 1UL),
                Player = MakeSamPlayer(new Vector3(118f, 0f, 100f)),
                Entities = new[] { boss },
                Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                    new[] { new CombatEvent(CombatEventKind.CastStarted, BossId, 26060u, 10_000L, 1, 1) { EffectPositionYalms = new Vector3(100f, 0f, 80f) } })
            };
            var w = tracker.ProcessFrame(in f, module);
            sink.BeginFrame(w.NowSec);
            module.Update(in w);
            module.Emit(in w, sink);

            var ownedHm = sink.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(96u, ownedHm);
            Assert.Contains(161u, ownedHm);
            Assert.Contains(218u, ownedHm);
            Assert.Contains(259u, ownedHm);
            Assert.Contains(305u, ownedHm);

            // 26060 keeps lethal 45x15 Rect hazard AND emits Raidwide hint + KnownRaidwideActionIds.
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(45f, sink.Hazards[0].Param1, precision: 2);
            Assert.Equal(15f, sink.Hazards[0].Param2, precision: 2);
            Assert.Equal(26060u, sink.HazardMeta[0].ActionId);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.Contains(26060u, sink.KnownRaidwideActionIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void T995_LightwaveEmitsMovingRectAndFutureLaneAndExpiresWhenIdleOrExited()
    {
        using var loaded = LoadScript("t_k5fa_995", "TK5fa995EncounterScript.cs", out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();

            var waveEntry = MakeNpc(WaveId, 0x34EEu, new Vector3(71.65f, 0f, 114f), rot: MathF.PI / 2f);
            var f1 = new CombatFrame
            {
                Header = new CombatFrameHeader(456_720L, TerritoryT995, 1UL),
                Player = MakeSamPlayer(new Vector3(100f, 0f, 100f)),
                Entities = new[] { waveEntry },
                Events = new CombatEventBatch(456_704L, 456_720L, new EventLoss(EventLossKind.Complete, null),
                    new[] { new CombatEvent(CombatEventKind.ActionEffect, WaveId, 26058u, 456_720L, 1, 1) })
            };
            var w1 = tracker.ProcessFrame(in f1, module);
            sink.BeginFrame(w1.NowSec);
            module.Update(in w1);
            module.Emit(in w1, sink);

            Assert.Equal(1, sink.Hazards.Length);
            var h = sink.Hazards[0];
            Assert.Equal(HazardKind.Rect, h.Kind);
            Assert.True(h.IsMovingOrRotating);
            Assert.InRange(h.LinearVelocity.X, 3.0f, 3.2f);
            Assert.Equal(26058u, sink.HazardMeta[0].ActionId);
            Assert.NotEqual(26060u, h.Id);
            Assert.NotEqual(26061u, h.Id);
            Assert.Equal(1, sink.FutureHazards.Length);

            // Wave exits past right edge (progressAlong = 33 > 32.5) -> skipped even while still alive.
            var waveExited = MakeNpc(WaveId, 0x34EEu, new Vector3(133f, 0f, 114f), rot: MathF.PI / 2f);
            var f2 = new CombatFrame
            {
                Header = new CombatFrameHeader(457_500L, TerritoryT995, 1UL),
                Player = MakeSamPlayer(new Vector3(100f, 0f, 100f)),
                Entities = new[] { waveExited }
            };
            var w2 = tracker.ProcessFrame(in f2, module);
            sink.BeginFrame(w2.NowSec);
            module.Update(in w2);
            module.Emit(in w2, sink);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.FutureHazards.Length);

            // Even if wave actor stays parked inside arena after idle > 1.5s without 26058 ticks, it is pruned!
            var waveParked = MakeNpc(WaveId, 0x34EEu, new Vector3(100f, 0f, 114f), rot: MathF.PI / 2f);
            var f3 = new CombatFrame
            {
                Header = new CombatFrameHeader(458_400L, TerritoryT995, 1UL),
                Player = MakeSamPlayer(new Vector3(100f, 0f, 100f)),
                Entities = new[] { waveParked }
            };
            var w3 = tracker.ProcessFrame(in f3, module);
            sink.BeginFrame(w3.NowSec);
            module.Update(in w3);
            module.Emit(in w3, sink);
            Assert.Equal(0, sink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void T995_EchoesAndT1200_DutysEdgeAndDawnOfAnAgeEmitPersonalDamageAndDelayedSnapshot()
    {
        // 1. T995 Echoes targeting local player emits PersonalDamage, sets ExpectedSoakActive & ActiveStackGoalTargetId.
        using (var t995 = LoadScript("t_k5fa_995", "TK5fa995EncounterScript.cs", out var cache995))
        {
            try
            {
                var mod = Assert.IsAssignableFrom<EncounterModule>(t995.Script);
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();

                var fIcon = new CombatFrame
                {
                    Header = new CombatFrameHeader(445_460L, TerritoryT995, 1UL),
                    Player = MakeSamPlayer(new Vector3(100f, 0f, 104f)),
                    Entities = new[] { MakeBoss(BossId, HydaelynDataId, new Vector3(100f, 0f, 100f)) },
                    Events = new CombatEventBatch(445_444L, 445_460L, new EventLoss(EventLossKind.Complete, null),
                        new[] { new CombatEvent(CombatEventKind.Headmarker, LocalPlayerId, 305u, 445_460L, 1, 1, TargetObjectId: LocalPlayerId) })
                };
                var w1 = tracker.ProcessFrame(in fIcon, mod);
                sink.BeginFrame(w1.NowSec);
                mod.Update(in w1);
                mod.Emit(in w1, sink);

                Assert.False(sink.HasGoal);
                Assert.NotNull(sink.NextPersonalDamageInSec);
                Assert.True(sink.IsExpectedSoakActive(w1.NowSec));
                Assert.Equal(LocalPlayerId, sink.ActiveStackGoalTargetId);
            }
            finally
            {
                TryDeleteTempDir(cache995);
            }
        }

        // 2. T1200 DutysEdge targeting self emits PersonalDamage + DawnOfAnAge strips use delayed snapshot StartSec.
        using (var t1200 = LoadScript("t_x6fa_1200", "TX6fa1200EncounterScript.cs", out var cache1200))
        {
            try
            {
                var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(t1200.Script);
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var boss = MakeBoss(BossId, ZoraalJaP2DataId, new Vector3(100f, 0f, 100f));

                var f = new CombatFrame
                {
                    Header = new CombatFrameHeader(200_000L, TerritoryT1200, 1UL),
                    Player = MakeSamPlayer(new Vector3(100f, 0f, 106f)),
                    Entities = new[] { boss },
                    Events = new CombatEventBatch(199_984L, 200_000L, new EventLoss(EventLossKind.Complete, null),
                        new[]
                        {
                            new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 200_000L, 2, 1, AuxiliaryValue: 0x20u),
                            new CombatEvent(CombatEventKind.ActionEffect, BossId, 35567u, 200_000L, 2, 2, TargetObjectId: LocalPlayerId)
                        })
                };
                multi.SyncActiveBoss(in f);
                var mod = multi.ActiveBossModule!;
                var w = tracker.ProcessFrame(in f, mod);
                sink.BeginFrame(w.NowSec);
                mod.Update(in w);
                mod.Emit(in w, sink);

                Assert.NotNull(sink.NextPersonalDamageInSec);
                Assert.True(sink.IsExpectedSoakActive(w.NowSec));
                Assert.Equal(LocalPlayerId, sink.ActiveStackGoalTargetId);

                Assert.Equal(4, sink.Hazards.Length);
                for (var i = 0; i < sink.Hazards.Length; i++)
                    Assert.True(sink.Hazards[i].StartSec >= w.NowSec + 7.0f, $"Expected delayed snapshot StartSec, got {sink.Hazards[i].StartSec:F2} at now={w.NowSec:F2}");
            }
            finally
            {
                TryDeleteTempDir(cache1200);
            }
        }
    }

    [Fact]
    public void AutoHazardSensorSuppressesUniversalStackMarkersAndScriptClaimedEntityHeadmarkersWithoutResurrection()
    {
        var sensor = new AutoHazardSensor(CreateEmptyActionGeometryData());
        var playerPos = new Vector3(100f, 0f, 105f);
        var allyPos = new Vector3(102f, 0f, 105f);
        var otherPos = new Vector3(95f, 0f, 105f);
        var entities = new[] { MakeAllyEntity(AllyId, allyPos), MakeAllyEntity(OtherAllyId, otherPos, JobRole.Healer) };
        var party = new[]
        {
            MakePartyMember(0, LocalPlayerId, playerPos, JobId.Samurai, JobRole.MeleeDps),
            MakePartyMember(1, AllyId, allyPos, JobId.Warrior, JobRole.Tank),
            MakePartyMember(2, OtherAllyId, otherPos, JobId.WhiteMage, JobRole.Healer)
        };

        Span<HazardPrimitive> dest = new HazardPrimitive[16];
        Span<HazardMetadata> meta = new HazardMetadata[16];

        // 1. Universal party stack markers (62/161/305) NEVER emit avoidance circles even with empty owned lists.
        var fStack = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, TerritoryT995, 1UL),
            Player = MakeSamPlayer(playerPos),
            Entities = entities,
            Party = party,
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                new[]
                {
                    new CombatEvent(CombatEventKind.Headmarker, AllyId, 62u, 10_000L, 1, 1, TargetObjectId: AllyId),
                    new CombatEvent(CombatEventKind.Headmarker, AllyId, 161u, 10_000L, 1, 2, TargetObjectId: AllyId),
                    new CombatEvent(CombatEventKind.Headmarker, OtherAllyId, 305u, 10_000L, 1, 3, TargetObjectId: OtherAllyId)
                })
        };
        Assert.Equal(0, sensor.SenseHazards(in fStack, dest, meta, nowSec: 10.0f));

        // 2. Unregistered headmarker 999 on AllyId is suppressed & pruned when AllyId is claimed by script hazard owner,
        //    while unregistered headmarker 998 on OtherAllyId still emits.
        var fClaimed = new CombatFrame
        {
            Header = new CombatFrameHeader(11_000L, TerritoryT995, 1UL),
            Player = MakeSamPlayer(playerPos),
            Entities = entities,
            Party = party,
            Events = new CombatEventBatch(10_984L, 11_000L, new EventLoss(EventLossKind.Complete, null),
                new[]
                {
                    new CombatEvent(CombatEventKind.Headmarker, AllyId, 999u, 11_000L, 1, 4, TargetObjectId: AllyId),
                    new CombatEvent(CombatEventKind.Headmarker, OtherAllyId, 998u, 11_000L, 1, 5, TargetObjectId: OtherAllyId)
                })
        };
        ReadOnlySpan<ulong> claimedOwners = [AllyId];
        var n1 = sensor.SenseHazards(in fClaimed, dest, meta, nowSec: 11.0f, activeScriptHazardOwnerIds: claimedOwners);
        Assert.Equal(1, n1);
        Assert.Equal(998u, meta[0].ActionId);
        Assert.Equal(OtherAllyId, dest[0].OwnerEntityId);

        // 3. On the next frame after script finishes (claimedOwners empty), headmarker 999 MUST NOT resurrect as a ghost!
        var fAfter = new CombatFrame
        {
            Header = new CombatFrameHeader(11_500L, TerritoryT995, 1UL),
            Player = MakeSamPlayer(playerPos),
            Entities = entities,
            Party = party
        };
        var n2 = sensor.SenseHazards(in fAfter, dest, meta, nowSec: 11.5f);
        Assert.Equal(1, n2);
        Assert.Equal(998u, meta[0].ActionId);

        // 4. ActiveStackGoalTargetId also suppresses & prunes an unregistered headmarker on the stack target.
        var fStackTarget = new CombatFrame
        {
            Header = new CombatFrameHeader(20_000L, TerritoryT995, 1UL),
            Player = MakeSamPlayer(playerPos),
            Entities = entities,
            Party = party,
            Events = new CombatEventBatch(19_984L, 20_000L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.Headmarker, AllyId, 777u, 20_000L, 1, 6, TargetObjectId: AllyId) })
        };
        var n3 = sensor.SenseHazards(in fStackTarget, dest, meta, nowSec: 20.0f, activeStackGoalTargetId: AllyId);
        Assert.Equal(0, n3);
    }
}
