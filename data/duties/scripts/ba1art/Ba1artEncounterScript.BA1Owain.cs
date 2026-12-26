using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ba1art;

public sealed partial class Ba1artEncounterScript
{
    private sealed class BA1OwainModule : EncounterModule
    {
        private const uint AidElementalMagicksFireBoss = 14650u;
        private const uint AidElementalMagicksIceBoss = 14651u;
        private const uint AidElementalMagicksFireSpears = 14652u;
        private const uint AidElementalMagicksIceSpears = 14653u;
        private const uint AidPiercingLight1 = 14655u;
        private const uint AidLegendaryImbas = 14656u;
        private const uint AidEurekanAero = 14657u;
        private const uint AidExplosion = 14658u;
        private const uint AidPiercingLight2 = 14660u;
        private const uint AidThricecull = 14661u;
        private const uint AidAcallamNaSenorach = 14662u;
        private const uint AidPitfall = 14669u;
        private const uint AidAcallamNaSenorachArt = 14628u;
        private const uint AidAcallamNaSenorachOwain = 14629u;

        private const uint OidMunderg = 0x265Eu;
        private const uint OidIvoryPalm = 0x266Bu;

        private const uint SidSoulOfFire = 1783u;
        private const uint SidSoulOfIce = 1784u;
        private const uint SidBloodSacrifice = 1753u;
        private const uint SidPetrification = 610u;

        private const uint IconDoritoStack = 55u;

        private static readonly Vector2 ArenaCenter = new(128.98f, 748f);

        public BA1OwainModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private static ArenaBoundsSpec BuildArena()
        {
            ReadOnlySpan<ArenaCutout> cutouts =
            [
                ArenaCutout.Rect(new Vector2(129f, 718f), 20f, 0.8f),
                ArenaCutout.Rect(new Vector2(129f, 778f), 20f, 0.825f),
                ArenaCutout.Circle(new Vector2(123.5f, 778f), 1.5f),
                ArenaCutout.Circle(new Vector2(134.5f, 778f), 1.5f),
                ArenaCutout.Circle(new Vector2(123.5f, 718f), 1.5f),
                ArenaCutout.Circle(new Vector2(134.5f, 718f), 1.5f)
            ];
            return ArenaBoundsSpec.CustomMultiDiff(ArenaCenter, 29.5f, 0f, cutouts);
        }

