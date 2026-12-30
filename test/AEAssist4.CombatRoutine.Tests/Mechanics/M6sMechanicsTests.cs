using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// M6S（阿卡狄亚零式 中量级2 - 糖糖大暴走，Territory 1259, CFC 1022）机制与多攻略行为回归测试：
/// 覆盖小怪阶段正确转火优先级（Jabberwock &gt; GimmeCat &gt; FeatherRay &gt; Mu/Yan &gt; Boss）、
/// Manxome Windersnatch 治疗点名+打断/眩晕与羊/牛分离、Wingmark 34y 安全落点锁向与禁用防击退、
/// Quicksand HeavenBomb 朝流沙瞄准且保留 23y 致死流沙与 DataId 过滤、Single/Double Style 按施法者清除、
/// Taste of Fire 暂停河流挖洞、Lightning Storm 炸桥避让及 Mousse Drip 岩浆孤岛多边形隔离与多跳刷新。
/// </summary>
public sealed class M6sMechanicsTests
{
    private const uint TerritoryM6s = 1259u;
    private const uint CfcM6s = 1022u;

    private const uint OidBoss = 0x479Fu;
    private const uint OidPaintBomb = 0x47A0u;
    private const uint OidHeavenBomb = 0x47A1u;
    private const uint OidSweetShot = 0x47A2u;
    private const uint OidCandiedSuccubus = 0x47A5u;
    private const uint OidMu = 0x47A7u;
    private const uint OidYan = 0x47A8u;
    private const uint OidJabberwock = 0x47A9u;
    private const uint OidFeatherRay = 0x47AAu;
    private const uint OidGimmeCat = 0x47ABu;

    private const uint AidColorRiot1 = 42641u;
    private const uint AidCoolBomb = 42643u;
    private const uint AidWarmBomb = 42644u;
    private const uint AidBurst1 = 42619u;
    private const uint AidDarkMist = 42629u;
    private const uint AidRush = 42630u;
    private const uint AidDoubleStyle3 = 42631u;
    private const uint AidTasteOfFire = 42632u;
    private const uint AidSoulSugar = 42661u;
    private const uint AidManxomeWindersnatch = 42669u;
    private const uint AidMousseDrip = 42680u;
    private const uint AidPuddingPartyVisual = 42605u;
    private const uint AidMoussacreVisual = 42682u;
    private const uint AidUnmitigatedExplosion = 42660u;

    private const uint IconManxomeWindersnatch = 23u;
    private const uint IconLightningStorm = 602u;
    private const uint IconMousseDrip = 316u;
    private const uint TetherDoubleStyle1 = 319u;
    private const uint SidWingmark = 4450u;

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

