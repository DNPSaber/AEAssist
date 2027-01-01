using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// T1304（桑多利亚：第二巡行 / a20detector，Territory 1304）脚本全量坐标复现回归测试：
/// 覆盖 4 位首领与克拉肯小怪组的 OID 绑定、26 处 CastLocation 原点修复、场地变化、多波次预测、
/// 反射射线、引导位移、槽位分配与三桶归属抑制。
/// </summary>
public sealed class A20detectorEncounterScriptTests
{
    private const uint TerritoryT1304 = 1304u;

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

    private static EncounterScriptLoadResult LoadA20Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t1304_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "a20detector", "scripts", "A20detectorEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"A20detectorEncounterScript compile failed: {loaded.ErrorSummary}");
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
            // 忽略临时目录清理瞬态错误。
        }
    }

    private static bool SpanContains(ReadOnlySpan<uint> span, uint value)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == value)
                return true;
        }
        return false;
    }

    private static CombatFrame BuildFrame(
        long sampledAtMs,
        ulong playerId,
        Vector3 playerPos,
        JobId playerJob = JobId.Samurai,
        JobRole playerRole = JobRole.MeleeDps,
        EntitySnapshot[]? entities = null,
        PartyMemberSnapshot[]? party = null,
        CombatEvent[]? events = null) =>
        new()
        {
            Header = new CombatFrameHeader(sampledAtMs, TerritoryT1304, 1UL),
            Player = new PlayerSnapshot(playerId, playerJob, 100, playerPos, 0f,
                160_000u, 160_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
            {
                Role = playerRole
            },
            Entities = entities ?? [],
            Party = party ?? [],
            Events = new CombatEventBatch(Math.Max(0L, sampledAtMs - 20L), sampledAtMs, new EventLoss(EventLossKind.Complete, null), events ?? [])
        };

    private static EntitySnapshot MakeBoss(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        float facing = 0f,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        Vector3? castLocation = null,
        float? castRotation = null,
        ulong castTargetId = 0UL) =>
        new(objectId, dataId, CombatEntityCategory.Hostile, pos, 5f, facing,
            IsMoving: false, IsCasting: castActionId != 0u, CastActionId: castActionId, CastRemainingMs: castRemainingMs,
            IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            CurrentHp: 10_000_000u, MaxHp: 10_000_000u, CurrentMp: 0u, MaxMp: 0u, CurrentTargetObjectId: castTargetId)
        {
            IsBoss = true,
            CastLocation = castLocation,
            CastRotation = castRotation ?? facing,
            CastTargetObjectId = castTargetId
        };

    private static EntitySnapshot MakeHelper(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        float facing = 0f,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        Vector3? castLocation = null,
        float? castRotation = null,
        int renderFlags = 0,
        EntityObjectKind? objectKind = null) =>
        new(objectId, dataId, CombatEntityCategory.Hostile, pos, 0.5f, facing,
            IsMoving: false, IsCasting: castActionId != 0u, CastActionId: castActionId, CastRemainingMs: castRemainingMs,
            IsTargetable: false, IsHostile: true, IsDead: false, InCombat: true,
            CurrentHp: 100_000u, MaxHp: 100_000u, CurrentMp: 0u, MaxMp: 0u, CurrentTargetObjectId: 0UL)
        {
            IsBoss = false,
            CastLocation = castLocation,
            CastRotation = castRotation ?? facing,
            RenderFlags = renderFlags,
            ObjectKind = objectKind
        };

    private static EncounterMechanicSink StepMultiBoss(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        in CombatFrame frame)
    {
        var active = script.SyncActiveBoss(in frame);
        Assert.NotNull(active);
        var world = tracker.ProcessFrame(in frame, active);
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(world.NowSec);
        script.Update(in world);
        script.Emit(in world, sink);
        return sink;
    }

    [Fact]
    public void Boss1_SynchronizedSmite44443_UsesCastLocationAndCoversLivePlayerCoords()
    {
        using var loaded = LoadA20Script(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            const ulong kirinId = 2001UL;
            const ulong arm1Id = 2002UL;
            const ulong arm2Id = 2003UL;

            var kirin = MakeBoss(kirinId, 0x493Cu, new Vector3(-850f, 0f, 780f));
            var arm1 = MakeHelper(arm1Id, 0x4941u, new Vector3(-872f, 0f, 780f), facing: 0f,
                castActionId: 44443u, castRemainingMs: 5_000L, castLocation: new Vector3(-872f, 0f, 750f), castRotation: 0f);
            var arm2 = MakeHelper(arm2Id, 0x4942u, new Vector3(-828f, 0f, 780f), facing: 0f);

            var frame = BuildFrame(10_000L, playerId, new Vector3(-859.4f, 0f, 777.9f),
                entities: [kirin, arm1, arm2],
                events:
                [
                    new CombatEvent(CombatEventKind.CastStarted, arm1Id, 44443u, 10_000L, 1, 1)
                    {
                        EffectPositionYalms = new Vector3(-872f, 0f, 750f)
                    }
                ]);

            var sink = StepMultiBoss(script, tracker, in frame);

            Assert.True(SpanContains(sink.EngineOwnedActionIds, 44443u));
            Assert.True(SpanContains(sink.EngineOwnedActionIds, 44437u));
            Assert.True(SpanContains(sink.EngineOwnedActionIds, 44448u));
            Assert.True(SpanContains(sink.EngineOwnedTetherIds, 342u));

            var matched = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId != 44443u)
                    continue;
                matched = true;
                var h = sink.Hazards[i];
                Assert.Equal(HazardKind.Rect, h.Kind);
                Assert.InRange(h.Origin.X, -872.1f, -871.9f);
                Assert.InRange(h.Origin.Y, 749.9f, 750.1f);
                // 实录致死点 (-859.4, 777.9) 必须落入矩形危险区内。
                Assert.True(h.SignedDistance(new Vector2(-859.4f, 777.9f)) < 0f);
            }
            Assert.True(matched);

            // 验证 SynchronizedStrike2 (44454) 会基于双臂朝向提前预测两道 Rect(60, 16)（置于 FutureHazards）。
            var fStrike2 = BuildFrame(16_000L, playerId, new Vector3(-850f, 0f, 780f),
                entities:
                [
                    kirin,
                    MakeHelper(arm1Id, 0x4941u, new Vector3(-872f, 0f, 780f), facing: 0f),
                    MakeHelper(arm2Id, 0x4942u, new Vector3(-828f, 0f, 780f), facing: 0f),
                    MakeHelper(2010UL, 0x233Cu, new Vector3(-850f, 0f, 750f), facing: 0f,
                        castActionId: 44454u, castRemainingMs: 2_000L, castLocation: new Vector3(-850f, 0f, 750f), castRotation: 0f)
                ],
                events:
                [
                    new CombatEvent(CombatEventKind.CastFinished, arm1Id, 44443u, 15_000L, 2, 1),
                    new CombatEvent(CombatEventKind.CastStarted, 2010UL, 44454u, 16_000L, 2, 2)
                    {
                        EffectPositionYalms = new Vector3(-850f, 0f, 750f)
                    }
                ]);
            var sinkStrike2 = StepMultiBoss(script, tracker, in fStrike2);
            Assert.Single(sinkStrike2.Hazards.ToArray());
            Assert.Equal(44454u, sinkStrike2.HazardMeta[0].ActionId);
            Assert.Equal(2, sinkStrike2.FutureHazards.Length);
            Assert.Equal(16f, sinkStrike2.FutureHazards[0].Param2);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss1_EastwindWheel44417_HoldsRectAcrossFourInstantTicksAndPredictsCone()
    {
        using var loaded = LoadA20Script(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            const ulong kirinId = 2001UL;
            const ulong seiryuId = 2004UL;

            var kirin = MakeBoss(kirinId, 0x493Cu, new Vector3(-850f, 0f, 780f));
            var seiryu = MakeHelper(seiryuId, 0x493Du, new Vector3(-850f, 0f, 750f), facing: 0f,
                castActionId: 44417u, castRemainingMs: 8_000L, castLocation: new Vector3(-850f, 0f, 750f), castRotation: 0f);

            var f0 = BuildFrame(10_000L, playerId, new Vector3(-855.5f, 0f, 774.3f),
                entities: [kirin, seiryu],
                events:
                [
                    new CombatEvent(CombatEventKind.CastStarted, seiryuId, 44417u, 10_000L, 1, 1)
                    {
                        EffectPositionYalms = new Vector3(-850f, 0f, 750f)
                    }
                ]);
            var sink0 = StepMultiBoss(script, tracker, in f0);

            Assert.True(SpanContains(sink0.EngineOwnedActionIds, 44416u));
            Assert.True(SpanContains(sink0.EngineOwnedActionIds, 44417u));
            Assert.True(SpanContains(sink0.EngineOwnedActionIds, 44418u));
            Assert.True(SpanContains(sink0.EngineOwnedActionIds, 44419u));
            Assert.True(SpanContains(sink0.EngineOwnedHeadmarkerIds, 501u));
            Assert.True(SpanContains(sink0.EngineOwnedHeadmarkerIds, 502u));
            Assert.Equal(2, sink0.Hazards.Length);

            // 读条于 t=18_000ms 结束；第 1 次瞬发 44418 在 18_800ms 触发，之后第 2 跳前矩形仍须保活并覆盖实录受击点 (-855.5, 774.3)。
            var fTick1 = BuildFrame(18_800L, playerId, new Vector3(-855.5f, 0f, 774.3f),
                entities: [kirin, MakeHelper(seiryuId, 0x493Du, new Vector3(-850f, 0f, 750f), facing: 0f)],
                events: [new CombatEvent(CombatEventKind.ActionEffect, seiryuId, 44418u, 18_800L, 2, 1)]);
            var sink1 = StepMultiBoss(script, tracker, in fTick1);
            Assert.Equal(2, sink1.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink1.Hazards[0].Kind);
            Assert.True(sink1.Hazards[0].SignedDistance(new Vector2(-855.5f, 774.3f)) < 0f);
            Assert.Equal(HazardKind.Cone, sink1.Hazards[1].Kind);
            Assert.InRange(sink1.Hazards[1].FacingRadians, (MathF.PI * 0.25f) - 0.05f, (MathF.PI * 0.25f) + 0.05f);

            // 第 2、3、4 次 44418 结算后清除矩形，仅剩 44419 扇形。
            var fTicks234 = BuildFrame(20_300L, playerId, new Vector3(-855.5f, 0f, 774.3f),
                entities: [kirin],
                events:
                [
                    new CombatEvent(CombatEventKind.ActionEffect, seiryuId, 44418u, 19_300L, 3, 1),
                    new CombatEvent(CombatEventKind.ActionEffect, seiryuId, 44418u, 19_800L, 3, 2),
                    new CombatEvent(CombatEventKind.ActionEffect, seiryuId, 44418u, 20_300L, 3, 3)
                ]);
            var sink4 = StepMultiBoss(script, tracker, in fTicks234);
            Assert.Single(sink4.Hazards.ToArray());
            Assert.Equal(44419u, sink4.HazardMeta[0].ActionId);

            // 44419 结算后全部清空。
            var fCone = BuildFrame(20_800L, playerId, new Vector3(-855.5f, 0f, 774.3f),
                entities: [kirin],
                events: [new CombatEvent(CombatEventKind.ActionEffect, seiryuId, 44419u, 20_800L, 4, 1)]);
            var sinkEnd = StepMultiBoss(script, tracker, in fCone);
            Assert.Equal(0, sinkEnd.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss1_WringerStrikingGenbuArenaAndDeadlyHoldTowers_WorkAsSpecified()
    {
        using var loaded = LoadA20Script(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            const ulong kirinId = 2001UL;
            const ulong arm1Id = 2002UL;
            const ulong arm2Id = 2003UL;
            const ulong genbuId = 2005UL;

            var kirin = MakeBoss(kirinId, 0x493Cu, new Vector3(-850f, 0f, 780f));
            var arm1 = MakeHelper(arm1Id, 0x4941u, new Vector3(-828f, 0f, 780f),
                castActionId: 44439u, castRemainingMs: 5_000L, castLocation: new Vector3(-850f, 0f, 780f));
            var arm2 = MakeHelper(arm2Id, 0x4942u, new Vector3(-872f, 0f, 780f));
            var genbu = MakeHelper(genbuId, 0x493Eu, new Vector3(-850f, 0f, 780f),
                castActionId: 44337u, castRemainingMs: 7_000L, castLocation: new Vector3(-850f, 0f, 780f));

            // 1. DeadWringer (44439) 使用 CastLocation (-850, 780) 而非 arm1 位置 (-828, 780)；Genbu 44337 产生 44424 前瞻月环；Icon 101 归属。
            var f1 = BuildFrame(10_000L, playerId, new Vector3(-850f, 0f, 780f),
                entities: [kirin, arm1, arm2, genbu],
                events:
                [
                    new CombatEvent(CombatEventKind.CastStarted, arm1Id, 44439u, 10_000L, 1, 1) { EffectPositionYalms = new Vector3(-850f, 0f, 780f) },
                    new CombatEvent(CombatEventKind.CastStarted, genbuId, 44337u, 10_000L, 1, 2) { EffectPositionYalms = new Vector3(-850f, 0f, 780f) }
                ]);
            var sink1 = StepMultiBoss(script, tracker, in f1);

            Assert.True(SpanContains(sink1.EngineOwnedHeadmarkerIds, 101u));
            Assert.True(SpanContains(sink1.EngineOwnedActionIds, 44440u));
            Assert.True(SpanContains(sink1.EngineOwnedActionIds, 44456u));

            var foundDonut = false;
            for (var i = 0; i < sink1.Hazards.Length; i++)
            {
                if (sink1.HazardMeta[i].ActionId == 44439u)
                {
                    foundDonut = true;
                    Assert.Equal(HazardKind.Donut, sink1.Hazards[i].Kind);
                    Assert.InRange(sink1.Hazards[i].Origin.X, -850.1f, -849.9f);
                    Assert.True(sink1.Hazards[i].SignedDistance(new Vector2(-850f, 780f)) > 0f);
                }
            }
            Assert.True(foundDonut);
            Assert.True(sink1.FutureHazards.Length >= 1);
            Assert.Equal(HazardKind.Donut, sink1.FutureHazards[0].Kind);

            // 2. MightyGrip 场地变化：0x46 = 0x00200010 预警外圈，0x00020001 切换为 Rect((-850, 785), 12.5, 15)。
            var f2 = BuildFrame(20_000L, playerId, new Vector3(-850f, 0f, 785f),
                entities: [kirin],
                events:
                [
                    new CombatEvent(CombatEventKind.CastFinished, arm1Id, 44439u, 15_000L, 2, 1),
                    new CombatEvent(CombatEventKind.ActionEffect, genbuId, 44337u, 17_000L, 2, 2),
                    new CombatEvent(CombatEventKind.ActionEffect, genbuId, 44424u, 19_000L, 2, 3),
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00200010u, 20_000L, 2, 4, AuxiliaryValue: 0x46u)
                ]);
            var sink2 = StepMultiBoss(script, tracker, in f2);
            Assert.Equal(4, sink2.Hazards.Length);
            for (var i = 0; i < sink2.Hazards.Length; i++)
                Assert.True(sink2.Hazards[i].SignedDistance(new Vector2(-850f, 785f)) > 0f);

            var f3 = BuildFrame(31_000L, playerId, new Vector3(-850f, 0f, 785f),
                entities: [kirin],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 31_000L, 3, 1, AuxiliaryValue: 0x46u)]);
            var sink3 = StepMultiBoss(script, tracker, in f3);
            Assert.Equal(ArenaBoundsKind.Rect, sink3.ArenaBounds.Kind);
            Assert.Equal(12.5f, sink3.ArenaBounds.Param1);
            Assert.Equal(15f, sink3.ArenaBounds.Param2);

            // 3. DeadlyHold 0x52 4 座坦克塔：对近战 DPS 标记禁止并生成 4 个避让圆，获得状态 4618 后清空。
            var fTower = BuildFrame(32_000L, playerId, new Vector3(-850f, 0f, 785f),
                playerJob: JobId.Samurai, playerRole: JobRole.MeleeDps,
                entities: [kirin],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 32_000L, 4, 1, AuxiliaryValue: 0x52u)]);
            var sinkTower = StepMultiBoss(script, tracker, in fTower);
            Assert.Single(sinkTower.SlotAssignments.ToArray());
            Assert.Equal((byte)4, sinkTower.SlotAssignments[0].SlotCount);
            Assert.Equal(4, sinkTower.Hazards.Length);

            var fTowerClear = BuildFrame(36_000L, playerId, new Vector3(-850f, 0f, 785f),
                entities: [kirin],
                events: [new CombatEvent(CombatEventKind.StatusApplied, kirinId, 4618u, 36_000L, 5, 1, TargetObjectId: playerId)]);
            var sinkTowerClear = StepMultiBoss(script, tracker, in fTowerClear);
            Assert.Equal(0, sinkTowerClear.SlotAssignments.Length);
            Assert.Equal(0, sinkTowerClear.Hazards.Length);

            // 3b. 同 0x52 对坦克玩家：允许踩塔（不发射 4 个禁止圆），槽位分配包含本机槽位；StrikingLeft1 (44436) 预测左臂 R=30 大圆。
            var fTowerTank = BuildFrame(37_000L, playerId, new Vector3(-850f, 0f, 785f),
                playerJob: JobId.Paladin, playerRole: JobRole.Tank,
                entities: [kirin, arm2],
                events:
                [
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 37_000L, 5, 2, AuxiliaryValue: 0x52u),
                    new CombatEvent(CombatEventKind.CastStarted, kirinId, 44436u, 37_000L, 5, 3) { EffectPositionYalms = new Vector3(-850f, 0f, 770f) }
                ]);
            var sinkTowerTank = StepMultiBoss(script, tracker, in fTowerTank);
            Assert.Single(sinkTowerTank.SlotAssignments.ToArray());
            Assert.True(sinkTowerTank.SlotAssignments[0].AllowedPartyMask.Has(0));
            Assert.Equal(2, sinkTowerTank.Hazards.Length);
            Assert.Equal(10f, sinkTowerTank.Hazards[0].Param1);
            Assert.Equal(30f, sinkTowerTank.Hazards[1].Param1);
            Assert.InRange(sinkTowerTank.Hazards[1].Origin.X, -872.1f, -871.9f);

            // 4. Byakko 0x3E 8 凹槽与 Suzaku 0x4B 方形场地及还原。
            var fByakko = BuildFrame(40_000L, playerId, new Vector3(-850f, 0f, 780f),
                entities: [kirin],
                events:
                [
                    new CombatEvent(CombatEventKind.StatusApplied, kirinId, 4618u, 38_000L, 6, 0, TargetObjectId: playerId),
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00080004u, 39_000L, 6, 1, AuxiliaryValue: 0x46u),
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 40_000L, 6, 2, AuxiliaryValue: 0x3Eu)
                ]);
            var sinkByakko = StepMultiBoss(script, tracker, in fByakko);
            Assert.Equal(ArenaBoundsKind.Composite, sinkByakko.ArenaBounds.Kind);
            Assert.False(sinkByakko.ArenaBounds.ContainsRawPoint(new Vector2(-850f, 752.5f)));

            var fSuzaku = BuildFrame(42_000L, playerId, new Vector3(-850f, 0f, 780f),
                entities: [kirin],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 42_000L, 7, 1, AuxiliaryValue: 0x4Bu)]);
            var sinkSuzaku = StepMultiBoss(script, tracker, in fSuzaku);
            Assert.Equal(ArenaBoundsKind.Rect, sinkSuzaku.ArenaBounds.Kind);
            Assert.Equal(20f, sinkSuzaku.ArenaBounds.Param1);
            Assert.Equal(20f, sinkSuzaku.ArenaBounds.Param2);
            // 1b. Wringer 排序回归：DoubleWringer (44445, 10s) 先起手、DeadWringer1 (44439, 5s) 后起手时，更早判定的 44439 月环必须在 Hazards 而 44445 圆在 FutureHazards。
            script.ResetRun();
            tracker.Reset();
            var kirinDouble = MakeBoss(kirinId, 0x493Cu, new Vector3(-850f, 0f, 780f),
                castActionId: 44445u, castRemainingMs: 10_000L, castLocation: new Vector3(-850f, 0f, 780f));
            var armDonut = MakeHelper(arm1Id, 0x4941u, new Vector3(-828f, 0f, 780f),
                castActionId: 44439u, castRemainingMs: 5_000L, castLocation: new Vector3(-850f, 0f, 780f));
            var fWringerOrder = BuildFrame(50_000L, playerId, new Vector3(-850f, 0f, 780f),
                entities: [kirinDouble, armDonut],
                events:
                [
                    new CombatEvent(CombatEventKind.CastStarted, kirinId, 44445u, 50_000L, 8, 1) { EffectPositionYalms = new Vector3(-850f, 0f, 780f) },
                    new CombatEvent(CombatEventKind.CastStarted, arm1Id, 44439u, 50_000L, 8, 2) { EffectPositionYalms = new Vector3(-850f, 0f, 780f) }
                ]);
            var sinkOrder = StepMultiBoss(script, tracker, in fWringerOrder);
            Assert.Single(sinkOrder.Hazards.ToArray());
            Assert.Equal(HazardKind.Donut, sinkOrder.Hazards[0].Kind);
            Assert.Equal(44439u, sinkOrder.HazardMeta[0].ActionId);
            Assert.Single(sinkOrder.FutureHazards.ToArray());
            Assert.Equal(HazardKind.Circle, sinkOrder.FutureHazards[0].Kind);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss2_OmegaOidBinding_CitadelSiegeArenaEscapeAndPostRezFallback_Work()
    {
        using var loaded = LoadA20Script(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            const ulong omegaId = 3001UL;
            const ulong helperId = 3002UL;

            // 仅出现 Omega (0x4918) 也必须正确绑定 A22UltimaOmegaModule。
            var omega = MakeBoss(omegaId, 0x4918u, new Vector3(800f, 0f, 800f));
            var helper = MakeHelper(helperId, 0x233Cu, new Vector3(780f, 0f, 812f), facing: 0f,
                castActionId: 44312u, castRemainingMs: 5_000L, castLocation: new Vector3(805f, 0f, 776.5f), castRotation: 0f);

            var f1 = BuildFrame(10_000L, playerId, new Vector3(805f, 0f, 800f),
                entities: [omega, helper],
                events:
                [
                    new CombatEvent(CombatEventKind.CastStarted, helperId, 44312u, 10_000L, 1, 1)
                    {
                        EffectPositionYalms = new Vector3(805f, 0f, 776.5f)
                    },
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 10_000L, 1, 2, AuxiliaryValue: 0x19u)
                ]);
            var sink1 = StepMultiBoss(script, tracker, in f1);

            Assert.True(sink1.HasGoal);
            Assert.True(sink1.GoalIsMandatory);
            Assert.InRange(sink1.Goal.TargetPosition.X, 781.9f, 782.1f);
            Assert.InRange(sink1.Goal.TargetPosition.Y, 799.9f, 800.1f);

            // 44312 必须落在 CastLocation (805, 776.5) 覆盖 (805, 800)，而非施法者 (780, 812)。
            var foundSiege = false;
            for (var i = 0; i < sink1.Hazards.Length; i++)
            {
                if (sink1.HazardMeta[i].ActionId == 44312u)
                {
                    foundSiege = true;
                    Assert.InRange(sink1.Hazards[i].Origin.X, 804.9f, 805.1f);
                    Assert.True(sink1.Hazards[i].SignedDistance(new Vector2(805f, 800f)) < 0f);
                }
            }
            Assert.True(foundSiege);

            // 0x18 燃烧缩圈与 0x19 切二号飞艇 (735, 800)。
            var fShrink = BuildFrame(12_000L, playerId, new Vector3(785f, 0f, 800f),
                entities: [omega],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00200010u, 12_000L, 2, 1, AuxiliaryValue: 0x18u)]);
            var sinkShrink = StepMultiBoss(script, tracker, in fShrink);
            Assert.InRange(sinkShrink.ArenaBounds.Center.X, 789.9f, 790.1f);
            Assert.Equal(10f, sinkShrink.ArenaBounds.Param1);

            var fShip2 = BuildFrame(15_000L, playerId, new Vector3(735f, 0f, 800f),
                entities: [omega],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00080004u, 15_000L, 3, 1, AuxiliaryValue: 0x19u)]);
            var sinkShip2 = StepMultiBoss(script, tracker, in fShip2);
            Assert.InRange(sinkShip2.ArenaBounds.Center.X, 734.9f, 735.1f);
            Assert.Equal(20f, sinkShip2.ArenaBounds.Param1);
            Assert.False(sinkShip2.HasGoal);

            // 复活漏收 MapEffect 0x19 兜底：重置脚本后直接置玩家于二号船 X=735 (< 780)，自动切至二号船边界。
            script.ResetRun();
            tracker.Reset();
            var fPostRez = BuildFrame(20_000L, playerId, new Vector3(735f, 0f, 800f), entities: [omega]);
            var sinkPostRez = StepMultiBoss(script, tracker, in fPostRez);
            Assert.InRange(sinkPostRez.ArenaBounds.Center.X, 734.9f, 735.1f);
            Assert.Equal(20f, sinkPostRez.ArenaBounds.Param1);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss2_EnergyRayReflect_EmitsShip1AndShip2ReflectionsCoveringLiveHits()
    {
        using var loaded = LoadA20Script(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            const ulong ultimaId = 3001UL;
            const ulong orbId = 3003UL;
            const ulong screenId = 3004UL;

            var ultima = MakeBoss(ultimaId, 0x4919u, new Vector3(800f, 0f, 800f));

            // 实录事件 1 (01:17:21)：一号船 EnergyOrb (820, 784) + ManaScreen2 (810, 784) -> 一跳向南 (810, 784, h=0) 命中 (805.8, 794.0)。
            var orb1 = MakeHelper(orbId, 0x491Au, new Vector3(820f, 0f, 784f), facing: -MathF.PI * 0.5f,
                castActionId: 44338u, castRemainingMs: 5_000L, castLocation: new Vector3(820f, 0f, 784f), castRotation: -MathF.PI * 0.5f);
            var screen1 = MakeHelper(screenId, 0x1EBE8Bu, new Vector3(810f, 0f, 784f));

            var f1 = BuildFrame(10_000L, playerId, new Vector3(805.8f, 0f, 794.0f),
                entities: [ultima, orb1, screen1],
                events: [new CombatEvent(CombatEventKind.CastStarted, orbId, 44338u, 10_000L, 1, 1) { EffectPositionYalms = new Vector3(820f, 0f, 784f) }]);
            var sink1 = StepMultiBoss(script, tracker, in f1);

            Assert.True(SpanContains(sink1.EngineOwnedActionIds, 44338u));
            Assert.True(SpanContains(sink1.EngineOwnedActionIds, 44300u));
            Assert.True(SpanContains(sink1.EngineOwnedActionIds, 44299u));
            Assert.True(SpanContains(sink1.EngineOwnedTetherIds, 278u));
            Assert.Equal(2, sink1.Hazards.Length);
            Assert.True(sink1.Hazards[1].SignedDistance(new Vector2(805.8f, 794.0f)) < 0f);

            // 结算清空一号船射线。
            var fClear1 = BuildFrame(16_000L, playerId, new Vector3(739.5f, 0f, 790.4f),
                entities: [ultima],
                events:
                [
                    new CombatEvent(CombatEventKind.ActionEffect, orbId, 44338u, 15_000L, 2, 1),
                    new CombatEvent(CombatEventKind.ActionEffect, orbId, 44300u, 15_700L, 2, 2)
                ]);
            var sinkClear1 = StepMultiBoss(script, tracker, in fClear1);
            Assert.Equal(0, sinkClear1.Hazards.Length);

            // 实录事件 2 (01:19:04)：二号船 EnergyOrb (755, 800) + ManaScreen3 (725, 800) -> 一跳向北 (725, 800) + 二跳向东 (725, 784) 命中 (739.5, 790.4)。
            var orb2 = MakeHelper(orbId + 10UL, 0x491Au, new Vector3(755f, 0f, 800f), facing: -MathF.PI * 0.5f,
                castActionId: 44338u, castRemainingMs: 5_000L, castLocation: new Vector3(755f, 0f, 800f), castRotation: -MathF.PI * 0.5f);
            var screen2 = MakeHelper(screenId + 10UL, 0x1EBE8Cu, new Vector3(725f, 0f, 800f));

            var f2 = BuildFrame(20_000L, playerId, new Vector3(739.5f, 0f, 790.4f),
                entities: [ultima, orb2, screen2],
                events: [new CombatEvent(CombatEventKind.CastStarted, orbId + 10UL, 44338u, 20_000L, 3, 1) { EffectPositionYalms = new Vector3(755f, 0f, 800f) }]);
            var sink2 = StepMultiBoss(script, tracker, in f2);

            Assert.Equal(3, sink2.Hazards.Length);
            Assert.True(sink2.Hazards[2].SignedDistance(new Vector2(739.5f, 790.4f)) < 0f);

            // 实录事件 3（EventObj 哨兵 ID 回归）：二号船两面镜子均携带 0xE0000000UL 时按坐标去重，不能互相覆盖，仍须完整发射 3 道射线。
            script.ResetRun();
            tracker.Reset();
            var orbSentinel = MakeHelper(orbId + 20UL, 0x491Au, new Vector3(755f, 0f, 800f), facing: -MathF.PI * 0.5f,
                castActionId: 44338u, castRemainingMs: 5_000L, castLocation: new Vector3(755f, 0f, 800f), castRotation: -MathF.PI * 0.5f);
            var screenSentinel1 = MakeHelper(0xE0000000UL, 0x1EBE8Bu, new Vector3(725f, 0f, 800f), objectKind: EntityObjectKind.EventObj);
            var screenSentinel2 = MakeHelper(0xE0000000UL, 0x1EBE8Cu, new Vector3(725f, 0f, 784f), objectKind: EntityObjectKind.EventObj);
            var fSentinel = BuildFrame(30_000L, playerId, new Vector3(739.5f, 0f, 790.4f),
                entities: [ultima, orbSentinel, screenSentinel1, screenSentinel2],
                events: [new CombatEvent(CombatEventKind.CastStarted, orbId + 20UL, 44338u, 30_000L, 4, 1) { EffectPositionYalms = new Vector3(755f, 0f, 800f) }]);
            var sinkSentinel = StepMultiBoss(script, tracker, in fSentinel);

            Assert.Equal(3, sinkSentinel.Hazards.Length);
            Assert.True(sinkSentinel.Hazards[2].SignedDistance(new Vector2(739.5f, 790.4f)) < 0f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss2_SurfaceMissile_TrajectoryProjection_OmegaBlaster_AndOwnership_Work()
    {
        using var loaded = LoadA20Script(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            const ulong allyId = 1002UL;
            const ulong omegaId = 3001UL;

            var omega = MakeBoss(omegaId, 0x4918u, new Vector3(735f, 0f, 800f));
            var ally = new PartyMemberSnapshot(2, allyId, JobId.WhiteMage, 100, 140_000u, 140_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Healer,
                PositionYalms = new Vector3(740f, 0f, 800f)
            };

            // 1. SurfaceMissile: Icon 616 产生 Rect(12, 10) 于 actorPos - 6*dir，波次 1/2 时延 10.1s/9.2s。
            var smHelpers = new EntitySnapshot[6];
            var smEvents = new CombatEvent[6];
            for (var i = 0; i < 6; i++)
            {
                var hid = 3100UL + (ulong)i;
                smHelpers[i] = MakeHelper(hid, 0x233Cu, new Vector3(725f + (i * 4f), 0f, 800f), facing: 0f);
                smEvents[i] = new CombatEvent(CombatEventKind.Headmarker, hid, 616u, 10_000L, 1, (uint)(i + 1), TargetObjectId: hid);
            }
            var fSm = BuildFrame(10_000L, playerId, new Vector3(735f, 0f, 800f),
                entities: [omega, .. smHelpers], party: [ally], events: smEvents);
            var sinkSm = StepMultiBoss(script, tracker, in fSm);

            Assert.True(SpanContains(sinkSm.EngineOwnedHeadmarkerIds, 616u));
            Assert.True(SpanContains(sinkSm.EngineOwnedHeadmarkerIds, 466u));
            Assert.True(SpanContains(sinkSm.EngineOwnedHeadmarkerIds, 218u));
            Assert.True(SpanContains(sinkSm.EngineOwnedHeadmarkerIds, 617u));
            Assert.True(SpanContains(sinkSm.EngineOwnedHeadmarkerIds, 618u));
            Assert.True(SpanContains(sinkSm.EngineOwnedHeadmarkerIds, 619u));
            Assert.True(SpanContains(sinkSm.EngineOwnedHeadmarkerIds, 620u));
            Assert.Equal(4, sinkSm.Hazards.Length);
            Assert.Equal(2, sinkSm.FutureHazards.Length);
            Assert.InRange(sinkSm.Hazards[0].Origin.Y, 793.9f, 794.1f);
            Assert.InRange(sinkSm.Hazards[0].EndSec, 10.0f, 10.2f);
            Assert.InRange(sinkSm.FutureHazards[0].EndSec, 9.1f, 9.3f);

            // 1b. SurfaceMissile 复用 Helper 回归：Helper A/B 分别标记砖 A/B，Helper B 以砖 A 的 CastLocation 读条并结算 45174 时，须更新/清除砖 A 且保留砖 B。
            script.ResetRun();
            tracker.Reset();
            var hA = MakeHelper(3150UL, 0x233Cu, new Vector3(725f, 0f, 818f), facing: 0f);
            var hB = MakeHelper(3151UL, 0x233Cu, new Vector3(745f, 0f, 818f), facing: 0f);
            var fPoolIcon = BuildFrame(12_000L, playerId, new Vector3(735f, 0f, 800f),
                entities: [omega, hA, hB],
                events:
                [
                    new CombatEvent(CombatEventKind.Headmarker, 3150UL, 616u, 12_000L, 1, 10, TargetObjectId: 3150UL),
                    new CombatEvent(CombatEventKind.Headmarker, 3151UL, 616u, 12_000L, 1, 11, TargetObjectId: 3151UL)
                ]);
            var sinkPoolIcon = StepMultiBoss(script, tracker, in fPoolIcon);
            Assert.Equal(2, sinkPoolIcon.Hazards.Length);

            var hBCastingTileA = MakeHelper(3151UL, 0x233Cu, new Vector3(745f, 0f, 818f), facing: 0f,
                castActionId: 45174u, castRemainingMs: 1_000L, castLocation: new Vector3(725f, 0f, 812f), castRotation: 0f);
            var fPoolCast = BuildFrame(13_000L, playerId, new Vector3(735f, 0f, 800f),
                entities: [omega, hA, hBCastingTileA],
                events: [new CombatEvent(CombatEventKind.CastStarted, 3151UL, 45174u, 13_000L, 1, 12) { EffectPositionYalms = new Vector3(725f, 0f, 812f) }]);
            var sinkPoolCast = StepMultiBoss(script, tracker, in fPoolCast);
            Assert.Equal(2, sinkPoolCast.Hazards.Length);
            Assert.InRange(sinkPoolCast.Hazards[0].Origin.X, 724.9f, 725.1f);
            Assert.InRange(sinkPoolCast.Hazards[0].EndSec, 1.9f, 2.1f);
            Assert.InRange(sinkPoolCast.Hazards[1].Origin.X, 744.9f, 745.1f);
            Assert.True(sinkPoolCast.Hazards[1].EndSec > 9.0f);

            var fPoolFin = BuildFrame(14_000L, playerId, new Vector3(735f, 0f, 800f),
                entities: [omega, hA, hB],
                events: [new CombatEvent(CombatEventKind.CastFinished, 3151UL, 45174u, 14_000L, 1, 13)]);
            var sinkPoolFin = StepMultiBoss(script, tracker, in fPoolFin);
            Assert.Single(sinkPoolFin.Hazards.ToArray());
            Assert.InRange(sinkPoolFin.Hazards[0].Origin.X, 744.9f, 745.1f);

            // 2. TrajectoryProjection: 44323 + Icons 619(South)/617(East) 偏移 5y 圆；44324 开始读条时切静态 CastLocation 圆。
            script.ResetRun();
            tracker.Reset();
            var fTp = BuildFrame(20_000L, playerId, new Vector3(806f, 0f, 797.6f),
                entities: [MakeBoss(omegaId, 0x4918u, new Vector3(800f, 0f, 800f), castActionId: 44323u, castRemainingMs: 3_500L)],
                party: [ally],
                events:
                [
                    new CombatEvent(CombatEventKind.CastStarted, omegaId, 44323u, 20_000L, 2, 1),
                    new CombatEvent(CombatEventKind.Headmarker, playerId, 619u, 20_000L, 2, 2, TargetObjectId: playerId),
                    new CombatEvent(CombatEventKind.Headmarker, allyId, 617u, 20_000L, 2, 3, TargetObjectId: allyId)
                ]);
            var sinkTp = StepMultiBoss(script, tracker, in fTp);
            Assert.Equal(2, sinkTp.Hazards.Length);
            Assert.Equal(HazardCertainty.SelfOwnedDynamic, sinkTp.Hazards[0].Certainty);
            Assert.InRange(sinkTp.Hazards[0].Origin.Y, 802.5f, 802.7f);
            Assert.Equal(HazardCertainty.AllyOwnedDynamic, sinkTp.Hazards[1].Certainty);
            Assert.InRange(sinkTp.Hazards[1].Origin.X, 744.9f, 745.1f);

            // 44324 落地快照在 (806.0, 801.6)，清除动态引导并改为静态 R=6 圆覆盖玩家 (806.0, 797.6)。
            var gmHelper = MakeHelper(3200UL, 0x233Cu, new Vector3(806f, 0f, 801.6f),
                castActionId: 44324u, castRemainingMs: 1_000L, castLocation: new Vector3(806f, 0f, 801.6f));
            var fGm = BuildFrame(32_000L, playerId, new Vector3(806f, 0f, 797.6f),
                entities: [omega, gmHelper], party: [ally],
                events: [new CombatEvent(CombatEventKind.CastStarted, 3200UL, 44324u, 32_000L, 3, 1) { EffectPositionYalms = new Vector3(806f, 0f, 801.6f) }]);
            var sinkGm = StepMultiBoss(script, tracker, in fGm);
            Assert.Single(sinkGm.Hazards.ToArray());
            Assert.Equal(HazardCertainty.DeterministicStatic, sinkGm.Hazards[0].Certainty);
            Assert.True(sinkGm.Hazards[0].SignedDistance(new Vector2(806f, 797.6f)) < 0f);

            // 3. OmegaBlaster: 44329 (+PI/2 东) 与 44330 (-PI/2 西) 同时读条时，第二发沿其朝向偏移 +5y 保留接缝安全带；第一发结束后还原。
            script.ResetRun();
            tracker.Reset();
            var hFirst = MakeHelper(3301UL, 0x233Cu, new Vector3(722f, 0f, 800f), facing: MathF.PI * 0.5f,
                castActionId: 44329u, castRemainingMs: 6_500L, castLocation: new Vector3(735f, 0f, 800f), castRotation: MathF.PI * 0.5f);
            var hSecond = MakeHelper(3302UL, 0x233Cu, new Vector3(722f, 0f, 800f), facing: -MathF.PI * 0.5f,
                castActionId: 44330u, castRemainingMs: 8_800L, castLocation: new Vector3(735f, 0f, 800f), castRotation: -MathF.PI * 0.5f);
            var fOb1 = BuildFrame(40_000L, playerId, new Vector3(733f, 0f, 800f),
                entities: [omega, hFirst, hSecond],
                events:
                [
                    new CombatEvent(CombatEventKind.CastStarted, 3301UL, 44329u, 40_000L, 4, 1) { EffectPositionYalms = new Vector3(735f, 0f, 800f) },
                    new CombatEvent(CombatEventKind.CastStarted, 3302UL, 44330u, 40_000L, 4, 2) { EffectPositionYalms = new Vector3(735f, 0f, 800f) }
                ]);
            var sinkOb1 = StepMultiBoss(script, tracker, in fOb1);
            Assert.Equal(2, sinkOb1.Hazards.Length);
            Assert.InRange(sinkOb1.Hazards[0].Origin.X, 734.9f, 735.1f);
            Assert.InRange(sinkOb1.Hazards[1].Origin.X, 729.9f, 730.1f);
            Assert.True(sinkOb1.Hazards[0].SignedDistance(new Vector2(733f, 800f)) > 0f);
            Assert.True(sinkOb1.Hazards[1].SignedDistance(new Vector2(733f, 800f)) > 0f);

            var fOb2 = BuildFrame(46_600L, playerId, new Vector3(733f, 0f, 800f),
                entities: [omega, hSecond],
                events: [new CombatEvent(CombatEventKind.CastFinished, 3301UL, 44329u, 46_600L, 5, 1)]);
            var sinkOb2 = StepMultiBoss(script, tracker, in fOb2);
            Assert.Single(sinkOb2.Hazards.ToArray());
            Assert.InRange(sinkOb2.Hazards[0].Origin.X, 734.9f, 735.1f);
            Assert.True(sinkOb2.Hazards[0].SignedDistance(new Vector2(733f, 800f)) < 0f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss3_Kamlanaut_ArenaChanges_PrincelyBlow_SublimeEstoc_AndOwnership_Work()
    {
        using var loaded = LoadA20Script(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            const ulong kamId = 4001UL;
            const ulong vzId = 4002UL;
            const ulong swordId = 4003UL;

            var kam = MakeBoss(kamId, 0x48F8u, new Vector3(-200f, 0f, 150f));
            var vzActive = MakeHelper(vzId, 0x1EBEEFu, new Vector3(-200f, 0f, 150f), renderFlags: 0, objectKind: EntityObjectKind.EventObj);

            // 1. ProvingGroundVoidzone 生成时中心 R=5 挖空；RenderFlags=256 后恢复。
            var f1 = BuildFrame(10_000L, playerId, new Vector3(-200f, 0f, 160f),
                playerJob: JobId.Paladin, playerRole: JobRole.Tank,
                entities: [kam, vzActive]);
            var sink1 = StepMultiBoss(script, tracker, in f1);
            Assert.Equal(ArenaBoundsKind.Composite, sink1.ArenaBounds.Kind);
            Assert.False(sink1.ArenaBounds.ContainsRawPoint(new Vector2(-200f, 150f)));
            Assert.True(SpanContains(sink1.EngineOwnedHeadmarkerIds, 376u));
            Assert.True(SpanContains(sink1.EngineOwnedHeadmarkerIds, 93u));
            Assert.True(SpanContains(sink1.EngineOwnedActionIds, 44907u));

            var vzCleared = MakeHelper(vzId, 0x1EBEEFu, new Vector3(-200f, 0f, 150f), renderFlags: 256, objectKind: EntityObjectKind.EventObj);
            var f2 = BuildFrame(11_000L, playerId, new Vector3(-200f, 0f, 160f),
                playerJob: JobId.Paladin, playerRole: JobRole.Tank,
                entities: [kam, vzCleared]);
            var sink2 = StepMultiBoss(script, tracker, in f2);
            Assert.True(sink2.ArenaBounds.ContainsRawPoint(new Vector2(-200f, 150f)));

            // 2. MapEffect 0x00 转 P2 + MapEffect 0x63 桥塌陷与恢复。
            var fP2Warn = BuildFrame(12_000L, playerId, new Vector3(-200f, 0f, 160f),
                entities: [kam],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 12_000L, 1, 1, AuxiliaryValue: 0x00u)]);
            var sinkP2Warn = StepMultiBoss(script, tracker, in fP2Warn);
            Assert.Single(sinkP2Warn.Hazards.ToArray());
            Assert.Equal(HazardKind.Donut, sinkP2Warn.Hazards[0].Kind);

            var fP2 = BuildFrame(17_200L, playerId, new Vector3(-200f, 0f, 120f),
                entities: [kam],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00200010u, 17_200L, 2, 1, AuxiliaryValue: 0x00u)]);
            var sinkP2 = StepMultiBoss(script, tracker, in fP2);
            // 站在北桥 (-200, 120) 时可行走。
            Assert.True(sinkP2.ArenaBounds.ContainsRawPoint(new Vector2(-200f, 120f)));

            var fBridgeWarn = BuildFrame(18_000L, playerId, new Vector3(-200f, 0f, 120f),
                entities: [kam],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00200010u, 18_000L, 3, 1, AuxiliaryValue: 0x63u)]);
            var sinkBridgeWarn = StepMultiBoss(script, tracker, in fBridgeWarn);
            Assert.Equal(HazardKind.Donut, sinkBridgeWarn.Hazards[0].Kind);
            Assert.Equal(40f, sinkBridgeWarn.Hazards[0].Param1);

            var fBridgeDown = BuildFrame(22_500L, playerId, new Vector3(-200f, 0f, 160f),
                entities: [kam],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 22_500L, 4, 1, AuxiliaryValue: 0x63u)]);
            var sinkBridgeDown = StepMultiBoss(script, tracker, in fBridgeDown);
            Assert.Equal(ArenaBoundsKind.Circle, sinkBridgeDown.ArenaBounds.Kind);
            Assert.Equal(20f, sinkBridgeDown.ArenaBounds.Param1);
            Assert.False(sinkBridgeDown.ArenaBounds.ContainsRawPoint(new Vector2(-200f, 120f)));

            // 3. PrincelyBlow (Icon 613 / 44220): 持续 8.3s（t+7.5s 仍活跃）+ 被点名坦克附带 30y 径向击退。
            var fPbStart = BuildFrame(30_000L, playerId, new Vector3(-200f, 0f, 160f),
                playerJob: JobId.Paladin, playerRole: JobRole.Tank,
                entities: [kam],
                events: [new CombatEvent(CombatEventKind.Headmarker, kamId, 613u, 30_000L, 5, 1, TargetObjectId: playerId)]);
            StepMultiBoss(script, tracker, in fPbStart);

            var fPbLate = BuildFrame(37_500L, playerId, new Vector3(-200f, 0f, 160f),
                playerJob: JobId.Paladin, playerRole: JobRole.Tank,
                entities: [kam]);
            var sinkPbLate = StepMultiBoss(script, tracker, in fPbLate);
            Assert.NotNull(sinkPbLate.NextTankBusterInSec);
            Assert.Single(sinkPbLate.Knockbacks.ToArray());
            Assert.Equal(30f, sinkPbLate.Knockbacks[0].DistanceYalms);
            Assert.True(sinkPbLate.Knockbacks[0].IsRadial);

            var fPbEnd = BuildFrame(38_400L, playerId, new Vector3(-200f, 0f, 160f),
                playerJob: JobId.Paladin, playerRole: JobRole.Tank,
                entities: [kam],
                events: [new CombatEvent(CombatEventKind.ActionEffect, kamId, 44220u, 38_400L, 6, 1, TargetObjectId: playerId)]);
            var sinkPbEnd = StepMultiBoss(script, tracker, in fPbEnd);
            Assert.Equal(0, sinkPbEnd.Knockbacks.Length);

            // 4. SublimeEstoc: PlayActionTimeline 0x2488 提前 5.1s 发射 Rect(40, 2.5)，44204 CastFinished 清空。
            var sword = MakeHelper(swordId, 0x48FAu, new Vector3(-210f, 0f, 150f), facing: MathF.PI * 0.5f);
            var fEstoc = BuildFrame(40_000L, playerId, new Vector3(-200f, 0f, 150f),
                entities: [kam, sword],
                events: [new CombatEvent(CombatEventKind.PlayActionTimeline, swordId, 0x2488u, 40_000L, 7, 1)]);
            var sinkEstoc = StepMultiBoss(script, tracker, in fEstoc);
            Assert.Single(sinkEstoc.Hazards.ToArray());
            Assert.Equal(44204u, sinkEstoc.HazardMeta[0].ActionId);
            Assert.Equal(HazardKind.Rect, sinkEstoc.Hazards[0].Kind);
            Assert.Equal(40f, sinkEstoc.Hazards[0].Param1);
            Assert.Equal(2.5f, sinkEstoc.Hazards[0].Param2);
            Assert.True(sinkEstoc.Hazards[0].SignedDistance(new Vector2(-200f, 150f)) < 0f);

            var fEstocEnd = BuildFrame(45_100L, playerId, new Vector3(-200f, 0f, 150f),
                entities: [kam, sword],
                events: [new CombatEvent(CombatEventKind.CastFinished, swordId, 44204u, 45_100L, 8, 1)]);
            var sinkEstocEnd = StepMultiBoss(script, tracker, in fEstocEnd);
            Assert.Equal(0, sinkEstocEnd.Hazards.Length);

            // 5. EventObj 哨兵 ID (0xE0000000UL) 中心黑水在 P2 桥面仍须挖空中心，且实体从 world.Actors 消失后自动清除黑水洞。
            var vzSentinel = MakeHelper(0xE0000000UL, 0x1EBEEFu, new Vector3(-200f, 0f, 150f), renderFlags: 0, objectKind: EntityObjectKind.EventObj);
            var fBridgeHole = BuildFrame(46_000L, playerId, new Vector3(-200f, 0f, 120f),
                entities: [kam, vzSentinel],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00080004u, 46_000L, 9, 1, AuxiliaryValue: 0x63u)]);
            var sinkBridgeHole = StepMultiBoss(script, tracker, in fBridgeHole);
            Assert.Equal(ArenaBoundsKind.ComplexPolygon, sinkBridgeHole.ArenaBounds.Kind);
            Assert.True(sinkBridgeHole.ArenaBounds.ContainsRawPoint(new Vector2(-200f, 120f)));
            Assert.False(sinkBridgeHole.ArenaBounds.ContainsRawPoint(new Vector2(-200f, 150f)));

            var fDespawn = BuildFrame(47_000L, playerId, new Vector3(-200f, 0f, 160f), entities: [kam]);
            var sinkDespawn = StepMultiBoss(script, tracker, in fDespawn);
            Assert.Equal(ArenaBoundsKind.ComplexPolygon, sinkDespawn.ArenaBounds.Kind);
            Assert.True(sinkDespawn.ArenaBounds.ContainsRawPoint(new Vector2(-200f, 150f)));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss3_Kamlanaut_Issue490_P2ThreeBridgesPolygon_AndShieldBashLaunchAnchor_Work()
    {
        using var loaded = LoadA20Script(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            const ulong kamId = 4001UL;
            const ulong vzId = 4002UL;
            var center = new Vector2(-200f, 150f);
            var kam = MakeBoss(kamId, 0x48F8u, new Vector3(center.X, 0f, center.Y));
            var livePlayerPos = new Vector3(-192.9f, 0f, 163.4f);

            // 1. P2 转阶段后即使玩家站在主圆内 (-192.9, 163.4)，ArenaBounds 仍完整包含全部 3 条 40m 石桥。
            var fP2 = BuildFrame(127_500L, playerId, livePlayerPos,
                playerJob: JobId.Summoner, playerRole: JobRole.MagicDps,
                entities: [kam],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00200010u, 127_500L, 1, 1, AuxiliaryValue: 0x00u)]);
            var sinkP2 = StepMultiBoss(script, tracker, in fP2);
            Assert.Equal(ArenaBoundsKind.ComplexPolygon, sinkP2.ArenaBounds.Kind);
            Assert.True(sinkP2.ArenaBounds.ContainsRawPoint(new Vector2(-200f, 113.5f)));
            Assert.True(sinkP2.ArenaBounds.SignedDistanceInside(new Vector2(-200f, 113.5f)) > 2.5f);
            var swLanding = center + new Vector2(-0.8660254f, 0.5f) * 36.5f;
            var seLanding = center + new Vector2(0.8660254f, 0.5f) * 36.5f;
            Assert.True(sinkP2.ArenaBounds.ContainsRawPoint(swLanding));
            Assert.True(sinkP2.ArenaBounds.SignedDistanceInside(swLanding) > 2.5f);
            Assert.True(sinkP2.ArenaBounds.ContainsRawPoint(seLanding));
            Assert.True(sinkP2.ArenaBounds.SignedDistanceInside(seLanding) > 2.5f);
            Assert.False(sinkP2.ArenaBounds.ContainsRawPoint(new Vector2(-200f, 175f)));

            // 2. 中心毒池激活时中心 (r=0) 被挖空，但 3 条桥与 r=7.5m 起跳位仍可行走。
            var vzActive = MakeHelper(vzId, 0x1EBEEFu, new Vector3(center.X, 0f, center.Y), renderFlags: 0, objectKind: EntityObjectKind.EventObj);
            var fHole = BuildFrame(130_000L, playerId, livePlayerPos,
                playerJob: JobId.Summoner, playerRole: JobRole.MagicDps,
                entities: [kam, vzActive]);
            var sinkHole = StepMultiBoss(script, tracker, in fHole);
            Assert.False(sinkHole.ArenaBounds.ContainsRawPoint(center));
            Assert.True(sinkHole.ArenaBounds.ContainsRawPoint(new Vector2(-200f, 113.5f)));
            Assert.True(sinkHole.ArenaBounds.ContainsRawPoint(seLanding));
            Assert.True(sinkHole.ArenaBounds.ContainsRawPoint(center + new Vector2(0.8660254f, 0.5f) * 7.5f));

            // 3. 桥塌陷 -> 恢复主圆 -> 桥重现，复现 0008.jsonl 时序。
            var fCollapsed = BuildFrame(177_400L, playerId, livePlayerPos,
                playerJob: JobId.Summoner, playerRole: JobRole.MagicDps,
                entities: [kam],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 177_400L, 2, 1, AuxiliaryValue: 0x63u)]);
            var sinkCollapsed = StepMultiBoss(script, tracker, in fCollapsed);
            Assert.Equal(ArenaBoundsKind.Circle, sinkCollapsed.ArenaBounds.Kind);
            Assert.False(sinkCollapsed.ArenaBounds.ContainsRawPoint(seLanding));

            var fRestored = BuildFrame(205_400L, playerId, livePlayerPos,
                playerJob: JobId.Summoner, playerRole: JobRole.MagicDps,
                entities: [kam],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00080004u, 205_400L, 3, 1, AuxiliaryValue: 0x63u)]);
            var sinkRestored = StepMultiBoss(script, tracker, in fRestored);
            Assert.Equal(ArenaBoundsKind.ComplexPolygon, sinkRestored.ArenaBounds.Kind);
            Assert.True(sinkRestored.ArenaBounds.ContainsRawPoint(seLanding));

            // 4. 44222 盾牌猛击在 0008.jsonl 实战坐标 (-192.9, 163.4) 下发射 30m 径向击退 + 东南桥强制 KnockbackDependent 锚点。
            var kamCasting = MakeBoss(kamId, 0x48F8u, new Vector3(center.X, 0f, center.Y),
                castActionId: 44222u, castRemainingMs: 6_700L);
            var fSbStart = BuildFrame(215_950L, playerId, livePlayerPos,
                playerJob: JobId.Summoner, playerRole: JobRole.MagicDps,
                entities: [kamCasting],
                events: [new CombatEvent(CombatEventKind.CastStarted, kamId, 44222u, 215_900L, 4, 1)]);
            var sinkSb = StepMultiBoss(script, tracker, in fSbStart);

            var kb = Assert.Single(sinkSb.Knockbacks.ToArray());
            Assert.Equal(44222u, kb.ActionId);
            Assert.Equal(30f, kb.DistanceYalms);
            Assert.True(kb.IsRadial);
            Assert.True(kb.ImmuneCanNegate);

            Assert.True(sinkSb.HasGoal);
            Assert.Equal(GoalHintKind.PointAnchor, sinkSb.LastGoalHintKind);
            Assert.True(sinkSb.GoalIsMandatory);
            Assert.True(sinkSb.GoalIsKnockbackDependent);
            var expectedLaunch = center + new Vector2(0.8660254f, 0.5f) * 7.5f;
            Assert.InRange(Vector2.Distance(expectedLaunch, sinkSb.Goal.TargetPosition), 0f, 0.05f);

            // 5. 验算锚点中心及圆周偏移 ±0.6m 吃 30m 径向击退后的落点均严格落在 3 桥安全区内。
            var preImage = kb.ToKnockbackPreImage();
            Vector2[] offsets =
            [
                Vector2.Zero,
                new(0.6f, 0f),
                new(-0.6f, 0f),
                new(0f, 0.6f),
                new(0f, -0.6f)
            ];
            foreach (var off in offsets)
            {
                var launch = sinkSb.Goal.TargetPosition + off;
                var landing = preImage.ComputeLandingPoint(launch);
                Assert.True(sinkSb.ArenaBounds.ContainsRawPoint(landing),
                    $"Landing {landing} from launch {launch} must remain inside P2 3-bridge arena.");
                Assert.True(sinkSb.ArenaBounds.SignedDistanceInside(landing) > 1.0f,
                    $"Landing {landing} clearance {sinkSb.ArenaBounds.SignedDistanceInside(landing)} must exceed 1.0m.");
            }

            // 6. 44222 读条结束自动清空击退与锚点。
            var fSbEnd = BuildFrame(222_900L, playerId, livePlayerPos,
                playerJob: JobId.Summoner, playerRole: JobRole.MagicDps,
                entities: [kam],
                events: [new CombatEvent(CombatEventKind.CastFinished, kamId, 44222u, 222_850L, 5, 1)]);
            var sinkSbEnd = StepMultiBoss(script, tracker, in fSbEnd);
            Assert.Equal(0, sinkSbEnd.Knockbacks.Length);
            Assert.False(sinkSbEnd.HasGoal);

            // 7. P2 有桥时 44220 PrincelyBlow 坦克点名同样发射 KnockbackDependent 桥轴起跳锚点。
            var fPbStart = BuildFrame(230_000L, playerId, livePlayerPos,
                playerJob: JobId.Paladin, playerRole: JobRole.Tank,
                entities: [kam],
                events: [new CombatEvent(CombatEventKind.Headmarker, kamId, 613u, 230_000L, 6, 1, TargetObjectId: playerId)]);
            var sinkPb = StepMultiBoss(script, tracker, in fPbStart);
            var pbKb = Assert.Single(sinkPb.Knockbacks.ToArray());
            Assert.Equal(44220u, pbKb.ActionId);
            Assert.True(sinkPb.HasGoal);
            Assert.Equal(GoalHintKind.PointAnchor, sinkPb.LastGoalHintKind);
            Assert.True(sinkPb.GoalIsMandatory);
            Assert.True(sinkPb.GoalIsKnockbackDependent);
            Assert.InRange(Vector2.Distance(expectedLaunch, sinkPb.Goal.TargetPosition), 0f, 0.05f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss4_Ealdnarche_DestroyTile_ArenaChanges_Duplicate_GaeaStream_Sleepga_Work()
    {
        using var loaded = LoadA20Script(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            const ulong bossId = 5001UL;
            const ulong helperId = 5002UL;

            var boss = MakeBoss(bossId, 0x460Fu, new Vector3(800f, 0f, -800f), facing: 0f);

            // 1. DestroyTile (44379): 必须是 Rect(16, 8) 而非 Circle(5)，并覆盖 16x16 地砖边角 (807, -793)。
            var dtHelper = MakeHelper(helperId, 0x233Cu, new Vector3(800f, 0f, -808f), facing: 0f,
                castActionId: 44379u, castRemainingMs: 13_000L, castLocation: new Vector3(800f, 0f, -808f), castRotation: 0f);
            var fDt = BuildFrame(10_000L, playerId, new Vector3(807f, 0f, -793f),
                entities: [boss, dtHelper],
                events: [new CombatEvent(CombatEventKind.CastStarted, helperId, 44379u, 10_000L, 1, 1) { EffectPositionYalms = new Vector3(800f, 0f, -808f) }]);
            var sinkDt = StepMultiBoss(script, tracker, in fDt);

            Assert.True(SpanContains(sinkDt.EngineOwnedHeadmarkerIds, 344u));
            Assert.True(SpanContains(sinkDt.EngineOwnedHeadmarkerIds, 376u));
            Assert.True(SpanContains(sinkDt.EngineOwnedHeadmarkerIds, 23u));
            Assert.True(SpanContains(sinkDt.EngineOwnedHeadmarkerIds, 210u));
            Assert.True(SpanContains(sinkDt.EngineOwnedActionIds, 44413u));
            Assert.True(SpanContains(sinkDt.EngineOwnedActionIds, 44403u));
            Assert.True(SpanContains(sinkDt.EngineOwnedTetherIds, 352u));

            Assert.Single(sinkDt.Hazards.ToArray());
            Assert.Equal(HazardKind.Rect, sinkDt.Hazards[0].Kind);
            Assert.Equal(16f, sinkDt.Hazards[0].Param1);
            Assert.Equal(8f, sinkDt.Hazards[0].Param2);
            Assert.True(sinkDt.Hazards[0].SignedDistance(new Vector2(807f, -793f)) < 0f);

            // 2. ArenaChanges: MapEffect 0x1A=0x00040004 挖掉 NW 地砖 (784, -816)，随后 Quake (44388) 挖掉南排 3 砖（共 4 砖生效）。
            var fTile1 = BuildFrame(15_000L, playerId, new Vector3(800f, 0f, -800f),
                entities: [boss],
                events:
                [
                    new CombatEvent(CombatEventKind.CastFinished, helperId, 44379u, 15_000L, 2, 1),
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00040004u, 15_000L, 2, 2, AuxiliaryValue: 0x1Au)
                ]);
            var sinkTile1 = StepMultiBoss(script, tracker, in fTile1);
            Assert.Equal(ArenaBoundsKind.Composite, sinkTile1.ArenaBounds.Kind);
            Assert.False(sinkTile1.ArenaBounds.ContainsRawPoint(new Vector2(784f, -816f)));
            Assert.True(sinkTile1.ArenaBounds.ContainsRawPoint(new Vector2(800f, -784f)));

            var quakeHelper = MakeHelper(5003UL, 0x233Cu, new Vector3(800f, 0f, -792f), facing: 0f);
            var fQuake = BuildFrame(18_000L, playerId, new Vector3(800f, 0f, -800f),
                entities: [boss, quakeHelper],
                events: [new CombatEvent(CombatEventKind.CastFinished, 5003UL, 44388u, 18_000L, 3, 1) { EffectPositionYalms = new Vector3(800f, 0f, -792f) }]);
            var sinkQuake = StepMultiBoss(script, tracker, in fQuake);
            Assert.False(sinkQuake.ArenaBounds.ContainsRawPoint(new Vector2(800f, -784f)));
            Assert.False(sinkQuake.ArenaBounds.ContainsRawPoint(new Vector2(816f, -784f)));

            // 3. Duplicate: MapEffect 0x24(phase2) + 0x30(中心十字 5 砖) 提前 11.1s 覆盖实录受击点 (800.1, -807.9)。
            var fDup = BuildFrame(25_000L, playerId, new Vector3(800.1f, 0f, -807.9f),
                entities: [boss],
                events:
                [
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00200040u, 24_000L, 4, 1, AuxiliaryValue: 0x24u),
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00080010u, 25_000L, 4, 2, AuxiliaryValue: 0x30u)
                ]);
            var sinkDup = StepMultiBoss(script, tracker, in fDup);
            Assert.Equal(5, sinkDup.Hazards.Length);
            var hitCovered = false;
            for (var i = 0; i < sinkDup.Hazards.Length; i++)
            {
                if (sinkDup.Hazards[i].SignedDistance(new Vector2(800.1f, -807.9f)) < 0f)
                    hitCovered = true;
            }
            Assert.True(hitCovered);

            // 44406 施法结束后清空 Duplicate 危险。
            var fDupEnd = BuildFrame(36_200L, playerId, new Vector3(800.1f, 0f, -807.9f),
                entities: [boss],
                events: [new CombatEvent(CombatEventKind.CastFinished, helperId, 44406u, 36_200L, 4, 3) { EffectPositionYalms = new Vector3(800f, 0f, -808f) }]);
            var sinkDupEnd = StepMultiBoss(script, tracker, in fDupEnd);
            Assert.Equal(0, sinkDupEnd.Hazards.Length);

            // 4. GaeaStream: 44372 生成 Rect(4, 12) 与 2 步前瞻，CastFinished 后沿朝向前进 4y。
            script.ResetRun();
            tracker.Reset();
            var gsHelper = MakeHelper(5010UL, 0x233Cu, new Vector3(776f, 0f, -800f), facing: MathF.PI * 0.5f,
                castActionId: 44372u, castRemainingMs: 4_000L, castLocation: new Vector3(776f, 0f, -800f), castRotation: MathF.PI * 0.5f);
            var fGs1 = BuildFrame(30_000L, playerId, new Vector3(782f, 0f, -800f),
                entities: [boss, gsHelper],
                events: [new CombatEvent(CombatEventKind.CastStarted, 5010UL, 44372u, 30_000L, 5, 1) { EffectPositionYalms = new Vector3(776f, 0f, -800f) }]);
            var sinkGs1 = StepMultiBoss(script, tracker, in fGs1);
            Assert.Single(sinkGs1.Hazards.ToArray());
            Assert.Equal(HazardKind.Rect, sinkGs1.Hazards[0].Kind);
            Assert.Equal(4f, sinkGs1.Hazards[0].Param1);
            Assert.Equal(12f, sinkGs1.Hazards[0].Param2);
            Assert.Equal(2, sinkGs1.FutureHazards.Length);
            Assert.InRange(sinkGs1.FutureHazards[0].Origin.X, 779.9f, 780.1f);

            var fGs2 = BuildFrame(34_000L, playerId, new Vector3(782f, 0f, -800f),
                entities: [boss, gsHelper],
                events: [new CombatEvent(CombatEventKind.CastFinished, 5010UL, 44372u, 34_000L, 6, 1) { EffectPositionYalms = new Vector3(776f, 0f, -800f) }]);
            var sinkGs2 = StepMultiBoss(script, tracker, in fGs2);
            Assert.Single(sinkGs2.Hazards.ToArray());
            Assert.InRange(sinkGs2.Hazards[0].Origin.X, 779.9f, 780.1f);
            Assert.Equal(44373u, sinkGs2.HazardMeta[0].ActionId);

            // 5. Sleepga: 44375 在 Boss 原位不发射假 R=6 圆，在落点 (pos!=bossPos && rot!=bossRot) 发射 Rect(70, 35)，44376 结束清空。
            script.ResetRun();
            tracker.Reset();
            var warpOrigin = MakeHelper(5020UL, 0x233Cu, new Vector3(800f, 0f, -800f), facing: 0f,
                castActionId: 44375u, castRemainingMs: 4_000L, castLocation: new Vector3(800f, 0f, -800f), castRotation: 0f);
            var warpDest = MakeHelper(5021UL, 0x233Cu, new Vector3(784f, 0f, -816f), facing: MathF.PI * 0.5f,
                castActionId: 44375u, castRemainingMs: 4_000L, castLocation: new Vector3(784f, 0f, -816f), castRotation: MathF.PI * 0.5f);
            var fSlp = BuildFrame(40_000L, playerId, new Vector3(800f, 0f, -800f),
                entities: [boss, warpOrigin, warpDest],
                events:
                [
                    new CombatEvent(CombatEventKind.CastStarted, 5020UL, 44375u, 40_000L, 7, 1) { EffectPositionYalms = new Vector3(800f, 0f, -800f) },
                    new CombatEvent(CombatEventKind.CastStarted, 5021UL, 44375u, 40_000L, 7, 2) { EffectPositionYalms = new Vector3(784f, 0f, -816f) }
                ]);
            var sinkSlp = StepMultiBoss(script, tracker, in fSlp);
            Assert.Single(sinkSlp.Hazards.ToArray());
            Assert.Equal(HazardKind.Rect, sinkSlp.Hazards[0].Kind);
            Assert.Equal(70f, sinkSlp.Hazards[0].Param1);
            Assert.Equal(35f, sinkSlp.Hazards[0].Param2);
            Assert.Equal(44376u, sinkSlp.HazardMeta[0].ActionId);

            var fSlpEnd = BuildFrame(50_500L, playerId, new Vector3(780f, 0f, -800f),
                entities: [boss],
                events: [new CombatEvent(CombatEventKind.CastFinished, bossId, 44376u, 50_500L, 8, 1)]);
            var sinkSlpEnd = StepMultiBoss(script, tracker, in fSlpEnd);
            Assert.Equal(0, sinkSlpEnd.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss4_Ealdnarche_OrbitalWind_VoidzoneClearsImmediatelyWhenRenderFlagsNonZero()
    {
        using var loaded = LoadA20Script(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            const ulong bossId = 5001UL;
            const ulong windId = 5030UL;
            const ulong inactiveWindId = 5031UL;

            var boss = MakeBoss(bossId, 0x460Fu, new Vector3(800f, 0f, -800f), facing: 0f);
            var windPos = new Vector3(796f, 0f, -804f);

            // 1. OrbitalWind (18747u) RenderFlags == 0 时发射 R=3 圆形地面危险区。
            var windActive = MakeHelper(windId, 18747u, windPos, renderFlags: 0);
            var fActive = BuildFrame(10_000L, playerId, new Vector3(805f, 0f, -800f), entities: [boss, windActive]);
            var sinkActive = StepMultiBoss(script, tracker, in fActive);
            Assert.Single(sinkActive.Hazards.ToArray());
            Assert.Equal(HazardKind.Circle, sinkActive.Hazards[0].Kind);
            Assert.Equal(3f, sinkActive.Hazards[0].Param1);
            Assert.True(sinkActive.Hazards[0].SignedDistance(new Vector2(796f, -804f)) < 0f);

            // 2. RenderFlags 变为非零（256）后立即清除危险区，不再残留。
            var windCleared = MakeHelper(windId, 18747u, windPos, renderFlags: 256);
            var fCleared = BuildFrame(10_500L, playerId, new Vector3(805f, 0f, -800f), entities: [boss, windCleared]);
            var sinkCleared = StepMultiBoss(script, tracker, in fCleared);
            Assert.Equal(0, sinkCleared.Hazards.Length);

            // 3. 初始 RenderFlags 非零的 18747u 实体不得发射危险区。
            var windBornHidden = MakeHelper(inactiveWindId, 18747u, new Vector3(808f, 0f, -796f), renderFlags: 256);
            var fHidden = BuildFrame(11_000L, playerId, new Vector3(805f, 0f, -800f), entities: [boss, windCleared, windBornHidden]);
            var sinkHidden = StepMultiBoss(script, tracker, in fHidden);
            Assert.Equal(0, sinkHidden.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Trash_A20KrakenModule_BindsAlkyoneus0x488BAndCoversLiveNorthZ()
    {
        using var loaded = LoadA20Script(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            const ulong alkyId = 6001UL;

            var alky = MakeBoss(alkyId, 0x488Bu, new Vector3(-848f, 0f, -878f));
            var frame = BuildFrame(10_000L, playerId, new Vector3(-850.4f, 0f, -883.3f), entities: [alky]);
            var sink = StepMultiBoss(script, tracker, in frame);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.True(sink.ArenaBounds.ContainsPlayer(new Vector2(-850.4f, -883.3f)));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Boss2_Ship1ApproachAndSurfaceMissile_StaysInsideShip1Arena()
    {
        using var loaded = LoadA20Script(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            const ulong omegaId = 3001UL;

            var omega = MakeBoss(omegaId, 0x4918u, new Vector3(800f, 380f, 810f));

            // 1. 复现 0005.jsonl：从一号飞艇入口间隙 X=775 靠近后再踏上一号飞艇 (787.534, 789.105)，绝不得被锁死到二号飞艇 (735, 800)。
            var fApproach = BuildFrame(1_000L, playerId, new Vector3(775f, 380f, 789f), entities: [omega]);
            var sinkApproach = StepMultiBoss(script, tracker, in fApproach);
            Assert.InRange(sinkApproach.ArenaBounds.Center.X, 799.9f, 800.1f);
            Assert.Equal(20f, sinkApproach.ArenaBounds.Param1);

            var fShip1 = BuildFrame(2_000L, playerId, new Vector3(787.534f, 380f, 789.105f), entities: [omega]);
            var sinkShip1 = StepMultiBoss(script, tracker, in fShip1);
            Assert.InRange(sinkShip1.ArenaBounds.Center.X, 799.9f, 800.1f);
            Assert.Equal(20f, sinkShip1.ArenaBounds.Param1);
            Assert.True(sinkShip1.ArenaBounds.ContainsPlayer(new Vector2(787.534f, 789.105f)));

            // 2. 即使先在二号飞艇 X=735 触发了 Ship2，回到一号飞艇 (stage=0) 时也必须自动恢复一号飞艇边界。
            var fOnShip2 = BuildFrame(3_000L, playerId, new Vector3(735f, 380f, 800f), entities: [omega]);
            var sinkOnShip2 = StepMultiBoss(script, tracker, in fOnShip2);
            Assert.InRange(sinkOnShip2.ArenaBounds.Center.X, 734.9f, 735.1f);

            var fBackShip1 = BuildFrame(4_000L, playerId, new Vector3(787.534f, 380f, 789.105f), entities: [omega]);
            var sinkBackShip1 = StepMultiBoss(script, tracker, in fBackShip1);
            Assert.InRange(sinkBackShip1.ArenaBounds.Center.X, 799.9f, 800.1f);
            Assert.Equal(20f, sinkBackShip1.ArenaBounds.Param1);

            // 3. 复现 0005.jsonl t=65753ms：东侧两发对地导弹 (810, 794) 与 (810, 806) 覆盖至东缘 X=820；
            // 有界 Ship1 场地生效时，求解器绝不得将 (814.533, 801.276) 的玩家推出东缘 X=820 摔死。
            var m1 = MakeHelper(3010UL, 0x233Cu, new Vector3(810f, 380f, 794f), facing: 0f,
                castActionId: 45174u, castRemainingMs: 1_500L, castLocation: new Vector3(810f, 380f, 794f), castRotation: 0f);
            var m2 = MakeHelper(3011UL, 0x233Cu, new Vector3(810f, 380f, 806f), facing: 0f,
                castActionId: 45174u, castRemainingMs: 1_500L, castLocation: new Vector3(810f, 380f, 806f), castRotation: 0f);
            var fMissile = BuildFrame(65_753L, playerId, new Vector3(814.533f, 380f, 801.276f),
                entities: [omega, m1, m2],
                events:
                [
                    new CombatEvent(CombatEventKind.CastStarted, 3010UL, 45174u, 65_753L, 10, 1) { EffectPositionYalms = new Vector3(810f, 380f, 794f) },
                    new CombatEvent(CombatEventKind.CastStarted, 3011UL, 45174u, 65_753L, 10, 2) { EffectPositionYalms = new Vector3(810f, 380f, 806f) }
                ]);
            var sinkMissile = StepMultiBoss(script, tracker, in fMissile);
            Assert.True(sinkMissile.HasArenaBounds);
            Assert.InRange(sinkMissile.ArenaBounds.Center.X, 799.9f, 800.1f);

            var solver = new HybridAvoidanceSolver();
            var workspace = new SolverWorkspace();
            var playerState = SolverPlayerState.Standing(new Vector2(814.533f, 801.276f));
            var domain = WalkableDomain.FromArena(sinkMissile.ArenaBounds);
            var result = solver.Solve(
                workspace,
                in domain,
                sinkMissile.Hazards,
                GoalSpec.None(),
                in playerState,
                nowSec: 65.753f,
                config: SolverConfig.CasterTurret);
            Assert.True(sinkMissile.ArenaBounds.ContainsPlayer(result.TargetPoint),
                $"Expected escape target inside Ship 1 arena, got ({result.TargetPoint.X:F2}, {result.TargetPoint.Y:F2})");
            Assert.True(result.TargetPoint.X <= 819.6f,
                $"Escape target must not walk off Ship 1 East edge (X=820), got X={result.TargetPoint.X:F2}");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public async Task Boss4_Ealdnarche_VisionsOfParadise_ObservedDuringOccupiedCutscene_AndNeverEntersMissingTileBeforeShift()
    {
        var tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t1304_eald_occ_{Guid.NewGuid():N}");
        try
        {
            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.ControlMovement = true;
            config.Mechanics.CustomDutiesDirectory = Path.Combine(FindRepoRoot(), "data", "packs", "_official");

            var dispatcher = new FrameworkDispatcher();
            dispatcher.MarkFrameworkThread();
            using var host = new EncounterHost(config, scriptCacheDirectoryOverride: tempCacheDir, frameworkDispatcher: dispatcher);
            host.PrewarmTerritoryAsync(TerritoryT1304);
            var prewarmTask = host.ActivePrewarmTaskForTest;
            Assert.NotNull(prewarmTask);
            await prewarmTask!.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            dispatcher.OnFrameworkUpdate();
            Assert.True(host.IsCustomScriptActive);

            var pipeline = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new MockMemApiData()));

            const ulong playerId = 1001UL;
            const ulong bossId = 5001UL;
            var boss = MakeBoss(bossId, 0x460Fu, new Vector3(800f, -900f, -800f), facing: 0f);
            var encounter = new EncounterSnapshot
            {
                TerritoryId = TerritoryT1304,
                DutyState = DutyState.InProgress,
                IsDutyStarted = true,
                InCombat = true,
                InBossBattle = true
            };

            // 1. 正常进战加载 A24EaldnarcheModule（全 9 砖完整）。
            var fInit = BuildFrame(150_000L, playerId, new Vector3(800f, -900f, -795f), entities: [boss]) with { Encounter = encounter };
            var snapInit = pipeline.EnsurePerceivedForFrame(in fInit);
            Assert.True(snapInit.IsFrameExecutable);
            Assert.Equal("A24EaldnarcheModule", host.ActiveModuleName);

            // 2. 复现 0009.jsonl t=174799 & t=182348：玩家处于过场击倒占用态（Status 2408 -> isOccupied=true）期间，
            //    MapEffect 0x24=0x00200040（进入 P2）与 0x1F=0x00040004（挖掉 5 号砖 (816, -800)）到达。
            //    管线必须保持 IsFrameExecutable=false（不移动），同时照常观测并更新脚本状态。
            var occupiedStatus = new[] { new StatusSnapshot(playerId, 2408u, bossId, 10_000, 1) };
            var fOcc1 = BuildFrame(174_799L, playerId, new Vector3(800f, -900f, -795f),
                entities: [boss],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00200040u, 174_799L, 1, 1, AuxiliaryValue: 0x24u)]) with
            {
                Encounter = encounter,
                Statuses = occupiedStatus
            };
            var snapOcc1 = pipeline.EnsurePerceivedForFrame(in fOcc1);
            Assert.False(snapOcc1.IsFrameExecutable);

            var fOcc2 = BuildFrame(182_348L, playerId, new Vector3(800f, -900f, -795f),
                entities: [boss],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00040004u, 182_348L, 2, 1, AuxiliaryValue: 0x1Fu)]) with
            {
                Encounter = encounter,
                Statuses = occupiedStatus
            };
            var snapOcc2 = pipeline.EnsurePerceivedForFrame(in fOcc2);
            Assert.False(snapOcc2.IsFrameExecutable);

            // 3. t=182873 解除过场占用后，5 号砖 (816, -800) 必须已作为洞口挖空（(809.33, -794.49) 不可行走）。
            var fResume = BuildFrame(182_873L, playerId, new Vector3(800f, -900f, -795f), entities: [boss]) with { Encounter = encounter };
            var snapResume = pipeline.EnsurePerceivedForFrame(in fResume);
            Assert.True(snapResume.IsFrameExecutable);
            Assert.Equal(ArenaBoundsKind.Composite, snapResume.Arena.Kind);
            Assert.False(snapResume.Arena.ContainsRawPoint(new Vector2(816f, -800f)));
            Assert.False(snapResume.Arena.ContainsPlayer(new Vector2(809.33f, -794.49f)));

            // 4. 复现 t=189744 + t=191049 + t=191142 乐园异象（44405）在 t=198878 地板转移之前的完整序列：
            //    0x33/0x2C=0x00020001（转移前预告，P2 必须忽略），随后 0x3C=0x00020001（7 号砖将消失）、
            //    0x3A=0x00080010（5 号砖十字）、0x2C=0x00080010（0 号砖十字）。
            var fPre = BuildFrame(189_744L, playerId, new Vector3(800f, -900f, -795f),
                entities: [boss],
                events:
                [
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 189_744L, 3, 1, AuxiliaryValue: 0x33u),
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 189_744L, 3, 2, AuxiliaryValue: 0x2Cu)
                ]) with { Encounter = encounter };
            pipeline.EnsurePerceivedForFrame(in fPre);

            var fVisions = BuildFrame(191_142L, playerId, new Vector3(800f, -900f, -795f),
                entities: [boss],
                events:
                [
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 191_049L, 4, 1, AuxiliaryValue: 0x3Cu),
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00080010u, 191_049L, 4, 2, AuxiliaryValue: 0x3Au),
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00080010u, 191_049L, 4, 3, AuxiliaryValue: 0x2Cu),
                    new CombatEvent(CombatEventKind.CastStarted, bossId, 44405u, 191_142L, 4, 4)
                ]) with { Encounter = encounter };
            var snapVisions = pipeline.EnsurePerceivedForFrame(in fVisions);

            // 6 号砖 (784, -784) 是真实安全格，绝不得被错误 P1 44408 覆盖；求解器在地板转移前绝不得走入缺失的 5 号砖洞口。
            var hazards = pipeline.BaseHazards;
            for (var i = 0; i < hazards.Length; i++)
            {
                Assert.True(hazards[i].SignedDistance(new Vector2(784f, -784f)) > 0f,
                    $"Safe tile 6 (784, -784) must not be covered by false P1 hazard #{i}");
            }

            var solver = new HybridAvoidanceSolver();
            var workspace = new SolverWorkspace();
            var playerState = SolverPlayerState.Standing(new Vector2(800f, -795f));
            var result = solver.Solve(
                workspace,
                snapVisions.Domain,
                hazards,
                GoalSpec.None(),
                in playerState,
                nowSec: 193.354f,
                config: SolverConfig.CasterTurret);
            Assert.True(snapVisions.Arena.ContainsPlayer(result.TargetPoint),
                $"Solver must stay on existing tiles before floor transfer; got ({result.TargetPoint.X:F2}, {result.TargetPoint.Y:F2})");
            Assert.False(result.TargetPoint.X >= 808f && result.TargetPoint.Y >= -808f && result.TargetPoint.Y <= -792f,
                $"Solver must NOT walk into missing Tile 5 hole before floor transfer; got ({result.TargetPoint.X:F2}, {result.TargetPoint.Y:F2})");
        }
        finally
        {
            TryDeleteTempDir(tempCacheDir);
        }
    }

    [Fact]
    public void Boss4_Ealdnarche_Duplicate_PromotesPhase2AndClearsBogusPreShiftEntriesWhen0x24Missed()
    {
        using var loaded = LoadA20Script(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong playerId = 1001UL;
            const ulong bossId = 5001UL;
            var boss = MakeBoss(bossId, 0x460Fu, new Vector3(800f, -900f, -800f), facing: 0f);

            // 未收到 0x24=0x00200040 时先收到 P2 转移前 0x33/0x2C=0x00020001。
            var fPre = BuildFrame(189_744L, playerId, new Vector3(800f, -900f, -795f),
                entities: [boss],
                events:
                [
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 189_744L, 1, 1, AuxiliaryValue: 0x33u),
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 189_744L, 1, 2, AuxiliaryValue: 0x2Cu)
                ]);
            StepMultiBoss(script, tracker, in fPre);

            // 随后收到 P2 专属索引 0x3C/0x3A 与 44405 乐园异象：必须自动升级为 P2 并清除错建的 P1 假危险，保留 6 号砖安全。
            var fShift = BuildFrame(191_142L, playerId, new Vector3(800f, -900f, -795f),
                entities: [boss],
                events:
                [
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 191_049L, 2, 1, AuxiliaryValue: 0x3Cu),
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00080010u, 191_049L, 2, 2, AuxiliaryValue: 0x3Au),
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00080010u, 191_049L, 2, 3, AuxiliaryValue: 0x2Cu),
                    new CombatEvent(CombatEventKind.CastStarted, bossId, 44405u, 191_142L, 2, 4)
                ]);
            var sink = StepMultiBoss(script, tracker, in fShift);
            Assert.True(sink.Hazards.Length > 0);
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                Assert.True(sink.Hazards[i].SignedDistance(new Vector2(784f, -784f)) > 0f,
                    $"Tile 6 (784, -784) must stay safe after phase-2 fallback promotion; hazard #{i}");
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
