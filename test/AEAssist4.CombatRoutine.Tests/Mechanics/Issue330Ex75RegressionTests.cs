using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Issue #330 极恩欧（ex75 / Territory 1362）黑魔 D4 实战坐标复现回归测试：
/// 覆盖 50033/50032 集束/分散分摊扇形、HM701 双奶分摊轻小队绑定、50013 分批头标宽限与 50038 四向引导、
/// 50006 接球时钟偏好、50040/50041/50042 中心截止时限与停手后八方分散，以及 49992/48475/49993 十二连追踪地火。
/// </summary>
public sealed class Issue330Ex75RegressionTests
{
    private const uint OidEnuo = 0x4DC1u;
    private const uint OidVoidSoakSmall = 0x4DC5u;
    private const uint OidVoidSoakLarge = 0x4DC6u;
    private const uint OidLoomingShadow = 0x4DC7u;
    private const uint OidNaughtHuntChaser = 0x4EB5u;

    private const ulong SelfId = 268566687UL; // BLM / D4 (LP2)
    private const ulong MtId = 268608617UL;   // MT (LP1)
    private const ulong StId = 268718573UL;   // PLD / ST (LP2)
    private const ulong WhmId = 268542412UL;  // WHM / H1 (LP1)
    private const ulong SgeId = 268537069UL;  // SGE / H2 (LP2)
    private const ulong SamId = 268539130UL;  // SAM / D1 (LP1)
    private const ulong RprId = 268546740UL;  // RPR / D2 (LP2)
    private const ulong MchId = 268546004UL;  // MCH / D3 (LP1)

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_ex75_i330_{Guid.NewGuid():N}");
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

    private static EncounterActor[] BuildIssue330Party(
        Vector2 selfPos,
        Vector2 mtPos,
        Vector2 stPos,
        Vector2 h1Pos,
        Vector2 h2Pos,
        Vector2 d1Pos,
        Vector2 d2Pos,
        Vector2 d3Pos) =>
    [
        new EncounterActor { EntityId = MtId, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionYalms = new Vector3(mtPos.X, 0f, mtPos.Y) },
        new EncounterActor { EntityId = StId, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, PositionYalms = new Vector3(stPos.X, 0f, stPos.Y) },
        new EncounterActor { EntityId = WhmId, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, PositionYalms = new Vector3(h1Pos.X, 0f, h1Pos.Y) },
        new EncounterActor { EntityId = SgeId, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, PositionYalms = new Vector3(h2Pos.X, 0f, h2Pos.Y) },
        new EncounterActor { EntityId = SamId, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, PositionYalms = new Vector3(d1Pos.X, 0f, d1Pos.Y) },
        new EncounterActor { EntityId = RprId, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, PositionYalms = new Vector3(d2Pos.X, 0f, d2Pos.Y) },
        new EncounterActor { EntityId = MchId, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, PositionYalms = new Vector3(d3Pos.X, 0f, d3Pos.Y) },
        new EncounterActor { EntityId = SelfId, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, IsLocalPlayer = true, PositionYalms = new Vector3(selfPos.X, 0f, selfPos.Y) }
    ];

