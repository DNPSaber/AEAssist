using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ba1art;

public sealed partial class Ba1artEncounterScript
{
    private sealed class BA3AbsoluteVirtueModule : EncounterModule
    {
        private const uint AidBrightAurora1 = 14217u;
        private const uint AidDarkAurora1 = 14218u;
        private const uint AidAstralRays2 = 14220u;
        private const uint AidAstralRays1 = 14221u;
        private const uint AidUmbralRays1 = 14222u;
        private const uint AidUmbralRays2 = 14223u;
        private const uint AidExplosiveImpulse1 = 14227u;
        private const uint AidExplosiveImpulse2 = 14228u;
        private const uint AidBrightAurora2 = 14230u;
        private const uint AidDarkAurora2 = 14231u;
        private const uint AidMeteor = 14233u;
        private const uint AidAuroralWind = 14234u;
        private const uint AidMedusaJavelin = 14235u;
        private const uint AidExplosionWyvern = 14676u;
        private const uint AidMeteorEnrage = 14700u;
        private const uint AidMeteorEnrageRepeat = 14703u;

        private const uint OidAernsWynav = 0x25DEu;
        private const uint OidDarkAuroraHelper = 0x1EAA49u;
        private const uint OidBrightAuroraHelper = 0x1EAA4Au;

        private const uint TetherDarkAurora = 1u;
        private const uint TetherBrightAurora = 2u;

        private const uint SidAstralEssence = 1710u;
        private const uint SidUmbralEssence = 1711u;

        private static readonly Vector2 ArenaCenter = new(-175f, 314f);

        public BA3AbsoluteVirtueModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private static ArenaBoundsSpec BuildArena()
        {
            ReadOnlySpan<ArenaCutout> cutouts =
            [
                ArenaCutout.Rect(new Vector2(-144.4f, 314f), 0.8f, 5.8f),
                ArenaCutout.Circle(new Vector2(-144.85f, 306.75f), 1.5f),
                ArenaCutout.Circle(new Vector2(-144.85f, 321.25f), 1.5f),
                ArenaCutout.Rect(new Vector2(-206f, 314f), 1.525f, 20f)
            ];
            return ArenaBoundsSpec.CustomMultiDiff(ArenaCenter, 29.95f, 0f, cutouts);
        }

