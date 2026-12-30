using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// M5S（阿卡狄亚零式 中量级1 - 炫舞绿影，Territory 1257, CFC 1020）机制与多攻略行为回归测试：
/// 覆盖 3-Snap/4-Snap Twist 中间读条保活与反向位移还原、Spotlights 实时状态与非活跃波避让、
/// Flip A/B 职能/轻锐引导与无站位兜底、Get Down Remix 计时刷新、Wavelength 漏计数容错、
/// Back-Up Dance 按施法者清除、Let's Dance 同侧不偏移及外部 strategies/waymarks 绑定。
/// </summary>
public sealed class M5sMechanicsTests
{
    private const uint TerritoryM5s = 1257u;
    private const uint CfcM5s = 1020u;
    private const uint OidBoss = 0x47B9u;
    private const uint OidFrogtourage = 0x47BAu;
    private const uint OidSpotlight = 0x47BBu;

    private const uint AidDeepCutVisual = 42785u;
    private const uint AidThreeSnapTwistFirst1 = 42205u;
    private const uint AidThreeSnapTwist2 = 42806u;
    private const uint AidThreeSnapTwist3 = 42807u;
    private const uint AidThreeSnapTwist4 = 42808u;
    private const uint AidFourSnapTwistFirst1 = 42207u;
    private const uint AidFourSnapTwist2 = 42815u;
    private const uint AidFourSnapTwist3 = 42816u;
    private const uint AidFourSnapTwist4 = 42817u;
    private const uint AidFourSnapTwist5 = 42818u;
    private const uint AidFlipToASide = 42880u;
    private const uint AidFlipToBSide = 42881u;
    private const uint AidPlayASide = 42883u;
    private const uint AidPlayBSide = 42884u;
    private const uint AidDiscoInfernal = 42838u;
    private const uint AidInsideOutVisual1 = 42876u;
    private const uint AidOutsideInVisual1 = 42878u;
    private const uint AidArcadyNightFever = 42848u;
    private const uint AidArcadyNightEncore = 41840u;
    private const uint AidGetDownCircle1 = 39908u;
    private const uint AidGetDownBait = 42852u;
    private const uint AidLetsDance = 39901u;
    private const uint AidBackUpDanceVisual = 42871u;
    private const uint AidBackUpDance = 42872u;

    private const uint SidBurnBabyBurn = 4461u;
    private const uint SidWavelengthAlpha = 4462u;
    private const uint SidWavelengthBeta = 4463u;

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

