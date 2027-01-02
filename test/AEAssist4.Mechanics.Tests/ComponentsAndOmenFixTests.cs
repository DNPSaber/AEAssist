using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 覆盖 LineStack 障碍物保护归属、BaitAway 60Hz 错峰清理/合并/断线/死源、
/// Chains/TetherComponent 连续拉断与场地裁剪、OmenGeometryParser、MultiBossEncounterScript 与 P2 组件回归测试。
/// </summary>
public sealed class ComponentsAndOmenFixTests
{
    private static EncounterWorldView BuildWorld(
        EncounterModule module,
        float nowSec,
        in EncounterActor self,
        EncounterActor[] party,
        EncounterActor[] actors,
        in EncounterActor primaryBoss,
        bool hasPrimaryBoss = true,
        ArenaBoundsSpec? arenaOverride = null) =>
        new()
        {
            NowSec = nowSec,
            Player = self,
            PlayerSlot = self.PartySlot,
            PrimaryBoss = primaryBoss,
            HasPrimaryBoss = hasPrimaryBoss,
            Party = party,
            Actors = actors,
            Arena = arenaOverride ?? module.CurrentBounds,
            RunState = module.RunState
        };

    [Fact]
    public void LineStackComponent_ProtectionConesUseZeroActionIdAndSnapshotStart()
    {
        var module = new TestEncounterModule();
        var comp = new LineStackComponent(
            module,
            iconId: 302u,
            resolveActionId: 30002u,
            lengthYalms: 50f,
            halfWidthYalms: 2.5f,
            durationSec: 6.0f,
            protectObstacleDataIds: [777u]);

        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(0f, 0f, 10f), Role = JobRole.MagicDps, PartySlot = 0 };
        var rock = new EncounterActor { EntityId = 500UL, DataId = 777u, HitboxRadius = 1.5f, PositionYalms = new Vector3(5f, 0f, 0f), PartySlot = -1 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = Vector3.Zero, IsHostile = true, PartySlot = -1 };

        comp.OnEventIcon(in self, iconId: 302u, targetEntityId: self.EntityId, nowSec: 10.0f);
        var sink = new RecordingMechanicSink();
        comp.Emit(BuildWorld(module, 11.0f, self, [self], [self, rock, boss], boss), sink);