    private static SlotMemberState[] BuildSlotMembers(EncounterActor[] party)
    {
        var members = new SlotMemberState[party.Length];
        // 将本机玩家放在索引 0，与 CombatObjectiveBuilder.FillSlotMembers 顺序对齐。
        var self = party[7];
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
        for (var i = 0; i < 7; i++)
        {
            var p = party[i];
            members[i + 1] = new SlotMemberState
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
    public void Ex75DenseAndAiryEmptiness_D4StacksAtFixedEastAndNeAndAvoidsOppositeCones()
    {
        // 复现 F1_0002 00:52.396 集束波动（50033）：D4 归属 2 组固定东侧 (106,100)，避让西侧扇形；
        // 50032 扩散波动（2+2+2+2）：D4 归属 H2+D4 固定东北 (104.24,95.76)，避让 NW/SE/SW 三向扇形。
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 1073773003UL, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = BuildIssue330Party(
                selfPos: new Vector2(107.9f, 93.8f),
                mtPos: new Vector2(99.8f, 91.1f),
                stPos: new Vector2(101.1f, 113.0f),
                h1Pos: new Vector2(87.3f, 100.5f),
                h2Pos: new Vector2(108.1f, 98.8f),
                d1Pos: new Vector2(96.2f, 103.7f),
                d2Pos: new Vector2(104.5f, 103.8f),
                d3Pos: new Vector2(89.6f, 88.9f));

            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 50033u, EndSec = 57.1f }, 52.4f);
            var view = new EncounterWorldView
            {
                NowSec = 52.45f,
                Player = party[7],
                PlayerSlot = 7,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [boss, .. party],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in view);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(view.NowSec);
            module.Emit(in view, sink);

            Assert.True(sink.HasGoal, "Dense Emptiness must emit a mandatory fixed East stack goal for D4.");
            Assert.True(sink.GoalIsMandatory);
            Assert.True(Vector2.Distance(new Vector2(106.0f, 100.0f), sink.Goal.TargetPosition) < 0.1f);

            // 仅避让对方（西侧）扇形，绝不把自身东侧分摊位判成危险区。
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.True(sink.Hazards[0].SignedDistance(new Vector2(106.0f, 100.0f)) > 0f);
            Assert.True(sink.Hazards[0].SignedDistance(new Vector2(94.0f, 100.0f)) < 0f);

            // 50032 扩散波动（2+2+2+2 固定搭档分摊）：D4 绑定 NE (H2+D4)，仅避让 NW/SE/SW 三个扇形。
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 50035u }, 57.3f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 50032u, EndSec = 105.0f }, 100.0f);
            var viewAiry = view with { NowSec = 100.1f };
            module.Update(in viewAiry);
            var sinkAiry = new EncounterMechanicSink();
            sinkAiry.BeginFrame(viewAiry.NowSec);
            module.Emit(in viewAiry, sinkAiry);

            Assert.True(sinkAiry.HasGoal);
            Assert.True(sinkAiry.Goal.TargetPosition.X > 103.5f && sinkAiry.Goal.TargetPosition.Y < 96.5f,
                $"D4 Airy Emptiness goal must be fixed NE ~(104.24,95.76), got {sinkAiry.Goal.TargetPosition}.");
            Assert.Equal(3, sinkAiry.Hazards.Length);
            for (var i = 0; i < sinkAiry.Hazards.Length; i++)
                Assert.True(sinkAiry.Hazards[i].SignedDistance(sinkAiry.Goal.TargetPosition) > 0f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75NaughtGrows_HM701_DoubleWildChargeBindsD4ToH2LightParty()
    {
        // 复现 F2_0001 00:21.161 HM701 双奶直线分摊：即使 D4 更靠近 WHM(H1)，也必须绑定 SGE(H2) 轻小队 2 组。
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 1073772853UL, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = BuildIssue330Party(
                selfPos: new Vector2(104.0f, 95.2f), // 故意紧贴 WHM(H1)
                mtPos: new Vector2(96.0f, 95.5f),
                stPos: new Vector2(97.0f, 96.0f),
                h1Pos: new Vector2(104.8f, 95.0f),
                h2Pos: new Vector2(95.8f, 95.5f),
                d1Pos: new Vector2(104.2f, 96.0f),
                d2Pos: new Vector2(96.2f, 96.0f),
                d3Pos: new Vector2(104.5f, 95.2f));

            module.DispatchEventIcon(in boss, 701u, WhmId, 21.161f);
            var view = new EncounterWorldView
            {
                NowSec = 21.2f,
                Player = party[7],
                PlayerSlot = 7,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [boss, .. party],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in view);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(view.NowSec);
            module.Emit(in view, sink);

            Assert.Equal(1, sink.SlotAssignments.Length);
            var spec = sink.SlotAssignments[0];
            Assert.Equal(SlotAssignmentMode.RoleBalancedPairStack, spec.Mode);
            Assert.Equal((byte)2, spec.SlotCount);
            // 两位治疗自身必须从 AllowedPartyMask 中剔除。
            Assert.False(spec.AllowedPartyMask.Has(2));
            Assert.False(spec.AllowedPartyMask.Has(3));
            Assert.Equal(ChoreographyParsing.Group1Mask, spec.Slots[0].AllowedPositions);
            Assert.Equal(ChoreographyParsing.Group2Mask, spec.Slots[1].AllowedPositions);

            // H1 对侧直线分摊同时提交为避让危险区。
            Assert.Single(sink.Hazards.ToArray(), h => h.Kind == HazardKind.Rect && h.OwnerEntityId == WhmId);

            // 求解器必须把 D4 分配到 H2 所在槽位（X < 100），绝不分配到 H1（X > 100）。
            var solver = new CombinatorialSlotSolver();
            var res = solver.Solve(in spec, DutyStrategyRuntime.Default, BuildSlotMembers(party), view.NowSec);
            Assert.True(res.SelfSlotIndex >= 0);
            Assert.True(res.SelfAnchorXZ.X < 100f, $"D4 must stack with H2 (West X<100), got {res.SelfAnchorXZ}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75EmptyShadowTowers_PartialBatchDefersUntilFourIconsAndAssignsD4ToEastTower()
    {
        // 复现 F2_0001 02:56.954 四塔（NW/SW/SE/ESE）与分批到达的 HM721：
        // 1..3 个头标到达时仍在 0.25s 宽限期内继续等待；4 个头标齐备后 D4 分配东侧 ESE 塔而非 42.4y 外的 NW 塔。
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var shadow = new EncounterActor { EntityId = 1073773072UL, DataId = OidLoomingShadow, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = BuildIssue330Party(
                selfPos: new Vector2(110.0f, 106.0f),
                mtPos: new Vector2(96.0f, 95.0f),
                stPos: new Vector2(104.0f, 95.0f),
                h1Pos: new Vector2(95.0f, 105.0f),
                h2Pos: new Vector2(105.0f, 105.0f),
                d1Pos: new Vector2(90.0f, 108.0f),
                d2Pos: new Vector2(108.0f, 112.0f),
                d3Pos: new Vector2(88.0f, 94.0f));

            var towerCoords = new[]
            {
                new Vector2(76.9f, 90.4f),   // NW
                new Vector2(76.9f, 109.6f),  // SW
                new Vector2(109.6f, 123.1f), // SE
                new Vector2(123.1f, 109.6f)  // ESE
            };
            var towerCasters = new EncounterActor[4];
            for (var i = 0; i < 4; i++)
            {
                towerCasters[i] = new EncounterActor { EntityId = 3000UL + (ulong)i, DataId = 9020u, PositionYalms = new Vector3(towerCoords[i].X, 0f, towerCoords[i].Y) };
                module.DispatchCastStarted(in towerCasters[i], new ActorCastInfo
                {
                    ActionId = 50013u,
                    HasLocation = true,
                    LocationXZ = towerCoords[i],
                    EndSec = 183.95f
                }, 176.95f);
            }

            var baseView = new EncounterWorldView
            {
                NowSec = 177.02f,
                Player = party[7],
                PlayerSlot = 7,
                PrimaryBoss = shadow,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [shadow, .. party, .. towerCasters],
                Arena = ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 40f),
                RunState = module.RunState
            };

            // 仅到达 2 个 HM721（分批到达）：0.25s 宽限期内必须继续延迟，避免锁定残缺分配。
            module.DispatchEventIcon(in party[0], 721u, MtId, 177.01f);
            module.DispatchEventIcon(in party[1], 721u, StId, 177.01f);
            module.Update(in baseView);
            var sinkPartial = new EncounterMechanicSink();
            sinkPartial.BeginFrame(baseView.NowSec);
            module.Emit(in baseView, sinkPartial);
            Assert.Equal(0, sinkPartial.SlotAssignments.Length);

            // 第 3、4 个 HM721 到达后立刻发射：西半区从北到南 D1/D3（Group1），东半区从北到南 D2/D4（Group2）。
            module.DispatchEventIcon(in party[2], 721u, WhmId, 177.03f);
            module.DispatchEventIcon(in party[3], 721u, SgeId, 177.03f);
            var viewReady = baseView with { NowSec = 177.04f };
            module.Update(in viewReady);
            var sinkReady = new EncounterMechanicSink();
            sinkReady.BeginFrame(viewReady.NowSec);
            module.Emit(in viewReady, sinkReady);

            Assert.Equal(1, sinkReady.SlotAssignments.Length);
            var spec = sinkReady.SlotAssignments[0];
            Assert.Equal((byte)4, spec.SlotCount);
            Assert.Equal(PartyPosition.D1, spec.Slots[0].PreferredPosition);
            Assert.Equal(PartyPosition.D3, spec.Slots[1].PreferredPosition);
            Assert.Equal(PartyPosition.D2, spec.Slots[2].PreferredPosition);
            Assert.Equal(PartyPosition.D4, spec.Slots[3].PreferredPosition);
            Assert.True(Vector2.Distance(new Vector2(109.6f, 123.1f), spec.Slots[3].AnchorXZ) < 0.1f);
            Assert.Equal(ChoreographyParsing.Group1Mask, spec.Slots[0].AllowedPositions);
            Assert.Equal(ChoreographyParsing.Group1Mask, spec.Slots[1].AllowedPositions);
            Assert.Equal(ChoreographyParsing.Group2Mask, spec.Slots[2].AllowedPositions);
            Assert.Equal(ChoreographyParsing.Group2Mask, spec.Slots[3].AllowedPositions);

            var solver = new CombinatorialSlotSolver();
            var res = solver.Solve(in spec, module.ActiveStrategy, BuildSlotMembers(party), viewReady.NowSec);
            Assert.True(res.SelfSlotIndex >= 0);
            Assert.True(res.SelfAnchorXZ.X > 105f, $"D4 must soak East/SE tower, not NW (76.9,90.4), got {res.SelfAnchorXZ}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75EmptyShadowTowers_WhenDpsGetHM721_EmitsFourWayConeBaitSlotsWith90DegSeparation()
    {
        // 复现 F1_0002 02:57.221..03:04.471：4 DPS 点名 HM721（50038 60°扇形）时，
        // 必须发射 4 个间隔 90° 的引导槽位，不给 D4 分配踩塔槽位，避免 D4 与 RPR 夹角 23.3° 重叠致死。
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var shadow = new EncounterActor { EntityId = 1073773072UL, DataId = OidLoomingShadow, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = BuildIssue330Party(
                selfPos: new Vector2(115.4f, 97.2f),
                mtPos: new Vector2(89.8f, 74.5f),
                stPos: new Vector2(110.6f, 75.1f),
                h1Pos: new Vector2(79.3f, 109.0f),
                h2Pos: new Vector2(120.9f, 108.0f),
                d1Pos: new Vector2(88.9f, 95.2f),
                d2Pos: new Vector2(112.0f, 92.0f),
                d3Pos: new Vector2(96.1f, 110.3f));

            var towerCoords = new[]
            {
                new Vector2(89.8f, 74.5f),
                new Vector2(110.6f, 75.1f),
                new Vector2(120.9f, 108.0f),
                new Vector2(79.3f, 109.0f)
            };
            var towerCasters = new EncounterActor[4];
            for (var i = 0; i < 4; i++)
            {
                towerCasters[i] = new EncounterActor { EntityId = 3100UL + (ulong)i, DataId = 9020u, PositionYalms = new Vector3(towerCoords[i].X, 0f, towerCoords[i].Y) };
                module.DispatchCastStarted(in towerCasters[i], new ActorCastInfo
                {
                    ActionId = 50013u,
                    HasLocation = true,
                    LocationXZ = towerCoords[i],
                    EndSec = 184.15f
                }, 177.15f);
            }

            // 4 名 DPS 获得 HM721。
            module.DispatchEventIcon(in party[4], 721u, SamId, 177.22f);
            module.DispatchEventIcon(in party[5], 721u, RprId, 177.22f);
            module.DispatchEventIcon(in party[6], 721u, MchId, 177.22f);
            module.DispatchEventIcon(in party[7], 721u, SelfId, 177.22f);

            var view = new EncounterWorldView
            {
                NowSec = 177.25f,
                Player = party[7],
                PlayerSlot = 7,
                PrimaryBoss = shadow,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [shadow, .. party, .. towerCasters],
                Arena = ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 40f),
                RunState = module.RunState
            };
            module.Update(in view);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(view.NowSec);
            module.Emit(in view, sink);

            Assert.Equal(1, sink.SlotAssignments.Length);
            var coneSpec = sink.SlotAssignments[0];
            Assert.Equal(50038u, coneSpec.RuleId);
            Assert.Equal((byte)1, coneSpec.StageIndex);
            Assert.Equal((byte)4, coneSpec.SlotCount);

            // 验证 4 个引导点落在无塔的 4 个空八分区（彼此至少相隔 45°，且与全部 4 座塔至少相隔 40°），拥有西/东从北到南 D1/D3/D2/D4 优先位。
            var seenPref = PartyPositionMask.None;
            for (var i = 0; i < 4; i++)
            {
                var p = coneSpec.Slots[i].PreferredPosition;
                Assert.NotEqual(PartyPosition.None, p);
                Assert.Equal(PartyPositionMask.None, seenPref & p.ToMask());
                seenPref |= p.ToMask();
                var dirI = Vector2.Normalize(coneSpec.Slots[i].AnchorXZ - new Vector2(100f, 100f));
                for (var t = 0; t < towerCoords.Length; t++)
                {
                    var dirT = Vector2.Normalize(towerCoords[t] - new Vector2(100f, 100f));
                    var towerSepDeg = MathF.Acos(Math.Clamp(Vector2.Dot(dirI, dirT), -1f, 1f)) * (180f / MathF.PI);
                    Assert.True(towerSepDeg >= 40f, $"Cone bait slot {i} overlaps tower {t} ({towerSepDeg:F1} deg).");
                }
                for (var j = i + 1; j < 4; j++)
                {
                    var dirJ = Vector2.Normalize(coneSpec.Slots[j].AnchorXZ - new Vector2(100f, 100f));
                    var angleDeg = MathF.Acos(Math.Clamp(Vector2.Dot(dirI, dirJ), -1f, 1f)) * (180f / MathF.PI);
                    Assert.True(angleDeg >= 42f, $"Cone bait slots {i} and {j} must be on distinct empty octants (>=45 deg), got {angleDeg:F1} deg.");
                }
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75GazeOfTheVoidOrbs_50006_AssignsDistinctClockPreferredPositions()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var boss = new EncounterActor { EntityId = 100UL, DataId = OidEnuo, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = BuildIssue330Party(
                selfPos: new Vector2(106f, 94f),
                mtPos: new Vector2(100f, 92f),
                stPos: new Vector2(100f, 108f),
                h1Pos: new Vector2(92f, 100f),
                h2Pos: new Vector2(108f, 100f),
                d1Pos: new Vector2(94f, 106f),
                d2Pos: new Vector2(106f, 106f),
                d3Pos: new Vector2(94f, 94f));

            var orbBig = new EncounterActor { EntityId = 2000UL, DataId = OidVoidSoakLarge, PositionYalms = new Vector3(100f, 0f, 84f) };
            var orbNe = new EncounterActor { EntityId = 2001UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(111f, 0f, 89f) };
            var orbSe = new EncounterActor { EntityId = 2002UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(111f, 0f, 111f) };
            var orbNw = new EncounterActor { EntityId = 2003UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(89f, 0f, 89f) };

            module.DispatchTethered(in orbBig, new ActorTetherEvent { TetherId = 407u, TargetEntityId = boss.EntityId }, 90f);
            module.DispatchTethered(in orbNe, new ActorTetherEvent { TetherId = 407u, TargetEntityId = boss.EntityId }, 90f);
            module.DispatchTethered(in orbSe, new ActorTetherEvent { TetherId = 407u, TargetEntityId = boss.EntityId }, 90f);
            module.DispatchTethered(in orbNw, new ActorTetherEvent { TetherId = 407u, TargetEntityId = boss.EntityId }, 90f);

            var view = new EncounterWorldView
            {
                NowSec = 91f,
                Player = party[7],
                PlayerSlot = 7,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [boss, .. party, orbBig, orbNe, orbSe, orbNw],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in view);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(view.NowSec);
            module.Emit(in view, sink);

            Assert.Equal(1, sink.SlotAssignments.Length);
            var spec = sink.SlotAssignments[0];
            // 从北侧大球顺时针编号：Big(N)=0(MT+ST)、NE=1(H1+H2)、SE=2(D1+D2)、NW=3(D3+D4)；
            // 本机玩家为 D4（ClockOrder 3），必须精确指向 NW 球，并将 NE/SE/Big 作为避让危险区提交。
            Assert.Equal((byte)1, spec.SlotCount);
            Assert.Equal(PartyPosition.D4, spec.Slots[0].PreferredPosition);
            Assert.Equal(PartyPositionMask.D3 | PartyPositionMask.D4, spec.Slots[0].AllowedPositions);
            Assert.Equal((byte)2, spec.Slots[0].MaxSoakers);
            Assert.True(spec.Slots[0].AnchorXZ.X < 95f && spec.Slots[0].AnchorXZ.Y < 95f,
                $"D4 (ClockOrder 3 CW from North Big orb) must soak NW orb, got {spec.Slots[0].AnchorXZ}.");
            // 3 个他组球避让圈（r>=6f）+ 1 个本组球未到齐前的防提前触碰小圈（r=2.2f）。
            var orbHazards = sink.Hazards.ToArray();
            Assert.Equal(4, orbHazards.Length);
            Assert.Equal(3, orbHazards.Count(h => h.Param1 >= 6.0f));
            Assert.Single(orbHazards, h => h.Param1 < 4.0f && Vector2.Distance(h.Origin, orbNw.PosXZ) < 0.2f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75Meltdown_TightensCenterDeadlineAndEmitsEightWayClockSpreadAfterCeaseFire()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 1073773003UL, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = BuildIssue330Party(
                selfPos: new Vector2(101.0f, 99.0f),
                mtPos: new Vector2(100.0f, 99.2f),
                stPos: new Vector2(100.0f, 100.8f),
                h1Pos: new Vector2(99.2f, 100.0f),
                h2Pos: new Vector2(100.8f, 100.0f),
                d1Pos: new Vector2(99.4f, 100.6f),
                d2Pos: new Vector2(100.6f, 100.6f),
                d3Pos: new Vector2(99.4f, 99.4f));
            var helper1 = new EncounterActor { EntityId = 1073746050UL, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 100f) };
            var helper2 = new EncounterActor { EntityId = 1073746051UL, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 100f) };

            // 1. 50040 读条期间：Goal 截止时间必须收紧到 castEnd (44.6s) 而非 castEnd+1.5s (46.1s)，且 Deadband = 2.0y。
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 50040u, EndSec = 44.6f }, 40.7f);
            var wCast = new EncounterWorldView
            {
                NowSec = 41.0f,
                Player = party[7],
                PlayerSlot = 7,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [boss, .. party],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in wCast);
            var sinkCast = new EncounterMechanicSink();
            sinkCast.BeginFrame(wCast.NowSec);
            module.Emit(in wCast, sinkCast);

            Assert.True(sinkCast.HasGoal);
            Assert.True(sinkCast.GoalIsMandatory);
            Assert.Equal(44.6f, sinkCast.GoalDeadlineSec, precision: 2);
            Assert.Equal(2.0f, sinkCast.Goal.DeadbandYalms, precision: 2);

            // 2. 50041/50042 启动并附加 SID 4562 停手期间：不得发射分散槽位。
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 50040u }, 44.6f);
            module.DispatchCastStarted(in helper1, new ActorCastInfo { ActionId = 50041u, HasLocation = true, LocationXZ = new Vector2(100f, 100f), EndSec = 49.1f }, 44.9f);
            module.DispatchCastStarted(in helper2, new ActorCastInfo { ActionId = 50042u, TargetEntityId = SelfId, EndSec = 50.1f }, 44.9f);
            var status4562 = new ActorStatusEvent { StatusId = 4562u, RemainingSec = 2.0f };
            module.DispatchStatusGain(in party[7], in status4562, 45.2f);
            var wFreeze = wCast with
            {
                NowSec = 45.5f,
                Actors = [boss, .. party, helper1, helper2],
                Statuses = [new EncounterStatus { TargetEntityId = SelfId, StatusId = 4562u, SourceEntityId = boss.EntityId, RemainingSec = 1.7f }]
            };
            module.Update(in wFreeze);
            var sinkFreeze = new EncounterMechanicSink();
            sinkFreeze.BeginFrame(wFreeze.NowSec);
            module.Emit(in wFreeze, sinkFreeze);
            Assert.Equal(WorldSpecialMode.NoMovement, sinkFreeze.ImminentSpecialMode);
            Assert.Equal(0, sinkFreeze.SlotAssignments.Length);

            // 3. SID 4562 结束后：发射八方时钟分散槽位，D4 -> NE (108.13, 91.87)，不撞 H2 (东) / MT (北) / D3 (西北)。
            module.DispatchStatusLose(in party[7], in status4562, 47.2f);
            var wSpread = wFreeze with { NowSec = 47.25f, Statuses = ReadOnlySpan<EncounterStatus>.Empty };
            module.Update(in wSpread);
            var sinkSpread = new EncounterMechanicSink();
            sinkSpread.BeginFrame(wSpread.NowSec);
            module.Emit(in wSpread, sinkSpread);

            Assert.Equal(WorldSpecialMode.None, sinkSpread.ImminentSpecialMode);
            Assert.Equal(1, sinkSpread.SlotAssignments.Length);
            var spreadSpec = sinkSpread.SlotAssignments[0];
            Assert.Equal(50042u, spreadSpec.RuleId);
            Assert.Equal((byte)8, spreadSpec.SlotCount);

            var solver = new CombinatorialSlotSolver();
            var solved = solver.Solve(in spreadSpec, DutyStrategyRuntime.Default, BuildSlotMembers(party), wSpread.NowSec);
            Assert.True(solved.SelfSlotIndex >= 0);
            Assert.True(solved.SelfAnchorXZ.X > 106f && solved.SelfAnchorXZ.Y < 94f,
                $"D4 post-cease-fire spread anchor must be NE ~(108.1,91.9), got {solved.SelfAnchorXZ}.");

            // 4. 验证三套 strategies.json 均含 P3 核心熔毁中心集合编排与 P4 追踪地火疾跑窗口。
            var catalog = new DutyDataCatalog();
            var report = catalog.LoadFromDirectory(Path.Combine(FindRepoRoot(), "data", "packs", "_official"));
            Assert.True(report.IsSuccess, string.Join(Environment.NewLine, report.Errors));
            Assert.True(catalog.TryGetByDutyKey("ex75", out var bundle));
            bundle.EnsureAssetsLoaded();
            var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f));
            foreach (var stratId in new[] { "default", "game8", "cn_moogle" })
            {
                Assert.True(bundle.Strategies.TryGetProfile(stratId, out var profile));
                Assert.Contains(profile.SprintWindows, w => w.PhaseId == "p4" && w.OffsetMs == 0 && w.IsMandatory);
                var rt = bundle.Strategies.CreateRuntime(new DutyStrategySelection { StrategyId = stratId }, bundle.Waymarks);
                var eval = PhaseChoreographyPlanner.Evaluate(rt, new PhaseChoreographyInput
                {
                    NowSec = 117.1f,
                    TimelinePhaseId = "p3",
                    TimelinePhaseElapsedMs = 117_100L,
                    LocalPartyPosition = PartyPosition.D4,
                    ArenaCenterXZ = new Vector2(100f, 100f),
                    PlayerXZ = new Vector2(108f, 92f),
                    MoveSpeedYalmsPerSec = 6f
                }, in domain, ReadOnlySpan<HazardPrimitive>.Empty);
                Assert.Equal(ChoreographyStage.HardCommit, eval.Stage);
                Assert.Equal("ex75_p3_meltdown_center_stack", eval.CueId);
                Assert.True(Vector2.Distance(new Vector2(100f, 100f), eval.ResolvedAnchorXZ) < 0.05f);
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75NaughtHunts_PrePositionsPerStrategyFixesStepTimingSurvivesUntetherZeroAndWave2()
    {
        // 复现 F1_0002 P4 07:30.858..08:19.126 十二连追踪地火。
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var player = new EncounterActor { EntityId = SelfId, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, IsLocalPlayer = true, PositionYalms = new Vector3(103.2f, 0f, 92.9f) };
            var chaser = new EncounterActor { EntityId = 1073773122UL, DataId = OidNaughtHuntChaser, PositionYalms = new Vector3(100f, 0f, 83f) };

            // 1. 读条阶段预站位：default (std_cw) 顺时针预站东偏北外圈；cn_moogle (cn_moogle_ccw) 逆时针预站西偏北外圈。
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });
            module.DispatchTethered(in chaser, new ActorTetherEvent { TetherId = 404u, TargetEntityId = SelfId }, 450.85f);
            module.DispatchCastStarted(in chaser, new ActorCastInfo { ActionId = 48475u, HasLocation = true, LocationXZ = new Vector2(100f, 83f), EndSec = 456.85f }, 450.95f);

            var viewPreCw = new EncounterWorldView
            {
                NowSec = 455.0f,
                Player = player,
                PlayerSlot = 7,
                Party = [player],
                Actors = [player, chaser],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in viewPreCw);
            var sinkCw = new EncounterMechanicSink();
            sinkCw.BeginFrame(viewPreCw.NowSec);
            module.Emit(in viewPreCw, sinkCw);

            Assert.True(sinkCw.HasGoal && sinkCw.GoalIsMandatory);
            Assert.True(sinkCw.Goal.TargetPosition.X > 110f, $"CW pre-pos from North orb should be East outer rim, got {sinkCw.Goal.TargetPosition}.");
            Assert.True(sinkCw.WantSprint, "Naught Hunts must emit SprintWindow (WantSprint=true) within 2.5s of chase start.");

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var sinkCcw = new EncounterMechanicSink();
            sinkCcw.BeginFrame(viewPreCw.NowSec);
            module.Emit(in viewPreCw, sinkCcw);
            Assert.True(sinkCcw.HasGoal && sinkCcw.Goal.TargetPosition.X < 90f, $"CCW pre-pos from North orb should be West outer rim, got {sinkCcw.Goal.TargetPosition}.");

            // 2. 活跃脉冲阶段：step1Pos 为实际下一跳（前进 +3.0y，而非已爆旧位置）且从 nowSec 立即生效；TetherBroken(0) 不得清空 TargetId。
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });
            module.DispatchCastFinished(in chaser, new ActorCastInfo { ActionId = 48475u }, 456.85f);
            var hitPos = new Vector2(100f, 83f);
            var playerKiting = player with { PositionYalms = new Vector3(115f, 0f, 93f) };
            module.DispatchEventCast(in chaser, new ActorCastInfo { ActionId = 49993u, HasLocation = true, LocationXZ = hitPos }, 457.50f);
            module.DispatchUntethered(in chaser, new ActorTetherEvent { TetherId = 0u, TargetEntityId = 0UL }, 457.52f);

            var viewChase = viewPreCw with { NowSec = 457.55f, Player = playerKiting, Party = [playerKiting], Actors = [playerKiting, chaser] };
            module.Update(in viewChase);
            var sinkChase = new EncounterMechanicSink();
            sinkChase.BeginFrame(viewChase.NowSec);
            module.Emit(in viewChase, sinkChase);

            var active49993 = sinkChase.Hazards.ToArray();
            Assert.Equal(2, active49993.Length);
            // 第一跳圆心必须已沿玩家方向步进 3.0y，不得停留在已爆炸的 (100,83)。
            Assert.True(Vector2.Distance(active49993[0].Origin, hitPos) >= 2.9f, $"Step 1 must advance 3.0y past exploded pos, got {active49993[0].Origin}.");
            Assert.True(active49993[0].StartSec <= viewChase.NowSec + 0.01f);
            Assert.True(active49993[0].EndSec <= 457.50f + 0.70f);
            Assert.True(active49993[1].EndSec <= 457.50f + 1.40f);
            Assert.True(sinkChase.FutureHazardCount >= 1);
            Assert.True(sinkChase.HasGoal && sinkChase.GoalIsMandatory);
            Assert.False(sinkChase.WantSprint, "Active Naught Hunts chase must pace smoothly without Sprint when 18y ahead of orb.");

            // 3. 满 13 跳失活后二段重连（Wave 2）：不得回退到 6s 初始延迟。
            for (var step = 2; step <= 13; step++)
                module.DispatchEventCast(in chaser, new ActorCastInfo { ActionId = 49993u, HasLocation = true, LocationXZ = new Vector2(105f, 95f) }, 457.50f + (step * 0.65f));
            var wave2Chaser = chaser with { PositionYalms = new Vector3(91.6f, 0f, 98.3f) };
            module.DispatchTethered(in wave2Chaser, new ActorTetherEvent { TetherId = 404u, TargetEntityId = SelfId }, 499.12f);
            var viewWave2 = viewChase with { NowSec = 499.20f, Actors = [playerKiting, wave2Chaser] };
            module.Update(in viewWave2);
            var sinkWave2 = new EncounterMechanicSink();
            sinkWave2.BeginFrame(viewWave2.NowSec);
            module.Emit(in viewWave2, sinkWave2);

            Assert.True(sinkWave2.Hazards.Length >= 2);
            for (var i = 0; i < sinkWave2.Hazards.Length; i++)
                Assert.True(sinkWave2.Hazards[i].EndSec < 499.20f + 1.5f, $"Wave-2 retarget must NOT regress to 6s delay, got EndSec={sinkWave2.Hazards[i].EndSec:F2}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