    private static EncounterScriptLoadResult LoadM5sScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m5s_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "m5s", "scripts", "M5sEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"M5s script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static (DutyStrategiesDocument Strat, DutyWaymarksDocument Waymarks) AttachM5sStrategies(EncounterModule module)
    {
        var root = FindRepoRoot();
        var stratPath = Path.Combine(root, "data", "packs", "_official", "duties", "m5s", "strategies.json");
        var wmPath = Path.Combine(root, "data", "packs", "_official", "duties", "m5s", "waymarks.json");
        var stratDoc = JsonSerializer.Deserialize(File.ReadAllText(stratPath), MechanicsJsonContext.Default.DutyStrategiesDocument);
        var wmDoc = JsonSerializer.Deserialize(File.ReadAllText(wmPath), MechanicsJsonContext.Default.DutyWaymarksDocument);
        Assert.NotNull(stratDoc);
        Assert.NotNull(wmDoc);
        module.AttachExternalStrategyCatalog(new DutyStrategyCatalog(stratDoc!.Strategies), wmDoc);
        return (stratDoc, wmDoc!);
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

    private static PartyMemberSnapshot MakeMember(byte slot, ulong id, JobId job, JobRole role, Vector2 posXZ, PartyPosition pos, bool isDead = false) =>
        new(slot, id, job, 100, isDead ? 0u : 100_000u, 100_000u, 10_000u, 10_000u, isDead)
        {
            Role = role,
            PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
            ResolvedPartyPosition = pos
        };

    private static EntitySnapshot MakeBoss(ulong id = 500UL, Vector2? posXZ = null)
    {
        var p = posXZ ?? new Vector2(100f, 100f);
        return new EntitySnapshot(id, OidBoss, CombatEntityCategory.Hostile, new Vector3(p.X, 0f, p.Y), 3f, 0f,
            false, false, null, null, true, true, false, true, 10_000_000u, 10_000_000u, 0u, 0u, null)
        {
            IsBoss = true
        };
    }

    private static EncounterWorldTracker CreateZeroOriginTracker(EncounterModule module)
    {
        var tracker = new EncounterWorldTracker();
        var originFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(0L, TerritoryM5s, 0UL),
            Player = new PlayerSnapshot(1UL, JobId.Bard, 100, new Vector3(100f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
        };
        tracker.ProcessFrame(in originFrame, module);
        return tracker;
    }

    [Fact]
    public void M5sStrategyAndWaymarks_DeserializeAndBindExternally_AllThreeProfilesValid()
    {
        using var loaded = LoadM5sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var (stratDoc, wmDoc) = AttachM5sStrategies(module);

            Assert.Equal(DutyManifest.CurrentSchemaVersion, stratDoc.SchemaVersion);
            Assert.Equal("m5s", stratDoc.DutyKey);
            Assert.Equal(3, stratDoc.Strategies.Count);
            Assert.Equal(CfcM5s, wmDoc.MapId);
            Assert.Equal(3, wmDoc.Presets.Count);

            foreach (var profile in stratDoc.Strategies)
            {
                Assert.Equal("m5s", profile.DutyKey);
                Assert.Equal(8, profile.RolePriorityOrder.Count);
                Assert.Equal(8, profile.RolePriorityOrder.Distinct().Count());
                Assert.Contains(wmDoc.Presets, p => string.Equals(p.StrategyId, profile.StrategyId, StringComparison.OrdinalIgnoreCase) && p.MapId == CfcM5s);
            }

            // 验证 Moogle <-> cn_moogle 别名解析生效且脚本选项可读。
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "Moogle" });
            Assert.Equal("cn_moogle", module.ActiveStrategy.StrategyId);
            Assert.Equal("cn_lp", module.ActiveStrategy.GetOption("ab_side.split", ""));
            Assert.Equal("cn_th_dps", module.ActiveStrategy.GetOption("disco.spots", ""));
            Assert.Equal("cn_clock_cw", module.ActiveStrategy.GetOption("get_down.order", ""));

            // 验证所有视觉动作 ID 均已注册至 EngineOwnedActionIds。
            var tracker = new EncounterWorldTracker();
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryM5s, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.Bard, 100, new Vector3(100f, 0f, 105f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
            };
            var world = tracker.ProcessFrame(in frame, module);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);