        var cone = Assert.Single(sink.Hazards);
        Assert.Equal(HazardShape.Cone, cone.Shape);
        Assert.Equal(0u, cone.ActionId);
        Assert.Equal(15.65f, cone.StartSec, precision: 2);
        Assert.Equal(16.0f, cone.EndSec, precision: 2);
    }

    [Fact]
    public void BaitAwayComponent_HandlesNullTargetCast_AuthoritativeCastMerge_TetherOnlyId_AndDeadSource()
    {
        var module = new TestEncounterModule();
        var self = new EncounterActor { EntityId = 100UL, PositionYalms = new Vector3(0f, 0f, 10f), Role = JobRole.MagicDps, PartySlot = 0 };
        var mt = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(-5f, 0f, 0f), Role = JobRole.Tank, PartySlot = 1 };
        var st = new EncounterActor { EntityId = 102UL, PositionYalms = new Vector3(5f, 0f, 0f), Role = JobRole.Tank, PartySlot = 2 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = Vector3.Zero, IsHostile = true, PartySlot = -1 };

        // 1. sourceId == 0 && IconSourceDataId == 0 && cast.TargetEntityId == 0UL 清理近同步目标并保留错峰目标。
        var untargeted = new BaitAwayComponent(module, HazardShape.Circle, param1: 5f, actionId: 40001u, iconId: 501u, defaultDurationSec: 5f);
        untargeted.OnEventIcon(in mt, 501u, mt.EntityId, nowSec: 10.0f);
        untargeted.OnEventIcon(in st, 501u, st.EntityId, nowSec: 12.0f);
        untargeted.OnEventCast(in boss, new ActorCastInfo { ActionId = 40001u, TargetEntityId = 0UL }, nowSec: 15.0f);
        var sink1 = new RecordingMechanicSink();
        untargeted.Emit(BuildWorld(module, 15.1f, self, [self, mt, st], [self, mt, st, boss], boss), sink1);
        Assert.Equal(st.EntityId, Assert.Single(sink1.Hazards).OwnerEntityId);

        // 2. AddBait 将 Cast 合并到纯 Icon 条目时，权威更早 cast.EndSec 覆盖默认估算。
        var merge = new BaitAwayComponent(module, HazardShape.Circle, param1: 5f, actionId: 40002u, iconId: 502u, defaultDurationSec: 10f);
        merge.OnEventIcon(in mt, 502u, mt.EntityId, nowSec: 10.0f);
        merge.OnCastStarted(in boss, new ActorCastInfo { ActionId = 40002u, TargetEntityId = mt.EntityId, EndSec = 13.0f }, nowSec: 10.1f);
        var sink2 = new RecordingMechanicSink();
        merge.Emit(BuildWorld(module, 10.2f, self, [self, mt], [self, mt, boss], boss), sink2);
        Assert.Equal(13.0f, Assert.Single(sink2.Hazards).EndSec, precision: 2);

        // 3. 纯连线触发（ActionId=0, IconId=0）回退使用 TetherId。
        var tetherOnly = new BaitAwayComponent(module, HazardShape.Circle, param1: 5f, tetherId: 88u, isTankBuster: true);
        tetherOnly.OnTethered(in boss, new ActorTetherEvent { TetherId = 88u, TargetEntityId = mt.EntityId }, nowSec: 10.0f);
        var sink3 = new RecordingMechanicSink();
        tetherOnly.Emit(BuildWorld(module, 10.1f, self, [self, mt], [self, mt, boss], boss), sink3);
        Assert.Equal(88u, Assert.Single(sink3.CombatHints).ActionOrStatusId);
        Assert.Equal(88u ^ unchecked((uint)mt.EntityId), Assert.Single(sink3.Hazards).Id);

        // 4. 非 IconSourceDataId 绑定源实体死亡后停止发射（不得回退到 PrimaryBoss）。
        var deadAdd = new EncounterActor { EntityId = 901UL, PositionYalms = new Vector3(-10f, 0f, 0f), IsHostile = true, IsDead = true, PartySlot = -1 };
        var deadSourceBait = new BaitAwayComponent(module, HazardShape.Rect, param1: 30f, param2: 3f, actionId: 40003u, tetherId: 89u);
        deadSourceBait.OnTethered(in deadAdd, new ActorTetherEvent { TetherId = 89u, TargetEntityId = mt.EntityId }, nowSec: 10.0f);
        var sink4 = new RecordingMechanicSink();
        deadSourceBait.Emit(BuildWorld(module, 10.1f, self, [self, mt], [self, mt, deadAdd, boss], boss), sink4);
        Assert.Empty(sink4.Hazards);
    }

    [Fact]
    public void ChainsAndTetherComponent_OptInRelative_Continuous_Clamped_ReverseUntether_RetetherReset_AndDeadPartnerSkip()
    {
        var module = new TestEncounterModule();
        var arena20 = ArenaBoundsSpec.Circle(Vector2.Zero, 20f);
        var self = new EncounterActor { EntityId = 100UL, PositionYalms = Vector3.Zero, Role = JobRole.MagicDps, PartySlot = 0 };
        var partnerFar = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(18f, 0f, 0f), Role = JobRole.Healer, PartySlot = 1 };
        var partnerClose = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(5f, 0f, 0f), Role = JobRole.Healer, PartySlot = 1 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(0f, 0f, -5f), IsHostile = true, PartySlot = -1 };

        // 默认 RelativeBreakDeltaYalms == 0f 且 DurationSec 对齐为 15f。
        var defaultChains = new Chains(module, tetherId: 9u, breakDistanceYalms: 20f);
        var defaultTether = new TetherComponent(module, tetherId: 9u, TetherMechanicKind.Chains, distanceYalms: 20f);
        Assert.Equal(0f, defaultChains.RelativeBreakDeltaYalms);
        Assert.Equal(0f, defaultTether.RelativeBreakDeltaYalms);
        Assert.Equal(15f, defaultChains.DurationSec);
        Assert.Equal(15f, defaultTether.DurationSec);

        // 显式启用相对增量后在 Initial=10 < BreakDistance=20 区间保持连续（max(20, 10+12)=22），消除阶跃。
        var optInChains = new Chains(module, tetherId: 9u, breakDistanceYalms: 20f, relativeBreakDeltaYalms: 12f);
        var partner10 = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(10f, 0f, 0f), Role = JobRole.Healer, PartySlot = 1 };
        var largeArena = ArenaBoundsSpec.Circle(Vector2.Zero, 40f);
        optInChains.OnTethered(in self, new ActorTetherEvent { TetherId = 9u, TargetEntityId = partner10.EntityId }, nowSec: 1.0f);
        var w1 = BuildWorld(module, 1.1f, self, [self, partner10], [self, partner10, boss], boss, arenaOverride: largeArena);
        optInChains.Update(in w1);
        var s1 = new RecordingMechanicSink();
        optInChains.Emit(in w1, s1);
        Assert.Equal(22f, Assert.Single(s1.CoupledBands).MinDistanceYalms, precision: 2);

        // 重连线必须重置 HasInitialDistance。
        optInChains.OnTethered(in self, new ActorTetherEvent { TetherId = 9u, TargetEntityId = partnerClose.EntityId }, nowSec: 2.0f);
        var w2 = BuildWorld(module, 2.1f, self, [self, partnerClose], [self, partnerClose, boss], boss, arenaOverride: largeArena);
        optInChains.Update(in w2);
        var s2 = new RecordingMechanicSink();
        optInChains.Emit(in w2, s2);
        Assert.Equal(20f, Assert.Single(s2.CoupledBands).MinDistanceYalms, precision: 2);

        // 超出场地极限时裁剪到 partner 可达最大跨度（partner 在 (18,0)，圆半径 20-0.5=19.5 => 最大 37.5）。
        var hugeChains = new Chains(module, tetherId: 9u, breakDistanceYalms: 50f);
        hugeChains.OnTethered(in self, new ActorTetherEvent { TetherId = 9u, TargetEntityId = partnerFar.EntityId }, nowSec: 3.0f);
        var wClamp = BuildWorld(module, 3.1f, self, [self, partnerFar], [self, partnerFar, boss], boss, arenaOverride: arena20);
        hugeChains.Update(in wClamp);
        var sClamp = new RecordingMechanicSink();
        hugeChains.Emit(in wClamp, sClamp);
        Assert.Equal(37.5f, Assert.Single(sClamp.CoupledBands).MinDistanceYalms, precision: 2);

        // 死亡队友跳过 Emit。
        var deadPartner = partnerFar with { IsDead = true };
        var sDead = new RecordingMechanicSink();
        hugeChains.Emit(BuildWorld(module, 3.2f, self, [self, deadPartner], [self, deadPartner, boss], boss, arenaOverride: arena20), sDead);
        Assert.Empty(sDead.CoupledBands);
        Assert.Empty(sDead.Goals);

        // 反向 OnUntethered(partner -> self) 正确清除。
        hugeChains.OnUntethered(in partnerFar, new ActorTetherEvent { TetherId = 9u, TargetEntityId = self.EntityId }, nowSec: 3.3f);
        var sUntethered = new RecordingMechanicSink();
        hugeChains.Emit(in wClamp, sUntethered);
        Assert.Empty(sUntethered.CoupledBands);
    }

    [Fact]
    public void OmenGeometryParser_EnforcesFanSkip_RejectsLeadingZeroUnderscore_MinOuter_AndIteratesMatches()
    {
        // 纯扇形后跟类似月环后缀时，跳过非扇形 Donut* 正则。
        var fanWithSuffix = OmenGeometryParser.Parse("m0820_fan60_d3010_01k1");
        Assert.True(fanWithSuffix.ConeHalfAngleRad > 0f);
        Assert.Equal(0f, fanWithSuffix.DonutInnerRatio);

        // 拒绝前导零变体后缀 _01。
        Assert.Equal(0f, OmenGeometryParser.Parse("m0830_donut30_01_k1").DonutInnerRatio);

        // TryParseFanDonut 强制外径最小值 >= 2。
        Assert.Equal(0f, OmenGeometryParser.Parse("m0943_fan90_1_0_t1").DonutInnerRatio);

        // 首个匹配校验失败时继续 m.NextMatch()。
        var nextMatch = OmenGeometryParser.Parse("m0820_d0205_d3010_01k1");
        Assert.Equal(10f / 30f, nextMatch.DonutInnerRatio, precision: 4);
        var nextFan = OmenGeometryParser.Parse("fan999_fan60_01");
        Assert.Equal(30f * (MathF.PI / 180f), nextFan.ConeHalfAngleRad, precision: 4);
    }

    private sealed class CustomDiffMultiBossScript : MultiBossEncounterScript
    {
        public TestEncounterModule Stage { get; }

        public override string DutyKey => "test_multiboss_null_combat";
        public override uint TerritoryId => 9997u;

        public CustomDiffMultiBossScript()
        {
            var outer = ArenaBoundsSpec.Circle(Vector2.Zero, 20f).WithCutouts([ArenaCutout.Circle(Vector2.Zero, 4f)]);
            Stage = new TestEncounterModule(outer);
            RegisterBoss(Stage, 0x777u);
        }
    }

    [Fact]
    public void MultiBossEncounterScript_UnifiesNullInCombatSemanticsAndCachesCustomDiffBounds()
    {
        var script = new CustomDiffMultiBossScript();
        var tracker = new EncounterWorldTracker();

        // Boss 存在以激活阶段 0。
        var frameWithBoss = new CombatFrame
        {
            Header = new CombatFrameHeader(SampledAtMs: 1000L, TerritoryId: 9997u, RuntimeSessionId: 1UL),
            Player = new PlayerSnapshot(1UL, JobId.Warrior, 100, new Vector3(10f, 0f, 0f), 0f, 100, 100, 10_000, 10_000, InCombat: null),
            Entities = new[]
            {
                new EntitySnapshot(
                    10UL, 0x777u, CombatEntityCategory.Hostile, Vector3.Zero, 4f, 0f,
                    false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
                {
                    IsBoss = true,
                    ObjectKind = EntityObjectKind.BattleNpc
                }
            }
        };
        script.SyncActiveBoss(in frameWithBoss);
        Assert.Equal(0, script.ActiveBossIndex);

        // Boss 暂离场地外 + Player.InCombat == null：Update 不得误调用 ResetRun / _activeIndex = -1。
        var frameNullCombatOutside = new CombatFrame
        {
            Header = new CombatFrameHeader(SampledAtMs: 2000L, TerritoryId: 9997u, RuntimeSessionId: 1UL),
            Player = new PlayerSnapshot(1UL, JobId.Warrior, 100, new Vector3(30f, 0f, 0f), 0f, 100, 100, 10_000, 10_000, InCombat: null),
            Entities = Array.Empty<EntitySnapshot>()
        };
        script.SyncActiveBoss(in frameNullCombatOutside);
        var worldNull = tracker.ProcessFrame(in frameNullCombatOutside, script.ActiveBossModule);
        script.Update(in worldNull);
        Assert.Equal(0, script.ActiveBossIndex);

        // 显式 InCombat == false 且在场地外时才释放阶段。
        var frameOutOfCombat = new CombatFrame
        {
            Header = new CombatFrameHeader(SampledAtMs: 3000L, TerritoryId: 9997u, RuntimeSessionId: 1UL),
            Player = new PlayerSnapshot(1UL, JobId.Warrior, 100, new Vector3(30f, 0f, 0f), 0f, 100, 100, 10_000, 10_000, InCombat: false),
            Entities = Array.Empty<EntitySnapshot>()
        };
        script.SyncActiveBoss(in frameOutOfCombat);
        Assert.Equal(-1, script.ActiveBossIndex);
    }

    [Fact]
    public void P2Components_CombatHintsRefreshTrigger_SharedTankbusterEventCast_AndGazeTimeout()
    {
        var module = new TestEncounterModule();
        var self = new EncounterActor { EntityId = 100UL, PositionYalms = Vector3.Zero, Role = JobRole.Tank, PartySlot = 0 };
        var boss = new EncounterActor
        {
            EntityId = 900UL,
            PositionYalms = new Vector3(0f, 0f, -5f),
            IsHostile = true,
            IsCasting = true,
            CastActionId = 60001u,
            CastRemainingSec = 7.5f,
            PartySlot = -1
        };

        // CombatHintsComponent：CastStarted 首帧无 EndSec（回退 +4s）后，Update 随 IsCasting 追上刷新为 10.1 + 7.5 = 17.6s。
        var hints = new CombatHintsComponent(module, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 60001u, Severity = 3, HintCode = "rw" }
        ]);
        hints.OnCastStarted(in boss, new ActorCastInfo { ActionId = 60001u, EndSec = 0f }, nowSec: 10.0f);
        var wHints = BuildWorld(module, 10.1f, self, [self], [self, boss], boss);
        hints.Update(in wHints);
        var hintSink = new RecordingMechanicSink();
        hints.Emit(in wHints, hintSink);
        Assert.Equal(17.6f, Assert.Single(hintSink.CombatHints).TriggerAtSec, precision: 2);

        // SharedTankbusterComponent：OnEventCast 立即清除活跃死刑。
        var sharedTb = new SharedTankbusterComponent(module, radiusYalms: 5f, actionId: 60002u);
        sharedTb.OnCastStarted(in boss, new ActorCastInfo { ActionId = 60002u, TargetEntityId = self.EntityId, EndSec = 15.0f }, nowSec: 10.0f);
        sharedTb.OnEventCast(in boss, new ActorCastInfo { ActionId = 60002u }, nowSec: 15.0f);
        var tbSink = new RecordingMechanicSink();
        sharedTb.Emit(BuildWorld(module, 15.05f, self, [self], [self, boss], boss), tbSink);
        Assert.Empty(tbSink.CombatHints);

        // Gaze：Update 超时清理过期凝视（超过 +0.25s 读条后宽限期后清理）。
        var gaze = new Gaze(module, actionId: 60003u);
        gaze.OnCastStarted(in boss, new ActorCastInfo { ActionId = 60003u, EndSec = 14.0f }, nowSec: 10.0f);
        var wGazeGrace = BuildWorld(module, 14.2f, self, [self], [self, boss], boss);
        gaze.Update(in wGazeGrace);
        var graceSink = new RecordingMechanicSink();
        gaze.Emit(in wGazeGrace, graceSink);
        Assert.Single(graceSink.Kinematics);

        var wGazeExpired = BuildWorld(module, 14.3f, self, [self], [self, boss], boss);
        gaze.Update(in wGazeExpired);
        var gazeSink = new RecordingMechanicSink();
        gaze.Emit(in wGazeExpired, gazeSink);
        Assert.Empty(gazeSink.Kinematics);
    }

    [Fact]
    public void Gaze_RetainsForbiddenFacingThroughPostCastGraceAfterCastFinishedAndExpiresCleanly()
    {
        var module = new TestEncounterModule();
        var self = new EncounterActor { EntityId = 100UL, PositionYalms = Vector3.Zero, Role = JobRole.MeleeDps, PartySlot = 0 };
        var boss = new EncounterActor { EntityId = 900UL, PositionYalms = new Vector3(0f, 0f, -5f), IsHostile = true, PartySlot = -1 };
        var gaze = new Gaze(module, actionId: 60004u);

        var cast = new ActorCastInfo { ActionId = 60004u, EndSec = 14.0f };
        gaze.OnCastStarted(in boss, in cast, nowSec: 10.0f);
        Assert.Equal(1, gaze.ActiveCount);

        // 客户端 CastFinished 在 14.0s 到达：不立即删除，保留 +0.25s 服务端快照宽限期。
        gaze.OnCastFinished(in boss, in cast, nowSec: 14.0f);
        Assert.Equal(1, gaze.ActiveCount);

        var wAt1420 = BuildWorld(module, 14.20f, self, [self], [self, boss], boss);
        gaze.Update(in wAt1420);
        var sink1420 = new RecordingMechanicSink();
        gaze.Emit(in wAt1420, sink1420);
        var emitted = Assert.Single(sink1420.Kinematics);
        Assert.Equal(KinematicsKind.Gaze, emitted.Kind);
        Assert.Equal(60004u, emitted.ActionId);
        Assert.Equal(boss.EntityId, emitted.SourceEntityId);
        Assert.Equal(14.0f, emitted.EndSec);

        // 超过 +0.25s 宽限期后由 Update 干净清理。
        var wAt1426 = BuildWorld(module, 14.26f, self, [self], [self, boss], boss);
        gaze.Update(in wAt1426);
        Assert.Equal(0, gaze.ActiveCount);
        var sink1426 = new RecordingMechanicSink();
        gaze.Emit(in wAt1426, sink1426);
        Assert.Empty(sink1426.Kinematics);

        // 施法取消与目标死亡仍立即清理，不额外保留宽限期。
        gaze.OnCastStarted(in boss, new ActorCastInfo { ActionId = 60004u, EndSec = 24.0f }, nowSec: 20.0f);
        gaze.OnCastCancelled(in boss, new ActorCastInfo { ActionId = 60004u }, nowSec: 22.0f);
        Assert.Equal(0, gaze.ActiveCount);

        gaze.OnCastStarted(in boss, new ActorCastInfo { ActionId = 60004u, EndSec = 34.0f }, nowSec: 30.0f);
        gaze.OnActorDeath(in boss, nowSec: 32.0f);
        Assert.Equal(0, gaze.ActiveCount);
    }

    [Fact]
    public void Gaze_StripsNpcCastFinishDelayAndDoesNotDriftEndSecForward()
    {
        var module = new TestEncounterModule();
        var self = new EncounterActor { EntityId = 100UL, PositionYalms = Vector3.Zero, Role = JobRole.MagicDps, PartySlot = 0 };
        var bossCastingStart = new EncounterActor
        {
            EntityId = 900UL,
            PositionYalms = new Vector3(-53f, 0f, -57f),
            IsHostile = true,
            PartySlot = -1,
            IsCasting = true,
            CastActionId = 36297u,
            CastTotalSec = 4.7f,
            CastRemainingSec = 4.633f,
            EffectiveResolveRemainingSec = 4.933f
        };
        var gaze = new Gaze(module, actionId: 36297u);

        // 真机 116.191s 起手 4.7s 读条：RawCastEndSec 为读条本体结束时刻 120.824s，EndSec 含 +0.30s 尾延迟为 121.124s。
        var startCast = new ActorCastInfo
        {
            ActionId = 36297u,
            EndSec = 116.191f + 4.933f,
            RawCastEndSec = 116.191f + 4.633f
        };
        gaze.OnCastStarted(in bossCastingStart, in startCast, nowSec: 116.191f);
        var sinkStart = new RecordingMechanicSink();
        var wStart = BuildWorld(module, 116.191f, self, [self], [self, bossCastingStart], bossCastingStart);
        gaze.Emit(in wStart, sinkStart);
        var expectedEnd = 116.191f + 4.633f;
        Assert.Equal(expectedEnd, Assert.Single(sinkStart.Kinematics).EndSec, precision: 3);

        // 读条满条前 120.391s：EndSec 未被后推，处于 0.65s 预锁窗内。
        var bossPre = bossCastingStart with { CastRemainingSec = 0.433f, EffectiveResolveRemainingSec = 0.733f };
        var wPre = BuildWorld(module, 120.391f, self, [self], [self, bossPre], bossPre);
        gaze.Update(in wPre);
        var sinkPre = new RecordingMechanicSink();
        gaze.Emit(in wPre, sinkPre);
        var preEnd = Assert.Single(sinkPre.Kinematics).EndSec;
        Assert.Equal(expectedEnd, preEnd, precision: 3);
        Assert.True(preEnd - 120.391f <= 0.65f);

        // 读条已满等待 CastFinished 期间（120.89s 与 121.05s，客户端本体剩余为 0，resolve 剩余仍为 0.30s）：
        // 仍保持活跃且 emitEndSec 贴住 nowSec，不提前解除也不无限后推原 EndSec。
        var bossTail = bossCastingStart with { CastRemainingSec = 0f, EffectiveResolveRemainingSec = 0.30f };
        var wTail1 = BuildWorld(module, 120.89f, self, [self], [self, bossTail], bossTail);
        gaze.Update(in wTail1);
        var sinkTail1 = new RecordingMechanicSink();
        gaze.Emit(in wTail1, sinkTail1);
        Assert.Equal(120.89f, Assert.Single(sinkTail1.Kinematics).EndSec, precision: 3);

        var wTail2 = BuildWorld(module, 121.05f, self, [self], [self, bossTail], bossTail);
        gaze.Update(in wTail2);
        var sinkTail2 = new RecordingMechanicSink();
        gaze.Emit(in wTail2, sinkTail2);
        Assert.Equal(121.05f, Assert.Single(sinkTail2.Kinematics).EndSec, precision: 3);

        // 121.191s 收到 CastFinished：保留 +0.25s 宽限期并在 121.45s 干净移除。
        gaze.OnCastFinished(in bossTail, new ActorCastInfo { ActionId = 36297u }, nowSec: 121.191f);
        var wGrace = BuildWorld(module, 121.40f, self, [self], [self, bossTail], bossTail);
        gaze.Update(in wGrace);
        Assert.Equal(1, gaze.ActiveCount);
        var wExpired = BuildWorld(module, 121.45f, self, [self], [self, bossTail], bossTail);
        gaze.Update(in wExpired);
        Assert.Equal(0, gaze.ActiveCount);
    }

    [Fact]
    public void SpreadFromCastComponent_StuckLowRemainingCast_ExpiresAfterAnchorEndCap()
    {
        var module = new TestEncounterModule();
        var comp = new SpreadFromCastComponent(module, actionId: 61001u, radiusYalms: 5f);
        var self = new EncounterActor { EntityId = 100UL, PositionYalms = Vector3.Zero, Role = JobRole.MagicDps, PartySlot = 0 };
        var ally = new EncounterActor { EntityId = 101UL, PositionYalms = new Vector3(10f, 0f, 0f), Role = JobRole.Healer, PartySlot = 1 };
        var boss = new EncounterActor
        {
            EntityId = 900UL,
            PositionYalms = new Vector3(0f, 0f, -5f),
            IsHostile = true,
            PartySlot = -1,
            IsCasting = true,
            CastActionId = 61001u,
            CastRemainingSec = 5.0f
        };

        comp.OnCastStarted(in boss, new ActorCastInfo { ActionId = 61001u, TargetEntityId = ally.EntityId, EndSec = 15.0f }, nowSec: 10.0f);
        Assert.Equal(1, comp.SpreadCount);

        // CastRemainingSec > 0.05f 推进 EndSec 时同步更新 AnchorEndSec（12.0 + 3.5 = 15.5s）。
        var bossExtended = boss with { CastRemainingSec = 3.5f };
        var wExtend = BuildWorld(module, 12.0f, self, [self, ally], [self, ally, bossExtended], bossExtended);
        comp.Update(in wExtend);
        Assert.Equal(1, comp.SpreadCount);

        // 客户端卡在 CastRemainingSec <= 0.05f 且未发 CastFinished：在 AnchorEndSec + 1.50s (17.0s) 前保持活跃。
        var bossStuck = boss with { CastRemainingSec = 0.01f };
        var wInCap1 = BuildWorld(module, 15.6f, self, [self, ally], [self, ally, bossStuck], bossStuck);
        comp.Update(in wInCap1);
        Assert.Equal(1, comp.SpreadCount);

        var wInCap2 = BuildWorld(module, 16.9f, self, [self, ally], [self, ally, bossStuck], bossStuck);
        comp.Update(in wInCap2);
        Assert.Equal(1, comp.SpreadCount);

        // 超过 AnchorEndSec + 1.50s (17.0s) 硬上限后不再无限续命，在宽限期过后正常过期移除。
        var wPastCap = BuildWorld(module, 17.35f, self, [self, ally], [self, ally, bossStuck], bossStuck);
        comp.Update(in wPastCap);
        Assert.Equal(0, comp.SpreadCount);
    }
}
