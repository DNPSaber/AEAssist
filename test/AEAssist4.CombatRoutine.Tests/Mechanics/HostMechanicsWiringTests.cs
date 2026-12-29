using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Phase 1A/1D 宿主机制接线端到端验证测试：
/// 覆盖 MultiBossEncounterScript 事件派发、按 ID 抑制、Freezing 持续移动语义、
/// T1314 Catoblepas 岩石遮挡/分散护岩全流程、Headmarker 提前量以及意外受击追踪器过滤。
/// </summary>
public sealed class HostMechanicsWiringTests
{
    private const ulong LocalPlayerId = 268637223UL;
    private const ulong AllyId = 1073747996UL;
    private const ulong BossId = 1073748261UL;
    private const ulong Rock11Id = 1073748251UL;
    private const ulong Rock13Id = 1073748253UL;

    private sealed class FixedClock : IComputeClock
    {
        public long ElapsedMicroseconds { get; set; }
    }

    private sealed class StubGeometryData : IMemApiData
    {
        private readonly Dictionary<uint, ActionGeometryInfo> _map;
        private readonly Dictionary<uint, byte> _statusCategories;

        public StubGeometryData(params (uint Id, ActionGeometryInfo Info)[] entries)
            : this(entries, [])
        {
        }

        public StubGeometryData((uint Id, ActionGeometryInfo Info)[] entries, (uint StatusId, byte Category)[] statusCategories)
        {
            _map = entries.ToDictionary(e => e.Id, e => e.Info);
            _statusCategories = statusCategories.ToDictionary(s => s.StatusId, s => s.Category);
        }

        public string? GetActionName(uint id) => null;
        public byte? GetStatusCategory(uint statusId) => _statusCategories.TryGetValue(statusId, out var cat) ? cat : null;
        public bool TryGetActionText(uint id, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }
        public string? GetItemName(uint id) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public bool TryGetActionGeometry(uint id, out ActionGeometryInfo info) => _map.TryGetValue(id, out info);
    }