    private static EncounterScriptLoadResult LoadM6sScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m6s_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "m6s", "scripts", "M6sEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"M6s script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static (DutyStrategiesDocument Strat, DutyWaymarksDocument Waymarks) AttachM6sStrategies(EncounterModule module)
    {
        var root = FindRepoRoot();
        var stratPath = Path.Combine(root, "data", "packs", "_official", "duties", "m6s", "strategies.json");
        var wmPath = Path.Combine(root, "data", "packs", "_official", "duties", "m6s", "waymarks.json");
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

    private static EntitySnapshot MakeHostile(ulong id, uint dataId, Vector2 posXZ, bool isBoss = false) =>
        new(id, dataId, CombatEntityCategory.Hostile, new Vector3(posXZ.X, 0f, posXZ.Y), 2f, 0f,
            false, false, null, null, true, true, false, true, 500_000u, 500_000u, 0u, 0u, null)
        {
            IsBoss = isBoss
        };

    private static EncounterWorldTracker CreateZeroOriginTracker(EncounterModule module)
    {
        var tracker = new EncounterWorldTracker();
        var originFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(0L, TerritoryM6s, 0UL),
            Player = new PlayerSnapshot(1UL, JobId.Bard, 100, new Vector3(100f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
        };
        tracker.ProcessFrame(in originFrame, module);
        return tracker;
    }

    [Fact]
    public void M6sStrategyAndWaymarks_DeserializeAndBindExternally_AllThreeProfilesValid()
    {
        using var loaded = LoadM6sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var (stratDoc, wmDoc) = AttachM6sStrategies(module);

            Assert.Equal(DutyManifest.CurrentSchemaVersion, stratDoc.SchemaVersion);
            Assert.Equal("m6s", stratDoc.DutyKey);
            Assert.Equal(3, stratDoc.Strategies.Count);
            Assert.Equal(CfcM6s, wmDoc.MapId);
            Assert.Equal(3, wmDoc.Presets.Count);

            foreach (var profile in stratDoc.Strategies)
            {
                Assert.Equal("m6s", profile.DutyKey);
                Assert.Equal(8, profile.RolePriorityOrder.Count);
                Assert.Equal(8, profile.RolePriorityOrder.Distinct().Count());
                Assert.Contains(wmDoc.Presets, p => string.Equals(p.StrategyId, profile.StrategyId, StringComparison.OrdinalIgnoreCase) && p.MapId == CfcM6s);
            }

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "Moogle" });
            Assert.Equal("cn_moogle", module.ActiveStrategy.StrategyId);
            Assert.Equal("st_close_mt_far", module.ActiveStrategy.GetOption("color_riot.tanks", ""));

            // 验证此前漏注册的 ActionId 均已登记为 EngineOwnedActionIds。
            var tracker = new EncounterWorldTracker();
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryM6s, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.Paladin, 100, new Vector3(100f, 0f, 105f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
            };
            var world = tracker.ProcessFrame(in frame, module);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);

