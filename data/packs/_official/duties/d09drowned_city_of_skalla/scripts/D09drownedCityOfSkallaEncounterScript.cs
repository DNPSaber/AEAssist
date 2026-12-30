using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D09drownedCityOfSkalla;

/// <summary>
/// Generated from BossModReborn CFC 279 for duty 'd09drowned_city_of_skalla' (Territory 1172).
/// </summary>
public sealed class D09drownedCityOfSkallaEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d09drowned_city_of_skalla";
    public const uint MapTerritoryId = 1172u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D09drownedCityOfSkallaEncounterScript()
    {
        RegisterBoss(new D091KelpieModule(), [0x1FABu]);
        RegisterBoss(new D092TheOldOneModule(), [0x1FACu]);
        RegisterBoss(new D093HrodricPoisonTongueModule(), [0x1FAEu]);
    }

    private sealed class D091KelpieModule : EncounterModule
    {
        public D091KelpieModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-220f, 4f), 14.5f, 14.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D09DrownedCityOfSkalla/D091Kelpie.cs
            // HydroPull (9809): BMR's full-arena SDRect is superseded by KnockbackPreImage (isDrawIn: true),
            // allowing the solver to pick a safe upstream landing point away from WaterPuddles.
            ActivatePersistentComponent(new WaterPuddlesComponent(this));
            ActivatePersistentComponent(new BloodyPuddleComponent(this));
            ActivatePersistentComponent(new HydroPushComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 9755u, iconId: 0u, tetherId: 3u, isTankBuster: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 9809u, 20f, isRadial: false, ignoreImmunity: false, isDrawIn: true));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 9808u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Emits directional HydroPush knockback plus outer-edge forbidden strips when not immune.</summary>
        private sealed class HydroPushComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint HydroPushActionId = 9810u;
            private bool _active;
            private Vector2 _originXZ;
            private float _directionRad;
            private float _startSec;
            private float _endSec;

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink) =>
                sink.RegisterOwnedActionId(HydroPushActionId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != HydroPushActionId)
                    return;
                _active = true;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _directionRad = cast.RotationRad;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == HydroPushActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.1f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DirectionRad = _directionRad,
                    DistanceYalms = 20f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = false,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });

                // Match BMR SDInvertedRect(origin, dir, 10f, 10f, 11f) to avoid corners holding puddles;
                // marked KnockbackDependent so Plan A anti-knockback suppresses these helper walls on frame 0.
                var fwd = MechanicsMath.DirectionFromFacing(_directionRad);
                var right = new Vector2(-fwd.Y, fwd.X);
                var backRad = MechanicsMath.NormalizeSignedAngle(_directionRad + MathF.PI);
                var rightRad = MechanicsMath.FacingFromDirection(right);
                var leftRad = MechanicsMath.NormalizeSignedAngle(rightRad + MathF.PI);

                var front = HazardSpec.Rect(_originXZ + (fwd * 10f), _directionRad, 30f, 40f, _startSec, _endSec, id: HydroPushActionId ^ 0x101u, dangerWeight: 2f, actionId: HydroPushActionId) with { KnockbackDependent = true };
                var back = HazardSpec.Rect(_originXZ - (fwd * 10f), backRad, 30f, 40f, _startSec, _endSec, id: HydroPushActionId ^ 0x102u, dangerWeight: 2f, actionId: HydroPushActionId) with { KnockbackDependent = true };
                var posSide = HazardSpec.Rect(_originXZ + (right * 11f), rightRad, 30f, 40f, _startSec, _endSec, id: HydroPushActionId ^ 0x103u, dangerWeight: 2f, actionId: HydroPushActionId) with { KnockbackDependent = true };
                var negSide = HazardSpec.Rect(_originXZ - (right * 11f), leftRad, 30f, 40f, _startSec, _endSec, id: HydroPushActionId ^ 0x104u, dangerWeight: 2f, actionId: HydroPushActionId) with { KnockbackDependent = true };
                sink.SubmitHazard(in front);
                sink.SubmitHazard(in back);
                sink.SubmitHazard(in posSide);
                sink.SubmitHazard(in negSide);
            }
        }

        /// <summary>Guides baited players to the nearest arena corner and avoids other players' Bloody Puddle baits.</summary>
        private sealed class BloodyPuddleComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint BaitIconId = 43u;
            private const uint PuddleActionId = 9813u;
            private const int MaxBaits = 8;

            private static readonly Vector2[] Corners =
            [
                new(-207f, -9f),
                new(-233f, -9f),
                new(-233f, 17f),
                new(-207f, 17f),
            ];

            private struct BaitEntry
            {
                public ulong TargetId;
                public float StartSec;
                public float EndSec;
            }

            private readonly BaitEntry[] _baits = new BaitEntry[MaxBaits];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_baits, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(PuddleActionId);
                sink.RegisterOwnedHeadmarkerId(BaitIconId);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != BaitIconId || targetEntityId == 0UL)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_baits[i].TargetId == targetEntityId)
                    {
                        _baits[i].StartSec = nowSec;
                        _baits[i].EndSec = nowSec + 5.0f;
                        return;
                    }
                }

                if (_count < MaxBaits)
                {
                    _baits[_count++] = new BaitEntry
                    {
                        TargetId = targetEntityId,
                        StartSec = nowSec,
                        EndSec = nowSec + 5.0f
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != PuddleActionId || _count == 0)
                    return;

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (cast.TargetEntityId != 0UL && _baits[i].TargetId == cast.TargetEntityId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
                RemoveAt(0);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _baits[i].EndSec + 0.15f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var selfId = world.Player.EntityId;
                var selfPos = world.Player.PosXZ;
                var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var bait = ref _baits[i];
                    if (bait.TargetId == selfId)
                    {
                        var bestCorner = Corners[0];
                        var bestDistSq = Vector2.DistanceSquared(selfPos, bestCorner);
                        for (var c = 1; c < Corners.Length; c++)
                        {
                            var dSq = Vector2.DistanceSquared(selfPos, Corners[c]);
                            if (dSq < bestDistSq)
                            {
                                bestDistSq = dSq;
                                bestCorner = Corners[c];
                            }
                        }

                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = bestCorner,
                            RadiusYalms = 1.5f,
                            TargetPartyMask = selfMask,
                            Weight = 6f,
                            StartSec = bait.StartSec,
                            EndSec = bait.EndSec,
                            IsMandatory = true
                        });
                        continue;
                    }

                    if (!world.TryFindActor(bait.TargetId, out var target) || target.IsDead)
                        continue;

                    var id = PuddleActionId ^ unchecked((uint)bait.TargetId) ^ unchecked((uint)(bait.TargetId >> 32));
                    var hazard = HazardSpec.Circle(
                        target.PosXZ, 4f, bait.StartSec, bait.EndSec,
                        HazardCertainty.AllyOwnedDynamic, bait.TargetId, id, dangerWeight: 2f, actionId: PuddleActionId);
                    sink.SubmitHazard(in hazard);
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_baits, index + 1, _baits, index, remaining);
                _baits[--_count] = default;
            }
        }

        /// <summary>Emits persistent 8y danger zones for living WaterPuddles event objects.</summary>
        private sealed class WaterPuddlesComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint WaterPuddleDataId = 0x1EA7D5u;
            private const ulong SentinelEventObjId = 0xE0000000UL;

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var actor = ref actors[i];
                    if (actor.DataId != WaterPuddleDataId || actor.IsDead || actor.EventState == 0x0004)
                        continue;

                    uint hazardId;
                    if (actor.EntityId is 0UL or SentinelEventObjId)
                    {
                        var qx = unchecked((uint)(int)MathF.Round(actor.PosXZ.X * 100f));
                        var qz = unchecked((uint)(int)MathF.Round(actor.PosXZ.Y * 100f));
                        hazardId = WaterPuddleDataId ^ (qx * 2654435761u) ^ (qz * 2246822519u);
                    }
                    else
                    {
                        hazardId = WaterPuddleDataId ^ unchecked((uint)actor.EntityId) ^ unchecked((uint)(actor.EntityId >> 32));
                    }
                    if (hazardId == 0u)
                        hazardId = WaterPuddleDataId;

                    var spec = HazardSpec.Circle(
                        actor.PosXZ, 8f, world.NowSec, world.NowSec + 1.0f,
                        HazardCertainty.DeterministicStatic, actor.EntityId, hazardId, dangerWeight: 2.5f);
                    sink.SubmitHazard(in spec);
                }
            }
        }
    }

    private sealed class D092TheOldOneModule : EncounterModule
    {
        public D092TheOldOneModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(115f, 4f), 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D09DrownedCityOfSkalla/D092TheOldOne.cs
            ActivatePersistentComponent(new InvincibleStatusComponent(this, 325u));
            ActivatePersistentComponent(new ShatterstoneComponent(this));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x1FADu], priority: 10));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 9817u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 9815u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 9819u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 9818u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Tracks Transfiguration status, guides the player to the southernmost living Subservient add, and observes Shatterstone helper casts (AID 9824).</summary>
        private sealed class ShatterstoneComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SubservientDataId = 0x1FADu;
            private const uint TransfigurationStatusId = 1448u;
            private const uint ShatterstoneDutyActionId = 9823u;
            // BMR AID.Shatterstone = 9824 (Helper->self, 2.0s cast, range 5 circle): player duty action resolution hitting Subservient adds, not an enemy hazard.
            private const uint ShatterstoneResolveActionId = 9824u;
            private const float ShatterstoneRadiusYalms = 5f;
            private const int MaxDetonations = 8;

            private struct DetonationEntry
            {
                public ulong SourceId;
                public Vector2 OriginXZ;
                public float EndSec;
            }

            private readonly DetonationEntry[] _detonations = new DetonationEntry[MaxDetonations];
            private int _detonationCount;
            private ulong _transfiguredMask;

            public override void Reset()
            {
                Array.Clear(_detonations, 0, _detonationCount);
                _detonationCount = 0;
                _transfiguredMask = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(ShatterstoneDutyActionId);
                sink.RegisterOwnedActionId(ShatterstoneResolveActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != ShatterstoneResolveActionId)
                    return;

                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.0f;
                for (var i = 0; i < _detonationCount; i++)
                {
                    if (_detonations[i].SourceId == caster.EntityId)
                    {
                        _detonations[i].OriginXZ = origin;
                        _detonations[i].EndSec = endSec;
                        return;
                    }
                }

                if (_detonationCount < MaxDetonations)
                {
                    _detonations[_detonationCount++] = new DetonationEntry
                    {
                        SourceId = caster.EntityId,
                        OriginXZ = origin,
                        EndSec = endSec
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == ShatterstoneResolveActionId)
                    RemoveDetonation(caster.EntityId);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == ShatterstoneResolveActionId)
                    RemoveDetonation(caster.EntityId);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == TransfigurationStatusId && actor.PartySlot >= 0 && actor.PartySlot < 64)
                    _transfiguredMask |= 1UL << actor.PartySlot;
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == TransfigurationStatusId && actor.PartySlot >= 0 && actor.PartySlot < 64)
                    _transfiguredMask &= ~(1UL << actor.PartySlot);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _detonationCount - 1; i >= 0; i--)
                {
                    if (world.NowSec >= _detonations[i].EndSec)
                        RemoveDetonationAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _detonationCount; i++)
                {
                    ref readonly var d = ref _detonations[i];
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x0924u + (uint)i,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = d.OriginXZ,
                        RadiusYalms = ShatterstoneRadiusYalms,
                        Label = "SHATTER",
                        ExpiresAtSec = d.EndSec
                    });
                }

                var found = false;
                EncounterActor closestSub = default;
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var actor = ref actors[i];
                    if (actor.DataId != SubservientDataId || actor.IsDead)
                        continue;
                    if (!found || actor.PosXZ.Y > closestSub.PosXZ.Y)
                    {
                        closestSub = actor;
                        found = true;
                    }
                }

                if (!found)
                    return;

                var slot = world.PlayerSlot;
                var isTransformed = (slot >= 0 && slot < 64 && (_transfiguredMask & (1UL << slot)) != 0UL)
                    || world.HasStatus(world.Player.EntityId, TransfigurationStatusId);
                var optimalPos = new Vector2(closestSub.PosXZ.X, closestSub.PosXZ.Y + 1f);
                var targetMask = slot >= 0 ? PartyBitMask.FromSlot(slot) : PartyBitMask.All8;

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = optimalPos,
                    RadiusYalms = 2f,
                    TargetEntityId = closestSub.EntityId,
                    TargetPartyMask = targetMask,
                    Weight = isTransformed ? 10f : 6f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 1.0f,
                    IsMandatory = isTransformed
                });

                if (isTransformed && Vector2.Distance(world.Player.PosXZ, optimalPos) <= 3.0f)
                {
                    sink.SubmitAffordance(new AffordanceSpec
                    {
                        Id = 0x0921u,
                        TriggerKind = AffordanceTriggerKind.DutyAction,
                        ForceExecute = true,
                        DutyActionSlot = 0,
                        DutyActionId = ShatterstoneDutyActionId,
                        TriggerXZ = optimalPos,
                        TriggerRadiusYalms = 3.5f,
                        LandingXZ = closestSub.PosXZ,
                        ValidFromSec = world.NowSec,
                        ValidUntilSec = world.NowSec + 2.0f
                    });
                }
            }

            private void RemoveDetonation(ulong sourceId)
            {
                for (var i = _detonationCount - 1; i >= 0; i--)
                {
                    if (_detonations[i].SourceId == sourceId)
                        RemoveDetonationAt(i);
                }
            }

            private void RemoveDetonationAt(int index)
            {
                var remaining = _detonationCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_detonations, index + 1, _detonations, index, remaining);
                _detonations[--_detonationCount] = default;
            }
        }
    }

    private sealed class D093HrodricPoisonTongueModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(479f, 4f);

        public D093HrodricPoisonTongueModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Stormblood/Dungeon/D09DrownedCityOfSkalla/D093HrodricPoisonTongue.cs
            ActivatePersistentComponent(new ChaosBaitsComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 9826u, HazardShape.Rect, 65f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new Gaze(this, 9829u, invertLookAt: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 9828u, HazardShape.Circle, 17f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 9827u, HazardShape.Cone, 50f, 0.698f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 9825u, HazardShape.Cone, 17f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
        }

        /// <summary>Handles Ring/Circle/Cross of Chaos headmarker baits and edge/center positioning hints.</summary>
        private sealed class ChaosBaitsComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint RingOfChaosIcon = 121u;
            private const uint SpreadCrossIcon = 122u;
            private const uint SpreadCircleIcon = 28u;
            private const uint RingOfChaosAction = 9831u;
            private const uint CrossOfChaosAction = 9832u;
            private const uint CircleOfChaosAction = 9833u;
            private const float BaitDurationSec = 4.7f;
            private const float SnapshotWindowSec = 0.35f;
            private const int MaxBaits = 16;

            private enum ChaosKind : byte
            {
                Circle = 0,
                Cross = 1,
                Donut = 2
            }

            private struct BaitEntry
            {
                public ulong TargetId;
                public ChaosKind Kind;
                public float EndSec;
                public float RotationRad;
                public bool HasCastLocation;
                public Vector2 CastLocationXZ;
                public bool CastStarted;
            }

            private readonly BaitEntry[] _baits = new BaitEntry[MaxBaits];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_baits, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(RingOfChaosIcon);
                sink.RegisterOwnedHeadmarkerId(SpreadCrossIcon);
                sink.RegisterOwnedHeadmarkerId(SpreadCircleIcon);
                sink.RegisterOwnedActionId(RingOfChaosAction);
                sink.RegisterOwnedActionId(CrossOfChaosAction);
                sink.RegisterOwnedActionId(CircleOfChaosAction);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                var resolvedTargetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                if (resolvedTargetId == 0UL)
                    return;

                ChaosKind kind;
                if (iconId == SpreadCrossIcon)
                    kind = ChaosKind.Cross;
                else if (iconId == SpreadCircleIcon)
                    kind = ChaosKind.Circle;
                else if (iconId == RingOfChaosIcon)
                    kind = ChaosKind.Donut;
                else
                    return;

                var endSec = nowSec + BaitDurationSec;
                for (var i = 0; i < _count; i++)
                {
                    if (_baits[i].TargetId == resolvedTargetId && _baits[i].Kind == kind)
                    {
                        _baits[i].EndSec = endSec;
                        _baits[i].CastStarted = false;
                        _baits[i].HasCastLocation = false;
                        return;
                    }
                }

                if (_count >= MaxBaits)
                    return;

                _baits[_count++] = new BaitEntry
                {
                    TargetId = resolvedTargetId,
                    Kind = kind,
                    EndSec = endSec,
                    RotationRad = 0f
                };
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!TryMapActionKind(cast.ActionId, out var kind))
                    return;

                var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + BaitDurationSec;

                var matchIndex = -1;
                if (targetId != 0UL)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_baits[i].TargetId == targetId && _baits[i].Kind == kind)
                        {
                            matchIndex = i;
                            break;
                        }
                    }
                }

                if (matchIndex < 0)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_baits[i].Kind == kind && !_baits[i].CastStarted)
                        {
                            matchIndex = i;
                            break;
                        }
                    }
                }

                if (matchIndex >= 0)
                {
                    _baits[matchIndex].EndSec = endSec;
                    _baits[matchIndex].RotationRad = cast.RotationRad;
                    _baits[matchIndex].HasCastLocation = cast.HasLocation;
                    _baits[matchIndex].CastLocationXZ = cast.LocationXZ;
                    _baits[matchIndex].CastStarted = true;
                    return;
                }

                if (_count >= MaxBaits)
                    return;

                _baits[_count++] = new BaitEntry
                {
                    TargetId = targetId,
                    Kind = kind,
                    EndSec = endSec,
                    RotationRad = cast.RotationRad,
                    HasCastLocation = cast.HasLocation,
                    CastLocationXZ = cast.LocationXZ,
                    CastStarted = true
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!TryMapActionKind(cast.ActionId, out var kind))
                    return;
                ClearResolved(kind, cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId, nowSec);
            }

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!TryMapActionKind(cast.ActionId, out var kind))
                    return;
                ClearResolved(kind, cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId, nowSec);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!TryMapActionKind(cast.ActionId, out var kind))
                    return;
                ClearResolved(kind, cast.TargetEntityId, nowSec);
            }

            public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByTarget(actor.EntityId);

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByTarget(actor.EntityId);

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    var expiryPad = _baits[i].CastStarted ? 1.5f : 0.85f;
                    if (world.NowSec > _baits[i].EndSec + expiryPad)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var selfId = world.Player.EntityId;
                var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var bait = ref _baits[i];
                    var startSec = MathF.Max(world.NowSec, bait.EndSec - SnapshotWindowSec);
                    if (bait.TargetId == selfId)
                    {
                        if (bait.Kind is ChaosKind.Circle or ChaosKind.Cross)
                        {
                            // Soft edge-bait preference so an ally Donut hard hazard never creates a zero-safe-zone contradiction.
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StayOutside,
                                TargetXZ = ArenaCenter,
                                RadiusYalms = 16f,
                                TargetEntityId = selfId,
                                TargetPartyMask = selfMask,
                                Weight = 2.5f,
                                StartSec = startSec,
                                EndSec = bait.EndSec,
                                IsMandatory = false
                            });
                        }
                        else
                        {
                            // Soft center-bait preference for Ring of Chaos (Donut).
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.PointAnchor,
                                TargetXZ = ArenaCenter,
                                RadiusYalms = 6f,
                                TargetEntityId = selfId,
                                TargetPartyMask = selfMask,
                                Weight = 2.5f,
                                StartSec = startSec,
                                EndSec = bait.EndSec,
                                IsMandatory = false
                            });
                        }
                        continue;
                    }

                    Vector2 origin;
                    if (bait.HasCastLocation)
                    {
                        origin = bait.CastLocationXZ;
                    }
                    else
                    {
                        if (!world.TryFindActor(bait.TargetId, out var target) || target.IsDead)
                            continue;
                        origin = target.PosXZ;
                    }

                    var idBase = bait.Kind switch
                    {
                        ChaosKind.Cross => CrossOfChaosAction,
                        ChaosKind.Donut => RingOfChaosAction,
                        _ => CircleOfChaosAction
                    };
                    var certainty = bait.HasCastLocation
                        ? HazardCertainty.DeterministicStatic
                        : HazardCertainty.AllyOwnedDynamic;
                    var id = idBase ^ unchecked((uint)bait.TargetId) ^ unchecked((uint)(bait.TargetId >> 32)) ^ (uint)i;
                    var hazard = bait.Kind switch
                    {
                        ChaosKind.Cross => HazardSpec.Cross(
                            origin, bait.RotationRad, 40f, 4f, startSec, bait.EndSec,
                            certainty, bait.TargetId, id, dangerWeight: 2f, actionId: CrossOfChaosAction),
                        ChaosKind.Donut => HazardSpec.Donut(
                            origin, 10f, 20f, startSec, bait.EndSec,
                            certainty, bait.TargetId, id, dangerWeight: 2f, actionId: RingOfChaosAction),
                        _ => HazardSpec.Circle(
                            origin, 7f, startSec, bait.EndSec,
                            certainty, bait.TargetId, id, dangerWeight: 2f, actionId: CircleOfChaosAction)
                    };
                    sink.SubmitHazard(in hazard);
                }
            }

            private static bool TryMapActionKind(uint actionId, out ChaosKind kind)
            {
                if (actionId == CrossOfChaosAction)
                {
                    kind = ChaosKind.Cross;
                    return true;
                }
                if (actionId == CircleOfChaosAction)
                {
                    kind = ChaosKind.Circle;
                    return true;
                }
                if (actionId == RingOfChaosAction)
                {
                    kind = ChaosKind.Donut;
                    return true;
                }
                kind = default;
                return false;
            }

            private void ClearResolved(ChaosKind kind, ulong targetId, float nowSec)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_baits[i].Kind != kind)
                        continue;
                    if (targetId == 0UL || _baits[i].TargetId == targetId || _baits[i].EndSec <= nowSec + 0.6f)
                        RemoveAt(i);
                }
            }

            private void RemoveByTarget(ulong targetId)
            {
                if (targetId == 0UL)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_baits[i].TargetId == targetId)
                        RemoveAt(i);
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_baits, index + 1, _baits, index, remaining);
                _baits[--_count] = default;
            }
        }
    }
}
