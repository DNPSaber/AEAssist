using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DR2d21066;

/// <summary>
/// Generated from BossModReborn CFC 34 for duty 'd_r2d2_1066' (Territory 1066).
/// </summary>
public sealed class DR2d21066EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_r2d2_1066";
    public const uint MapTerritoryId = 1066u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DR2d21066EncounterScript()
    {
        RegisterBoss(new D041SerAdelphelModule(), [0x1051u]);
        RegisterBoss(new D042SerGrinnauxModule(), [0x1054u]);
        RegisterBoss(new D043SerCharibertModule(), [0x1056u]);
    }

    private sealed class D041SerAdelphelModule : EncounterModule
    {
        public D041SerAdelphelModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(0f, -100f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D04TheVault/D041SerAdelphel.cs
            ActivatePersistentComponent(new BrightSphereComponent(this));
            ActivatePersistentComponent(new ShiningBladeComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1099u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 4131u, iconId: 32u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new CleaveComponent(this, 4125u, HazardShape.Cone, 10.2f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x1051u]));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 4126u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 4127u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>Tracks BrightSphere orbs (6y circle) for 4.6s after spawn until Bright Flare fires.</summary>
        private sealed class BrightSphereComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SphereDataId = 0x1052u;
            private const uint BrightFlareActionId = 4132u;
            private readonly Vector2[] _positions = new Vector2[8];
            private readonly float[] _ends = new float[8];
            private int _count;

            public override void Reset() => _count = 0;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(BrightFlareActionId);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != SphereDataId || _count >= _positions.Length)
                    return;
                _positions[_count] = actor.PosXZ;
                _ends[_count] = nowSec + 4.6f;
                _count++;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != BrightFlareActionId || _count == 0)
                    return;
                _count--;
                for (var i = 0; i < _count; i++)
                {
                    _positions[i] = _positions[i + 1];
                    _ends[i] = _ends[i + 1];
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _ends[i] + 0.5f)
                    {
                        _count--;
                        for (var j = i; j < _count; j++)
                        {
                            _positions[j] = _positions[j + 1];
                            _ends[j] = _ends[j + 1];
                        }
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    var endSec = _ends[i];
                    if (endSec <= world.NowSec)
                        continue;
                    var weight = i == 0 && _count > 1 ? 2.0f : 1.0f;
                    sink.SubmitHazard(HazardSpec.Circle(_positions[i], 6f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: BrightFlareActionId + (uint)i, actionId: BrightFlareActionId, dangerWeight: weight));
                }
            }
        }

        /// <summary>Predicts Shining Blade's 4 sequential charge rects after NPC yell 2523.</summary>
        private sealed class ShiningBladeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint ShiningBladeActionId = 4130u;
            private static readonly Vector2 Center = new(0f, -100f);
            private static readonly Vector2 West = new(-18.509f, -100.023f);
            private static readonly Vector2 South = new(-0.015f, -81.834f);
            private static readonly Vector2 North = new(-0.015f, -117.205f);
            private static readonly Vector2 East = new(18.387f, -100.053f);

            private struct ChargeRect
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Length;
                public float EndSec;
            }

            private readonly ChargeRect[] _rects = new ChargeRect[4];
            private int _count;
            private bool _pendingYell;
            private float _yellSec;

            public override void Reset()
            {
                _count = 0;
                _pendingYell = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(ShiningBladeActionId);

            public override void OnActorNpcYell(in EncounterActor actor, ushort yellId, float nowSec)
            {
                if (yellId == 2523u)
                {
                    _pendingYell = true;
                    _yellSec = nowSec;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != ShiningBladeActionId || _count == 0)
                    return;
                _count--;
                for (var i = 0; i < _count; i++)
                    _rects[i] = _rects[i + 1];
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingYell && world.HasPrimaryBoss)
                {
                    _pendingYell = false;
                    var p = world.PrimaryBoss.PosXZ;
                    var d = p - Center;
                    var t0 = _yellSec + 0.08f;
                    if (MathF.Abs(d.X) >= MathF.Abs(d.Y))
                    {
                        if (d.X > 0f)
                            Queue(p, West, South, North, East, t0);
                        else
                            Queue(p, East, North, South, West, t0);
                    }
                    else
                    {
                        if (d.Y > 0f)
                            Queue(p, North, West, East, South, t0);
                        else
                            Queue(p, South, East, West, North, t0);
                    }
                }

                if (_count > 0 && world.NowSec > _rects[_count - 1].EndSec + 2.5f)
                    _count = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var r = ref _rects[i];
                    var weight = i == 0 && _count > 1 ? 2.0f : 1.0f;
                    sink.SubmitHazard(HazardSpec.Rect(r.OriginXZ, r.FacingRad, r.Length, 3f, MathF.Max(world.NowSec, r.EndSec - 0.35f), r.EndSec, id: ShiningBladeActionId + (uint)i, actionId: ShiningBladeActionId, dangerWeight: weight));
                }
            }

            private void Queue(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, Vector2 p4, float t0)
            {
                _rects[0] = MakeRect(p0, p1, t0);
                _rects[1] = MakeRect(p1, p2, t0 + 2.2f);
                _rects[2] = MakeRect(p2, p3, t0 + 4.4f);
                _rects[3] = MakeRect(p3, p4, t0 + 6.6f);
                _count = 4;
            }

            private static ChargeRect MakeRect(Vector2 from, Vector2 to, float endSec)
            {
                var delta = to - from;
                return new ChargeRect
                {
                    OriginXZ = from,
                    FacingRad = MechanicsMath.FacingFromDirection(delta),
                    Length = delta.Length(),
                    EndSec = endSec
                };
            }
        }
    }

    private sealed class D042SerGrinnauxModule : EncounterModule
    {
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(0f, 72f),
            19.7f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(19.5f, 72f), 1.75f, 7.75f),
                ArenaCutout.Rect(new Vector2(0f, 51f), 7.75f, 2f),
                ArenaCutout.Rect(new Vector2(-20.8f, 72f), 1.75f, 5f),
            ]);

        public D042SerGrinnauxModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D04TheVault/D042SerGrinnaux.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4134u, HazardShape.Rect, 47.2f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4139u, HazardShape.DonutSector, 17.5f, 12.5f, 1.571f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4138u, HazardShape.DonutSector, 12.5f, 7.5f, 1.571f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4137u, HazardShape.DonutSector, 7.5f, 2.5f, 1.571f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1135u, HazardShape.Rect, 30.5f, 1f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new KnockbackComponent(this, 4135u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 7f, entityDataId: 4181u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2003393u, dropActionId: 4140u));
            ActivatePersistentComponent(new CleaveComponent(this, 4133u, HazardShape.Cone, 6.5f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x1054u]));
            ActivatePersistentComponent(new CleaveComponent(this, 2188u, HazardShape.Cone, 10.2f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x1054u]));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 4135u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 4980u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class D043SerCharibertModule : EncounterModule
    {
        public D043SerCharibertModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 4.1f), 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D04TheVault/D043SerCharibert.cs
            ActivatePersistentComponent(new TurretTourComponent(this));
            ActivatePersistentComponent(new HolyChainComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4146u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4152u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4153u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 4149u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 4151u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Matches BMR TurretTour/TurretTourHint for marching Dawn/Dusk Knights (4183/4184).</summary>
        private sealed class TurretTourComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint DawnKnightDataId = 4183u; // 0x1057
            private const uint DuskKnightDataId = 4184u; // 0x1058
            private const uint TurretChargeDawnActionId = 4154u;
            private const uint TurretChargeDuskActionId = 4155u;
            private const ushort MarchModelState = 8;
            private const float KnightRadiusYalms = 2f;
            private const float MarchMoveHintLengthYalms = 10f;
            private const float SpawnHintLengthYalms = 3f;
            private const float CenterExclusionRadiusSq = 10f * 10f;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(TurretChargeDawnActionId);
                sink.RegisterOwnedActionId(TurretChargeDuskActionId);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var actor = ref actors[i];
                    if (actor.EntityId == 0UL || actor.DataId is not (DawnKnightDataId or DuskKnightDataId))
                        continue;
                    if (actor.RenderFlags != 0u || (actor.MaxHp > 0u && actor.IsDead))
                        continue;

                    var isMarching = actor.ModelState == MarchModelState;
                    if (!isMarching && Vector2.DistanceSquared(actor.PosXZ, world.Arena.CenterXZ) <= CenterExclusionRadiusSq)
                        continue;

                    var moveHintLength = isMarching ? MarchMoveHintLengthYalms : SpawnHintLengthYalms;
                    var actionId = actor.DataId == DawnKnightDataId ? TurretChargeDawnActionId : TurretChargeDuskActionId;
                    var hazardId = actor.DataId ^ unchecked((uint)actor.EntityId) ^ unchecked((uint)(actor.EntityId >> 32));
                    if (hazardId == 0u)
                        hazardId = actionId;
                    var endPos = actor.PosXZ + (MechanicsMath.DirectionFromFacing(actor.FacingRad) * moveHintLength);
                    var spec = new HazardSpec
                    {
                        Id = hazardId,
                        ActionId = actionId,
                        Shape = HazardShape.Capsule,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = actor.PosXZ,
                        SecondaryXZ = endPos,
                        Param1 = KnightRadiusYalms,
                        OwnerEntityId = actor.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1.5f,
                        DangerWeight = isMarching ? 2.0f : 1.5f
                    };
                    sink.SubmitHazard(in spec);
                }
            }
        }

        /// <summary>Matches BMR Components.Chains(tetherID: 9, aid: 4148) with zero heap allocations.</summary>
        private sealed class HolyChainComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint HolyChainTetherId = 9u;
            private const uint HolyChainPlayerTetherActionId = 4148u;
            private const float BreakDistanceYalms = 20f;
            private const float StretchDeltaYalms = 13f;
            private const float DurationSec = 15f;
            private const int MaxChains = 8;

            private struct ChainEntry
            {
                public ulong SourceId;
                public ulong TargetId;
                public float StartSec;
                public float InitialDistanceYalms;
            }

            private readonly ChainEntry[] _chains = new ChainEntry[MaxChains];
            private int _count;
            private int _numCasts;

            public override void Reset()
            {
                Array.Clear(_chains, 0, _count);
                _count = 0;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(HolyChainPlayerTetherActionId);
                sink.RegisterOwnedTetherId(HolyChainTetherId);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != HolyChainTetherId)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_chains[i].SourceId == source.EntityId && _chains[i].TargetId == tether.TargetEntityId)
                    {
                        _chains[i].StartSec = nowSec;
                        return;
                    }
                }
                if (_count < MaxChains)
                    _chains[_count++] = new ChainEntry { SourceId = source.EntityId, TargetId = tether.TargetEntityId, StartSec = nowSec, InitialDistanceYalms = -1f };
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != 0u && tether.TetherId != HolyChainTetherId)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_chains[i].SourceId != source.EntityId)
                        continue;
                    if (tether.TargetEntityId != 0UL && _chains[i].TargetId != tether.TargetEntityId)
                        continue;
                    RemoveAt(i);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == HolyChainPlayerTetherActionId)
                    _numCasts++;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _chains[i].StartSec + DurationSec)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                for (var i = 0; i < _count; i++)
                {
                    ref var c = ref _chains[i];
                    if (!world.TryFindActor(c.SourceId, out var src) || !world.TryFindActor(c.TargetId, out var dst))
                        continue;

                    if (c.InitialDistanceYalms < 0f)
                        c.InitialDistanceYalms = Vector2.Distance(src.PosXZ, dst.PosXZ);
                    var requiredDist = MathF.Max(BreakDistanceYalms, c.InitialDistanceYalms + StretchDeltaYalms);

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = (uint)(8600 + i),
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = src.PosXZ,
                        SecondaryXZ = dst.PosXZ,
                        Label = _numCasts > 0 ? "CHAIN*" : "CHAIN"
                    });

                    if (selfId != c.SourceId && selfId != c.TargetId)
                        continue;

                    var partner = selfId == c.SourceId ? dst : src;
                    sink.SubmitCoupledBand(new CoupledBandSpec
                    {
                        RuleId = 8600u ^ HolyChainTetherId,
                        Kind = CoupledBandKind.PairDistanceBand,
                        PartnerEntityId = partner.EntityId,
                        AnchorXZ = partner.PosXZ,
                        MinDistanceYalms = requiredDist,
                        StartSec = c.StartSec,
                        EndSec = c.StartSec + DurationSec,
                        Weight = 8f
                    });
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StayOutside,
                        TargetXZ = partner.PosXZ,
                        RadiusYalms = requiredDist,
                        TargetEntityId = partner.EntityId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 8f,
                        StartSec = c.StartSec,
                        EndSec = c.StartSec + DurationSec,
                        IsMandatory = true
                    });
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_chains, index + 1, _chains, index, remaining);
                _chains[--_count] = default;
            }
        }
    }
}