            Assert.True(sink.EngineOwnedActionIds.Contains(AidDoubleStyle3));
            Assert.True(sink.EngineOwnedActionIds.Contains(AidSoulSugar));
            Assert.True(sink.EngineOwnedActionIds.Contains(AidManxomeWindersnatch));
            Assert.True(sink.EngineOwnedActionIds.Contains(AidUnmitigatedExplosion));
            Assert.True(sink.EngineOwnedActionIds.Contains(AidPuddingPartyVisual));
            Assert.True(sink.EngineOwnedActionIds.Contains(AidMoussacreVisual));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M6sAddPhase_PrioritizesJabberwockOverBoss_HandlesHealerPreyStun_AndSeparatesYanMu()
    {
        using var loaded = LoadM6sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachM6sStrategies(module);
            var tracker = CreateZeroOriginTracker(module);

            var healerActor = new EncounterActor { EntityId = 3UL, PartySlot = 2 };
            module.DispatchEventIcon(in healerActor, IconManxomeWindersnatch, 3UL, 10.0f);

            var entities = new[]
            {
                MakeHostile(100UL, OidBoss, new Vector2(100f, 100f), isBoss: true),
                MakeHostile(101UL, OidJabberwock, new Vector2(104f, 100f)),
                MakeHostile(102UL, OidGimmeCat, new Vector2(96f, 100f)),
                MakeHostile(103UL, OidFeatherRay, new Vector2(92f, 92f)), // 偏离原 1y 精确点，仍须识别为 NW 鳐鱼！
                MakeHostile(104UL, OidMu, new Vector2(98f, 102f)),
                MakeHostile(105UL, OidYan, new Vector2(102f, 102f))
            };

            // 1. 治疗本机视角：验证优先级顺序 Jabberwock > GimmeCat > FeatherRay > Mu/Yan > Boss，且 Manxome 触发 PersonalDamage+Interrupt+放风筝而非 TankBuster！
            var healerFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(11_000L, TerritoryM6s, 1UL),
                Player = new PlayerSnapshot(3UL, JobId.WhiteMage, 100, new Vector3(105f, 0f, 102f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
                {
                    Role = JobRole.Healer,
                    PartyPosition = PartyPosition.H1
                },
                Party = new[]
                {
                    MakeMember(1, 1UL, JobId.Paladin, JobRole.Tank, new Vector2(98f, 102f), PartyPosition.MT),
                    MakeMember(2, 2UL, JobId.Warrior, JobRole.Tank, new Vector2(102f, 102f), PartyPosition.ST),
                    MakeMember(3, 3UL, JobId.WhiteMage, JobRole.Healer, new Vector2(105f, 102f), PartyPosition.H1)
                },
                Entities = entities
            };
            var hWorld = tracker.ProcessFrame(in healerFrame, module);
            var hSink = new EncounterMechanicSink();
            hSink.BeginFrame(hWorld.NowSec);
            module.Update(in hWorld);
            module.Emit(in hWorld, hSink);

            var prioByDataId = new Dictionary<uint, int>();
            var hasJabberInterrupt = false;
            for (var i = 0; i < hSink.PriorityTargets.Length; i++)
            {
                var pt = hSink.PriorityTargets[i];
                prioByDataId[pt.DataId] = pt.Priority;
                if (pt.Kind == PriorityTargetKind.Interrupt && pt.DataId == OidJabberwock)
                    hasJabberInterrupt = true;
            }

            Assert.True(prioByDataId[OidJabberwock] > prioByDataId[OidGimmeCat]);
            Assert.True(prioByDataId[OidGimmeCat] > prioByDataId[OidFeatherRay]);
            Assert.True(prioByDataId[OidFeatherRay] > prioByDataId[OidMu]);
            Assert.True(prioByDataId[OidMu] > prioByDataId[OidBoss]);
            Assert.True(prioByDataId[OidYan] > prioByDataId[OidBoss]);
            Assert.Equal(OidJabberwock, hSink.PriorityTargets[0].DataId);
            Assert.True(hasJabberInterrupt, "Manxome Windersnatch must emit Interrupt/Stun priority target on OidJabberwock.");
            Assert.Null(hSink.NextTankBusterInSec);
            Assert.NotNull(hSink.NextPersonalDamageInSec);
            Assert.NotNull(hSink.NextInterruptInSec);
            Assert.True(hSink.HasGoal);
            Assert.Equal(GoalHintKind.StayOutside, hSink.LastGoalHintKind);

            // 2. 坦克本机视角：Yan 与 Mu 距离 4y (<12y) 时，坦克必须收到分离危险圈与减伤/拉离提示！
            var tankFrame = healerFrame with
            {
                Header = new CombatFrameHeader(11_500L, TerritoryM6s, 2UL),
                Player = new PlayerSnapshot(1UL, JobId.Paladin, 100, new Vector3(98f, 0f, 102f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
                {
                    Role = JobRole.Tank,
                    PartyPosition = PartyPosition.MT
                }
            };
            var tWorld = tracker.ProcessFrame(in tankFrame, module);
            var tSink = new EncounterMechanicSink();
            tSink.BeginFrame(tWorld.NowSec);
            module.Update(in tWorld);
            module.Emit(in tWorld, tSink);

            Assert.True(tSink.Hazards.Length >= 1, "Tank must receive Yan/Mu separation hazard.");
            Assert.NotNull(tSink.NextMitigationInSec);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M6sWingmark_SolvesSafeLandingFacing_LocksFacingViaForcedMarch_AndDisablesAntiKb()
    {
        using var loaded = LoadM6sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = CreateZeroOriginTracker(module);

            var selfActor = new EncounterActor { EntityId = 1UL, PartySlot = 0, IsLocalPlayer = true };
            module.DispatchStatusGain(in selfActor, new ActorStatusEvent { StatusId = SidWingmark, RemainingSec = 5.0f }, 10.0f);

            // 1. 玩家在西侧 (83, 100) 且错误面朝西侧 (-90°)：直接前跳 34y 会飞出界到 (49, 100)！
            // WingmarkComponent 必须解出朝东侧安全落点的锁向，且禁用防击退 (ImmuneCanNegate == false)。
            var edgeFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(10_500L, TerritoryM6s, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.Bard, 100, new Vector3(83f, 0f, 100f), -MathF.PI * 0.5f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false),
                Party = new[] { MakeMember(1, 1UL, JobId.Bard, JobRole.RangedDps, new Vector2(83f, 100f), PartyPosition.D3) }
            };
            var eWorld = tracker.ProcessFrame(in edgeFrame, module);
            var eSink = new EncounterMechanicSink();
            eSink.BeginFrame(eWorld.NowSec);
            module.Update(in eWorld);
            module.Emit(in eWorld, eSink);

            Assert.Equal(1, eSink.ForcedMarches.Length);
            Assert.Equal(1, eSink.Knockbacks.Length);
            Assert.False(eSink.Knockbacks[0].ImmuneCanNegate, "Wingmark mandatory jump must set ImmuneCanNegate = false.");
            Assert.Equal(34f, eSink.ForcedMarches[0].DistanceYalms);

            var solvedDir = MechanicsMath.DirectionFromFacing(eSink.ForcedMarches[0].DirectionRad);
            var landing = new Vector2(83f, 100f) + (solvedDir * 34f);
            Assert.True(module.CurrentBounds.ToArenaBounds().SignedDistanceInside(landing, applyPlayerInset: true) >= 0f,
                $"Wingmark solved landing {landing} must stay inside walkable arena.");

            // 2. 玩家在场地正中 (100, 100)（任意方向 34y 均出界）：必须发射边缘起跳锚点目标！
            var centerFrame = edgeFrame with
            {
                Header = new CombatFrameHeader(11_000L, TerritoryM6s, 2UL),
                Player = new PlayerSnapshot(1UL, JobId.Bard, 100, new Vector3(100f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false),
                Party = new[] { MakeMember(1, 1UL, JobId.Bard, JobRole.RangedDps, new Vector2(100f, 100f), PartyPosition.D3) }
            };
            var cWorld = tracker.ProcessFrame(in centerFrame, module);
            var cSink = new EncounterMechanicSink();
            cSink.BeginFrame(cWorld.NowSec);
            module.Update(in cWorld);
            module.Emit(in cWorld, cSink);

            Assert.True(cSink.HasGoal, "Center player with no safe 34y landing must receive an edge launch PointAnchor.");
            Assert.Equal(GoalHintKind.PointAnchor, cSink.LastGoalHintKind);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M6sQuicksand_HeavenBombAimsIntoQuicksandWithoutPlayerKb_Keeps23yHazard_AndFiltersByDataId()
    {
        using var loaded = LoadM6sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = CreateZeroOriginTracker(module);

            // 北侧流沙 (100, 80) 激活
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x20, State = 0x00020001u, ObservedAtSec = 10.0f });

            // 1. 非炸弹实体 (OidSweetShot) 共享 TetherDoubleStyle1 (319) -> QuicksandComponent 必须忽略！
            var sweetShot = new EncounterActor { EntityId = 301UL, DataId = OidSweetShot, PositionYalms = new Vector3(85f, 0f, 100f), IsHostile = true };
            module.DispatchTethered(in sweetShot, new ActorTetherEvent { TetherId = TetherDoubleStyle1, TargetEntityId = 1UL }, 10.2f);

            var frame1 = new CombatFrame
            {
                Header = new CombatFrameHeader(10_500L, TerritoryM6s, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.Bard, 100, new Vector3(100f, 0f, 106f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false),
                Party = new[] { MakeMember(1, 1UL, JobId.Bard, JobRole.RangedDps, new Vector2(100f, 106f), PartyPosition.D3) }
            };
            var w1 = tracker.ProcessFrame(in frame1, module);
            var s1 = new EncounterMechanicSink();
            s1.BeginFrame(w1.NowSec);
            module.Update(in w1);
            module.Emit(in w1, s1);

            Assert.Equal(0, s1.TemporalAnchors.Length);
            Assert.Equal(0, s1.Knockbacks.Length);

            // 2. OidHeavenBomb 连线 TetherDoubleStyle1 到玩家 -> 不得对玩家发射 Knockback，必须保留 23y 流沙危险圈，并锁向指向流沙中心 (100, 80)！
            var heavenBomb = new EncounterActor { EntityId = 302UL, DataId = OidHeavenBomb, PositionYalms = new Vector3(100f, 0f, 110f), IsHostile = true };
            module.DispatchTethered(in heavenBomb, new ActorTetherEvent { TetherId = TetherDoubleStyle1, TargetEntityId = 1UL }, 11.0f);

            var frame2 = frame1 with { Header = new CombatFrameHeader(11_500L, TerritoryM6s, 2UL) };
            var w2 = tracker.ProcessFrame(in frame2, module);
            var s2 = new EncounterMechanicSink();
            s2.BeginFrame(w2.NowSec);
            module.Update(in w2);
            module.Emit(in w2, s2);

            Assert.Equal(0, s2.Knockbacks.Length);
            Assert.Equal(1, s2.TemporalAnchors.Length);
            Assert.True(s2.TemporalAnchors[0].HasFacingLock);
            var expectedFacing = MechanicsMath.FacingBetween(new Vector2(100f, 106f), new Vector2(100f, 80f));
            Assert.True(MathF.Abs(MechanicsMath.NormalizeSignedAngle(s2.TemporalAnchors[0].LockFacingRad - expectedFacing)) < 0.05f);

            var hasQuicksandHazard = false;
            for (var i = 0; i < s2.Hazards.Length; i++)
            {
                if (s2.Hazards[i].Kind == HazardKind.Circle && MathF.Abs(s2.Hazards[i].Param1 - 23f) < 0.1f)
                    hasQuicksandHazard = true;
            }
            Assert.True(hasQuicksandHazard, "23y lethal quicksand hazard must remain active for HeavenBomb carrier.");

            // 3. 断线后清理 HeavenBomb 状态。
            module.DispatchUntethered(in heavenBomb, new ActorTetherEvent { TetherId = 0u, TargetEntityId = 1UL }, 12.0f);
            var frame3 = frame1 with { Header = new CombatFrameHeader(12_200L, TerritoryM6s, 3UL) };
            var w3 = tracker.ProcessFrame(in frame3, module);
            var s3 = new EncounterMechanicSink();
            s3.BeginFrame(w3.NowSec);
            module.Update(in w3);
            module.Emit(in w3, s3);

            Assert.Equal(0, s3.TemporalAnchors.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M6sSingleDoubleStyle_ClearsPerCaster_AndTasteOfFireSuspendsAndRestoresRiver()
    {
        using var loaded = LoadM6sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = CreateZeroOriginTracker(module);

            // 1. Double Style：SweetShot (7.2s Rush) + Succubus (13.1s DarkMist) + PaintBomb (15y Burst1)。
            var sweet = new EncounterActor { EntityId = 401UL, DataId = OidSweetShot, PositionYalms = new Vector3(85f, 0f, 100f), FacingRad = MathF.PI * 0.5f, IsHostile = true };
            var succ = new EncounterActor { EntityId = 402UL, DataId = OidCandiedSuccubus, PositionYalms = new Vector3(115f, 0f, 100f), IsHostile = true };
            var bomb = new EncounterActor { EntityId = 403UL, DataId = OidPaintBomb, PositionYalms = new Vector3(100f, 0f, 85f), IsHostile = true };
            module.DispatchTethered(in sweet, new ActorTetherEvent { TetherId = TetherDoubleStyle1, TargetEntityId = 500UL }, 10.0f);
            module.DispatchTethered(in succ, new ActorTetherEvent { TetherId = TetherDoubleStyle1, TargetEntityId = 500UL }, 10.0f);
            module.DispatchTethered(in bomb, new ActorTetherEvent { TetherId = TetherDoubleStyle1, TargetEntityId = 500UL }, 10.0f);

            // 7.2s Rush 先完成：仅清除 SweetShot，Succubus (DarkMist) 与 PaintBomb (15y Burst1) 必须保留！
            module.DispatchCastFinished(in sweet, new ActorCastInfo { ActionId = AidRush }, 17.2f);

            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(18_000L, TerritoryM6s, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.Bard, 100, new Vector3(100f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
            };
            var w1 = tracker.ProcessFrame(in frame, module);
            var s1 = new EncounterMechanicSink();
            s1.BeginFrame(w1.NowSec);
            module.Update(in w1);
            module.Emit(in w1, s1);

            Assert.Equal(2, s1.Hazards.Length);
            var hasDarkMist = false;
            var hasBurst15 = false;
            for (var i = 0; i < s1.Hazards.Length; i++)
            {
                if (s1.HazardMeta[i].ActionId == AidDarkMist) hasDarkMist = true;
                if (s1.HazardMeta[i].ActionId == AidBurst1 && MathF.Abs(s1.Hazards[i].Param1 - 15f) < 0.1f) hasBurst15 = true;
            }
            Assert.True(hasDarkMist);
            Assert.True(hasBurst15);

            // 2. 河流激活 -> 河道中心点 (100.5, 95) 不可通行；DoubleStyle3 (Taste of Fire) 开始 -> 暂停 ModIdRiver 变为可通行；结算后恢复！
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x04, State = 0x00200010u, ObservedAtSec = 30.0f });
            var riverPt = new Vector2(100.5f, 95.0f);
            Assert.True(module.CurrentBounds.ToArenaBounds().SignedDistanceInside(riverPt, applyPlayerInset: false) < 0f,
                "River channel must be unwalkable while ModIdRiver is active.");

            var boss = new EncounterActor { EntityId = 500UL, DataId = OidBoss, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true };
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidDoubleStyle3, EndSec = 40.0f }, 34.0f);
            Assert.True(module.CurrentBounds.ToArenaBounds().SignedDistanceInside(riverPt, applyPlayerInset: false) > 0f,
                "ModIdRiver must be suspended during AidDoubleStyle3 (Taste of Fire) so players can stand in the river.");

            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidTasteOfFire }, 44.0f);
            Assert.True(module.CurrentBounds.ToArenaBounds().SignedDistanceInside(riverPt, applyPlayerInset: false) < 0f,
                "ModIdRiver must be restored after AidTasteOfFire resolves.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void M6sLightningStorm_EmitsBridgeHazards_MousseDripIsolatesPolygonIslands_AndColorRiotStrategy()
    {
        using var loaded = LoadM6sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachM6sStrategies(module);
            var tracker = CreateZeroOriginTracker(module);

            // 1. Lightning Storm 点名本机 -> 发射 3 座木桥避让矩形危险！
            var selfActor = new EncounterActor { EntityId = 1UL, PartySlot = 0, IsLocalPlayer = true };
            module.DispatchEventIcon(in selfActor, IconLightningStorm, 1UL, 10.0f);

            var stormFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(11_000L, TerritoryM6s, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.Bard, 100, new Vector3(85f, 0f, 90f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false),
                Party = new[] { MakeMember(1, 1UL, JobId.Bard, JobRole.RangedDps, new Vector2(85f, 90f), PartyPosition.D3) }
            };
            var sw = tracker.ProcessFrame(in stormFrame, module);
            var ss = new EncounterMechanicSink();
            ss.BeginFrame(sw.NowSec);
            module.Update(in sw);
            module.Emit(in sw, ss);

            var bridgeRects = 0;
            for (var i = 0; i < ss.Hazards.Length; i++)
            {
                if (ss.Hazards[i].Kind == HazardKind.Rect)
                    bridgeRects++;
            }
            Assert.Equal(3, bridgeRects);

            // 2. 岩浆阶段多边形孤岛分类与 Mousse Drip 跨岛隔离 + 多跳时间刷新：
            // 东岛塔 0x58=(117, 106) 必须归类东岛，玩家在西岛 (88, 92) 时只看到西岛 Mousse Drip 承伤点名，绝不跨岩浆指向东岛！
            module.ResetRun();
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x05, State = 0x00020001u, ObservedAtSec = 50.0f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x58, State = 0x00020001u, ObservedAtSec = 51.0f }); // East (117, 106)
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x5D, State = 0x00020001u, ObservedAtSec = 51.0f }); // South (92, 110)

