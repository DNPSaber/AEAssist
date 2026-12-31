using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D09grandCosmos;

/// <summary>
/// Generated from BossModReborn CFC 692 for duty 'd09grand_cosmos' (Territory 884).
/// </summary>
public sealed class D09grandCosmosEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d09grand_cosmos";
    public const uint MapTerritoryId = 884u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D09grandCosmosEncounterScript()
    {
        RegisterBoss(new D091SeekerOfSolitudeModule(), [0x2C1Au]);
        RegisterBoss(new D092LeananSithModule(), [0x2C04u]);
        RegisterBoss(new D093LugusModule(), [0x2C13u]);
    }

    private sealed class D091SeekerOfSolitudeModule : EncounterModule
    {
        public D091SeekerOfSolitudeModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 187f), 20.5f, 14.5f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D09GrandCosmos/D091SeekerOfSolitude.cs
            ActivatePersistentComponent(new VoidzoneComponent(this, 3.125f, entityDataId: 11291u, dropActionId: 0u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 18287u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 18285u, 5f, suppressHeadmarkerId: 96u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 18282u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 62u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2010798u, dropActionId: 18852u));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 18281u, StatusId = 0u, HeadmarkerId = 198u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 18851u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class D092LeananSithModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(0f, -60f);

        public D092LeananSithModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D09GrandCosmos/D092LeannanSith.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2C05u], priority: 10, reasonCode: "focus_lovers_ring"));
            ActivatePersistentComponent(new GreenTilesComponent(this, ArenaCenter));
            ActivatePersistentComponent(new KnockbackComponent(this, 18209u, 10f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 18768u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 18211u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 18212u, 5f, suppressHeadmarkerId: 96u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 18203u, StatusId = 0u, HeadmarkerId = 198u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 18204u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class GreenTilesComponent(EncounterModule module, Vector2 arenaCenter) : EncounterComponent(module)
        {
            private const float HalfSize = 5f;
            private const uint SidTransporting = 404u;
            private const int MaxTiles = 16;

            private static readonly Vector2[] DefaultTiles =
            [
                new(-5f, -75f), new(5f, -75f), new(-15f, -65f), new(15f, -65f),
                new(-15f, -55f), new(5f, -55f), new(-5f, -45f), new(15f, -45f)
            ];

            private readonly Vector2[] _tiles = new Vector2[MaxTiles];
            private int _tileCount;
            private int _numSeedingCasts;
            private PartyBitMask _transportingMask;

            public override void Reset()
            {
                _tileCount = 0;
                _numSeedingCasts = 0;
                _transportingMask = default;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == SidTransporting && actor.PartySlot >= 0)
                    _transportingMask = _transportingMask.With(actor.PartySlot);
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == SidTransporting && actor.PartySlot >= 0)
                    _transportingMask = _transportingMask.Without(actor.PartySlot);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x0B)
                    return;

                switch (mapEffect.State)
                {
                    case 0x00020001u: LoadRotated(0f); break;
                    case 0x00200010u: LoadRotated(MathF.PI); break;
                    case 0x01000080u: LoadRotated(-MathF.PI * 0.5f); break;
                    case 0x08000400u: LoadRotated(MathF.PI * 0.5f); break;
                    default: _tileCount = 0; break;
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 18205u)
                {
                    _numSeedingCasts++;
                }
                else if (cast.ActionId == 18209u && _tileCount > 0)
                {
                    var roundedRad = MathF.Round(cast.RotationRad / (MathF.PI * 0.5f)) * (MathF.PI * 0.5f);
                    var offset = 10f * MechanicsMath.DirectionFromFacing(roundedRad);
                    var origCount = Math.Min(_tileCount, 8);
                    var newCount = 0;
                    Span<Vector2> tmp = stackalloc Vector2[MaxTiles];
                    for (var i = 0; i < origCount && newCount < MaxTiles; i++)
                    {
                        var shifted = _tiles[i] - offset;
                        tmp[newCount++] = shifted;
                        if (Vector2.DistanceSquared(caster.PosXZ, shifted) > 625f && newCount < MaxTiles)
                            tmp[newCount++] = shifted + offset;
                    }
                    for (var i = 0; i < newCount; i++)
                        _tiles[i] = tmp[i];
                    _tileCount = newCount;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var active = _numSeedingCasts == 1 ? _tileCount > 0 : _tileCount > 8;
                if (!active)
                    return;

                var selfSlot = world.PlayerSlot;
                var selfTransporting = world.HasStatus(world.Player.EntityId, SidTransporting) ||
                    (selfSlot >= 0 && _transportingMask.Has(selfSlot));

                var mask = _transportingMask;
                if (selfTransporting && selfSlot >= 0)
                    mask = mask.With(selfSlot);

                if (!mask.IsEmpty)
                {
                    for (var i = 0; i < _tileCount; i++)
                    {
                        var spec = HazardSpec.Rect(
                            _tiles[i],
                            0f,
                            HalfSize,
                            HalfSize,
                            world.NowSec,
                            world.NowSec + 1.5f,
                            backLengthYalms: HalfSize,
                            id: 18205u + (uint)i,
                            dangerWeight: 2.5f,
                            targetPartyMask: mask);
                        sink.SubmitHazard(in spec);
                    }
                }

                if (!selfTransporting)
                {
                    var found = false;
                    var bestDistSq = float.MaxValue;
                    Vector2 bestPos = default;
                    ulong bestId = 0UL;

                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        ref readonly var a = ref world.Actors[i];
                        if (!a.IsTargetable || !IsSeedDataId(a.DataId))
                            continue;
                        if (!IsInsideAnyTile(a.PosXZ))
                            continue;

                        var dSq = Vector2.DistanceSquared(world.Player.PosXZ, a.PosXZ);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestPos = a.PosXZ;
                            bestId = a.EntityId;
                            found = true;
                        }
                    }

                    if (found)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = bestPos,
                            RadiusYalms = 2.5f,
                            TargetEntityId = bestId,
                            TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                            Weight = 5f,
                            StartSec = world.NowSec,
                            EndSec = world.NowSec + 1.0f,
                            IsMandatory = false
                        });
                    }
                }
                else if (!IsInsideAnyTile(world.Player.PosXZ))
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Cleanse,
                        SourceEntityId = world.Player.EntityId,
                        TargetEntityId = world.Player.EntityId,
                        ActionOrStatusId = SidTransporting,
                        TriggerAtSec = world.NowSec,
                        Severity = 4,
                        HintCode = "drop_seed"
                    });
                }
            }

            private bool IsInsideAnyTile(Vector2 pos)
            {
                for (var i = 0; i < _tileCount; i++)
                {
                    var d = pos - _tiles[i];
                    if (MathF.Abs(d.X) <= HalfSize && MathF.Abs(d.Y) <= HalfSize)
                        return true;
                }
                return false;
            }

            private void LoadRotated(float rad)
            {
                var sin = MathF.Sin(rad);
                var cos = MathF.Cos(rad);
                for (var i = 0; i < DefaultTiles.Length; i++)
                {
                    var d = DefaultTiles[i] - arenaCenter;
                    _tiles[i] = arenaCenter + new Vector2((d.X * cos) - (d.Y * sin), (d.X * sin) + (d.Y * cos));
                }
                _tileCount = DefaultTiles.Length;
            }

            private static bool IsSeedDataId(uint dataId) =>
                dataId is 0x1EAE9Eu or 0x1EAE9Fu or 0x1EAEA0u or 0x1EAEA1u;
        }
    }

    private sealed class D093LugusModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(0f, -340f);

        public D093LugusModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D09GrandCosmos/D093Lugus.cs
            ActivatePersistentComponent(new MortalFlameComponent(this));
            ActivatePersistentComponent(new BlackFlameComponent(this));
            ActivatePersistentComponent(new FiresDomainComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 18279u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 1.6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 18268u, HazardShape.Cross, 10f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 18275u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 18274u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 18273u, HazardShape.Cone, 20f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 18277u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 18276u, StatusId = 0u, HeadmarkerId = 218u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private static bool IsFurnitureDataId(uint dataId, bool includeChandelierHelper) =>
            dataId is 0x2C14u or 0x2C15u or 0x2C16u or 0x2C17u or 0x2C18u || (includeChandelierHelper && dataId == 0x2C19u);

        private static bool HasTargetableChandelier(in EncounterWorldView world)
        {
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].DataId == 0x2C12u && world.Actors[i].IsTargetable)
                    return true;
            }
            return false;
        }

        private sealed class MortalFlameComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SidMortalFlame = 2136u;

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!world.TryGetStatus(world.Player.EntityId, SidMortalFlame, out var st))
                    return;

                var includeChandelier = HasTargetableChandelier(in world);
                var bestDistSq = float.MaxValue;
                Vector2 bestPos = default;
                ulong bestId = 0UL;
                var found = false;

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (!IsFurnitureDataId(a.DataId, includeChandelier))
                        continue;
                    var dSq = Vector2.DistanceSquared(world.Player.PosXZ, a.PosXZ);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestPos = a.PosXZ;
                        bestId = a.EntityId;
                        found = true;
                    }
                }

                if (found)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = bestPos,
                        RadiusYalms = 1.2f,
                        TargetEntityId = bestId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 6f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + MathF.Max(0.5f, st.RemainingSec),
                        IsMandatory = true
                    });
                }
            }
        }

        private sealed class BlackFlameComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint IconBlackFlame = 25u;
            private readonly ulong[] _targets = new ulong[8];
            private int _count;
            private float _endSec;

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconBlackFlame);
                sink.RegisterOwnedActionId(18269u);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconBlackFlame || _count >= _targets.Length)
                    return;
                _targets[_count++] = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _endSec = nowSec + 4f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == 18269u)
                    _count = 0;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var selfId = world.Player.EntityId;
                var selfTargeted = false;
                for (var i = 0; i < _count; i++)
                {
                    if (_targets[i] == selfId)
                    {
                        selfTargeted = true;
                        continue;
                    }
                    if (!world.TryFindActor(_targets[i], out var t))
                        continue;

                    var c = HazardSpec.Circle(t.PosXZ, 6f, world.NowSec, _endSec, HazardCertainty.AllyOwnedDynamic, t.EntityId, HazardSpec.InstanceId(18269u, t.EntityId), actionId: 18269u);
                    var x = HazardSpec.Cross(t.PosXZ, MathF.PI * 0.5f, 10f, 2f, world.NowSec, _endSec, HazardCertainty.AllyOwnedDynamic, t.EntityId, HazardSpec.InstanceId(18269u + 1u, t.EntityId), actionId: 18269u);
                    sink.SubmitHazard(in c);
                    sink.SubmitHazard(in x);
                }

                if (selfTargeted)
                {
                    var includeChandelier = HasTargetableChandelier(in world);
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        ref readonly var f = ref world.Actors[i];
                        if (!IsFurnitureDataId(f.DataId, includeChandelier))
                            continue;
                        var r = f.HitboxRadius > 0.1f ? f.HitboxRadius : 1f;
                        var fc = HazardSpec.Circle(f.PosXZ, 6f + r, world.NowSec, _endSec, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: f.EntityId, id: HazardSpec.InstanceId(18269u + 10u, f.EntityId), actionId: 18269u);
                        var fx = HazardSpec.Cross(f.PosXZ, MathF.PI * 0.5f, 10f + r, 2f + r, world.NowSec, _endSec, certainty: HazardCertainty.DeterministicStatic, ownerEntityId: f.EntityId, id: HazardSpec.InstanceId(18269u + 11u, f.EntityId), actionId: 18269u);
                        sink.SubmitHazard(in fc);
                        sink.SubmitHazard(in fx);
                    }
                }
            }
        }

        private sealed class FiresDomainComponent(EncounterModule module) : EncounterComponent(module)
        {
            private readonly ulong[] _targets = new ulong[4];
            private int _count;

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(18271u);
                sink.RegisterOwnedActionId(18272u);
                sink.RegisterOwnedHeadmarkerId(50u);
                sink.RegisterOwnedHeadmarkerId(51u);
                sink.RegisterOwnedHeadmarkerId(52u);
                sink.RegisterOwnedHeadmarkerId(53u);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId is >= 50u and <= 53u && _count < _targets.Length)
                    _targets[_count++] = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count > 0 && cast.ActionId is 18271u or 18272u)
                    Array.Copy(_targets, 1, _targets, 0, --_count);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0 || !world.HasPrimaryBoss)
                    return;

                var bossPos = world.PrimaryBoss.PosXZ;
                var bossRadius = world.PrimaryBoss.HitboxRadius > 0.1f ? world.PrimaryBoss.HitboxRadius : 4f;
                var selfId = world.Player.EntityId;

                for (var i = 0; i < _count; i++)
                {
                    if (!world.TryFindActor(_targets[i], out var t))
                        continue;

                    var delta = t.PosXZ - bossPos;
                    var dist = delta.Length();
                    var facing = dist > 1e-4f ? MathF.Atan2(delta.X, delta.Y) : world.PrimaryBoss.FacingRad;
                    var dir = dist > 1e-4f ? delta / dist : MechanicsMath.DirectionFromFacing(facing);

                    var rect = HazardSpec.Rect(
                        bossPos,
                        facing,
                        MathF.Max(1f, dist),
                        2f,
                        world.NowSec,
                        world.NowSec + 1.5f,
                        certainty: t.EntityId == selfId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: t.EntityId,
                        id: HazardSpec.InstanceId(18271u, t.EntityId), actionId: 18271u);
                    sink.SubmitHazard(in rect);

                    if (t.EntityId != selfId)
                    {
                        var tRad = t.HitboxRadius > 0.1f ? t.HitboxRadius : 0.5f;
                        var coneOrigin = t.PosXZ - ((tRad + bossRadius) * dir);
                        var cone = HazardSpec.Cone(coneOrigin, facing, 20f, MathF.PI * 0.25f, world.NowSec, world.NowSec + 1.5f, HazardCertainty.AllyOwnedDynamic, t.EntityId, HazardSpec.InstanceId(18273u, t.EntityId), actionId: 18271u);
                        sink.SubmitHazard(in cone);
                    }
                    else
                    {
                        var includeChandelier = HasTargetableChandelier(in world);
                        for (var f = 0; f < world.Actors.Length; f++)
                        {
                            ref readonly var furn = ref world.Actors[f];
                            if (!IsFurnitureDataId(furn.DataId, includeChandelier))
                                continue;
                            var fc = HazardSpec.Circle(furn.PosXZ, 10f, world.NowSec, world.NowSec + 1.5f, id: HazardSpec.InstanceId(18273u + 10u, furn.EntityId), actionId: 18271u);
                            sink.SubmitHazard(in fc);
                        }
                        for (var p = 0; p < world.Party.Length; p++)
                        {
                            ref readonly var ally = ref world.Party[p];
                            if (ally.EntityId == selfId || ally.IsDead)
                                continue;
                            var ac = HazardSpec.Circle(ally.PosXZ, 10f, world.NowSec, world.NowSec + 1.5f, HazardCertainty.AllyOwnedDynamic, ally.EntityId, HazardSpec.InstanceId(18273u + 20u, ally.EntityId), actionId: 18271u);
                            sink.SubmitHazard(in ac);
                        }
                    }
                }
            }
        }
    }
}