        private void RegisterComponents()
        {
            // Source: Stormblood/Foray/BaldesionArsenal/BA1Owain/BA1Owain.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidIvoryPalm], priority: 10, reasonCode: "ivory_palm"));
            ActivatePersistentComponent(new ElementalMagicksComponent(this));
            ActivatePersistentComponent(new EurekanAeroComponent(this));
            ActivatePersistentComponent(new IvoryPalmGazeComponent(this));
            ActivatePersistentComponent(new SpiritcullComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidPitfall, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, AidPiercingLight1, 6f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, AidPiercingLight2, 6f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidAcallamNaSenorach, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidThricecull, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidLegendaryImbas, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidExplosion, StatusId = 0u, Severity = 5, HintCode = "ivory_palm_enrage" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidAcallamNaSenorachArt, StatusId = 0u, Severity = 5, HintCode = "enrage" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidAcallamNaSenorachOwain, StatusId = 0u, Severity = 5, HintCode = "enrage" },
            ]));
        }

        /// <summary>Spawns r=13 circle AoEs on the boss and Munderg spears matching the cast element status.</summary>
        private sealed class ElementalMagicksComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxAoes = 16;

            private struct CircleAoe
            {
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
                public uint HazardId;
                public uint ActionId;
            }

            private readonly CircleAoe[] _aoes = new CircleAoe[MaxAoes];
            private int _count;
            private uint _nextSeq = 1u;
            private bool _pendingSpears;
            private uint _pendingSid;
            private Vector2 _pendingBossOrigin;
            private float _pendingStartSec;
            private float _pendingEndSec;

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
                _nextSeq = 1u;
                _pendingSpears = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidElementalMagicksFireBoss);
                sink.RegisterOwnedActionId(AidElementalMagicksIceBoss);
                sink.RegisterOwnedActionId(AidElementalMagicksFireSpears);
                sink.RegisterOwnedActionId(AidElementalMagicksIceSpears);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                uint sid;
                if (cast.ActionId == AidElementalMagicksFireBoss)
                    sid = SidSoulOfFire;
                else if (cast.ActionId == AidElementalMagicksIceBoss)
                    sid = SidSoulOfIce;
                else
                    return;

                _pendingSpears = true;
                _pendingSid = sid;
                _pendingBossOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _pendingStartSec = nowSec;
                _pendingEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0)
                    return;

                if (cast.ActionId is AidElementalMagicksFireBoss or AidElementalMagicksFireSpears
                    or AidElementalMagicksIceBoss or AidElementalMagicksIceSpears)
                {
                    RemoveAt(0);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_pendingSpears)
                {
                    _pendingSpears = false;
                    for (var i = 0; i < world.Actors.Length && _count < MaxAoes; i++)
                    {
                        ref readonly var actor = ref world.Actors[i];
                        if (actor.DataId != OidMunderg)
                            continue;
                        if (world.HasStatus(actor.EntityId, _pendingSid))
                            Enqueue(actor.PosXZ, _pendingStartSec, _pendingEndSec, _pendingSid);
                    }
                    Enqueue(_pendingBossOrigin, _pendingStartSec, _pendingEndSec, _pendingSid);
                }

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _aoes[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var aoe = ref _aoes[i];
                    sink.SubmitHazard(HazardSpec.Circle(aoe.OriginXZ, 13f, aoe.StartSec, aoe.EndSec, id: aoe.HazardId, actionId: aoe.ActionId));
                }
            }

            private void Enqueue(Vector2 originXZ, float startSec, float endSec, uint sid)
            {
                if (_count >= MaxAoes)
                    return;
                var actionId = sid == SidSoulOfFire ? AidElementalMagicksFireBoss : AidElementalMagicksIceBoss;
                _aoes[_count++] = new CircleAoe
                {
                    OriginXZ = originXZ,
                    StartSec = startSec,
                    EndSec = endSec,
                    HazardId = actionId ^ (_nextSeq++ * 2654435761u),
                    ActionId = actionId
                };
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_aoes, index + 1, _aoes, index, remaining);
                _aoes[--_count] = default;
            }
        }

        /// <summary>Tracks active unpetrified Ivory Palm cleaves (range 6, 120-deg cone toward each hand's target).</summary>
        private sealed class EurekanAeroComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const float Range = 6f;
            private const float HalfAngleRad = MathF.PI / 3f;

            public override void RegisterOwnedIds(IMechanicSink sink) =>
                sink.RegisterOwnedActionId(AidEurekanAero);

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var hand = ref world.Actors[i];
                    if (hand.DataId != OidIvoryPalm || hand.IsDead)
                        continue;
                    if (world.HasStatus(hand.EntityId, SidPetrification))
                        continue;
                    if (hand.TargetId == 0UL || hand.TargetId == selfId)
                        continue;
                    if (!world.TryFindActor(hand.TargetId, out var target) || target.IsDead)
                        continue;

                    var facing = MechanicsMath.FacingBetween(hand.PosXZ, target.PosXZ);
                    var id = AidEurekanAero ^ unchecked((uint)hand.EntityId);
                    sink.SubmitHazard(HazardSpec.Cone(
                        hand.PosXZ, facing, Range, HalfAngleRad,
                        world.NowSec, world.NowSec + 1.0f,
                        ownerEntityId: hand.EntityId, id: id, actionId: AidEurekanAero));
                }
            }
        }

        /// <summary>Tracks Ivory Palm tethers and emits inverted gaze (face toward the hand to petrify it).</summary>
        private sealed class IvoryPalmGazeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxTethers = 16;

            private struct TetherEntry
            {
                public ulong SourceId;
                public ulong TargetId;
            }

            private readonly TetherEntry[] _tethers = new TetherEntry[MaxTethers];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_tethers, 0, _count);
                _count = 0;
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                // Only Ivory Palm tethers appear in BA1Owain; accept source DataId 0 in case event source was stubbed.
                if (source.DataId != 0u && source.DataId != OidIvoryPalm)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_tethers[i].SourceId == source.EntityId && _tethers[i].TargetId == tether.TargetEntityId)
                        return;
                }

                if (_count < MaxTethers)
                    _tethers[_count++] = new TetherEntry { SourceId = source.EntityId, TargetId = tether.TargetEntityId };
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_tethers[i].SourceId != source.EntityId)
                        continue;
                    if (tether.TargetEntityId != 0UL && _tethers[i].TargetId != tether.TargetEntityId)
                        continue;
                    RemoveAt(i);
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_tethers[i].SourceId == actor.EntityId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.TryFindActor(_tethers[i].SourceId, out var src) && src.IsDead)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                for (var i = 0; i < _count; i++)
                {
                    if (_tethers[i].TargetId != selfId)
                        continue;
                    if (!world.TryFindActor(_tethers[i].SourceId, out var src) || src.IsDead)
                        continue;
                    if (world.HasStatus(src.EntityId, SidPetrification))
                        continue;

                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Gaze,
                        OriginXZ = src.PosXZ,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1.0f,
                        ExtraParam = 1,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                    });
                    return;
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_tethers, index + 1, _tethers, index, remaining);
                _tethers[--_count] = default;
            }
        }

        /// <summary>Tracks Spiritcull dorito stack markers (icon 55, r=1.5) and guides marked players to nearest marked ally.</summary>
        private sealed class SpiritcullComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxTargets = 24;

            private readonly ulong[] _targets = new ulong[MaxTargets];
            private int _count;
            private float _startSec;
            private float _endSec;

            public override void Reset()
            {
                Array.Clear(_targets, 0, _count);
                _count = 0;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) =>
                sink.RegisterOwnedHeadmarkerId(IconDoritoStack);

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconDoritoStack || targetEntityId == 0UL)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_targets[i] == targetEntityId)
                        return;
                }

                if (_count == 0)
                {
                    _startSec = nowSec;
                    _endSec = nowSec + 5.1f;
                }

                if (_count < MaxTargets)
                    _targets[_count++] = targetEntityId;
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId == SidBloodSacrifice)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_count > 0 && world.NowSec > _endSec + 1.0f)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var selfId = world.Player.EntityId;
                var selfMarked = false;
                for (var i = 0; i < _count; i++)
                {
                    if (_targets[i] == selfId)
                    {
                        selfMarked = true;
                        break;
                    }
                }

                if (!selfMarked)
                    return;

                var selfPos = world.Player.PosXZ;
                var foundPartner = false;
                var bestDistSq = float.MaxValue;
                var partnerId = 0UL;
                var partnerPos = selfPos;

                for (var i = 0; i < _count; i++)
                {
                    var tid = _targets[i];
                    if (tid == selfId)
                        continue;
                    if (!world.TryFindActor(tid, out var ally) || ally.IsDead)
                        continue;
                    var dSq = Vector2.DistanceSquared(selfPos, ally.PosXZ);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        partnerId = tid;
                        partnerPos = ally.PosXZ;
                        foundPartner = true;
                    }
                }

                if (!foundPartner)
                    return;

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = partnerPos,
                    RadiusYalms = 1.5f,
                    TargetEntityId = partnerId,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 8f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    DeadbandYalms = 0.5f,
                    IsMandatory = true
                });
            }
        }
    }
}