            var eastPlayerFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(60_000L, TerritoryM6s, 2UL),
                Player = new PlayerSnapshot(1UL, JobId.Bard, 100, new Vector3(114f, 0f, 95f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false),
                Party = new[]
                {
                    MakeMember(1, 1UL, JobId.Bard, JobRole.RangedDps, new Vector2(114f, 95f), PartyPosition.D3),
                    MakeMember(2, 2UL, JobId.WhiteMage, JobRole.Healer, new Vector2(88f, 92f), PartyPosition.H1),
                    MakeMember(3, 3UL, JobId.Scholar, JobRole.Healer, new Vector2(115f, 94f), PartyPosition.H2)
                }
            };
            var ew = tracker.ProcessFrame(in eastPlayerFrame, module);
            var es = new EncounterMechanicSink();
            es.BeginFrame(ew.NowSec);
            module.Update(in ew);
            module.Emit(in ew, es);

            Assert.Equal(1, es.SlotAssignments.Length);
            Assert.Equal(1, es.SlotAssignments[0].SlotCount);
            Assert.True(Vector2.Distance(es.SlotAssignments[0].Slots[0].AnchorXZ, new Vector2(117f, 106f)) < 0.1f,
                "East-island tower (117,106) must be classified as East island (not South) and assigned to East player.");

