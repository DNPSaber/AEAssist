using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DG3d11145;

/// <summary>
/// Generated from BossModReborn CFC 242 for duty 'd_g3d1_1145' (Territory 1145).
/// </summary>
public sealed class DG3d11145EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_g3d1_1145";
    public const uint MapTerritoryId = 1145u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DG3d11145EncounterScript()
    {
        RegisterBoss(new D051MagnaRoaderModule(), [0x1AA9u]);
        RegisterBoss(new D053InfernoModule(), [0x1AAEu]);
        RegisterBoss(new D052SubjectNumberXXIVModule(), [0x3F3Bu]);
    }

    private sealed class D051MagnaRoaderModule : EncounterModule
    {
        public D051MagnaRoaderModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-212.99f, 186.99f), 19.55f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D05CastrumAbania/D051MagnaRoader.cs
            // Verified ActionIds (CrossCheckedCommunity BMR + CN Lumina, T1145/C242 Castrum Abania).
            var haywire = new WildSpeedHaywireComponent(this);
            ActivatePersistentComponent(haywire);
            ActivatePersistentComponent(new MagitekPulseTurretComponent(this, haywire));
            // 8336 (Magitek Pulse): Lumina cast=3.0s, ct=2, r=100, er=6, ta=true -> CastLocation.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8336u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            // 7957 (Magitek Fire II): Lumina cast=3.0s, ct=2, r=100, er=5, ta=true -> CastLocation.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7957u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 7958u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Tracks queued Wild Speed / Haywire charge rects (40.5x6) cleared on boss Fetters (1399).</summary>
        private sealed class WildSpeedHaywireComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint HaywireTelegraphActionId = 7960u;
            private const uint WildSpeedActionId = 8184u;
            private const uint FettersStatusId = 1399u;

            private struct ChargeLine
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly ChargeLine[] _lines = new ChargeLine[8];
            private int _count;

            public bool HasActiveLines => _count > 0;

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(HaywireTelegraphActionId);
                sink.RegisterOwnedActionId(WildSpeedActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != HaywireTelegraphActionId || _count >= _lines.Length)
                    return;
                var endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.5f) - 0.2f;
                _lines[_count++] = new ChargeLine
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = MathF.Max(nowSec + 0.1f, endSec)
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != WildSpeedActionId || _count == 0)
                    return;
                _count--;
                for (var i = 0; i < _count; i++)
                    _lines[i] = _lines[i + 1];
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == FettersStatusId && actor.DataId == 0x1AA9u)
                    _count = 0;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _lines[i].EndSec + 1.5f)
                    {
                        _count--;
                        for (var j = i; j < _count; j++)
                            _lines[j] = _lines[j + 1];
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var l = ref _lines[i];
                    var weight = i == 0 && _count > 1 ? 2.0f : 1.0f;
                    sink.SubmitHazard(HazardSpec.Rect(l.OriginXZ, l.FacingRad, 40.5f, 3f, MathF.Max(world.NowSec, l.EndSec - 0.35f), l.EndSec, id: HaywireTelegraphActionId + (uint)i, dangerWeight: weight, actionId: WildSpeedActionId));
                }
            }
        }

        /// <summary>Guides players to mini cannons during Haywire charges and prioritizes Optio adds otherwise.</summary>
        private sealed class MagitekPulseTurretComponent(EncounterModule module, WildSpeedHaywireComponent haywire) : EncounterComponent(module)
        {
            private const uint MiniCannonDataId = 0x1AACu;
            private const uint OptioDataId = 0x1AAAu;

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (haywire.HasActiveLines)
                {
                    var foundCannon = false;
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        ref readonly var cannon = ref world.Actors[i];
                        if (cannon.DataId != MiniCannonDataId || !cannon.IsTargetable || cannon.IsDead)
                            continue;
                        foundCannon = true;
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = cannon.PosXZ,
                            RadiusYalms = 3f,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 7f,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 6f,
                            IsMandatory = true
                        });
                    }

                    if (foundCannon)
                    {
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.Interrupt,
                            ActionOrStatusId = 7961u,
                            TriggerAtSec = world.NowSec + 1f,
                            Severity = 5,
                            HintCode = "use_turret_stun"
                        });
                    }
                    return;
                }

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var optio = ref world.Actors[i];
                    if (optio.DataId != OptioDataId || optio.IsDead || !optio.IsTargetable || !optio.IsHostile)
                        continue;
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = optio.EntityId,
                        DataId = optio.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 15,
                        ReasonCode = "legion_optio"
                    });
                }
            }
        }
    }

    private sealed class D053InfernoModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(282.5f, -27.25f);

        public D053InfernoModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 19.51f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D05CastrumAbania/D053Inferno.cs
            // Verified ActionIds (CrossCheckedCommunity BMR + CN Lumina, T1145/C242 Castrum Abania; physical boss 3).
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1AB0u], priority: 30, reasonCode: "death_claw"));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1AAFu], priority: 15, reasonCode: "legion_packer"));
            ActivatePersistentComponent(new RahuCometKnockbackComponent(this, ArenaCenter, 8328u, 5f));
            ActivatePersistentComponent(new RahuCometKnockbackComponent(this, ArenaCenter, 8329u, 10f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 74u, 10f, durationSec: 4.1f, clearActionId: 7978u));
            // 7975 (Ketu Slash/Cone): Lumina cast=4.0s, ct=3, r=0, er=20, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7975u, HazardShape.Cone, 20.5f, 0.175f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            // 7977 (3.0s) / 8334 (2.0s) / 8335 (2.0s) (Rahu Blaster): Lumina ct=4, r=100, er=40, xa=6, ta=true -> CastLocation.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7977u, HazardShape.Rect, 44.5f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8334u, HazardShape.Rect, 44.5f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8335u, HazardShape.Rect, 44.5f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2f));
            // 7979 / 8328 / 8329 (Rahu Comet): Lumina cast=3.5s, ct=2, r=100, er=40, ta=true -> CastLocation.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7979u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8328u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 8329u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new TetherComponent(this, 1u, TetherMechanicKind.StretchTether, distanceYalms: 10f));
            // 7976 (Ketu Wave): Lumina cast=4.0s, ct=2, r=100, er=10, ta=true -> CastLocation.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 7976u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 7974u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 8331u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 8332u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>Handles Rahu Comet radial knockback (5y or 10y) while steering safely toward arena center.</summary>
        private sealed class RahuCometKnockbackComponent(EncounterModule module, Vector2 center, uint actionId, float distanceYalms) : EncounterComponent(module)
        {
            private readonly KnockbackComponent _kb = new(module, actionId, distanceYalms, isRadial: true, ignoreImmunity: false, isDrawIn: false);
            private bool _active;
            private Vector2 _originXZ;
            private float _endSec;
            private int _ketuWaveCasts;

            public override void Reset()
            {
                _kb.Reset();
                _active = false;
                _ketuWaveCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => _kb.RegisterOwnedIds(sink);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                _kb.OnCastStarted(in caster, in cast, nowSec);
                if (cast.ActionId == 7976u)
                    _ketuWaveCasts++;
                if (cast.ActionId == actionId)
                {
                    _active = true;
                    _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3.5f;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                _kb.OnCastFinished(in caster, in cast, nowSec);
                if (cast.ActionId == 7976u && _ketuWaveCasts > 0)
                    _ketuWaveCasts--;
                if (cast.ActionId == actionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                _kb.Update(in world);
                if (_active && world.NowSec > _endSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                _kb.Emit(in world, sink);
                if (!_active || _ketuWaveCasts > 0)
                    return;
                var toCenter = center - _originXZ;
                if (toCenter.LengthSquared() < 0.01f)
                    return;
                var safePoint = _originXZ + Vector2.Normalize(toCenter) * 6f;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = safePoint,
                    RadiusYalms = 3f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = MathF.Max(world.NowSec, _endSec - 0.5f),
                    EndSec = _endSec,
                    IsMandatory = false
                });
            }
        }
    }

    private sealed class D052SubjectNumberXXIVModule : EncounterModule
    {
        public D052SubjectNumberXXIVModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(10.5f, 186.5f), 19.55f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D05CastrumAbania/D052SubjectNumberXXIV.cs
            // Verified ActionIds (CrossCheckedCommunity BMR + CN Lumina, T1145/C242 Castrum Abania; physical boss 2).
            ActivatePersistentComponent(new SparkingCurrentBaitComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 33461u, 5f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 33462u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 5f));
            // 33463 (Tri-fire cone): Lumina cast=4.0s, ct=13, r=0, er=60, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33463u, HazardShape.Cone, 60f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            // 33460 (Ice rect): Lumina cast=4.0s, ct=12, r=0, er=40, xa=4, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33460u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new TowerComponent(this, 33464u, defaultRadiusYalms: 5f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 33450u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 33452u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 33451u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 33453u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 33448u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 33449u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Tracks Sparking Current rect baits (20x6) from marker 33467 until hit 33466.</summary>
        private sealed class SparkingCurrentBaitComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint MarkerActionId = 33467u;
            private const uint HitActionId = 33466u;
            private struct Bait
            {
                public ulong CasterId;
                public ulong TargetId;
                public float EndSec;
            }

            private readonly Bait[] _baits = new Bait[4];
            private int _count;

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(MarkerActionId);
                sink.RegisterOwnedActionId(HitActionId);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == MarkerActionId && _count < _baits.Length)
                    _baits[_count++] = new Bait { CasterId = caster.EntityId, TargetId = cast.TargetEntityId, EndSec = nowSec + 5f };
                else if (cast.ActionId == HitActionId)
                    _count = 0;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _baits[i].EndSec + 0.5f)
                        _baits[i] = _baits[--_count];
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var b = ref _baits[i];
                    if (!world.TryFindActor(b.CasterId, out var caster) || !world.TryFindActor(b.TargetId, out var target))
                        continue;
                    var delta = target.PosXZ - caster.PosXZ;
                    if (delta.LengthSquared() < 0.01f)
                        continue;
                    sink.SubmitHazard(HazardSpec.Rect(caster.PosXZ, MechanicsMath.FacingFromDirection(delta), 20f, 3f, world.NowSec, b.EndSec, id: HitActionId + (uint)i, dangerWeight: 1.5f, actionId: HitActionId));
                }
            }
        }
    }
}
