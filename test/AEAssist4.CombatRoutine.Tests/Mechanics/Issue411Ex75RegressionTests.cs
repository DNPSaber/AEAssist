using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Issue #411 极恩欧（ex75 / Territory 1362）机工 D3 实战坐标复现回归测试：
/// 1. 混沌激流撞球（50006/50007）：game8 策略下仍按大球顺时针分配（0=T,1=H,2=近,3=远），且 StatusLose 2941 当帧立即解锁第二波慢球；
/// 2. 核心熔毁（50040/50041/50042）：解除烈焰锢后直穿未激活中心黄圈奔向八方点不反向绕大圈，且 P3 无之漩涡（50001）引爆后不残留幽灵圆；
/// 3. 无之追踪（49992/49993）：收到二段接力预告连线 Tether 405 后立即提交外圈前方预站位目标并在换人前 2.5s 预开疾跑。
/// </summary>
public sealed class Issue411Ex75RegressionTests
{
    private const uint OidEnuo = 0x4DC1u;
    private const uint OidVoidVacuum = 0x4DC4u;
    private const uint OidVoidSoakSmall = 0x4DC5u;
    private const uint OidVoidSoakLarge = 0x4DC6u;
    private const uint OidNaughtHuntChaser = 0x4EB5u;

    private const ulong MtId = 268538097UL;
    private const ulong StId = 268615539UL;
    private const ulong H1Id = 268586927UL;
    private const ulong H2Id = 268655215UL;
    private const ulong D1Id = 268696584UL;
    private const ulong D2Id = 268547980UL;
    private const ulong SelfD3Id = 268557189UL;
    private const ulong D4Id = 268536305UL;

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

    private static EncounterScriptLoadResult LoadEx75Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_ex75_i411_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var repoRoot = FindRepoRoot();
        var scriptPath = Path.Combine(repoRoot, "data", "packs", "_official", "duties", "ex75", "scripts", "Ex75EncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Ex75 script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);

        var catalog = new DutyDataCatalog();
        var report = catalog.LoadFromDirectory(Path.Combine(repoRoot, "data", "packs", "_official"));
        Assert.True(report.IsSuccess, string.Join(Environment.NewLine, report.Errors));
        Assert.True(catalog.TryGetByDutyKey("ex75", out var bundle));
        bundle.EnsureAssetsLoaded();
        if (loaded.Script is EncounterModule mod)
            mod.AttachExternalStrategyCatalog(bundle.Strategies, bundle.Waymarks);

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

    private static EncounterActor[] BuildD3Party(
        Vector2 selfD3Pos,
        Vector2 mtPos,
        Vector2 stPos,
        Vector2 h1Pos,
        Vector2 h2Pos,
        Vector2 d1Pos,
        Vector2 d2Pos,
        Vector2 d4Pos) =>
    [
        new EncounterActor { EntityId = MtId, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionYalms = new Vector3(mtPos.X, 0f, mtPos.Y) },
        new EncounterActor { EntityId = StId, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, PositionYalms = new Vector3(stPos.X, 0f, stPos.Y) },
        new EncounterActor { EntityId = H1Id, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, PositionYalms = new Vector3(h1Pos.X, 0f, h1Pos.Y) },
        new EncounterActor { EntityId = H2Id, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, PositionYalms = new Vector3(h2Pos.X, 0f, h2Pos.Y) },
        new EncounterActor { EntityId = D1Id, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, PositionYalms = new Vector3(d1Pos.X, 0f, d1Pos.Y) },
        new EncounterActor { EntityId = D2Id, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, PositionYalms = new Vector3(d2Pos.X, 0f, d2Pos.Y) },
        new EncounterActor { EntityId = SelfD3Id, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, IsLocalPlayer = true, PositionYalms = new Vector3(selfD3Pos.X, 0f, selfD3Pos.Y) },
        new EncounterActor { EntityId = D4Id, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, PositionYalms = new Vector3(d4Pos.X, 0f, d4Pos.Y) }
    ];

    private static SlotMemberState[] BuildSlotMembersForD3(EncounterActor[] party)
    {
        var members = new SlotMemberState[party.Length];
        var self = party[6];
        members[0] = new SlotMemberState
        {
            EntityId = self.EntityId,
            PartySlotIndex = self.PartySlot,
            PartyPosition = self.PartyPosition,
            Role = self.Role,
            PositionXZ = self.PosXZ,
            IsAlive = true,
            MoveSpeedYalmsPerSec = 6f,
            IsSelf = true
        };
        var outIdx = 1;
        for (var i = 0; i < party.Length; i++)
        {
            if (i == 6)
                continue;
            var p = party[i];
            members[outIdx++] = new SlotMemberState
            {
                EntityId = p.EntityId,
                PartySlotIndex = p.PartySlot,
                PartyPosition = p.PartyPosition,
                Role = p.Role,
                PositionXZ = p.PosXZ,
                IsAlive = true,
                MoveSpeedYalmsPerSec = 6f,
                IsSelf = false
            };
        }
        return members;
    }

    [Fact]
    public void I411_Orbs_Game8StrategyStillOrdersClockwiseAndUnlocksSlowOrbImmediatelyOnVulnLose()
    {
        // 复现 Fight 1 P1 撞球（1:29.384..1:39.901，game8 策略）：
        // 快球: Big=SE(114.1,114.1), W=H1+H2(80,100), NW=D1+D2(85.9,85.9), NE=D3+D4(114.1,85.9)
        // 慢球: Big=E(120,100), S=H1+H2(100,120), SW=D1+D2(85.9,114.1), N=D3+D4(100,80)
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "game8" });

