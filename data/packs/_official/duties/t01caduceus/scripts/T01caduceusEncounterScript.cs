using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T01caduceus;

/// <summary>
/// Generated from BossModReborn CFC 93 for duty 't01caduceus' (Territory 241).
/// </summary>
public sealed class T01caduceusEncounterScript : MultiBossEncounterScript
{
    public const string Key = "t01caduceus";
    public const uint MapTerritoryId = 241u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T01caduceusEncounterScript()
    {
        RegisterBoss(new T01ADSModule(), [0x887u]);
        RegisterBoss(new T01CaduceusModule(), [0x7D7u]);
    }

    private sealed class T01ADSModule : EncounterModule
    {
        public T01ADSModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-3f, 27f), 7f, 28f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Raid/T01Caduceus/T01ADS.cs
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2000680u, dropActionId: 1220u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1378u, HazardShape.Circle, 5.15f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 1.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1450u, HazardShape.Rect, 32.3f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1448u, HazardShape.Circle, 8.3f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x888u, 0x889u, 0x88Au], priority: 5, reasonCode: "ot_add_node"));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 1447u, StatusId = 0u, Severity = 4, HintCode = "interrupt_high_voltage" },
            ]));
            ActivatePersistentComponent(new AdsInterruptPriorityComponent(this));
        }

        // Highlights ADS as interrupt priority target while HighVoltage is casting (BMR T01ADS.CalculateModuleAIHints).
        private sealed class AdsInterruptPriorityComponent : EncounterComponent
        {
            private const uint BossDataId = 0x887u;
            private const uint HighVoltageActionId = 1447u;

            public AdsInterruptPriorityComponent(EncounterModule module) : base(module) { }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!world.HasPrimaryBoss || world.PrimaryBoss.IsDead || world.PrimaryBoss.DataId != BossDataId)
                    return;
                if (world.PrimaryBoss.IsCasting && world.PrimaryBoss.CastActionId == HighVoltageActionId)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = world.PrimaryBoss.EntityId,
                        DataId = BossDataId,
                        Kind = PriorityTargetKind.Interrupt,
                        Priority = 30,
                        ReasonCode = "interrupt_high_voltage"
                    });
                }
            }
        }
    }

    private sealed class T01CaduceusModule : EncounterModule
    {
        public T01CaduceusModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-26f, -407f), 35f, 43f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Raid/T01Caduceus/T01Caduceus.cs
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2001137u, dropActionId: 1214u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2001696u, dropActionId: 1210u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1209u, HazardShape.Cone, 9f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new HoodSwingCleaveComponent(this));
            ActivatePersistentComponent(new CaduceusPlatformsAndAiComponent(this));
        }

        // HoodSwing cleave with 18s cooldown forecast hint (BMR HoodSwing).
        private sealed class HoodSwingCleaveComponent : EncounterComponent
        {
            private const uint HoodSwingActionId = 1208u;
            private const float IntervalSec = 18f;

            private readonly Cleave _cleave;
            private float _lastBossCastSec;
            private bool _hasCast;

            public HoodSwingCleaveComponent(EncounterModule module) : base(module)
            {
                _cleave = new Cleave(module, HoodSwingActionId, HazardShape.Cone, 11f, 1.047f, enemyOids: [0x7D7u]);
            }

            public override void Reset()
            {
                _cleave.Reset();
                _lastBossCastSec = 0f;
                _hasCast = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => _cleave.RegisterOwnedIds(sink);
            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _cleave.OnCastStarted(in caster, in cast, nowSec);
            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _cleave.OnCastFinished(in caster, in cast, nowSec);

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == HoodSwingActionId && caster.DataId == 0x7D7u)
                {
                    _lastBossCastSec = nowSec;
                    _hasCast = true;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                _cleave.Emit(in world, sink);
                if (!_hasCast || !world.HasPrimaryBoss || world.PrimaryBoss.IsDead)
                    return;

                var remaining = MathF.Max(0f, IntervalSec - (world.NowSec - _lastBossCastSec));
                if (remaining <= 3f)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.TankBuster,
                        SourceEntityId = world.PrimaryBoss.EntityId,
                        TargetEntityId = world.PrimaryBoss.TargetId,
                        ActionOrStatusId = HoodSwingActionId,
                        TriggerAtSec = world.NowSec + remaining,
                        Severity = 3,
                        HintCode = "hood_swing_soon"
                    });
                }
            }
        }

        // Combines BMR Platforms (13 hex/oct platforms), CloneMerge tracking, and T01AI target priorities.
        private sealed class CaduceusPlatformsAndAiComponent : EncounterComponent
        {
            private const uint BossDataId = 0x7D7u;
            private const uint SlimeDataId = 0x7D8u;
            private const uint PlatformDataId = 0x1E8729u;
            private const uint SteelScalesStatusId = 349u;
            private const float HexSide = 9f;
            private const float HexX = HexSide * 0.8660254f;
            private const float HexZ = HexSide * 0.5f;
            private const float HexDistX = HexX * 2f;
            private const float HexDistZ = HexSide * 1.5f;
            private const float OctaLong = 13f;
            private const float OctaShort = 7f;

            private static readonly Vector2 BaseCenter = new(0.6f, -374f);
            private static readonly Vector2[] HexCenters = BuildHexCenters();
            private static readonly Vector2Buffer8[] PlatformPolys = BuildPlatformPolys();
            private static readonly byte[] PlatformVertexCounts = BuildPlatformVertexCounts();

            private uint _activePlatformMask;
            private float _explosionAtSec;
            private ulong _cloneEntityId;
            private float _cloneSpawnSec;
            private bool _cloneEverSeen;

            public CaduceusPlatformsAndAiComponent(EncounterModule module) : base(module) { }

            private static Vector2 HexCenter(int x, int y) =>
                new(BaseCenter.X - (x * HexDistX + ((y & 1) != 0 ? HexX : 0f)), BaseCenter.Y - (y * HexDistZ));

            private static Vector2[] BuildHexCenters() =>
            [
                HexCenter(0, 0), HexCenter(0, 1), HexCenter(1, 1),
                HexCenter(0, 2), HexCenter(1, 2), HexCenter(2, 2), HexCenter(3, 2),
                HexCenter(0, 3), HexCenter(1, 3), HexCenter(2, 3),
                HexCenter(1, 4), HexCenter(2, 4)
            ];

            private static byte[] BuildPlatformVertexCounts() =>
                [6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 6, 8];

            private static Vector2Buffer8[] BuildPlatformPolys()
            {
                var polys = new Vector2Buffer8[13];
                ReadOnlySpan<Vector2> offsets =
                [
                    new(HexX, -HexZ), new(HexX, HexZ), new(0f, HexSide),
                    new(-HexX, HexZ), new(-HexX, -HexZ), new(0f, -HexSide)
                ];
                for (var i = 0; i < 12; i++)
                {
                    var c = HexCenters[i];
                    var buf = default(Vector2Buffer8);
                    for (var v = 0; v < 6; v++)
                        buf[v] = c + offsets[v];
                    polys[i] = buf;
                }

                var octaOffset = new Vector2(OctaShort * 0.5f, (OctaLong - HexSide) * 0.5f);
                var oc = HexCenter(3, 4) - octaOffset;
                var ob = default(Vector2Buffer8);
                ob[0] = oc + new Vector2(octaOffset.X, -octaOffset.Y - HexSide);
                ob[1] = oc + new Vector2(octaOffset.X + HexX, -octaOffset.Y - HexZ);
                ob[2] = oc + new Vector2(octaOffset.X + HexX, octaOffset.Y + HexZ);
                ob[3] = oc + new Vector2(octaOffset.X, octaOffset.Y + HexSide);
                ob[4] = oc - new Vector2(octaOffset.X, -octaOffset.Y - HexSide);
                ob[5] = oc - new Vector2(octaOffset.X + HexX, -octaOffset.Y - HexZ);
                ob[6] = oc - new Vector2(octaOffset.X + HexX, octaOffset.Y + HexZ);
                ob[7] = oc - new Vector2(octaOffset.X, octaOffset.Y + HexSide);
                polys[12] = ob;
                return polys;
            }

            public override void Reset()
            {
                _activePlatformMask = 0u;
                _explosionAtSec = 0f;
                _cloneEntityId = 0UL;
                _cloneSpawnSec = 0f;
                _cloneEverSeen = false;
            }

            public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec)
            {
                if (actor.DataId != PlatformDataId)
                    return;

                var idx = 12;
                var pos = actor.PosXZ;
                for (var i = 0; i < 12; i++)
                {
                    if (Vector2.DistanceSquared(pos, HexCenters[i]) <= 4f)
                    {
                        idx = i;
                        break;
                    }
                }

                if (state == 2)
                {
                    _activePlatformMask |= 1u << idx;
                    _explosionAtSec = nowSec + 6f;
                }
                else
                {
                    _activePlatformMask &= ~(1u << idx);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_activePlatformMask != 0u && world.NowSec > _explosionAtSec + 1f)
                    _activePlatformMask = 0u;

                if (!world.HasPrimaryBoss)
                    return;

                if (_cloneEntityId == 0UL && world.PrimaryBoss.MaxHp > 0u && world.PrimaryBoss.CurrentHp <= world.PrimaryBoss.MaxHp / 2u)
                {
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        ref readonly var a = ref world.Actors[i];
                        if (a.DataId == BossDataId && a.EntityId != world.PrimaryBoss.EntityId && !a.IsDead)
                        {
                            _cloneEntityId = a.EntityId;
                            _cloneSpawnSec = world.NowSec;
                            _cloneEverSeen = true;
                            break;
                        }
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                // Submit active glowing platforms as polygon hazards (avoid standing unless deliberately spawning slime).
                if (_activePlatformMask != 0u)
                {
                    Span<Vector2> verts = stackalloc Vector2[8];
                    for (var i = 0; i < 13; i++)
                    {
                        if ((_activePlatformMask & (1u << i)) == 0u)
                            continue;
                        var vc = PlatformVertexCounts[i];
                        var buf = PlatformPolys[i];
                        for (var v = 0; v < vc; v++)
                            verts[v] = buf[v];
                        sink.SubmitHazard(HazardSpec.Polygon(
                            verts.Slice(0, vc),
                            world.NowSec,
                            MathF.Max(world.NowSec + 0.5f, _explosionAtSec),
                            id: PlatformDataId ^ ((uint)i + 1u),
                            dangerWeight: 2.5f));
                    }
                }

                // Slime kiting / target priority hints (BMR T01AI).
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == SlimeDataId && !a.IsDead && a.IsTargetable && a.MaxHp > 0u)
                    {
                        var lowHp = a.CurrentHp <= a.MaxHp / 5u;
                        if (!lowHp && a.TargetId == world.Player.EntityId)
                        {
                            sink.SubmitPriorityTarget(new PriorityTargetSpec
                            {
                                EntityId = a.EntityId,
                                DataId = SlimeDataId,
                                Kind = PriorityTargetKind.FocusAdd,
                                Priority = 30,
                                ReasonCode = "weaken_kited_slime"
                            });
                        }
                    }
                }

                if (!world.HasPrimaryBoss)
                    return;

                // Warn about SteelScales stacks and clone merge proximity/HP imbalance.
                if (world.HasStatus(world.PrimaryBoss.EntityId, SteelScalesStatusId))
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Mitigation,
                        SourceEntityId = world.PrimaryBoss.EntityId,
                        ActionOrStatusId = SteelScalesStatusId,
                        TriggerAtSec = world.NowSec + 1f,
                        Severity = 3,
                        HintCode = "steel_scales_buff"
                    });
                }

                if (_cloneEntityId != 0UL && world.TryFindActor(_cloneEntityId, out var clone) && !clone.IsDead && clone.IsTargetable)
                {
                    if (!world.PrimaryBoss.IsDead && world.PrimaryBoss.MaxHp > 0u)
                    {
                        var hpDiffPct = ((int)clone.CurrentHp - (int)world.PrimaryBoss.CurrentHp) * 100f / world.PrimaryBoss.MaxHp;
                        if (hpDiffPct > 5f)
                        {
                            sink.SubmitPriorityTarget(new PriorityTargetSpec
                            {
                                EntityId = clone.EntityId,
                                DataId = BossDataId,
                                Kind = PriorityTargetKind.FocusAdd,
                                Priority = 20,
                                ReasonCode = "balance_clone_hp"
                            });
                        }
                        if (Vector2.DistanceSquared(clone.PosXZ, world.PrimaryBoss.PosXZ) < 625f)
                        {
                            sink.SubmitCombatHint(new CombatHintSpec
                            {
                                Kind = CombatHintKind.TankSwap,
                                SourceEntityId = clone.EntityId,
                                TargetEntityId = world.PrimaryBoss.EntityId,
                                TriggerAtSec = MathF.Max(world.NowSec + 0.5f, _cloneSpawnSec + 20f),
                                Severity = 4,
                                HintCode = "separate_caduceus_clone"
                            });
                        }
                    }
                }
                else if (_cloneEverSeen && world.PrimaryBoss.IsDead)
                {
                    _cloneEntityId = 0UL;
                }
            }
        }
    }
}