            Assert.True(sink.EngineOwnedActionIds.Contains(AidDeepCutVisual));
            Assert.True(sink.EngineOwnedActionIds.Contains(AidInsideOutVisual1));
            Assert.True(sink.EngineOwnedActionIds.Contains(AidOutsideInVisual1));
            Assert.True(sink.EngineOwnedActionIds.Contains(AidBackUpDanceVisual));
            Assert.True(sink.EngineOwnedActionIds.Contains(AidDiscoInfernal));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M5sSnapTwist_ThreeSnapAndFourSnap_SurvivesIntermediateCastsAndUnshiftsOpposite()
    {
        using var loaded = LoadM5sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = CreateZeroOriginTracker(module);
            var boss = new EncounterActor { EntityId = 500UL, DataId = OidBoss, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true };
            const float eastRot = MathF.PI * 0.5f;

            // 1. 3-Snap Twist：Snap 1 (5.0s) -> Snap 2 (42806, 1.2s) -> Snap 3 (42807, 1.9s) -> Twist (42808, 3.5s)
            var snap1 = new ActorCastInfo { ActionId = AidThreeSnapTwistFirst1, LocationXZ = new Vector2(100f, 100f), HasLocation = true, RotationRad = eastRot, EndSec = 15.0f };
            module.DispatchCastStarted(in boss, in snap1, 10.0f);

            // 在 t=17.0s（已超过旧代码致命 bug 的 15.0 + 1.5s = 16.5s！），中间读条 42806 期间仍必须维持第 1 侧（东侧）。
            var snap2 = new ActorCastInfo { ActionId = AidThreeSnapTwist2, LocationXZ = new Vector2(100f, 100f), HasLocation = true, RotationRad = eastRot, EndSec = 17.2f };
            module.DispatchCastStarted(in boss, in snap2, 16.0f);
            module.DispatchCastFinished(in boss, in snap2, 17.2f);

            var midFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(17_500L, TerritoryM5s, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.Bard, 100, new Vector3(95f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
            };
            var midWorld = tracker.ProcessFrame(in midFrame, module);
            var midSink = new EncounterMechanicSink();
            midSink.BeginFrame(midWorld.NowSec);
            module.Update(in midWorld);
            module.Emit(in midWorld, midSink);

            Assert.True(midSink.Hazards.Length >= 1);
            Assert.True(MathF.Abs(MechanicsMath.NormalizeSignedAngle(midSink.Hazards[0].FacingRadians - eastRot)) < 0.05f,
                $"3-Snap intermediate cast must keep first side active, got rot={midSink.Hazards[0].FacingRadians}.");
            Assert.True(midSink.FutureHazardCount >= 1);

            // 最终第 1 侧读条 42807 完成 -> 切换到对侧（西侧），且 OriginXZ 必须精确还原为 (100, 100)（不可残留 5y 偏移）。
            var snap3 = new ActorCastInfo { ActionId = AidThreeSnapTwist3, LocationXZ = new Vector2(100f, 100f), HasLocation = true, RotationRad = eastRot, EndSec = 19.2f };
            module.DispatchCastStarted(in boss, in snap3, 17.3f);
            module.DispatchCastFinished(in boss, in snap3, 19.2f);

            var flipFrame = midFrame with { Header = new CombatFrameHeader(19_500L, TerritoryM5s, 2UL) };
            var flipWorld = tracker.ProcessFrame(in flipFrame, module);
            var flipSink = new EncounterMechanicSink();
            flipSink.BeginFrame(flipWorld.NowSec);
            module.Update(in flipWorld);
            module.Emit(in flipWorld, flipSink);

            Assert.True(flipSink.Hazards.Length >= 1);
            Assert.True(MathF.Abs(MechanicsMath.NormalizeSignedAngle(flipSink.Hazards[0].FacingRadians - (-eastRot))) < 0.05f,
                "Opposite side must activate after 42807 finishes.");
            Assert.True(Vector2.Distance(flipSink.Hazards[0].Origin, new Vector2(100f, 100f)) < 0.1f,
                $"Opposite side OriginXZ must be unshifted to (100,100), got {flipSink.Hazards[0].Origin}.");

            var twistDone = new ActorCastInfo { ActionId = AidThreeSnapTwist4, LocationXZ = new Vector2(100f, 100f), HasLocation = true, RotationRad = -eastRot, EndSec = 22.7f };
            module.DispatchCastFinished(in boss, in twistDone, 22.7f);

            // 2. 4-Snap Twist：检查 42815 & 42816 两个中间读条均不提前翻边。
            var four1 = new ActorCastInfo { ActionId = AidFourSnapTwistFirst1, LocationXZ = new Vector2(100f, 100f), HasLocation = true, RotationRad = eastRot, EndSec = 35.0f };
            module.DispatchCastStarted(in boss, in four1, 30.0f);
            var four2 = new ActorCastInfo { ActionId = AidFourSnapTwist2, LocationXZ = new Vector2(100f, 100f), HasLocation = true, RotationRad = eastRot, EndSec = 36.2f };
            module.DispatchCastStarted(in boss, in four2, 35.2f);
            module.DispatchCastFinished(in boss, in four2, 36.2f);
            var four3 = new ActorCastInfo { ActionId = AidFourSnapTwist3, LocationXZ = new Vector2(100f, 100f), HasLocation = true, RotationRad = eastRot, EndSec = 37.8f };
            module.DispatchCastStarted(in boss, in four3, 36.3f);
            module.DispatchCastFinished(in boss, in four3, 37.8f);

            var fourMidFrame = midFrame with { Header = new CombatFrameHeader(38_000L, TerritoryM5s, 3UL) };
            var fourMidWorld = tracker.ProcessFrame(in fourMidFrame, module);
            var fourMidSink = new EncounterMechanicSink();
            fourMidSink.BeginFrame(fourMidWorld.NowSec);
            module.Update(in fourMidWorld);
            module.Emit(in fourMidWorld, fourMidSink);

            Assert.True(fourMidSink.Hazards.Length >= 1);
            Assert.True(MathF.Abs(MechanicsMath.NormalizeSignedAngle(fourMidSink.Hazards[0].FacingRadians - eastRot)) < 0.05f,
                "4-Snap intermediate casts 42815/42816 must keep first side active.");

            var four4 = new ActorCastInfo { ActionId = AidFourSnapTwist4, LocationXZ = new Vector2(100f, 100f), HasLocation = true, RotationRad = eastRot, EndSec = 40.0f };
            module.DispatchCastStarted(in boss, in four4, 38.0f);
            module.DispatchCastFinished(in boss, in four4, 40.0f);
            var four5 = new ActorCastInfo { ActionId = AidFourSnapTwist5, LocationXZ = new Vector2(100f, 100f), HasLocation = true, RotationRad = -eastRot, EndSec = 43.5f };
            module.DispatchCastStarted(in boss, in four5, 40.1f);
            module.DispatchCastFinished(in boss, in four5, 43.5f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M5sSpotlights_UsesLiveRemaining_EmitsAvoidanceForNonActiveWave_AndRecoversOnDeath()
    {
        using var loaded = LoadM5sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachM5sStrategies(module);
            var tracker = CreateZeroOriginTracker(module);
            var boss = new EncounterActor { EntityId = 500UL, DataId = OidBoss, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true };

            // 开启 Disco Infernal 1 + MapEffect 0x03，但故意不发 OnActorPlayActionTimeline，测试实时 OidSpotlight 实体回退推断。
            var discoCast = new ActorCastInfo { ActionId = AidDiscoInfernal, EndSec = 5.0f };
            module.DispatchCastStarted(in boss, in discoCast, 1.0f);
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x03, State = 0x00020001u, ObservedAtSec = 6.0f });

            // 玩家 (slot 0, id=1) 为第 2 波（Remaining 32s），队友 (slot 1, id=2) 为第 1 波（Remaining 20s）。
            var p1Actor = new EncounterActor { EntityId = 1UL, PartySlot = 0, IsLocalPlayer = true };
            var p2Actor = new EncounterActor { EntityId = 2UL, PartySlot = 1 };
            module.DispatchStatusGain(in p1Actor, new ActorStatusEvent { StatusId = SidBurnBabyBurn, RemainingSec = 32f }, 6.0f);
            module.DispatchStatusGain(in p2Actor, new ActorStatusEvent { StatusId = SidBurnBabyBurn, RemainingSec = 20f }, 6.0f);

            var spotlightEntity = new EntitySnapshot(900UL, OidSpotlight, CombatEntityCategory.Hostile, new Vector3(102.5f, 0f, 107.5f), 1f, 0f,
                false, false, null, null, false, false, false, false, 1u, 1u, 0u, 0u, null);

            // 第 1 波活跃窗口内（t=20s，波 1 剩余 6s）：本机是第 2 波，应收到 4 个避让聚光灯危险圈而非抢塔！
            var wave1Frame = new CombatFrame
            {
                Header = new CombatFrameHeader(20_000L, TerritoryM5s, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.Bard, 100, new Vector3(100f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false),
                Party = new[]
                {
                    MakeMember(1, 1UL, JobId.Bard, JobRole.RangedDps, new Vector2(100f, 100f), PartyPosition.D3),
                    MakeMember(2, 2UL, JobId.Paladin, JobRole.Tank, new Vector2(95f, 100f), PartyPosition.MT)
                },
                Entities = new[] { MakeBoss(), spotlightEntity }
            };
            var w1World = tracker.ProcessFrame(in wave1Frame, module);
            var w1Sink = new EncounterMechanicSink();
            w1Sink.BeginFrame(w1World.NowSec);
            module.Update(in w1World);
            module.Emit(in w1World, w1Sink);

            Assert.Equal(0, w1Sink.SlotAssignments.Length);
            var avoidSpotlights = 0;
            for (var i = 0; i < w1Sink.Hazards.Length; i++)
            {
                if (w1Sink.Hazards[i].Kind == HazardKind.Circle && w1Sink.HazardMeta[i].ActionId == AidDiscoInfernal)
                    avoidSpotlights++;
            }
            Assert.Equal(4, avoidSpotlights);

            // 第 1 波玩家死亡（未触发 OnStatusLose）且推进至 t=30s（波 2 剩余 8s）：波 1 必须自动清除，波 2 为本机发射 4 塔槽位分配！
            var wave2Frame = wave1Frame with
            {
                Header = new CombatFrameHeader(30_000L, TerritoryM5s, 2UL),
                Party = new[]
                {
                    MakeMember(1, 1UL, JobId.Bard, JobRole.RangedDps, new Vector2(100f, 100f), PartyPosition.D3),
                    MakeMember(2, 2UL, JobId.Paladin, JobRole.Tank, new Vector2(95f, 100f), PartyPosition.MT, isDead: true)
                }
            };
            var w2World = tracker.ProcessFrame(in wave2Frame, module);
            var w2Sink = new EncounterMechanicSink();
            w2Sink.BeginFrame(w2World.NowSec);
            module.Update(in w2World);
            module.Emit(in w2World, w2Sink);

            Assert.Equal(1, w2Sink.SlotAssignments.Length);
            Assert.Equal(4, w2Sink.SlotAssignments[0].SlotCount);
            Assert.Equal((byte)1, w2Sink.SlotAssignments[0].StageIndex);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M5sFlipToABSide_GuidesAnchorRole_HealerLpSide_AndOppositeLpExclusionWithoutPartyPos()
    {
        using var loaded = LoadM5sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachM5sStrategies(module);
            var tracker = CreateZeroOriginTracker(module);
            var boss = new EncounterActor { EntityId = 500UL, DataId = OidBoss, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true };

            // 1. A-Side：本机是唯一/首个坦克锚点，仍必须获得 PointAnchor 站位引导 + 治疗/DPS 扇形避让！
            var flipA = new ActorCastInfo { ActionId = AidFlipToASide, EndSec = 4.0f };
            module.DispatchCastStarted(in boss, in flipA, 0.0f);

            var aFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(13_000L, TerritoryM5s, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.Paladin, 100, new Vector3(100f, 0f, 95f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
                {
                    Role = JobRole.Tank,
                    PartyPosition = PartyPosition.MT
                },
                Party = new[]
                {
                    MakeMember(1, 1UL, JobId.Paladin, JobRole.Tank, new Vector2(100f, 95f), PartyPosition.MT),
                    MakeMember(2, 2UL, JobId.WhiteMage, JobRole.Healer, new Vector2(92f, 100f), PartyPosition.H1),
                    MakeMember(3, 3UL, JobId.Bard, JobRole.RangedDps, new Vector2(108f, 100f), PartyPosition.D3)
                },
                Entities = new[] { MakeBoss() }
            };
            var aWorld = tracker.ProcessFrame(in aFrame, module);
            var aSink = new EncounterMechanicSink();
            aSink.BeginFrame(aWorld.NowSec);
            module.Update(in aWorld);
            module.Emit(in aWorld, aSink);

            Assert.True(aSink.HasGoal, "A-Side role anchor player must receive PointAnchor guidance.");
            Assert.Equal(GoalHintKind.PointAnchor, aSink.LastGoalHintKind);
            Assert.Equal(2, aSink.Hazards.Length);

            // 2. B-Side：未分配 PartyPosition.None 的 DPS 仍须获得对侧轻锐直线排除危险！
            module.ResetRun();
            var flipB = new ActorCastInfo { ActionId = AidFlipToBSide, EndSec = 4.0f };
            module.DispatchCastStarted(in boss, in flipB, 0.0f);

            var bFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(13_000L, TerritoryM5s, 2UL),
                Player = new PlayerSnapshot(3UL, JobId.Bard, 100, new Vector3(93f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
                {
                    Role = JobRole.RangedDps,
                    PartyPosition = PartyPosition.None
                },
                Party = new[]
                {
                    MakeMember(1, 1UL, JobId.WhiteMage, JobRole.Healer, new Vector2(92f, 100f), PartyPosition.None),
                    MakeMember(2, 2UL, JobId.Scholar, JobRole.Healer, new Vector2(108f, 100f), PartyPosition.None),
                    MakeMember(3, 3UL, JobId.Bard, JobRole.RangedDps, new Vector2(93f, 100f), PartyPosition.None)
                },
                Entities = new[] { MakeBoss() }
            };
            var bWorld = tracker.ProcessFrame(in bFrame, module);
            var bSink = new EncounterMechanicSink();
            bSink.BeginFrame(bWorld.NowSec);
            module.Update(in bWorld);
            module.Emit(in bWorld, bSink);

            Assert.Equal(1, bSink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, bSink.Hazards[0].Kind);
            Assert.Equal(1, bSink.SlotAssignments.Length);

            // 3. B-Side 治疗本机获得 LP1/LP2 侧边 PointAnchor 引导。
            var hFrame = bFrame with
            {
                Header = new CombatFrameHeader(13_500L, TerritoryM5s, 3UL),
                Player = new PlayerSnapshot(1UL, JobId.WhiteMage, 100, new Vector3(95f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
                {
                    Role = JobRole.Healer,
                    PartyPosition = PartyPosition.H1
                }
            };
            var hWorld = tracker.ProcessFrame(in hFrame, module);
            var hSink = new EncounterMechanicSink();
            hSink.BeginFrame(hWorld.NowSec);
            module.Update(in hWorld);
            module.Emit(in hWorld, hSink);

            Assert.True(hSink.HasGoal);
            Assert.Equal(GoalHintKind.PointAnchor, hSink.LastGoalHintKind);
            Assert.Equal(1, hSink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M5sGetDownRemix_RefreshesTimerAcrossBaits_AndWavelengthSurvivesMissingBaitCast()
    {
        using var loaded = LoadM5sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachM5sStrategies(module);
            var tracker = CreateZeroOriginTracker(module);
            var boss = new EncounterActor { EntityId = 500UL, DataId = OidBoss, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true };

            // 进入 Remix（_firstRound = false），不触发 Wavelength 状态。
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidArcadyNightEncore, EndSec = 4.0f }, 1.0f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidGetDownCircle1, EndSec = 10.0f }, 5.0f);

            var baseParty = new[]
            {
                MakeMember(1, 1UL, JobId.Bard, JobRole.RangedDps, new Vector2(94f, 94f), PartyPosition.D3),
                MakeMember(2, 2UL, JobId.Paladin, JobRole.Tank, new Vector2(100f, 94f), PartyPosition.MT),
                MakeMember(3, 3UL, JobId.Warrior, JobRole.Tank, new Vector2(100f, 106f), PartyPosition.ST),
                MakeMember(4, 4UL, JobId.WhiteMage, JobRole.Healer, new Vector2(94f, 100f), PartyPosition.H1),
                MakeMember(5, 5UL, JobId.Scholar, JobRole.Healer, new Vector2(106f, 100f), PartyPosition.H2)
            };

            var initFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(6_000L, TerritoryM5s, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.Bard, 100, new Vector3(94f, 0f, 94f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false),
                Party = baseParty,
                Entities = new[] { MakeBoss() }
            };
            var initWorld = tracker.ProcessFrame(in initFrame, module);
            module.Update(in initWorld);

            // 在 t=10.5s, 13.0s, 15.5s, 18.0s 连续触发 GetDownBait（已远超初始 10.3 + 6.0 = 16.3s！）。
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidGetDownBait, TargetEntityId = 2UL }, 10.5f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidGetDownBait, TargetEntityId = 3UL }, 13.0f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidGetDownBait, TargetEntityId = 4UL }, 15.5f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidGetDownBait, TargetEntityId = 5UL }, 18.0f);

            var lateFrame = initFrame with { Header = new CombatFrameHeader(18_500L, TerritoryM5s, 2UL) };
            var lateWorld = tracker.ProcessFrame(in lateFrame, module);
            var lateSink = new EncounterMechanicSink();
            lateSink.BeginFrame(lateWorld.NowSec);
            module.Update(in lateWorld);
            module.Emit(in lateWorld, lateSink);

            // 本机仍在待引导列表内：必须获得时钟引导 PointAnchor，不能在 +6s 被误清空！
            Assert.True(lateSink.HasGoal, "Remix GetDownBait must NOT wipe pending baits 6s after initial activation.");
            Assert.Equal(GoalHintKind.PointAnchor, lateSink.LastGoalHintKind);

            // Wavelength 测试：仅收到 7 次（不足 8 次）GetDownBait，但本机与搭档状态剩余 4s -> 必须发射配对 CoupledBand！
            module.ResetRun();
            var selfActor = new EncounterActor { EntityId = 1UL, PartySlot = 0, IsLocalPlayer = true };
            var partnerActor = new EncounterActor { EntityId = 2UL, PartySlot = 1 };
            module.DispatchStatusGain(in selfActor, new ActorStatusEvent { StatusId = SidWavelengthAlpha, RemainingSec = 4.0f }, 50.0f);
            module.DispatchStatusGain(in partnerActor, new ActorStatusEvent { StatusId = SidWavelengthBeta, RemainingSec = 4.2f }, 50.0f);
            for (var k = 0; k < 7; k++)
                module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidGetDownBait }, 40.0f + k);