            var boss = new EncounterActor { EntityId = 1073742884UL, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = BuildD3Party(
                selfD3Pos: new Vector2(101.3f, 105.6f),
                mtPos: new Vector2(106f, 106f),
                stPos: new Vector2(107f, 107f),
                h1Pos: new Vector2(92f, 100f),
                h2Pos: new Vector2(93f, 100f),
                d1Pos: new Vector2(94f, 94f),
                d2Pos: new Vector2(95f, 94f),
                d4Pos: new Vector2(106f, 94f));

            var orbFastBig = new EncounterActor { EntityId = 1073742988UL, DataId = OidVoidSoakLarge, PositionYalms = new Vector3(114.1f, 0f, 114.1f) }; // SE (0)
            var orbFastW = new EncounterActor { EntityId = 1073742983UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(80.0f, 0f, 100.0f) };    // W  (1)
            var orbFastNw = new EncounterActor { EntityId = 1073742984UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(85.9f, 0f, 85.9f) };    // NW (2)
            var orbFastNe = new EncounterActor { EntityId = 1073742986UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(114.1f, 0f, 85.9f) };   // NE (3 -> D3+D4)

            var orbSlowBig = new EncounterActor { EntityId = 1073742987UL, DataId = OidVoidSoakLarge, PositionYalms = new Vector3(120.0f, 0f, 100.0f) }; // E  (0)
            var orbSlowS = new EncounterActor { EntityId = 1073742981UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(100.0f, 0f, 120.0f) };   // S  (1)
            var orbSlowSw = new EncounterActor { EntityId = 1073742982UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(85.9f, 0f, 114.1f) };   // SW (2)
            var orbSlowN = new EncounterActor { EntityId = 1073742985UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(100.0f, 0f, 80.0f) };    // N  (3 -> D3+D4)

            EncounterActor[] allOrbs = [orbFastBig, orbFastW, orbFastNw, orbFastNe, orbSlowBig, orbSlowS, orbSlowSw, orbSlowN];
            foreach (var o in new[] { orbFastBig, orbFastW, orbFastNw, orbFastNe })
                module.DispatchTethered(in o, new ActorTetherEvent { TetherId = 407u, TargetEntityId = boss.EntityId }, 89.38f);
            foreach (var o in new[] { orbSlowBig, orbSlowS, orbSlowSw, orbSlowN })
                module.DispatchTethered(in o, new ActorTetherEvent { TetherId = 406u, TargetEntityId = boss.EntityId }, 89.38f);

            // 1. 快球：game8 下 D3 仍必须指向顺时针第 3 颗 NE (114.1, 85.9)，绝不能反向指向 W (80, 100)！
            var viewFast = new EncounterWorldView
            {
                NowSec = 89.40f,
                Player = party[6],
                PlayerSlot = 6,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [boss, .. party, .. allOrbs],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in viewFast);
            var sinkFast = new EncounterMechanicSink();
            sinkFast.BeginFrame(viewFast.NowSec);
            module.Emit(in viewFast, sinkFast);

            Assert.Equal(1, sinkFast.SlotAssignments.Length);
            var fastAssign = sinkFast.SlotAssignments[0];
            Assert.True(fastAssign.ResolveAtSec >= viewFast.NowSec + 6.0f,
                $"Orb soak ResolveAtSec must reflect real travel ETA (>= now+6s), not fake 2.0s panic deadline; got {fastAssign.ResolveAtSec - viewFast.NowSec:F2}s.");
            // D4 尚在 (106,94)（距 NE 球 11.45y）-> 必须先在 NE 球内侧 4y 安全候点 (111.3, 88.7) 等待队友，不直接撞球也不反向选 W！
            var expectedStageNe = new Vector2(114.1f, 85.9f) - (Vector2.Normalize(new Vector2(14.1f, -14.1f)) * 4.0f);
            Assert.True(Vector2.Distance(expectedStageNe, fastAssign.Slots[0].AnchorXZ) < 0.25f,
                $"Under game8 with partner D4 still far away, D3 fast orb must stage 4y inward on CW order 3 NE ray ({expectedStageNe}), got {fastAssign.Slots[0].AnchorXZ}.");
            Assert.True(Vector2.Distance(new Vector2(114.1f, 85.9f), fastAssign.Slots[0].AnchorXZ) >= 3.8f,
                "Staging anchor must stay outside solo contact trigger radius.");
            Assert.Contains(sinkFast.Hazards.ToArray(), h => h.Id >= 50106u && h.Id < 50114u && Vector2.Distance(h.Origin, new Vector2(114.1f, 85.9f)) < 0.2f);

            // D4 到达 NE 候点后，D3 立即切换至精确 NE 球心 (114.1, 85.9) 与队友一起撞球！
            var partyD4Ready = (EncounterActor[])party.Clone();
            partyD4Ready[6] = party[6] with { PositionYalms = new Vector3(expectedStageNe.X, 0f, expectedStageNe.Y) };
            partyD4Ready[7] = party[7] with { PositionYalms = new Vector3(111.6f, 0f, 88.4f) };
            var viewD4Ready = viewFast with { NowSec = 91.50f, Player = partyD4Ready[6], Party = partyD4Ready, Actors = [boss, .. partyD4Ready, .. allOrbs] };
            module.Update(in viewD4Ready);
            var sinkD4Ready = new EncounterMechanicSink();
            sinkD4Ready.BeginFrame(viewD4Ready.NowSec);
            module.Emit(in viewD4Ready, sinkD4Ready);
            Assert.Equal(1, sinkD4Ready.SlotAssignments.Length);
            Assert.True(Vector2.Distance(new Vector2(114.1f, 85.9f), sinkD4Ready.SlotAssignments[0].Slots[0].AnchorXZ) < 0.2f,
                $"Once partner D4 arrives, D3 must commit directly into NE orb (114.1,85.9); got {sinkD4Ready.SlotAssignments[0].Slots[0].AnchorXZ}.");
            Assert.DoesNotContain(sinkD4Ready.Hazards.ToArray(), h => h.Id >= 50106u && h.Id < 50114u);

            // 2. 快球 NE 爆炸获得 5s 易伤 (2941)，并在 99.88s 仅剩 0.02s -> 99.90s StatusLose 到达当帧必须立即解锁慢球 N (100,80)！
            var d3AtNe = party[6] with { PositionYalms = new Vector3(108.8f, 0f, 91.8f) };
            var partyAtNe = (EncounterActor[])party.Clone();
            partyAtNe[6] = d3AtNe;
            var viewPrePop = viewFast with { NowSec = 94.90f, Player = d3AtNe, Party = partyAtNe };
            module.Update(in viewPrePop);
            module.DispatchEventCast(in orbFastNe, new ActorCastInfo { ActionId = 50006u, HasLocation = true, LocationXZ = new Vector2(108.8f, 91.2f) }, 94.93f);
            module.DispatchStatusGain(in d3AtNe, new ActorStatusEvent { StatusId = 2941u, RemainingSec = 4.95f }, 94.95f);

            // 99.88s 易伤尚余 0.02s 时仍在持续（不提前撞球），且不得把过期时间虚抬 +0.25s。
            var viewNearExpiry = viewPrePop with
            {
                NowSec = 99.88f,
                Statuses = [new EncounterStatus { TargetEntityId = SelfD3Id, StatusId = 2941u, SourceEntityId = orbFastNe.EntityId, RemainingSec = 0.02f }]
            };
            module.Update(in viewNearExpiry);
            var sinkNearExpiry = new EncounterMechanicSink();
            sinkNearExpiry.BeginFrame(viewNearExpiry.NowSec);
            module.Emit(in viewNearExpiry, sinkNearExpiry);
            Assert.Equal(0, sinkNearExpiry.SlotAssignments.Length);

            // 99.90s 收到 StatusLose 2941：当帧立即解锁并指向慢球 N (100, 80)（绝非 S (100, 120) 且零 0.5s 拖延）！
            module.DispatchStatusLose(in d3AtNe, new ActorStatusEvent { StatusId = 2941u }, 99.90f);
            var viewUnlocked = viewPrePop with { NowSec = 99.91f, Statuses = ReadOnlySpan<EncounterStatus>.Empty };
            module.Update(in viewUnlocked);
            var sinkUnlocked = new EncounterMechanicSink();
            sinkUnlocked.BeginFrame(viewUnlocked.NowSec);
            module.Emit(in viewUnlocked, sinkUnlocked);

            Assert.Equal(1, sinkUnlocked.SlotAssignments.Length);
            var expectedSlowStageN = new Vector2(100.0f, 84.0f); // D4 仍在 (106,94) 未到位 -> 北球内侧 4y 等待
            Assert.True(Vector2.Distance(expectedSlowStageN, sinkUnlocked.SlotAssignments[0].Slots[0].AnchorXZ) < 0.25f,
                $"D3 slow orb must unlock immediately on StatusLose and stage on N ray (100,84) waiting for D4, got {sinkUnlocked.SlotAssignments[0].Slots[0].AnchorXZ}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void I411_Meltdown_P1AndP3ExitDirectlyToNwClockSpotWithoutDetourAndClearDetonatedVacuums()
    {
        // 复现 Fight 1 P3 核心熔毁（6:06.072..6:13.30）：
        // 1. 8 个无之漩涡（50001）在 6:12.183 引爆后，即使实体仍以 RenderFlags=0 滞留至 6:13.6，也不得再发幽灵漩涡圈；
        // 2. 6:13.135 烈焰锢（4562）解除后，玩家从偏移东侧 (103.8, 98.3) 出发，求解器应直线穿出未激活黄圈奔向 D3 西北八方 (91.9, 91.9)，绝不反向往东 (109.8, 97.5) 绕大圈！
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 1073742884UL, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = BuildD3Party(
                selfD3Pos: new Vector2(103.8f, 98.3f),
                mtPos: new Vector2(104.6f, 101.9f),
                stPos: new Vector2(103.1f, 101.8f),
                h1Pos: new Vector2(101.6f, 95.8f),
                h2Pos: new Vector2(101.2f, 103.4f),
                d1Pos: new Vector2(104.4f, 101.6f),
                d2Pos: new Vector2(103.7f, 101.8f),
                d4Pos: new Vector2(102.1f, 98.0f));

            // 8 个 P3 无之漩涡实体在 372.18s 引爆但仍滞留场上（RenderFlags == 0）。
            Vector2[] vacCoords =
            [
                new(93.1f, 83.4f), new(89.6f, 93.4f), new(93.7f, 100.3f), new(93.4f, 110.4f),
                new(106.9f, 116.6f), new(110.4f, 106.6f), new(116.6f, 93.1f), new(106.6f, 89.6f)
            ];
            var vacActors = new EncounterActor[8];
            for (var i = 0; i < 8; i++)
            {
                vacActors[i] = new EncounterActor
                {
                    EntityId = 1073743379UL + (ulong)i,
                    DataId = OidVoidVacuum,
                    RenderFlags = 0u,
                    EventState = 0,
                    PositionYalms = new Vector3(vacCoords[i].X, 0f, vacCoords[i].Y)
                };
                module.DispatchCastStarted(in vacActors[i], new ActorCastInfo
                {
                    ActionId = 50001u,
                    HasLocation = true,
                    LocationXZ = vacCoords[i],
                    EndSec = 371.86f
                }, 370.66f);
            }

            // 371.12s 核心熔毁 8 黄圈 (50041, dur=4.2s -> 375.32s) + 8 分散 (50042, dur=5.2s -> 376.32s) + 烈焰锢 (4562)。
            Vector2[] puddleCoords =
            [
                new(101.9f, 96.9f), new(103.8f, 98.3f), new(104.8f, 102.0f), new(104.6f, 101.9f),
                new(101.6f, 95.8f), new(104.4f, 101.6f), new(101.2f, 103.4f), new(103.1f, 101.8f)
            ];
            var helpers = new EncounterActor[16];
            for (var i = 0; i < 8; i++)
            {
                helpers[i] = new EncounterActor { EntityId = 1073742897UL + (ulong)i, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 100f) };
                module.DispatchCastStarted(in helpers[i], new ActorCastInfo
                {
                    ActionId = 50041u,
                    HasLocation = true,
                    LocationXZ = puddleCoords[i],
                    EndSec = 375.32f
                }, 371.12f);

                helpers[8 + i] = new EncounterActor { EntityId = 1073742889UL + (ulong)i, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 100f) };
                module.DispatchCastStarted(in helpers[8 + i], new ActorCastInfo
                {
                    ActionId = 50042u,
                    TargetEntityId = party[i].EntityId,
                    HasLocation = true,
                    LocationXZ = party[i].PosXZ,
                    EndSec = 376.32f
                }, 371.12f);
            }
            var status4562 = new ActorStatusEvent { StatusId = 4562u, RemainingSec = 2.0f };
            module.DispatchStatusGain(in party[6], in status4562, 371.20f);

            // 372.18s 所有 8 个 50001 引爆结束。
            for (var i = 0; i < 8; i++)
            {
                module.DispatchEventCast(in vacActors[i], new ActorCastInfo { ActionId = 50001u, HasLocation = true, LocationXZ = vacCoords[i] }, 372.18f);
                module.DispatchCastFinished(in vacActors[i], new ActorCastInfo { ActionId = 50001u, HasLocation = true, LocationXZ = vacCoords[i] }, 372.20f);
            }

            // 373.14s 烈焰锢解除；验证 373.30s 帧：0 个幽灵漩涡（仅 16 个熔毁圆），且 HybridAvoidanceSolver 直线朝 NW (91.9, 91.9) 前进不绕东！
            module.DispatchStatusLose(in party[6], in status4562, 373.14f);
            var view = new EncounterWorldView
            {
                NowSec = 373.30f,
                Player = party[6],
                PlayerSlot = 6,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [boss, .. party, .. vacActors, .. helpers],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in view);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(view.NowSec);
            module.Emit(in view, sink);

            // 仅应有 16 个熔毁圆（r=5f），绝不能出现任何 7f 的已引爆幽灵漩涡！
            Assert.Equal(16, sink.Hazards.Length);
            Assert.DoesNotContain(sink.Hazards.ToArray(), h => h.Param1 > 5.5f);
            Assert.Equal(1, sink.SlotAssignments.Length);

            var slotSolver = new CombinatorialSlotSolver();
            var slotResult = slotSolver.Solve(in sink.SlotAssignments[0], DutyStrategyRuntime.Default, BuildSlotMembersForD3(party), view.NowSec);
            Assert.True(slotResult.SelfSlotIndex >= 0);
            Assert.True(slotResult.SelfAnchorXZ.X < 93f && slotResult.SelfAnchorXZ.Y < 93f,
                $"D3 clock spot must be NW ~(91.9,91.9), got {slotResult.SelfAnchorXZ}.");

            // 过滤掉本机自己的 SelfOwnedDynamic 50042，保留 8 个 50041 黄圈 + 7 个队友 50042 分散，交给 HybridAvoidanceSolver 实算路径！
            var activeHazards = sink.Hazards.ToArray()
                .Where(h => h.Certainty != HazardCertainty.SelfOwnedDynamic)
                .ToArray();
            var goal = GoalSpec.CreateSoakDisk(slotResult.SelfAnchorXZ, effectiveRadiusYalms: 1.8f, soakWeight: 8.0f) with { DeadlineSec = 376.62f };
            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f));
            var playerState = new SolverPlayerState
            {
                Position = party[6].PosXZ,
                MoveSpeedYalmsPerSec = 6.0f
            };
            var res = solver.Solve(ws, in domain, activeHazards, in goal, in playerState, view.NowSec, SolverConfig.Default);

            Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
            Assert.True(res.NeedsMove);
            Assert.True(res.NextWaypoint.X < party[6].PosXZ.X - 3.0f && res.NextWaypoint.Y < party[6].PosXZ.Y - 2.0f,
                $"Meltdown exit must head directly WNW toward NW clock spot (91.9,91.9), NOT detour East; player={party[6].PosXZ}, nextWp={res.NextWaypoint}, target={res.TargetPoint}, tier={res.Tier}.");
            Assert.True(Vector2.Distance(res.TargetPoint, slotResult.SelfAnchorXZ) <= 2.2f,
                $"Meltdown solver target should land on NW clock spot {slotResult.SelfAnchorXZ}, got {res.TargetPoint} (tier={res.Tier}).");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void I411_NaughtHunts_Tether405PrePositionsReceiverAheadOfKiterAndPreArmsSprintBeforeHandoff()
    {
        // 复现 Fight 1 P4 无之追踪 #1（7:16.208..7:31.327）：
        // 7:16.21 chaser 1073743474 追 D2 (268547980)；
        // 7:25.76 Tether 405 从 D2 连向玩家 D3 (268557189)（提前 5.56s 预告接力！）；
        // 7:31.33 Tether 404 正式换人追 D3。
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "game8" });

            var chaser = new EncounterActor { EntityId = 1073743474UL, DataId = OidNaughtHuntChaser, PositionYalms = new Vector3(117f, 0f, 100f) };
            var d2Initial = new EncounterActor { EntityId = D2Id, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, PositionYalms = new Vector3(103.9f, 0f, 102.2f) };
            var selfD3 = new EncounterActor { EntityId = SelfD3Id, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, IsLocalPlayer = true, PositionYalms = new Vector3(100.0f, 0f, 97.0f) };

            module.DispatchTethered(in chaser, new ActorTetherEvent { TetherId = 404u, TargetEntityId = D2Id }, 436.21f);
            module.DispatchCastStarted(in chaser, new ActorCastInfo { ActionId = 48475u, HasLocation = true, LocationXZ = new Vector2(117f, 100f), EndSec = 442.23f }, 436.30f);
            module.DispatchCastFinished(in chaser, new ActorCastInfo { ActionId = 48475u }, 442.25f);

            // 7:25.76 (445.76s): chaser 在 SE (107.1, 106.6)，D2 顺时针跑到 SSW (95.6, 114.7)，Tether 405 连向 D3！
            module.DispatchEventCast(in chaser, new ActorCastInfo { ActionId = 49993u, HasLocation = true, LocationXZ = new Vector2(107.1f, 106.6f) }, 445.76f);
            var d2At405 = d2Initial with { PositionYalms = new Vector3(95.6f, 0f, 114.7f) };
            var chaserAt405 = chaser with { PositionYalms = new Vector3(107.1f, 0f, 106.6f) };
            module.DispatchTethered(in d2At405, new ActorTetherEvent { TetherId = 405u, TargetEntityId = SelfD3Id }, 445.76f);

            var viewEarly = new EncounterWorldView
            {
                NowSec = 445.85f,
                Player = selfD3,
                PlayerSlot = 6,
                Party = [d2At405, selfD3],
                Actors = [chaserAt405, d2At405, selfD3],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in viewEarly);
            var sinkEarly = new EncounterMechanicSink();
            sinkEarly.BeginFrame(viewEarly.NowSec);
            module.Emit(in viewEarly, sinkEarly);

            // 1. 收到 Tether 405 当刻（距换人 ~5.5s）就必须立刻发射强制外圈预站位目标（在 D2 顺时针前方 WSW 外圈 r≈17y），且远离球 >= 12y。
            Assert.True(sinkEarly.HasGoal && sinkEarly.GoalIsMandatory,
                "Receiving Tether 405 must immediately emit a mandatory perimeter pre-position goal instead of waiting for Tether 404.");
            var earlyTarget = sinkEarly.Goal.TargetPosition;
            var earlyRadius = Vector2.Distance(earlyTarget, new Vector2(100f, 100f));
            Assert.InRange(earlyRadius, 15.5f, 18.5f);
            Assert.True(earlyTarget.X < 92f, $"CW ahead of D2 at SSW (95.6,114.7) must be on West outer rim (X<92), got {earlyTarget}.");
            Assert.True(Vector2.Distance(earlyTarget, new Vector2(107.1f, 106.6f)) >= 12f,
                $"Handoff pre-pos {earlyTarget} must stay safely clear of active chaser at (107.1,106.6).");
            Assert.False(sinkEarly.WantSprint, "Should not burn Sprint 5.5s before handoff.");

            // 2. 7:29.50 (449.50s，距预计换人 451.36s 仅 1.86s)：D2 跑到 W (87.5, 102)，球在 SW (90.7, 106.3) -> 预站位随之前移至 NW 外圈并预开疾跑！
            module.DispatchEventCast(in chaser, new ActorCastInfo { ActionId = 49993u, HasLocation = true, LocationXZ = new Vector2(90.7f, 106.3f) }, 449.45f);
            var d2NearHandoff = d2Initial with { PositionYalms = new Vector3(87.5f, 0f, 102.0f) };
            var chaserNearHandoff = chaser with { PositionYalms = new Vector3(90.7f, 0f, 106.3f) };
            var viewPreSprint = viewEarly with { NowSec = 449.50f, Party = [d2NearHandoff, selfD3], Actors = [chaserNearHandoff, d2NearHandoff, selfD3] };
            module.Update(in viewPreSprint);
            var sinkPreSprint = new EncounterMechanicSink();
            sinkPreSprint.BeginFrame(viewPreSprint.NowSec);
            module.Emit(in viewPreSprint, sinkPreSprint);

            Assert.True(sinkPreSprint.HasGoal && sinkPreSprint.GoalIsMandatory);
            Assert.True(sinkPreSprint.Goal.TargetPosition.X < 94f && sinkPreSprint.Goal.TargetPosition.Y < 96f,
                $"Near handoff, CW pre-pos ahead of D2 at W (87.5,102) must advance to NW outer rim, got {sinkPreSprint.Goal.TargetPosition}.");
            Assert.True(sinkPreSprint.WantSprint, "Within 2.5s of Tether 405 handoff, receiver must pre-arm Sprint.");

            // 3. 7:31.33 (451.33s)：Tether 404 正式转交 D3（此时距球 16.8y、领先 61.6°），应贴外圈 r=18.4y 控速等待而不滥交疾跑；
            //    当球贴近到 <= 11.5y 时再沿 r=18.4y 顺时针小步前移并开启疾跑。
            var d3Ready = selfD3 with { PositionYalms = new Vector3(92.8f, 0f, 84.6f) };
            var chaserHandoff = chaser with { PositionYalms = new Vector3(88.0f, 0f, 100.7f) };
            module.DispatchTethered(in chaserHandoff, new ActorTetherEvent { TetherId = 404u, TargetEntityId = SelfD3Id }, 451.33f);
            var viewActive = viewEarly with { NowSec = 451.35f, Player = d3Ready, Party = [d2NearHandoff, d3Ready], Actors = [chaserHandoff, d2NearHandoff, d3Ready] };
            module.Update(in viewActive);
            var sinkActive = new EncounterMechanicSink();
            sinkActive.BeginFrame(viewActive.NowSec);
            module.Emit(in viewActive, sinkActive);

            Assert.True(sinkActive.HasGoal && sinkActive.GoalIsMandatory);
            Assert.False(sinkActive.WantSprint, "Should not burn Sprint when already safely 16.8y ahead of orb on outer rim.");
            Assert.InRange(Vector2.Distance(sinkActive.Goal.TargetPosition, new Vector2(100f, 100f)), 18.0f, 18.8f);

            // 球追近到 NW (88.5, 92.5)（距玩家 9.0y < 11.5y）-> 立即开启疾跑并沿 r=18.4y 顺时针小步（<=22°）前移，绝不横切内圈。
            module.DispatchEventCast(in chaser, new ActorCastInfo { ActionId = 49993u, HasLocation = true, LocationXZ = new Vector2(88.5f, 92.5f) }, 452.70f);
            var chaserClose = chaser with { PositionYalms = new Vector3(88.5f, 0f, 92.5f) };
            var viewClose = viewEarly with { NowSec = 452.75f, Player = d3Ready, Party = [d2NearHandoff, d3Ready], Actors = [chaserClose, d2NearHandoff, d3Ready] };
            module.Update(in viewClose);
            var sinkClose = new EncounterMechanicSink();
            sinkClose.BeginFrame(viewClose.NowSec);
            module.Emit(in viewClose, sinkClose);

            Assert.True(sinkClose.HasGoal && sinkClose.GoalIsMandatory);
            Assert.True(sinkClose.WantSprint, "When chaser closes within 11.5y, Sprint must activate.");
            Assert.InRange(Vector2.Distance(sinkClose.Goal.TargetPosition, new Vector2(100f, 100f)), 18.0f, 18.8f);
            Assert.True(sinkClose.Goal.TargetPosition.X > d3Ready.PosXZ.X,
                $"When orb closes in at NNW (92.8,84.6), CW kite target must advance Eastward along outer rim, got {sinkClose.Goal.TargetPosition}.");
            Assert.True(Vector2.Distance(sinkClose.Goal.TargetPosition, d3Ready.PosXZ) <= 8.5f,
                $"Single rim arc step must stay short (<=22 deg ≈ 7y) so chords never cut toward center; got dist={Vector2.Distance(sinkClose.Goal.TargetPosition, d3Ready.PosXZ):F2}y.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