        private void RegisterComponents()
        {
            // Source: Stormblood/Foray/BaldesionArsenal/BA3AbsoluteVirtue/BA3AbsoluteVirtue.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidAernsWynav], priority: 10, reasonCode: "aerns_wynav"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidExplosiveImpulse1, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidExplosiveImpulse2, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: AidAuroralWind, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidMedusaJavelin, HazardShape.Cone, 65.4f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new BrightDarkAuroraComponent(this));
            ActivatePersistentComponent(new AstralUmbralRaysComponent(this));
            ActivatePersistentComponent(new AuroraTethersAndTowersComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidMeteor, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidExplosionWyvern, StatusId = 0u, Severity = 5, HintCode = "aerns_wynav_enrage" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidMeteorEnrage, StatusId = 0u, Severity = 5, HintCode = "enrage" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidMeteorEnrageRepeat, StatusId = 0u, Severity = 5, HintCode = "enrage" },
            ]));
        }

        /// <summary>Half-room 30x100 rects emitted only for the caster matching its Umbral/Astral Essence status.</summary>
        private sealed class BrightDarkAuroraComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxCasts = 8;

            private struct AuroraCast
            {
                public ulong CasterId;
                public uint ActionId;
                public uint RequiredStatusId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
                public bool Evaluated;
                public bool IsActiveHazard;
                public uint HazardId;
            }

            private readonly AuroraCast[] _casts = new AuroraCast[MaxCasts];
            private int _count;
            private uint _nextSeq = 1u;

            public override void Reset()
            {
                Array.Clear(_casts, 0, _count);
                _count = 0;
                _nextSeq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBrightAurora1);
                sink.RegisterOwnedActionId(AidBrightAurora2);
                sink.RegisterOwnedActionId(AidDarkAurora1);
                sink.RegisterOwnedActionId(AidDarkAurora2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                uint requiredSid;
                switch (cast.ActionId)
                {
                    case AidDarkAurora1:
                    case AidDarkAurora2:
                        requiredSid = SidUmbralEssence;
                        break;
                    case AidBrightAurora1:
                    case AidBrightAurora2:
                        requiredSid = SidAstralEssence;
                        break;
                    default:
                        return;
                }

                if (_count >= MaxCasts)
                    return;

                _casts[_count++] = new AuroraCast
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    RequiredStatusId = requiredSid,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f,
                    Evaluated = false,
                    IsActiveHazard = false,
                    HazardId = cast.ActionId ^ (_nextSeq++ * 2654435761u)
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidBrightAurora1 or AidBrightAurora2 or AidDarkAurora1 or AidDarkAurora2))
                    return;

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    ref var c = ref _casts[i];
                    if (world.NowSec > c.EndSec + 0.5f)
                    {
                        RemoveAt(i);
                        continue;
                    }

                    if (!c.Evaluated)
                    {
                        c.Evaluated = true;
                        c.IsActiveHazard = world.HasStatus(c.CasterId, c.RequiredStatusId);
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _casts[i];
                    if (!c.Evaluated || !c.IsActiveHazard)
                        continue;

                    sink.SubmitHazard(HazardSpec.Rect(c.OriginXZ, c.FacingRad, 30f, 50f, c.StartSec, c.EndSec, id: c.HazardId, actionId: c.ActionId));
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_casts, index + 1, _casts, index, remaining);
                _casts[--_count] = default;
            }
        }

        /// <summary>Umbral/Astral Rays circles: r=16 when boss Essence matches the ray element, else r=8.</summary>
        private sealed class AstralUmbralRaysComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxRays = 16;

            private struct RayEntry
            {
                public Vector2 OriginXZ;
                public uint RequiredBossStatusId;
                public float StartSec;
                public float EndSec;
                public bool Evaluated;
                public float Radius;
                public uint HazardId;
            }

            private readonly RayEntry[] _rays = new RayEntry[MaxRays];
            private int _count;
            private uint _nextSeq = 1u;

            public override void Reset()
            {
                Array.Clear(_rays, 0, _count);
                _count = 0;
                _nextSeq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidUmbralRays1);
                sink.RegisterOwnedActionId(AidUmbralRays2);
                sink.RegisterOwnedActionId(AidAstralRays1);
                sink.RegisterOwnedActionId(AidAstralRays2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                uint sid;
                switch (cast.ActionId)
                {
                    case AidUmbralRays1:
                    case AidUmbralRays2:
                        sid = SidUmbralEssence;
                        break;
                    case AidAstralRays1:
                    case AidAstralRays2:
                        sid = SidAstralEssence;
                        break;
                    default:
                        return;
                }

                if (_count >= MaxRays)
                    return;

                _rays[_count++] = new RayEntry
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    RequiredBossStatusId = sid,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8.0f,
                    Evaluated = false,
                    Radius = 8f,
                    HazardId = cast.ActionId ^ (_nextSeq++ * 2654435761u)
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidUmbralRays1 or AidUmbralRays2 or AidAstralRays1 or AidAstralRays2)
                {
                    Array.Clear(_rays, 0, _count);
                    _count = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    ref var r = ref _rays[i];
                    if (world.NowSec > r.EndSec + 0.5f)
                    {
                        RemoveAt(i);
                        continue;
                    }

                    if (!r.Evaluated)
                    {
                        r.Evaluated = true;
                        r.Radius = world.HasPrimaryBoss && world.HasStatus(world.PrimaryBoss.EntityId, r.RequiredBossStatusId)
                            ? 16f
                            : 8f;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var r = ref _rays[i];
                    sink.SubmitHazard(HazardSpec.Circle(r.OriginXZ, r.Radius, r.StartSec, r.EndSec, id: r.HazardId));
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_rays, index + 1, _rays, index, remaining);
                _rays[--_count] = default;
            }
        }

        /// <summary>
        /// Tracks Dark/Bright Aurora orb tethers (r=8 explosion around non-self orbs) and opposite-element towers (r=2).
        /// Bright tether (2) soaks Dark tower (0x1EAA49); Dark tether (1) soaks Bright tower (0x1EAA4A).
        /// </summary>
        private sealed class AuroraTethersAndTowersComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxTethers = 16;
            private const int MaxTowers = 16;
            private const float OrbExplosionRadius = 8f;
            private const float TowerRadius = 2f;
            private const ulong SentinelEventObjId = 0xE0000000UL;

            private struct TetherEntry
            {
                public ulong SourceId;
                public ulong TargetId;
                public uint TetherId;
            }

            private struct TowerEntry
            {
                public ulong EntityId;
                public uint DataId;
                public Vector2 PosXZ;
                public float ExpireAtSec;
                public uint LastSeenGen;
                public bool IsSentinel;
            }

            private readonly TetherEntry[] _tethers = new TetherEntry[MaxTethers];
            private int _tetherCount;
            private readonly TowerEntry[] _towers = new TowerEntry[MaxTowers];
            private int _towerCount;
            private uint _sentinelGen;

            public override void Reset()
            {
                Array.Clear(_tethers, 0, _tetherCount);
                _tetherCount = 0;
                Array.Clear(_towers, 0, _towerCount);
                _towerCount = 0;
                _sentinelGen = 0u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedTetherId(TetherDarkAurora);
                sink.RegisterOwnedTetherId(TetherBrightAurora);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidDarkAuroraHelper && actor.DataId != OidBrightAuroraHelper)
                    return;
                if (IsSentinel(actor.EntityId))
                    return;

                UpsertTower(actor.EntityId, actor.DataId, actor.PosXZ, nowSec + 20f, isSentinel: false, gen: 0u);
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != OidDarkAuroraHelper && actor.DataId != OidBrightAuroraHelper)
                    return;

                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00040008u)
                    RemoveTowerByPos(actor.DataId, actor.PosXZ);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherDarkAurora && tether.TetherId != TetherBrightAurora)
                    return;

                for (var i = 0; i < _tetherCount; i++)
                {
                    if (_tethers[i].SourceId == source.EntityId && _tethers[i].TargetId == tether.TargetEntityId)
                    {
                        _tethers[i].TetherId = tether.TetherId;
                        return;
                    }
                }

                if (_tetherCount < MaxTethers)
                {
                    _tethers[_tetherCount++] = new TetherEntry
                    {
                        SourceId = source.EntityId,
                        TargetId = tether.TargetEntityId,
                        TetherId = tether.TetherId
                    };
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                for (var i = _tetherCount - 1; i >= 0; i--)
                {
                    if (_tethers[i].SourceId == actor.EntityId)
                        RemoveTetherAt(i);
                }

                for (var i = _towerCount - 1; i >= 0; i--)
                {
                    if (!_towers[i].IsSentinel && _towers[i].EntityId == actor.EntityId)
                        RemoveTowerAt(i);
                }
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                for (var i = _tetherCount - 1; i >= 0; i--)
                {
                    if (_tethers[i].SourceId != source.EntityId)
                        continue;
                    if (tether.TetherId != 0u && _tethers[i].TetherId != tether.TetherId)
                        continue;
                    if (tether.TargetEntityId != 0UL && _tethers[i].TargetId != tether.TargetEntityId)
                        continue;
                    RemoveTetherAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                var gen = ++_sentinelGen;
                if (gen == 0u)
                {
                    for (var i = 0; i < _towerCount; i++)
                    {
                        if (_towers[i].IsSentinel)
                            _towers[i].LastSeenGen = 0u;
                    }
                    gen = _sentinelGen = 1u;
                }

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId != OidDarkAuroraHelper && actor.DataId != OidBrightAuroraHelper)
                        continue;
                    if (!IsSentinel(actor.EntityId) || actor.EventState == 0x04)
                        continue;
                    UpsertTower(actor.EntityId, actor.DataId, actor.PosXZ, world.NowSec + 20f, isSentinel: true, gen: gen);
                }

                for (var i = _towerCount - 1; i >= 0; i--)
                {
                    ref readonly var t = ref _towers[i];
                    if (world.NowSec >= t.ExpireAtSec || (t.IsSentinel && t.LastSeenGen != gen))
                        RemoveTowerAt(i);
                }

                for (var i = _tetherCount - 1; i >= 0; i--)
                {
                    if (world.TryFindActor(_tethers[i].SourceId, out var src) && src.IsDead)
                        RemoveTetherAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                var selfTetherId = 0u;
                var selfOrbPos = Vector2.Zero;
                var hasSelfOrb = false;

                for (var i = 0; i < _tetherCount; i++)
                {
                    if (_tethers[i].TargetId == selfId)
                    {
                        selfTetherId = _tethers[i].TetherId;
                        if (world.TryFindActor(_tethers[i].SourceId, out var orb))
                        {
                            selfOrbPos = orb.PosXZ;
                            hasSelfOrb = true;
                        }
                        break;
                    }
                }

                // Emit orb explosion hazards around all orbs not tethered to the local player.
                var orbDangerWeight = selfTetherId != 0u ? 0.5f : 2f;
                for (var i = 0; i < _tetherCount; i++)
                {
                    ref readonly var th = ref _tethers[i];
                    if (th.TargetId == selfId)
                        continue;
                    if (!world.TryFindActor(th.SourceId, out var orb) || orb.IsDead)
                        continue;

                    var id = (0xA000u ^ th.TetherId) ^ unchecked((uint)th.SourceId);
                    sink.SubmitHazard(HazardSpec.Circle(
                        orb.PosXZ, OrbExplosionRadius, world.NowSec, world.NowSec + 1.5f,
                        id: id, dangerWeight: orbDangerWeight));
                }

                if (hasSelfOrb)
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0xA100u ^ selfTetherId,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = selfOrbPos,
                        SecondaryXZ = world.Player.PosXZ,
                        Label = selfTetherId == TetherBrightAurora ? "BRIGHT" : "DARK"
                    });
                }

                if (_towerCount == 0)
                    return;

                var desiredTowerDataId = selfTetherId == TetherBrightAurora ? OidDarkAuroraHelper
                    : selfTetherId == TetherDarkAurora ? OidBrightAuroraHelper
                    : 0u;

                var bestTowerIdx = -1;
                var bestDistSq = float.MaxValue;
                var selfPos = world.Player.PosXZ;

                for (var i = 0; i < _towerCount; i++)
                {
                    ref readonly var t = ref _towers[i];
                    if (desiredTowerDataId != 0u && t.DataId == desiredTowerDataId)
                    {
                        var dSq = Vector2.DistanceSquared(selfPos, t.PosXZ);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestTowerIdx = i;
                        }
                    }
                    else
                    {
                        var avoidWeight = selfTetherId != 0u ? 3f : 1.5f;
                        sink.SubmitHazard(HazardSpec.Circle(
                            t.PosXZ, TowerRadius, world.NowSec, t.ExpireAtSec,
                            id: 0xA200u ^ t.DataId ^ (uint)i, dangerWeight: avoidWeight));
                    }
                }

                if (bestTowerIdx >= 0)
                {
                    ref readonly var target = ref _towers[bestTowerIdx];
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = target.PosXZ,
                        RadiusYalms = TowerRadius,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 8f,
                        StartSec = world.NowSec,
                        EndSec = target.ExpireAtSec,
                        IsMandatory = true
                    });
                }
            }

            private static bool IsSentinel(ulong entityId) => entityId is 0UL or SentinelEventObjId;

            private void UpsertTower(ulong entityId, uint dataId, Vector2 posXZ, float expireAtSec, bool isSentinel, uint gen)
            {
                for (var i = 0; i < _towerCount; i++)
                {
                    ref var t = ref _towers[i];
                    if (t.DataId != dataId)
                        continue;
                    if (!isSentinel && !t.IsSentinel && t.EntityId == entityId)
                    {
                        t.PosXZ = posXZ;
                        t.ExpireAtSec = expireAtSec;
                        return;
                    }
                    if (isSentinel && t.IsSentinel && Vector2.DistanceSquared(t.PosXZ, posXZ) <= 0.25f)
                    {
                        t.PosXZ = posXZ;
                        t.LastSeenGen = gen;
                        return;
                    }
                }

                if (_towerCount >= MaxTowers)
                    return;

                _towers[_towerCount++] = new TowerEntry
                {
                    EntityId = entityId,
                    DataId = dataId,
                    PosXZ = posXZ,
                    ExpireAtSec = expireAtSec,
                    LastSeenGen = gen,
                    IsSentinel = isSentinel
                };
            }

            private void RemoveTowerByPos(uint dataId, Vector2 posXZ)
            {
                for (var i = _towerCount - 1; i >= 0; i--)
                {
                    if (_towers[i].DataId == dataId && Vector2.DistanceSquared(_towers[i].PosXZ, posXZ) <= 0.25f)
                    {
                        RemoveTowerAt(i);
                        return;
                    }
                }
            }

            private void RemoveTetherAt(int index)
            {
                var remaining = _tetherCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_tethers, index + 1, _tethers, index, remaining);
                _tethers[--_tetherCount] = default;
            }

            private void RemoveTowerAt(int index)
            {
                var remaining = _towerCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_towers, index + 1, _towers, index, remaining);
                _towers[--_towerCount] = default;
            }
        }
    }
}