    [Fact]
    public void EncounterHostDispatchesCastDestroyedAndMapEffectIntoMultiBossScript()
    {
        const uint territoryId = 9931u;
        var tempDir = Path.Combine(Path.GetTempPath(), "ae4-host-dispatch-" + Guid.NewGuid().ToString("N"));
        var scriptDir = Path.Combine(tempDir, "scripts", "custom_multi");
        Directory.CreateDirectory(scriptDir);
        try
        {
            var manifest = new DutyManifest
            {
                Entries =
                [
                    new DutyManifestEntry
                    {
                        DutyKey = "dispatch_multi",
                        TerritoryId = territoryId,
                        HasCustomScript = true,
                        ScriptDirectory = "scripts/custom_multi"
                    }
                ]
            };
            var manifestDir = Path.Combine(tempDir, "global", "duties");
            Directory.CreateDirectory(manifestDir);
            File.WriteAllText(Path.Combine(manifestDir, "manifest.json"), JsonSerializer.Serialize(manifest));
            File.WriteAllText(Path.Combine(scriptDir, "MultiSpyScript.cs"), $$"""
                using AEAssist4.Mechanics;

                namespace TestDispatchScripts;

                public sealed class MultiSpyScript : MultiBossEncounterScript
                {
                    public override string DutyKey => "dispatch_multi";
                    public override uint TerritoryId => {{territoryId}}u;

                    public MultiSpyScript()
                    {
                        RegisterBoss(new Boss1Mod(), 18497u, ArenaBoundsSpec.Rect(new Vector2(84f, 370f), 19.5f, 19.5f));
                        RegisterBoss(new Boss1Mod(), 18498u);
                    }

                    private sealed class Boss1Mod : EncounterModule
                    {
                        public Boss1Mod() : base(ArenaBoundsSpec.Rect(new Vector2(84f, 370f), 19.5f, 19.5f))
                        {
                            ActivatePersistentComponent(new SpyComp(this));
                        }

                        protected override void OnInitializeComponents()
                        {
                            ActivatePersistentComponent(new SpyComp(this));
                        }

                        protected override EncounterStateMachine BuildStateMachine()
                        {
                            var b = new EncounterStateMachineBuilder();
                            b.Phase("boss1", p => p.Timeout(1u, 999f, "idle"));
                            return b.Build();
                        }
                    }

                    private sealed class SpyComp(EncounterModule module) : EncounterComponent(module)
                    {
                        private int _casts;
                        private int _destroyed;
                        private int _mapEffects;

                        public override void Reset()
                        {
                            _casts = 0;
                            _destroyed = 0;
                            _mapEffects = 0;
                        }

                        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                        {
                            if (cast.ActionId == 43330u)
                                _casts++;
                        }

                        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
                        {
                            if (actor.DataId == 0x4843u)
                                _destroyed++;
                        }

                        public override void OnMapEffect(in MapEffectEvent mapEffect)
                        {
                            if (mapEffect.Index == 0x11 && mapEffect.State == 0x00020001u)
                                _mapEffects++;
                        }

                        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                        {
                            // 用 3 个 RadarMarker 编码回调命中数（仅用于验证宿主确实派发）。
                            if (_casts > 0)
                                sink.SubmitRadarMarker(new RadarMarkerSpec { Id = 1u, Label = "cast", PosXZ = Vector2.Zero });
                            if (_destroyed > 0)
                                sink.SubmitRadarMarker(new RadarMarkerSpec { Id = 2u, Label = "destroyed", PosXZ = Vector2.Zero });
                            if (_mapEffects > 0)
                                sink.SubmitRadarMarker(new RadarMarkerSpec { Id = 3u, Label = "mapeffect", PosXZ = Vector2.Zero });
                            if (world.TryGetWaymark(0, out var mark) && world.GetTargetSignObjectId(0) == {{BossId}}UL)
                                sink.SubmitRadarMarker(new RadarMarkerSpec { Id = 4u, Label = "waymark", PosXZ = new Vector2(mark.X, mark.Z) });
                        }
                    }
                }
                """);

            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.CustomDutiesDirectory = tempDir;
            using var host = new EncounterHost(config, computeClock: new FixedClock());
            Assert.True(host.PrewarmTerritoryForReplay(territoryId, TimeSpan.FromSeconds(30)));
            Assert.True(host.IsCustomScriptActive);

            var sink = new EncounterMechanicSink();
            var boss = new EntitySnapshot(BossId, 18497u, CombatEntityCategory.Hostile, new Vector3(84f, 0f, 370f), 4f, 0f,
                false, true, 43330u, 7000L, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null);
            var rock = new EntitySnapshot(Rock11Id, 0x4843u, CombatEntityCategory.Friendly, new Vector3(89.5f, 0f, 380f), 1.5f, 0f,
                false, false, null, null, false, false, false, false, 100u, 100u, 0u, 0u, null)
            {
                ObjectKind = EntityObjectKind.BattleNpc
            };

            // Frame 1: Boss + rock appear, CastStarted 43330 + MapEffect 0x11.
            var f1 = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, territoryId, 1UL),
                Encounter = new EncounterSnapshot { TerritoryId = territoryId },
                Player = new PlayerSnapshot(LocalPlayerId, JobId.BlackMage, 100, new Vector3(84f, 0f, 379f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
                Entities = new[] { boss, rock },
                Events = new CombatEventBatch(984L, 1_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
                {
                    new(CombatEventKind.CastStarted, BossId, 43330u, 1_000L, 1, 1),
                    new(CombatEventKind.MapEffect, 0UL, 0x00020001u, 1_000L, 1, 2, AuxiliaryValue: 0x11u)
                })
            };
            sink.BeginFrame(1f);
            Assert.True(host.EvaluateFrame(in f1, 1f, 1L, sink));
            Assert.Equal("boss1", host.ActiveStageId);
            Assert.Equal(2, sink.RadarMarkers.Length);

            // Frame 2: rock disappears -> OnActorDestroyed must fire.
            var f2 = new CombatFrame
            {
                Header = new CombatFrameHeader(2_000L, territoryId, 1UL),
                Encounter = new EncounterSnapshot { TerritoryId = territoryId },
                Player = f1.Player,
                Entities = new[] { boss }
            };
            sink.BeginFrame(2f);
            Assert.True(host.EvaluateFrame(in f2, 2f, 1L, sink));
            Assert.Equal(3, sink.RadarMarkers.Length);

            var nextBoss = boss with { DataId = 18498u, IsCasting = false, CastActionId = null, CastRemainingMs = null };
            var stageChange = f2 with
            {
                Header = new CombatFrameHeader(3_000L, territoryId, 1UL),
                Entities = new[] { nextBoss },
                FieldWaymarks = new FieldWaymarkSnapshot().With(FieldWaymarkSlot.A, new Vector3(88f, 0f, 371f)),
                TargetSigns = new TargetSignSnapshot().With(TargetSignSlot.Attack1, BossId)
            };
            sink.BeginFrame(3f);
            Assert.True(host.EvaluateFrame(in stageChange, 3f, 1L, sink));
            Assert.Equal(1, sink.RadarMarkers.Length);
            Assert.Equal(new Vector2(88f, 371f), sink.RadarMarkers[0].PosXZ);

            var cleared = stageChange with
            {
                Header = new CombatFrameHeader(4_000L, territoryId, 1UL),
                FieldWaymarks = default,
                TargetSigns = default
            };
            sink.BeginFrame(4f);
            Assert.True(host.EvaluateFrame(in cleared, 4f, 1L, sink));
            Assert.True(sink.RadarMarkers.IsEmpty);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void PerIdSuppressionHidesOwnedCastAndHeadmarkerWhileKeepingUnhandledEventsActive()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(10f);
        sink.RegisterOwnedActionId(43330u);
        sink.RegisterOwnedHeadmarkerId(641u);

        var data = new StubGeometryData(
            (43330u, new ActionGeometryInfo(CastType: 2, EffectRange: 30, XAxisModifier: 0)),
            (49999u, new ActionGeometryInfo(CastType: 2, EffectRange: 6, XAxisModifier: 0)));
        var sensor = new AutoHazardSensor(data);

        var bossOwned = new EntitySnapshot(BossId, 18497u, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 0f), 4f, 0f,
            false, true, 43330u, 7000L, true, true, false, true, 100u, 100u, 0u, 0u, null);
        var addUnhandled = new EntitySnapshot(999UL, 18498u, CombatEntityCategory.Hostile, new Vector3(10f, 0f, 0f), 1f, 0f,
            false, true, 49999u, 3000L, true, true, false, true, 100u, 100u, 0u, 0u, null);
        var ally = new PartyMemberSnapshot(1, AllyId, JobId.Paladin, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = new Vector3(5f, 0f, 5f),
            IsTargetable = true
        };

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1314u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.BlackMage, 100, new Vector3(0f, 0f, 5f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
            Entities = new[] { bossOwned, addUnhandled },
            Party = new[] { ally },
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.Headmarker, BossId, 641u, 10_000L, 1, 1, TargetObjectId: AllyId),
                new(CombatEventKind.Headmarker, BossId, 777u, 10_000L, 1, 2, TargetObjectId: AllyId)
            })
        };

        Span<HazardPrimitive> sensed = new HazardPrimitive[8];
        Span<HazardMetadata> meta = stackalloc HazardMetadata[8];
        var count = sensor.SenseHazards(
            in frame, sensed, meta, nowSec: 10f,
            suppressGenericEventHazards: false,
            engineOwnedActionIds: sink.EngineOwnedActionIds,
            engineOwnedHeadmarkerIds: sink.EngineOwnedHeadmarkerIds);

        Assert.Equal(2, count);
        Assert.Equal(49999u, meta[0].ActionId);
        Assert.Equal(HazardSourceKind.AutoCast, meta[0].Source);
        Assert.Equal(777u, meta[1].ActionId);
        Assert.Equal(HazardSourceKind.AutoEvent, meta[1].Source);
        // Generic Headmarker 必须有正的提前量（StartSec > nowSec），不再 0s 慌乱触发急停。
        Assert.True(sensed[1].StartSec > 10f, $"Expected Headmarker StartSec > nowSec, got {sensed[1].StartSec}.");
        Assert.True(sensed[1].EndSec > sensed[1].StartSec);
    }

    [Fact]
    public void KinematicsFreezingDoesNotEmitStillnessWindowOrSuppressActions()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(5f);
        sink.SubmitKinematicsOverride(new KinematicsSpec
        {
            Kind = KinematicsKind.Freezing,
            OriginXZ = Vector2.Zero,
            StartSec = 5f,
            EndSec = 8f,
            TargetPartyMask = PartyBitMask.All8
        });

        Assert.Equal(WorldSpecialMode.Freezing, sink.ImminentSpecialMode);
        Assert.False(sink.StillnessWindow.IsActive);
        Assert.False(sink.SuppressActions);

        // 对比 Pyretic 仍须正常触发 StillnessWindow 与 SuppressActions。
        sink.BeginFrame(5f);
        sink.SubmitKinematicsOverride(new KinematicsSpec
        {
            Kind = KinematicsKind.Pyretic,
            OriginXZ = Vector2.Zero,
            StartSec = 5f,
            EndSec = 8f,
            TargetPartyMask = PartyBitMask.All8
        });
        Assert.Equal(WorldSpecialMode.Pyretic, sink.ImminentSpecialMode);
        Assert.True(sink.StillnessWindow.IsActive);
        Assert.True(sink.SuppressActions);
    }

    private sealed class T1314Boss1Module : EncounterModule
    {
        public static readonly uint[] RockDataIds = [0x4851u, 0x4843u, 0x4842u];
        public ArenaObstacleTracker Obstacles { get; }

        public T1314Boss1Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(84f, 370f), 19.5f, 19.5f))
        {
            Obstacles = ActivatePersistentComponent(new ArenaObstacleTracker(
                this,
                ArenaBoundsSpec.Rect(new Vector2(84f, 370f), 19.5f, 19.5f),
                RockDataIds,
                [
                    ArenaObstacleCutoutDef.Rock(0x11, new Vector2(89.5f, 380.0f), 1.5f),
                    ArenaObstacleCutoutDef.Rock(0x13, new Vector2(97.5f, 383.0f), 1.5f)
                ]));
            ActivatePersistentComponent(new SpreadFromCastComponent(
                this, actionId: 43333u, radiusYalms: 5f, suppressHeadmarkerId: 641u,
                protectObstacleDataIds: RockDataIds, skipCoveredByActionIds: [43332u]));
            ActivatePersistentComponent(new LineOfSightAoeComponent(
                this, actionId: 43330u, maxRangeYalms: 30f, blockerDataIds: RockDataIds,
                mode: LineOfSightMode.Radial, blockersImpassable: true, defaultDurationSec: 7f));
        }

        protected override EncounterStateMachine BuildStateMachine()
        {
            var b = new EncounterStateMachineBuilder();
            b.Phase("d121treno_catoblepas", p => p.Timeout(1u, 999f, "idle"));
            return b.Build();
        }
    }

    [Fact]
    public void T1314Boss1ThunderIISpreadProtectsRocksAndBedevilingLightHidesBehindSurvivingRock()
    {
        var module = new T1314Boss1Module();
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();

        var boss = new EntitySnapshot(BossId, 18497u, CombatEntityCategory.Hostile, new Vector3(84f, 0f, 370f), 4f, 0f,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null);
        var rock11 = new EntitySnapshot(Rock11Id, 0x4843u, CombatEntityCategory.Friendly, new Vector3(89.5f, 0f, 380.0f), 1.5f, 0f,
            false, false, null, null, false, false, false, false, 100u, 100u, 0u, 0u, null)
        { ObjectKind = EntityObjectKind.BattleNpc };
        var rock13 = new EntitySnapshot(Rock13Id, 0x4843u, CombatEntityCategory.Friendly, new Vector3(97.5f, 0f, 383.0f), 1.5f, 0f,
            false, false, null, null, false, false, false, false, 100u, 100u, 0u, 0u, null)
        { ObjectKind = EntityObjectKind.BattleNpc };

        // 1. Thunder II Spread (43333) targets player -> suppresses Headmarker 641 and emits rock protection zones.
        var fSpread = new CombatFrame
        {
            Header = new CombatFrameHeader(17_453L, 1314u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.BlackMage, 100, new Vector3(89.1f, 0f, 381.9f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
            Entities = new[] { boss, rock11, rock13 },
            Events = new CombatEventBatch(17_437L, 17_453L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, 1073748276UL, 43333u, 17_453L, 1, 1, TargetObjectId: LocalPlayerId),
                new(CombatEventKind.Headmarker, BossId, 641u, 17_453L, 1, 2, TargetObjectId: AllyId)
            })
        };
        var wSpread = tracker.ProcessFrame(in fSpread, activeModule: module);
        sink.BeginFrame(wSpread.NowSec);
        module.Update(in wSpread);
        module.Emit(in wSpread, sink);

        Assert.Contains(43333u, sink.EngineOwnedActionIds.ToArray());
        Assert.Contains(641u, sink.EngineOwnedHeadmarkerIds.ToArray());
        Assert.Contains(43330u, sink.EngineOwnedActionIds.ToArray());
        Assert.Equal(2, sink.Hazards.Length);

        var sensor = new AutoHazardSensor(new MockMemApiData());
        Span<HazardPrimitive> sensed = new HazardPrimitive[8];
        Assert.Equal(0, sensor.SenseHazards(
            in fSpread, sensed, Span<HazardMetadata>.Empty, wSpread.NowSec,
            suppressGenericEventHazards: false,
            engineOwnedActionIds: sink.EngineOwnedActionIds,
            engineOwnedHeadmarkerIds: sink.EngineOwnedHeadmarkerIds));

        // 2. Rock 0x11 destroyed via MapEffect + actor removal; Boss casts Bedeviling Light (43330).
        var fLoS = new CombatFrame
        {
            Header = new CombatFrameHeader(27_169L, 1314u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.BlackMage, 100, new Vector3(91.5f, 0f, 382.0f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
            Entities = new[] { boss with { IsCasting = true, CastActionId = 43330u, CastRemainingMs = 7000L }, rock13 },
            Events = new CombatEventBatch(27_153L, 27_169L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.CastFinished, 1073748276UL, 43333u, 22_453L, 1, 3),
                new(CombatEventKind.MapEffect, 0UL, 0x00020001u, 22_821L, 1, 4, AuxiliaryValue: 0x11u),
                new(CombatEventKind.CastStarted, BossId, 43330u, 27_169L, 1, 5)
            })
        };
        var wLoS = tracker.ProcessFrame(in fLoS, activeModule: module);
        sink.BeginFrame(wLoS.NowSec);
        module.Update(in wLoS);
        module.Emit(in wLoS, sink);

        Assert.Equal(1, module.Obstacles.ActiveCutoutCount);
        Assert.Single(sink.Hazards.ToArray());
        Assert.Equal(HazardKind.LineOfSight, sink.Hazards[0].Kind);
        Assert.Equal((byte)1, sink.Hazards[0].LoSBlockerCount);

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(sink.ArenaBounds);
        var playerState = SolverPlayerState.Standing(new Vector2(91.5f, 382.0f), 6f);
        var result = solver.Solve(ws, in domain, sink.Hazards, GoalSpec.None(), in playerState, wLoS.NowSec + 1.05f, SolverConfig.Default);

        Assert.NotEqual(SolveTier.Unavoidable, result.Tier);
        Assert.True(result.NeedsMove);
        // 目标必须在存活岩石 0x13 (97.5, 383.0) 后方（远离 Boss (84, 370) 的阴影内）。
        var bossToRock = Vector2.Normalize(new Vector2(97.5f, 383.0f) - new Vector2(84f, 370f));
        var rockToTarget = result.TargetPoint - new Vector2(97.5f, 383.0f);
        Assert.True(Vector2.Dot(rockToTarget, bossToRock) > 0f, $"Expected LoS target behind Rock 0x13, got {result.TargetPoint}.");
        Assert.True(sink.Hazards[0].SignedDistance(result.TargetPoint) >= 0f, $"Expected target inside safe LoS shadow, got sdf={sink.Hazards[0].SignedDistance(result.TargetPoint)}.");
    }

    [Fact]
    public void UnplannedHitTrackerIgnoresAutoAttacksAndCatchesUnavoidableAndStatusOnlyHits()
    {
        var data = new StubGeometryData(
            (43328u, new ActionGeometryInfo(CastType: 1, EffectRange: 0, XAxisModifier: 0, Range: 25, TargetArea: false, OmenId: 0)),
            (43332u, new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0, Range: 30, TargetArea: true, OmenId: 1)));
        var tracker = new MechanicsUnplannedHitTracker(data);

        var player = new PlayerSnapshot(LocalPlayerId, JobId.BlackMage, 100, new Vector3(89f, 0f, 381f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true);

        // 1. Non-cast auto-attack (CastType=1, OmenId=0) must be ignored.
        var fAuto = new CombatFrame
        {
            Header = new CombatFrameHeader(1_000L, 1314u, 1UL),
            Player = player,
            Events = new CombatEventBatch(984L, 1_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.ActionEffect, BossId, 43328u, 1_000L, 1, 1, TargetObjectId: LocalPlayerId, AuxiliaryValue: 38_069u),
                new(CombatEventKind.ActionEffect, BossId, 870u, 1_000L, 1, 2, TargetObjectId: LocalPlayerId, AuxiliaryValue: 12_000u)
            })
        };
        tracker.ObserveFrame(in fAuto, playerThoughtSafe: true, "tier=L0Stay");
        Assert.Equal(0, tracker.TotalHitCount);

        // 2. Unavoidable-tier real mechanic hit (43332) must be recorded.
        var fUnavoidable = new CombatFrame
        {
            Header = new CombatFrameHeader(22_407L, 1314u, 1UL),
            Player = player,
            Events = new CombatEventBatch(22_391L, 22_407L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, 1073748269UL, 43332u, 17_453L, 1, 3),
                new(CombatEventKind.ActionEffect, 1073748269UL, 43332u, 22_407L, 1, 4, TargetObjectId: LocalPlayerId, AuxiliaryValue: 11_403u)
            })
        };
        tracker.ObserveFrame(in fUnavoidable, playerThoughtSafe: false, "tier=Unavoidable", isUnavoidable: true);
        Assert.Equal(1, tracker.TotalHitCount);

        // 3. Cast-telegraphed zero-damage status-only hit (43330) + hostile StatusApplied (5058 Petrification) must be recorded.
        var fStatusOnly = new CombatFrame
        {
            Header = new CombatFrameHeader(34_114L, 1314u, 1UL),
            Player = player,
            Events = new CombatEventBatch(34_098L, 34_114L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossId, 43330u, 27_169L, 1, 5),
                new(CombatEventKind.ActionEffect, BossId, 43330u, 34_114L, 1, 6, TargetObjectId: LocalPlayerId, AuxiliaryValue: 0u),
                new(CombatEventKind.StatusApplied, BossId, 5058u, 34_638L, 1, 7, TargetObjectId: LocalPlayerId, AuxiliaryValue: 1u)
            })
        };
        tracker.ObserveFrame(in fStatusOnly, playerThoughtSafe: false, "tier=Unavoidable", isUnavoidable: true);
        Assert.Equal(3, tracker.TotalHitCount);
    }

    [Fact]
    public void UnplannedHitTrackerIgnoresFriendlyPetBuffsButStillCatchesUntargetableHostileHelpers()
    {
        const ulong petId = 1073771960UL;
        const ulong helperId = 1073772009UL;
        var data = new StubGeometryData(
            entries:
            [
                (16867u, new ActionGeometryInfo(CastType: 1, EffectRange: 0, XAxisModifier: 0, Range: 30, TargetArea: false, OmenId: 0)),
                (15822u, new ActionGeometryInfo(CastType: 11, EffectRange: 40, XAxisModifier: 6, Range: 0, TargetArea: false, OmenId: 188))
            ],
            statusCategories:
            [
                (687u, (byte)1),  // Beneficial buff (Damage Up)
                (1789u, (byte)2)  // Detrimental debuff (Vulnerability Up)
            ]);
        var tracker = new MechanicsUnplannedHitTracker(data);

        var player = new PlayerSnapshot(LocalPlayerId, JobId.BlackMage, 71, new Vector3(-23f, 0f, 237f), 0f, 18_436u, 18_436u, 10_000u, 10_000u, InCombat: true);
        var party = new PartyMemberSnapshot[]
        {
            new(1, LocalPlayerId, JobId.BlackMage, 71, 18_436u, 18_436u, 10_000u, 10_000u, false),
            new(2, AllyId, JobId.Scholar, 71, 14_273u, 14_273u, 10_000u, 10_000u, false)
        };
        var entities = new EntitySnapshot[]
        {
            // Friendly pet owned by Scholar party member.
            new(petId, 10184u, CombatEntityCategory.Friendly, new Vector3(-20f, 0f, 234f), 0.675f, 0f, false, false, null, null,
                IsTargetable: false, IsHostile: false, IsDead: false, InCombat: true, 100u, 100u, 0u, 0u, null)
            {
                OwnerObjectId = AllyId
            },
            // Untargetable boss helper NPC (Category is Friendly in live game snapshots, OwnerObjectId is null).
            new(helperId, 10390u, CombatEntityCategory.Friendly, new Vector3(-26f, 0f, 235f), 1.1f, 0f, false, false, null, null,
                IsTargetable: false, IsHostile: false, IsDead: false, InCombat: true, 100u, 100u, 0u, 0u, null)
        };

        // 1. Party pet buff cast (16867 aux=0) + beneficial status (687 Category=1) must be ignored in both overloads.
        var fPet = new CombatFrame
        {
            Header = new CombatFrameHeader(1_000L, 837u, 1UL),
            Player = player,
            Party = party,
            Entities = entities,
            Events = new CombatEventBatch(984L, 1_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, petId, 16867u, 900L, 1, 1),
                new(CombatEventKind.ActionEffect, petId, 16867u, 1_000L, 1, 2, TargetObjectId: LocalPlayerId, AuxiliaryValue: 0u),
                new(CombatEventKind.StatusApplied, petId, 687u, 1_000L, 1, 3, TargetObjectId: LocalPlayerId, AuxiliaryValue: 1u)
            })
        };
        tracker.ObserveFrame(in fPet, playerThoughtSafe: true, "tier=L0Stay");
        Assert.Equal(0, tracker.TotalHitCount);

        var forensicCtx = new UnplannedHitContext
        {
            MechanicHint = "tier=L0Stay",
            PlayerThoughtSafe = true,
            SolverTier = SolveTier.L0Stay,
            NeedsMove = false,
            ControlMovement = true
        };
        var fPetForensic = fPet with
        {
            Header = new CombatFrameHeader(1_100L, 837u, 1UL),
            Events = new CombatEventBatch(1_084L, 1_100L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.ActionEffect, petId, 16867u, 1_100L, 1, 4, TargetObjectId: LocalPlayerId, AuxiliaryValue: 0u),
                new(CombatEventKind.StatusApplied, petId, 687u, 1_100L, 1, 5, TargetObjectId: LocalPlayerId, AuxiliaryValue: 1u)
            })
        };
        tracker.ObserveFrame(in fPetForensic, in forensicCtx);
        Assert.Equal(0, tracker.TotalHitCount);

        // 2. Untargetable boss helper (10390) damage (15822) + detrimental status (1789 Category=2) must BOTH still be recorded.
        var fHelper = fPet with
        {
            Header = new CombatFrameHeader(2_000L, 837u, 1UL),
            Events = new CombatEventBatch(1_984L, 2_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, helperId, 15822u, 1_500L, 1, 6),
                new(CombatEventKind.ActionEffect, helperId, 15822u, 2_000L, 1, 7, TargetObjectId: LocalPlayerId, AuxiliaryValue: 20_478u),
                new(CombatEventKind.StatusApplied, helperId, 1789u, 2_050L, 1, 8, TargetObjectId: LocalPlayerId, AuxiliaryValue: 2u)
            })
        };
        tracker.ObserveFrame(in fHelper, in forensicCtx);
        Assert.Equal(2, tracker.TotalHitCount);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void AvoidedGazeIgnoresOnlyMatchingZeroDamageEffect(bool inverted, bool forensic)
    {
        const uint action = 7949u;
        var tracker = new MechanicsUnplannedHitTracker();
        var sink = new EncounterMechanicSink();
        var gaze = new Gaze(new T1314Boss1Module(), action, invertLookAt: inverted);
        var caster = new EncounterActor { EntityId = BossId, PositionYalms = new Vector3(23.941f, -167.5f, -483.543f) };
        var cast = new ActorCastInfo { ActionId = action, EndSec = 49.6f };
        gaze.OnCastStarted(in caster, in cast, 45.2f);
        sink.BeginFrame(3_103.418f);
        sink.SetEncounterTimeOffset(3_054.082f);
        gaze.Emit(default, sink);

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(3_103_418L, 1143u, 1UL),
            Player = new PlayerSnapshot
            {
                ObjectId = LocalPlayerId, PositionYalms = new Vector3(31.644f, -167.614f, -465.561f),
                FacingRadians = inverted ? -2.737f : 0.405f, InCombat = true
            },
            Events = new CombatEventBatch(3_099_247L, 3_103_418L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossId, action, 3_099_247L, 1, 1),
                new(CombatEventKind.CastStarted, BossId, 43330u, 3_099_247L, 1, 2)
            })
        };
        var context = new UnplannedHitContext { PlayerThoughtSafe = true, ActiveGazes = sink.Gazes };
        tracker.ObserveFrame(in frame, in context);
        gaze.OnCastFinished(in caster, in cast, 49.59f);
        sink.BeginFrame(3_103.673f);
        context = new UnplannedHitContext { PlayerThoughtSafe = true, ActiveGazes = sink.Gazes };
        var effect = new CombatEvent(CombatEventKind.ActionEffect, BossId, action, 3_103_673L, 1, 3,
            TargetObjectId: AllyId) { TargetsLocalPlayer = true };
        var resolved = frame with
        {
            Header = new CombatFrameHeader(3_103_673L, 1143u, 1UL),
            Events = new CombatEventBatch(3_103_418L, 3_103_673L, new EventLoss(EventLossKind.Complete, null), new[] { effect })
        };
        if (forensic)
            tracker.ObserveFrame(in resolved, in context);
        else
            tracker.ObserveFrame(in resolved, playerThoughtSafe: true);
        Assert.Equal(0, tracker.TotalHitCount);

        var confirmed = resolved with
        {
            Header = new CombatFrameHeader(3_103_689L, 1143u, 1UL),
            Events = new CombatEventBatch(3_103_673L, 3_103_689L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                effect with { SourceSequence = 4, ActionId = 43330u },
                effect with { SourceSequence = 5, AuxiliaryValue = 800u },
                new(CombatEventKind.StatusApplied, BossId, 5058u, 3_103_689L, 1, 6, TargetObjectId: LocalPlayerId)
            })
        };
        tracker.ObserveFrame(in confirmed, in context);
        Assert.Equal(3, tracker.TotalHitCount);

        // 读条快照朝向安全时，仅在延迟 ActionEffect 帧转向危险朝向仍应按快照判定为已规避（不计受击）。
        var delayedUnsafeTurn = resolved with
        {
            Player = resolved.Player with { FacingRadians = inverted ? 0.405f : -2.737f },
            Header = new CombatFrameHeader(3_103_705L, 1143u, 1UL),
            Events = new CombatEventBatch(3_103_689L, 3_103_705L, new EventLoss(EventLossKind.Complete, null),
                new[] { effect with { SourceSequence = 7, ObservedAtMs = 3_103_705L } })
        };
        tracker.ObserveFrame(in delayedUnsafeTurn, in context);
        Assert.Equal(3, tracker.TotalHitCount);

        // 新一轮凝视在读条快照时即朝向危险方向，结算的零伤害 ActionEffect 必须计入非预期受击。
        var secondCast = new ActorCastInfo { ActionId = action, EndSec = 59.6f };
        gaze.OnCastStarted(in caster, in secondCast, 55.2f);
        sink.BeginFrame(3_113.418f);
        gaze.Emit(default, sink);
        var unsafeSnapshot = frame with
        {
            Header = new CombatFrameHeader(3_113_418L, 1143u, 1UL),
            Player = frame.Player with { FacingRadians = inverted ? 0.405f : -2.737f },
            Events = new CombatEventBatch(3_109_247L, 3_113_418L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.CastStarted, BossId, action, 3_109_247L, 1, 8) })
        };
        var unsafeSnapshotContext = new UnplannedHitContext { PlayerThoughtSafe = true, ActiveGazes = sink.Gazes };
        tracker.ObserveFrame(in unsafeSnapshot, in unsafeSnapshotContext);
        gaze.OnCastFinished(in caster, in secondCast, 59.59f);
        sink.BeginFrame(3_113.673f);
        var unsafeResolved = unsafeSnapshot with
        {
            Header = new CombatFrameHeader(3_113_673L, 1143u, 1UL),
            Events = new CombatEventBatch(3_113_418L, 3_113_673L, new EventLoss(EventLossKind.Complete, null),
                new[] { effect with { SourceSequence = 9, ObservedAtMs = 3_113_673L } })
        };
        var unsafeResolvedContext = new UnplannedHitContext { PlayerThoughtSafe = true, ActiveGazes = sink.Gazes };
        tracker.ObserveFrame(in unsafeResolved, in unsafeResolvedContext);
        Assert.Equal(4, tracker.TotalHitCount);
    }

    [Fact]
    public void BuildHintsContextRecommendsSafeTeleportAllyWhenWalkIsUnavoidableWithShortEmergencyTarget()
    {
        var config = new Configuration();
        using var host = new EncounterHost(config);
        var sensor = new AutoHazardSensor(new StubGeometryData());
        var perceptionPipe = new EncounterPerceptionPipeline(config, host, sensor);

        var playerPos = new Vector2(-23.431f, 237.624f);
        var safeAllyPos = new Vector2(-9.506f, 257.130f);
        var arena = ArenaBounds.CreateCircle(new Vector2(-15f, 240f), 25f, playerEdgeInsetYalms: 0.5f);
        var domain = WalkableDomain.FromArena(arena);

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 837u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.BlackMage, 71, new Vector3(playerPos.X, 0f, playerPos.Y), 0f, 18_436u, 18_436u, 10_000u, 10_000u, InCombat: true),
            Party = new PartyMemberSnapshot[]
            {
                new(1, LocalPlayerId, JobId.BlackMage, 71, 18_436u, 18_436u, 10_000u, 10_000u, false) { PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y), IsTargetable = true },
                new(2, AllyId, JobId.Scholar, 71, 14_273u, 14_273u, 10_000u, 10_000u, false) { PositionYalms = new Vector3(safeAllyPos.X, 0f, safeAllyPos.Y), IsTargetable = true }
            }
        };

        ReadOnlySpan<HazardPrimitive> hazards =
        [
            HazardPrimitive.CreateCross(new Vector2(-26.017f, 234.974f), 0f, 40f, 3f, startSec: 10.04f, endSec: 10.39f, id: 15822u)
        ];

        var perception = new PerceptionFrameSnapshot
        {
            IsActive = true,
            IsFrameExecutable = true,
            InCombat = true,
            ControlMovement = true,
            HasEncounterEngine = true,
            NowSec = 10.0f,
            NowMs = 10_000L,
            SafetyMarginYalms = 0.25f,
            PlayerPos3D = new Vector3(playerPos.X, 0f, playerPos.Y),
            PlayerXZ = playerPos,
            Arena = arena,
            Domain = domain
        };
        var objective = new CombatObjectiveFrameOutput
        {
            IsTurretMode = true,
            MoveSpeedYalmsPerSec = 7.8f,
            MergedHazardCount = hazards.Length
        };
        var solveOut = new TacticalSolveFrameOutput
        {
            Domain = domain,
            Result = new SolverResult
            {
                Tier = SolveTier.Unavoidable,
                UrgencyTier = GuideUrgencyTier.Unavoidable,
                Regime = CasterMovementRegime.EmergencyBreak,
                NeedsMove = true,
                PlanNeedsMove = true,
                TargetPoint = new Vector2(-23.480f, 237.593f),
                NextWaypoint = new Vector2(-23.480f, 237.593f),
                RequiredMoveDistanceYalms = 0.058f,
                EarliestThreatSec = 10.04f,
                TimeUntilMandatoryMoveSec = 0f,
                SlackToDeadlineSec = -0.40f
            }
        };
        var sink = new EncounterMechanicSink();
        var gate = new GuardGateOutput();
        var solverCfg = SolverConfig.CasterTurret;

        var hints = WorldHintsAndEdgeLogSystem.BuildHintsContext(
            in frame, perceptionPipe, in perception, in objective, in solveOut, sink,
            hazards, hazards, ReadOnlySpan<HazardPrimitive>.Empty, in gate, in solverCfg,
            safetyMarginYalms: 0.25f, takeoverActive: true, isNonHazardApproachOrDrift: false,
            stationDisplacedDurationMs: 0, knockbackLeadMs: 3000L, raidwideLeadMs: 5000L, tankBusterLeadMs: 5000L);

        Assert.Equal(AllyId, hints.RecommendedTeleportAllyObjectId);
        Assert.True(hints.IsTeleportLandingSafe);
        Assert.True(hints.TeleportGainYalms >= 8.0f, $"Expected rescue gain >= 8.0y, got {hints.TeleportGainYalms:F2}.");
    }

    [Fact]
    public void AutoHazardSensorSuppressesLineStackHeadmarker719WhileKeepingUnknownHeadmarkerActive()
    {
        var data = new StubGeometryData();
        var sensor = new AutoHazardSensor(data);
        var ally = new PartyMemberSnapshot(1, AllyId, JobId.Paladin, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = new Vector3(88.5f, 0f, 96.2f),
            IsTargetable = true
        };
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1361u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.BlackMage, 100, new Vector3(99f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
            Party = new[] { ally },
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.Headmarker, BossId, 719u, 10_000L, 1, 1, TargetObjectId: AllyId),
                new(CombatEventKind.Headmarker, BossId, 558u, 10_000L, 1, 2, TargetObjectId: AllyId)
            })
        };

        var hazards = new HazardPrimitive[8];
        Span<HazardMetadata> meta = stackalloc HazardMetadata[8];
        var count = sensor.SenseHazards(in frame, hazards, meta, nowSec: 10.0f);

        Assert.Equal(1, count);
        Assert.Equal(558u, meta[0].ActionId);
    }

    [Fact]
    public void MechanicsSolverHintsAdapter_FreezingHoldsCastsWithoutSuppressingActions_WhilePyreticAndNoMovementKeepSemantics()
    {
        var stay = new SolverResult { NeedsMove = false, PlanNeedsMove = false, TimeUntilMandatoryMoveSec = float.PositiveInfinity, Tier = SolveTier.L0Stay };

        var freezingCtx = MechanicsSolverHintsContext.Create(10_000L) with
        {
            ImminentSpecialMode = WorldSpecialMode.Freezing,
            SuppressActions = false,
            IsDashSafe = true,
            IsFixedDashSafe = true,
            IsBackdashSafe = true
        };
        var freezingOut = MechanicsSolverHintsAdapter.Convert(in stay, in freezingCtx);
        Assert.Equal(WorldSpecialMode.Freezing, freezingOut.WorldHints.ImminentSpecialMode);
        Assert.False(freezingOut.SuppressActions);
        Assert.False(freezingOut.ForceCancelCast);
        Assert.True(freezingOut.HoldCasts);
        Assert.Equal(0L, freezingOut.MaxCastTimeMs);
        Assert.Equal(0L, freezingOut.WorldHints.MaxCastTimeMs);
        Assert.Equal(0L, freezingOut.WorldHints.MaxStationaryMs);
        Assert.False(freezingOut.IsTerrainOnlyCastLimit);

        var pyreticCtx = MechanicsSolverHintsContext.Create(10_000L) with
        {
            ImminentSpecialMode = WorldSpecialMode.Pyretic,
            SuppressActions = false
        };
        var pyreticOut = MechanicsSolverHintsAdapter.Convert(in stay, in pyreticCtx);
        Assert.Equal(WorldSpecialMode.Pyretic, pyreticOut.WorldHints.ImminentSpecialMode);
        Assert.True(pyreticOut.SuppressActions);

        var noMoveCtx = MechanicsSolverHintsContext.Create(10_000L) with
        {
            ImminentSpecialMode = WorldSpecialMode.NoMovement,
            SuppressActions = false,
            IsDashSafe = true,
            IsFixedDashSafe = true,
            IsBackdashSafe = true
        };
        var noMoveOut = MechanicsSolverHintsAdapter.Convert(in stay, in noMoveCtx);
        Assert.Equal(WorldSpecialMode.NoMovement, noMoveOut.WorldHints.ImminentSpecialMode);
        Assert.False(noMoveOut.SuppressActions);
        Assert.False(noMoveOut.WorldHints.IsDashSafe);
        Assert.False(noMoveOut.WorldHints.IsFixedDashSafe);
        Assert.False(noMoveOut.WorldHints.IsBackdashSafe);

        // 防御性校验：即使 StillnessWindow 误带 Freezing，同步护栏也不得将 SuppressActions 置为 true。
        var guard = new SyncRealtimeGuard();
        var guardRes = guard.Evaluate(
            new RealtimeGuardInput
            {
                CurrentEpoch = 1UL,
                SampledAtMs = 1_000L,
                NowSec = 1.0f,
                SelfPositionXZ = Vector2.Zero,
                MoveSpeedYalmsPerSec = 6.0f,
                IsCasting = true,
                LatencyBudget = LatencyBudgetModel.Default,
                WalkableDomain = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded()),
                Goal = GoalSpec.None(),
                StillnessWindow = new StillnessWindowSpec
                {
                    IsActive = true,
                    Mode = WorldSpecialMode.Freezing,
                    StartSec = 0.5f,
                    ScheduledEndSec = 3.0f
                }
            },
            ReadOnlySpan<HazardPrimitive>.Empty,
            ReadOnlySpan<ForbiddenFacingArc>.Empty);
        Assert.False(guardRes.SuppressActions);
        Assert.False(guardRes.StopAutoAttack);
        Assert.False(guardRes.ForceCancelCast);
    }
}