            // Mousse Drip：西岛 H1(2) 与东岛 H2(3) 同时点名，东岛本机只能收到东岛 H2(3) 的分摊目标，且连续 3 次 EventCast 后仍在有效期内！
            var h1Actor = new EncounterActor { EntityId = 2UL, PartySlot = 1 };
            var h2Actor = new EncounterActor { EntityId = 3UL, PartySlot = 2 };
            module.DispatchEventIcon(in h1Actor, IconMousseDrip, 2UL, 61.0f);
            module.DispatchEventIcon(in h2Actor, IconMousseDrip, 3UL, 61.0f);
            var boss = new EncounterActor { EntityId = 500UL, DataId = OidBoss, PositionYalms = new Vector3(100f, 0f, 100f), IsHostile = true };
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidMousseDrip, LocationXZ = new Vector2(115f, 94f), HasLocation = true }, 66.5f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidMousseDrip, LocationXZ = new Vector2(88f, 92f), HasLocation = true }, 66.5f);

            var dripFrame = eastPlayerFrame with { Header = new CombatFrameHeader(67_500L, TerritoryM6s, 3UL) };
            var dw = tracker.ProcessFrame(in dripFrame, module);
            var ds = new EncounterMechanicSink();
            ds.BeginFrame(dw.NowSec);
            module.Update(in dw);
            module.Emit(in dw, ds);

            Assert.True(ds.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, ds.LastGoalHintKind);
            Assert.True(Vector2.Distance(ds.Goal.TargetPosition, new Vector2(115f, 94f)) < 0.1f,
                "Mousse Drip must isolate carriers to the player's lava island (East H2 only).");
            Assert.True(ds.GoalDeadlineSec > 68.0f, "Mousse Drip multi-hit EventCast must refresh deadline.");

            // 3. 首次 Color Riot 无 Warm/Cool Tint 时，cn_moogle 策略让 MT 走远端，且单颗 WarmBomb 溅射两次不提前清空！
            module.ResetRun();
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = AidColorRiot1, EndSec = 10.0f }, 3.0f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidWarmBomb }, 10.0f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidWarmBomb }, 10.0f);

            var crFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(10_200L, TerritoryM6s, 4UL),
                Player = new PlayerSnapshot(1UL, JobId.Paladin, 100, new Vector3(100f, 0f, 95f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
                {
                    Role = JobRole.Tank,
                    PartyPosition = PartyPosition.MT
                },
                Party = new[]
                {
                    MakeMember(1, 1UL, JobId.Paladin, JobRole.Tank, new Vector2(100f, 95f), PartyPosition.MT),
                    MakeMember(2, 2UL, JobId.Warrior, JobRole.Tank, new Vector2(100f, 115f), PartyPosition.ST)
                },
                Entities = new[] { MakeHostile(500UL, OidBoss, new Vector2(100f, 100f), isBoss: true) }
            };
            var cw = tracker.ProcessFrame(in crFrame, module);
            var cs = new EncounterMechanicSink();
            cs.BeginFrame(cw.NowSec);
            module.Update(in cw);
            module.Emit(in cw, cs);

            Assert.True(cs.HasGoal, "Double WarmBomb splash must not clear ColorRiot before CoolBomb also resolves.");
            Assert.True(Vector2.Distance(cs.Goal.TargetPosition, new Vector2(100f, 100f)) > 10f,
                "Under cn_moogle (st_close_mt_far), opening ColorRiot must guide MT far from boss.");
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = AidCoolBomb }, 10.3f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