            var wlFrame = initFrame with { Header = new CombatFrameHeader(50_500L, TerritoryM5s, 3UL) };
            var wlWorld = tracker.ProcessFrame(in wlFrame, module);
            var wlSink = new EncounterMechanicSink();
            wlSink.BeginFrame(wlWorld.NowSec);
            module.Update(in wlWorld);
            module.Emit(in wlWorld, wlSink);

            Assert.True(wlSink.CoupledBands.Length >= 1, "Wavelength partner band must fire even if 1 of 8 GetDownBait EventCasts was missed.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M5sBackUpDance_ClearsPerCaster_AndLetsDance_DoesNotShiftConsecutiveSameSide()
    {
        using var loaded = LoadM5sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = CreateZeroOriginTracker(module);

            var frog1 = new EncounterActor { EntityId = 701UL, DataId = OidFrogtourage, PositionYalms = new Vector3(90f, 0f, 90f), IsHostile = true };
            var frog2 = new EncounterActor { EntityId = 702UL, DataId = OidFrogtourage, PositionYalms = new Vector3(110f, 0f, 90f), IsHostile = true };
            var castVis = new ActorCastInfo { ActionId = AidBackUpDanceVisual, EndSec = 10.0f };
            module.DispatchCastStarted(in frog1, in castVis, 1.0f);
            module.DispatchCastStarted(in frog2, in castVis, 1.0f);

            // 第 1 只青蛙结算后，第 2 只青蛙的扇形危险必须保留！
            module.DispatchEventCast(in frog1, new ActorCastInfo { ActionId = AidBackUpDance }, 10.2f);

            var frogFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(10_300L, TerritoryM5s, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.Bard, 100, new Vector3(100f, 0f, 110f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false),
                Party = new[]
                {
                    MakeMember(1, 1UL, JobId.Bard, JobRole.RangedDps, new Vector2(100f, 110f), PartyPosition.D3),
                    MakeMember(2, 2UL, JobId.Paladin, JobRole.Tank, new Vector2(108f, 92f), PartyPosition.MT)
                },
                Entities = new[]
                {
                    MakeBoss(),
                    new EntitySnapshot(701UL, OidFrogtourage, CombatEntityCategory.Hostile, new Vector3(90f, 0f, 90f), 1f, 0f, false, false, null, null, true, false, false, true, 1u, 1u, 0u, 0u, null),
                    new EntitySnapshot(702UL, OidFrogtourage, CombatEntityCategory.Hostile, new Vector3(110f, 0f, 90f), 1f, 0f, false, false, null, null, true, false, false, true, 1u, 1u, 0u, 0u, null)
                }
            };
            var fWorld = tracker.ProcessFrame(in frogFrame, module);
            var fSink = new EncounterMechanicSink();
            fSink.BeginFrame(fWorld.NowSec);
            module.Update(in fWorld);
            module.Emit(in fWorld, fSink);

            Assert.Equal(1, fSink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, fSink.Hazards[0].Kind);

            // Let's Dance 非 Remix：连续三步同侧（东/东/东），步骤 1 结算后步骤 2/3 不得被错误偏移 +5y。
            module.ResetRun();
            var boss = new EncounterActor { EntityId = 500UL, DataId = OidBoss, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true };
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidArcadyNightFever, EndSec = 4.0f }, 1.0f);
            module.DispatchActorModelStateChanged(in frog1, 0, 5, 10.0f); // East
            module.DispatchActorModelStateChanged(in frog1, 0, 5, 11.0f); // East
            module.DispatchActorModelStateChanged(in frog1, 0, 5, 12.0f); // East

            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidLetsDance }, 36.0f);

            var ldFrame = frogFrame with { Header = new CombatFrameHeader(36_500L, TerritoryM5s, 2UL) };
            var ldWorld = tracker.ProcessFrame(in ldFrame, module);
            var ldSink = new EncounterMechanicSink();
            ldSink.BeginFrame(ldWorld.NowSec);
            module.Update(in ldWorld);
            module.Emit(in ldWorld, ldSink);

            Assert.Equal(1, ldSink.Hazards.Length);
            Assert.True(Vector2.Distance(ldSink.Hazards[0].Origin, new Vector2(100f, 100f)) < 0.1f);
            Assert.Equal(1, ldSink.FutureHazardCount);
            Assert.True(Vector2.Distance(ldSink.FutureHazards[0].Origin, new Vector2(100f, 100f)) < 0.1f,
                $"Consecutive same-side Let's Dance step must NOT be shifted +5y, got {ldSink.FutureHazards[0].Origin}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
