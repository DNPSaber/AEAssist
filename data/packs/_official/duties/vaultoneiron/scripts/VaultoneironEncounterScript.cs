using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Vaultoneiron;

/// <summary>
/// Vault Oneiron encounter script (Territory 1279, CFC 1060) with full BossModReborn custom-logic parity.
/// </summary>
public sealed class VaultoneironEncounterScript : MultiBossEncounterScript
{
    public const string Key = "vaultoneiron";
    public const uint MapTerritoryId = 1279u;

    private const uint OidVaultOnion = 0x48B9u;
    private const uint OidVaultEggplant = 0x48BAu;
    private const uint OidVaultGarlic = 0x48BBu;
    private const uint OidVaultTomato = 0x48BCu;
    private const uint OidVaultQueen = 0x48BDu;
    private const uint OidGoldyCat = 0x48B7u;
    private const uint OidVaultkeeper = 0x48B8u;

    private const uint AidTearyTwirl = 32301u;
    private const uint AidPluckAndPrune = 32302u;
    private const uint AidPungentPirouette = 32303u;
    private const uint AidHeirloomScream = 32304u;
    private const uint AidPollen = 32305u;
    private const uint AidLanceSwing = 43726u;
    private const uint AidThunderlance = 43727u;

    // SharedArenaBounds.cs: new(100f, 100f), new ArenaBoundsSquare(19.5f)
    private static readonly ArenaBoundsSpec SharedArena = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 19.5f, 19.5f);

    private static readonly TargetPriorityEntry[] StandardBonusPriorities =
    [
        new(OidVaultOnion, 6),
        new(OidVaultEggplant, 5),
        new(OidVaultGarlic, 4),
        new(OidVaultTomato, 3),
        new(OidVaultQueen, 2),
        new(OidGoldyCat, 2),
        new(OidVaultkeeper, 1)
    ];

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public VaultoneironEncounterScript()
    {
        RegisterBoss(new VaultGargantuanModule(), [0x4898u, 0x4899u, 0x489Au]);
        RegisterBoss(new GreatGimmeCatModule(), [0x48ACu]);
        RegisterBoss(new VaultRoadripperModule(), [0x48A1u, 0x48A2u, 0x48A3u]);
        RegisterBoss(new FastitocalonModule(), [0x48A8u]);
        RegisterBoss(new PaeoniaModule(), [0x48AEu]);
        RegisterBoss(new OldBitterEyeModule(), [0x48AAu]);
        RegisterBoss(new VaultWindSpiritModule(), [0x489Bu, 0x489Cu, 0x489Du]);
        RegisterBoss(new VaultYanModule(), [0x1EBE48u, 0x1EBE47u, 0x4902u]);
        RegisterBoss(new VaultBatModule(), [0x489Eu, 0x489Fu, 0x48A0u]);
        RegisterBoss(new GildedSentryModule(), [0x48B0u]);
        RegisterBoss(new GwyddneuModule(), [0x48A4u]);
        RegisterBoss(new SpiritOfThunderModule(), [0x48B5u]);
        RegisterBoss(new VaultFluidSoulModule(), [0x4895u, 0x4896u, 0x4897u]);
        RegisterBoss(new HexapodModule(), [0x48B3u]);
        RegisterBoss(new MobileFortressModule(), [0x48B2u]);
    }

    private static void RegisterMandragoraAoes(EncounterModule module)
    {
        module.ActivatePersistentComponent(new SimpleAoeComponent(module, AidPluckAndPrune, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        module.ActivatePersistentComponent(new SimpleAoeComponent(module, AidTearyTwirl, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        module.ActivatePersistentComponent(new SimpleAoeComponent(module, AidHeirloomScream, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        module.ActivatePersistentComponent(new SimpleAoeComponent(module, AidPungentPirouette, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        module.ActivatePersistentComponent(new SimpleAoeComponent(module, AidPollen, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }

    private static void RegisterVaultkeeperAoes(EncounterModule module)
    {
        module.ActivatePersistentComponent(new SimpleAoeComponent(module, AidLanceSwing, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        module.ActivatePersistentComponent(new SimpleAoeComponent(module, AidThunderlance, HazardShape.Rect, 20f, 1.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
    }

    private static bool AnyRoomActorAlive(in EncounterWorldView world, uint[] roomOids)
    {
        var actors = world.Actors;
        for (var i = 0; i < actors.Length; i++)
        {
            ref readonly var actor = ref actors[i];
            if (actor.IsDead || actor.DataId == 0u)
                continue;

            var id = actor.DataId;
            for (var k = 0; k < roomOids.Length; k++)
            {
                if (roomOids[k] == id)
                    return true;
            }
        }
        return false;
    }

    private static EncounterStateMachine BuildRoomCompletionMachine(EncounterStatePredicate isCleared)
    {
        var builder = new EncounterStateMachineBuilder();
        builder.Phase("P1", p =>
        {
            p.Timeout(1u, 0f, "Active").TransitionWhen(isCleared, 2u);
        });
        builder.Phase("Complete", p =>
        {
            p.Timeout(2u, 0f, "Done").Terminal();
        });
        return builder.Build();
    }

    private readonly struct TargetPriorityEntry(uint dataId, int priority)
    {
        public readonly uint DataId = dataId;
        public readonly int Priority = priority;
    }

    private sealed class VaultPriorityComponent(EncounterModule module, TargetPriorityEntry[] entries) : EncounterComponent(module)
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var actor = ref actors[i];
                if (actor.IsDead || !actor.IsTargetable || !actor.IsHostile || actor.DataId == 0u)
                    continue;

                var dataId = actor.DataId;
                for (var k = 0; k < entries.Length; k++)
                {
                    if (entries[k].DataId != dataId)
                        continue;

                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = dataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = entries[k].Priority,
                        ReasonCode = "bonus_add"
                    });
                    break;
                }
            }
        }
    }

    private abstract class MultiWaveRoomModule : EncounterModule
    {
        private readonly uint[] _roomOids;
        private bool _sawAnyRoomActor;

        protected MultiWaveRoomModule(uint[] roomOids)
            : base(SharedArena)
        {
            _roomOids = roomOids;
        }

        public override void ResetRun()
        {
            _sawAnyRoomActor = false;
            base.ResetRun();
        }

        protected override EncounterStateMachine BuildStateMachine() =>
            BuildRoomCompletionMachine(CheckRoomCleared);

        private bool CheckRoomCleared(EncounterModule module, in EncounterWorldView world)
        {
            if (AnyRoomActorAlive(in world, _roomOids))
            {
                _sawAnyRoomActor = true;
                return false;
            }
            return _sawAnyRoomActor;
        }
    }

    private sealed class GroupedSimpleAoeComponent : EncounterComponent
    {
        private const int MaxCasts = 32;

        private struct CastEntry
        {
            public ulong CasterId;
            public uint ActionId;
            public uint HazardId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly CastEntry[] _entries = new CastEntry[MaxCasts];
        private readonly uint[] _actionIds;
        private readonly HazardShape _shape;
        private readonly float _param1;
        private readonly float _param2;
        private readonly AoeOriginSource _originSource;
        private readonly int _maxEmitted;
        private readonly float _riskyWindowSec;
        private int _count;
        private uint _nextSeq = 1u;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public GroupedSimpleAoeComponent(
            EncounterModule module,
            uint[] actionIds,
            HazardShape shape,
            float param1,
            float param2,
            int maxEmitted,
            float riskyWindowSec,
            AoeOriginSource originSource = AoeOriginSource.SourceActor)
            : base(module)
        {
            _actionIds = actionIds;
            _shape = shape;
            _param1 = param1;
            _param2 = param2;
            _maxEmitted = maxEmitted;
            _riskyWindowSec = riskyWindowSec;
            _originSource = originSource;
        }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
            {
                if (_actionIds[i] != 0u)
                    sink.RegisterOwnedActionId(_actionIds[i]);
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!MatchesAction(cast.ActionId) || _count >= MaxCasts)
                return;

            var origin = _originSource == AoeOriginSource.CastLocation && cast.HasLocation
                ? cast.LocationXZ
                : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            var entry = new CastEntry
            {
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                HazardId = cast.ActionId ^ (_nextSeq++ * 2654435761u),
                OriginXZ = origin,
                FacingRad = cast.RotationRad,
                StartSec = MathF.Max(nowSec, endSec - 0.35f),
                EndSec = endSec
            };

            var insertAt = _count;
            while (insertAt > 0 && _entries[insertAt - 1].EndSec > entry.EndSec)
            {
                _entries[insertAt] = _entries[insertAt - 1];
                insertAt--;
            }
            _entries[insertAt] = entry;
            _count++;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!MatchesAction(cast.ActionId))
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].CasterId == caster.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.15f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var limit = _maxEmitted < _count ? _maxEmitted : _count;
            var deadline = _entries[0].EndSec + _riskyWindowSec;
            for (var i = 0; i < limit; i++)
            {
                ref readonly var e = ref _entries[i];
                if (_riskyWindowSec > 0f && i > 0 && e.EndSec > deadline)
                    break;

                var spec = _shape switch
                {
                    HazardShape.Circle => HazardSpec.Circle(e.OriginXZ, _param1, e.StartSec, e.EndSec, ownerEntityId: e.CasterId, id: e.HazardId, actionId: e.ActionId),
                    HazardShape.Cone => HazardSpec.Cone(e.OriginXZ, e.FacingRad, _param1, _param2, e.StartSec, e.EndSec, ownerEntityId: e.CasterId, id: e.HazardId, actionId: e.ActionId),
                    HazardShape.Rect => HazardSpec.Rect(e.OriginXZ, e.FacingRad, _param1, _param2, e.StartSec, e.EndSec, ownerEntityId: e.CasterId, id: e.HazardId, actionId: e.ActionId),
                    _ => HazardSpec.Circle(e.OriginXZ, _param1, e.StartSec, e.EndSec, ownerEntityId: e.CasterId, id: e.HazardId, actionId: e.ActionId)
                };
                sink.SubmitHazard(in spec);
            }
        }

        private bool MatchesAction(uint actionId)
        {
            for (var i = 0; i < _actionIds.Length; i++)
            {
                if (_actionIds[i] == actionId)
                    return true;
            }
            return false;
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }

    private sealed class TriConeGroupComponent : EncounterComponent
    {
        private const int MaxCasts = 16;

        private struct CastEntry
        {
            public ulong CasterId;
            public uint ActionId;
            public uint HazardId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly CastEntry[] _entries = new CastEntry[MaxCasts];
        private readonly uint[] _actionIds;
        private readonly float _sideLength;
        private readonly float _halfAngleRad;
        private readonly int _maxEmitted;
        private int _count;
        private uint _nextSeq = 1u;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TriConeGroupComponent(EncounterModule module, uint[] actionIds, float sideLength, float halfAngleRad, int maxEmitted)
            : base(module)
        {
            _actionIds = actionIds;
            _sideLength = sideLength;
            _halfAngleRad = halfAngleRad;
            _maxEmitted = maxEmitted;
        }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
            {
                if (_actionIds[i] != 0u)
                    sink.RegisterOwnedActionId(_actionIds[i]);
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!MatchesAction(cast.ActionId) || _count >= MaxCasts)
                return;

            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
            var entry = new CastEntry
            {
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                HazardId = cast.ActionId ^ (_nextSeq++ * 2654435761u),
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                StartSec = MathF.Max(nowSec, endSec - 0.35f),
                EndSec = endSec
            };

            var insertAt = _count;
            while (insertAt > 0 && _entries[insertAt - 1].EndSec > entry.EndSec)
            {
                _entries[insertAt] = _entries[insertAt - 1];
                insertAt--;
            }
            _entries[insertAt] = entry;
            _count++;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!MatchesAction(cast.ActionId))
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].CasterId == caster.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.15f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var limit = _maxEmitted < _count ? _maxEmitted : _count;
            var deadline = _entries[0].EndSec + 0.5f;
            Span<Vector2> verts = stackalloc Vector2[3];
            for (var i = 0; i < limit; i++)
            {
                ref readonly var e = ref _entries[i];
                if (i > 0 && e.EndSec > deadline)
                    break;

                verts[0] = e.OriginXZ;
                verts[1] = e.OriginXZ + (MechanicsMath.DirectionFromFacing(e.FacingRad + _halfAngleRad) * _sideLength);
                verts[2] = e.OriginXZ + (MechanicsMath.DirectionFromFacing(e.FacingRad - _halfAngleRad) * _sideLength);
                var spec = HazardSpec.Polygon(verts, e.StartSec, e.EndSec, ownerEntityId: e.CasterId, id: e.HazardId, actionId: e.ActionId);
                sink.SubmitHazard(in spec);
            }
        }

        private bool MatchesAction(uint actionId)
        {
            for (var i = 0; i < _actionIds.Length; i++)
            {
                if (_actionIds[i] == actionId)
                    return true;
            }
            return false;
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }

    private sealed class ConcentricSequenceComponent : EncounterComponent
    {
        private readonly uint[] _actionIds;
        private readonly float[] _innerRadii;
        private readonly float[] _outerRadii;
        private readonly float _intervalSec;
        private int _currentIndex = -1;
        private Vector2 _centerXZ;
        private float _startSec;
        private float _nextHitSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public ConcentricSequenceComponent(
            EncounterModule module,
            uint[] actionIds,
            float[] innerRadii,
            float[] outerRadii,
            float intervalSec)
            : base(module)
        {
            _actionIds = actionIds;
            _innerRadii = innerRadii;
            _outerRadii = outerRadii;
            _intervalSec = intervalSec;
        }

        public override void Reset()
        {
            _currentIndex = -1;
            _centerXZ = default;
            _startSec = 0f;
            _nextHitSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
            {
                if (_actionIds[i] != 0u)
                    sink.RegisterOwnedActionId(_actionIds[i]);
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_actionIds.Length == 0 || cast.ActionId != _actionIds[0])
                return;

            _centerXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _currentIndex = 0;
            _startSec = nowSec;
            _nextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_currentIndex < 0 || _currentIndex >= _actionIds.Length)
                return;
            if (cast.ActionId != _actionIds[_currentIndex])
                return;

            _centerXZ = cast.HasLocation ? cast.LocationXZ : _centerXZ;
            _currentIndex++;
            if (_currentIndex >= _actionIds.Length)
            {
                _currentIndex = -1;
                return;
            }
            _startSec = nowSec;
            _nextHitSec = nowSec + _intervalSec;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_currentIndex >= 0 && world.NowSec > _nextHitSec + 2f)
                _currentIndex = -1;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_currentIndex < 0 || _currentIndex >= _outerRadii.Length)
                return;

            var inner = _innerRadii[_currentIndex];
            var outer = _outerRadii[_currentIndex];
            var id = _actionIds[_currentIndex];
            var spec = inner > 0.05f
                ? HazardSpec.Donut(_centerXZ, inner, outer, _startSec, _nextHitSec, id: id, actionId: id)
                : HazardSpec.Circle(_centerXZ, outer, _startSec, _nextHitSec, id: id, actionId: id);
            sink.SubmitHazard(in spec);
        }
    }

    // 1. VaultGargantuan (0x4898 / 0x4899 / 0x489A)
    private sealed class VaultGargantuanModule : MultiWaveRoomModule
    {
        private static readonly uint[] RoomOids =
        [
            0x4898u, 0x4899u, 0x489Au,
            OidVaultOnion, OidVaultEggplant, OidVaultGarlic, OidVaultTomato, OidVaultQueen, OidGoldyCat, OidVaultkeeper
        ];

        public VaultGargantuanModule() : base(RoomOids) => RegisterComponents();
        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/TreasureHunt/VaultOneiron/VaultGargantuan.cs
            ActivatePersistentComponent(new VaultPriorityComponent(this, StandardBonusPriorities));
            RegisterMandragoraAoes(this);
            RegisterVaultkeeperAoes(this);
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43618u, HazardShape.Cone, 15f, MathF.PI / 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43619u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43614u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43612u, HazardShape.Cone, 9f, 3f * MathF.PI / 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43613u, HazardShape.Cone, 9f, 3f * MathF.PI / 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 43616u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 43615u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    // 2. GreatGimmeCat (0x48AC)
    private sealed class GreatGimmeCatModule : EncounterModule
    {
        private static readonly TargetPriorityEntry[] Priorities = [new(OidGoldyCat, 1)];

        public GreatGimmeCatModule() : base(SharedArena) => RegisterComponents();
        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/TreasureHunt/VaultOneiron/GreatGimmeCat.cs
            ActivatePersistentComponent(new VaultPriorityComponent(this, Priorities));
            ActivatePersistentComponent(new BaskingBeamComponent(this));
            ActivatePersistentComponent(new TriConeGroupComponent(this, [43687u, 43688u], 20f, MathF.PI / 4f, 4));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 43698u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 43696u, 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43692u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 43694u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class BaskingBeamComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidCatCollar = 0x48ADu;
            private const uint AidBaskingBeam = 43690u;
            private const int MaxEntries = 32;

            private struct BeamEntry
            {
                public ulong EntityId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly BeamEntry[] _entries = new BeamEntry[MaxEntries];
            private readonly ulong[] _seenIds = new ulong[32];
            private int _seenCount;
            private int _count;
            private int _numCasts;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                Array.Clear(_seenIds, 0, _seenCount);
                _seenCount = 0;
                _count = 0;
                _numCasts = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) =>
                sink.RegisterOwnedActionId(AidBaskingBeam);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidCatCollar)
                    TryAdd(in actor, nowSec);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidBaskingBeam)
                    return;

                _numCasts++;
                if ((_numCasts & 3) == 0 && _count >= 4)
                    RemoveFirstFour();
            }

            public override void Update(in EncounterWorldView world)
            {
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var actor = ref actors[i];
                    if (actor.DataId == OidCatCollar && !actor.IsDead)
                        TryAdd(in actor, world.NowSec);
                }

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var max = _count > 4 ? 4 : _count;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var id = AidBaskingBeam ^ unchecked((uint)e.EntityId);
                    sink.SubmitHazard(HazardSpec.Rect(e.OriginXZ, e.FacingRad, 42f, 2.5f, e.StartSec, e.EndSec, ownerEntityId: e.EntityId, id: id, actionId: AidBaskingBeam));
                }
            }

            private void TryAdd(in EncounterActor actor, float nowSec)
            {
                if (actor.EntityId == 0UL || _count >= MaxEntries)
                    return;
                for (var i = 0; i < _seenCount; i++)
                {
                    if (_seenIds[i] == actor.EntityId)
                        return;
                }
                if (_seenCount < _seenIds.Length)
                    _seenIds[_seenCount++] = actor.EntityId;

                _entries[_count++] = new BeamEntry
                {
                    EntityId = actor.EntityId,
                    OriginXZ = actor.PosXZ + new Vector2(0f, -21f),
                    FacingRad = actor.FacingRad,
                    StartSec = nowSec,
                    EndSec = nowSec + 7.7f
                };
            }

            private void RemoveFirstFour()
            {
                var remaining = _count - 4;
                if (remaining > 0)
                    Array.Copy(_entries, 4, _entries, 0, remaining);
                Array.Clear(_entries, remaining, 4);
                _count = remaining;
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }
    }

    // 3. VaultRoadripper (0x48A1 / 0x48A2 / 0x48A3)
    private sealed class VaultRoadripperModule : MultiWaveRoomModule
    {
        private static readonly uint[] RoomOids =
        [
            0x48A1u, 0x48A2u, 0x48A3u,
            OidVaultOnion, OidVaultEggplant, OidVaultGarlic, OidVaultTomato, OidVaultQueen, OidGoldyCat, OidVaultkeeper
        ];

        public VaultRoadripperModule() : base(RoomOids) => RegisterComponents();
        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/TreasureHunt/VaultOneiron/VaultRoadripper.cs
            ActivatePersistentComponent(new VaultPriorityComponent(this, StandardBonusPriorities));
            RegisterMandragoraAoes(this);
            RegisterVaultkeeperAoes(this);
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43641u, HazardShape.Cone, 40f, MathF.PI / 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 4f, actionId: 43640u, iconId: 0u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43637u, HazardShape.Donut, 12f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43636u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43635u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 43639u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 43638u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    // 4. Fastitocalon (0x48A8)
    private sealed class FastitocalonModule : EncounterModule
    {
        private static readonly TargetPriorityEntry[] Priorities =
        [
            new(OidVaultOnion, 7),
            new(OidVaultEggplant, 6),
            new(OidVaultGarlic, 5),
            new(OidVaultTomato, 4),
            new(OidVaultQueen, 3),
            new(OidGoldyCat, 3),
            new(OidVaultkeeper, 2),
            new(0x48A9u, 1) // VaultLaserCannon
        ];

        public FastitocalonModule() : base(SharedArena) => RegisterComponents();
        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/TreasureHunt/VaultOneiron/Fastitocalon.cs
            ActivatePersistentComponent(new VaultPriorityComponent(this, Priorities));
            RegisterVaultkeeperAoes(this);
            RegisterMandragoraAoes(this);
            ActivatePersistentComponent(new ConcentricSequenceComponent(
                this,
                [43664u, 43665u, 43666u],
                [0f, 10f, 20f],
                [10f, 20f, 30f],
                3f));
            ActivatePersistentComponent(new GroupedSimpleAoeComponent(
                this,
                [43659u, 43660u, 43661u, 43662u],
                HazardShape.Circle,
                6f,
                0f,
                maxEmitted: 16,
                riskyWindowSec: 1.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43670u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 43668u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 43672u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    // 5. Paeonia (0x48AE)
    private sealed class PaeoniaModule : EncounterModule
    {
        private static readonly TargetPriorityEntry[] Priorities =
        [
            new(OidVaultOnion, 6),
            new(OidVaultEggplant, 5),
            new(OidVaultGarlic, 4),
            new(OidVaultTomato, 3),
            new(OidVaultQueen, 2),
            new(0x48AFu, 1) // PaeoniaSeedling
        ];

        public PaeoniaModule() : base(SharedArena) => RegisterComponents();
        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/TreasureHunt/VaultOneiron/Paeonia.cs
            ActivatePersistentComponent(new VaultPriorityComponent(this, Priorities));
            RegisterMandragoraAoes(this);
            ActivatePersistentComponent(new ConcentricSequenceComponent(
                this,
                [43710u, 43712u], // EpicenterShock1 -> LevinrootRing2
                [0f, 10f],
                [10f, 30f],
                2f));
            ActivatePersistentComponent(new ConcentricSequenceComponent(
                this,
                [43713u, 43709u], // LevinrootRing1 -> EpicenterShock2
                [10f, 0f],
                [30f, 10f],
                2f));
            ActivatePersistentComponent(new GroupedSimpleAoeComponent(
                this,
                [43706u, 43707u],
                HazardShape.Cone,
                40f,
                MathF.PI / 8f,
                maxEmitted: 4,
                riskyWindowSec: 1.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43704u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 43714u, 6f));
            ActivatePersistentComponent(new Gaze(this, 43701u, invertLookAt: false));
            ActivatePersistentComponent(new Gaze(this, 43702u, invertLookAt: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 43716u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 43715u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    // 6. OldBitterEye (0x48AA)
    private sealed class OldBitterEyeModule : EncounterModule
    {
        private static readonly TargetPriorityEntry[] Priorities =
        [
            new(OidVaultOnion, 7),
            new(OidVaultEggplant, 6),
            new(OidVaultGarlic, 5),
            new(OidVaultTomato, 4),
            new(OidVaultQueen, 3),
            new(OidGoldyCat, 3),
            new(OidVaultkeeper, 2),
            new(0x48ABu, 1) // VaultEyeclops
        ];

        public OldBitterEyeModule() : base(SharedArena) => RegisterComponents();
        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/TreasureHunt/VaultOneiron/OldBitterEye.cs
            ActivatePersistentComponent(new VaultPriorityComponent(this, Priorities));
            RegisterVaultkeeperAoes(this);
            RegisterMandragoraAoes(this);
            ActivatePersistentComponent(new HundredStoneComboComponent(this));
            ActivatePersistentComponent(new KnockbackComponent(this, 43684u, 50f, isRadial: true, ignoreImmunity: false, isDrawIn: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43685u, HazardShape.Rect, 19f, 3.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43681u, HazardShape.Rect, 20f, 3.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 65f, 4f, actionId: 43682u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43678u, HazardShape.Cone, 40f, MathF.PI / 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43683u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43675u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 43677u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 43677u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }

        private sealed class HundredStoneComboComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidPredatorialInstinct = 43684u;
            private const uint AidHundredStoneSwing = 43676u;
            private const uint AidEyeOfTheThunderstorm = 43680u;
            private const uint AidLumberingLeap = 43683u;
            private static readonly Vector2 MiddleLeapPos = new(99.99231f, 99.99231f);

            private bool _active;
            private bool _isDonut;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _active = false;
                _isDonut = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidHundredStoneSwing);
                sink.RegisterOwnedActionId(AidEyeOfTheThunderstorm);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidPredatorialInstinct:
                        _active = true;
                        _isDonut = false;
                        _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        _startSec = nowSec;
                        _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f) + 4.6f;
                        break;
                    case AidEyeOfTheThunderstorm:
                        _active = true;
                        _isDonut = true;
                        _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        _startSec = nowSec;
                        _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
                        break;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidHundredStoneSwing:
                    case AidEyeOfTheThunderstorm:
                        _active = false;
                        break;
                    case AidLumberingLeap:
                    {
                        var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        if (Vector2.DistanceSquared(loc, MiddleLeapPos) < 0.25f)
                            return; // Boss only chains into donut if jumping away from middle.
                        _active = true;
                        _isDonut = true;
                        _originXZ = loc;
                        _startSec = nowSec;
                        _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec) + 7.1f;
                        break;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var spec = _isDonut
                    ? HazardSpec.Donut(_originXZ, 5f, 40f, _startSec, _endSec, id: AidEyeOfTheThunderstorm, actionId: AidEyeOfTheThunderstorm)
                    : HazardSpec.Circle(_originXZ, 13f, _startSec, _endSec, id: AidHundredStoneSwing, actionId: AidHundredStoneSwing);
                sink.SubmitHazard(in spec);
            }
        }
    }

    // 7. VaultWindSpirit (0x489B / 0x489C / 0x489D)
    private sealed class VaultWindSpiritModule : MultiWaveRoomModule
    {
        private static readonly uint[] RoomOids =
        [
            0x489Bu, 0x489Cu, 0x489Du,
            OidVaultOnion, OidVaultEggplant, OidVaultGarlic, OidVaultTomato, OidVaultQueen, OidGoldyCat, OidVaultkeeper
        ];

        private static readonly TargetPriorityEntry[] Priorities =
        [
            new(OidVaultOnion, 6),
            new(OidVaultEggplant, 5),
            new(OidVaultGarlic, 4),
            new(OidVaultTomato, 3),
            new(OidVaultQueen, 2),
            new(OidVaultkeeper, 1)
        ];

        public VaultWindSpiritModule() : base(RoomOids) => RegisterComponents();
        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/TreasureHunt/VaultOneiron/VaultWindSpirit.cs
            ActivatePersistentComponent(new VaultPriorityComponent(this, Priorities));
            RegisterVaultkeeperAoes(this);
            RegisterMandragoraAoes(this);
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 40f, 4f, actionId: 43623u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43625u, HazardShape.Rect, 60f, 20f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43622u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43624u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43621u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43620u, HazardShape.Rect, 14f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 43626u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    // 8. VaultYan (0x1EBE48 / 0x1EBE47 / 0x4902)
    private sealed class VaultYanModule : MultiWaveRoomModule
    {
        private const uint OidSilverSack = 0x1EBE48u;
        private const uint OidGoldSack = 0x1EBE47u;
        private const uint AidRush = 44269u;

        private static readonly uint[] SackOids = [OidSilverSack, OidGoldSack];

        public VaultYanModule() : base(SackOids) => RegisterComponents();
        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/TreasureHunt/VaultOneiron/VaultYan.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidRush, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new CollectSacksComponent(this));
        }

        private sealed class CollectSacksComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxRushes = 8;

            private struct RushEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Length;
                public float EndSec;
            }

            private readonly RushEntry[] _rushes = new RushEntry[MaxRushes];
            private int _rushCount;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_rushes, 0, _rushCount);
                _rushCount = 0;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidRush || _rushCount >= MaxRushes)
                    return;

                var start = caster.PosXZ;
                var end = cast.HasLocation ? cast.LocationXZ : start;
                var delta = end - start;
                var dist = delta.Length();
                var facing = dist > 0.1f ? MechanicsMath.FacingFromDirection(delta) : cast.RotationRad;
                _rushes[_rushCount++] = new RushEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = start,
                    FacingRad = facing,
                    Length = dist > 0.1f ? dist : 20f,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidRush)
                    return;

                for (var i = _rushCount - 1; i >= 0; i--)
                {
                    if (_rushes[i].CasterId == caster.EntityId)
                        RemoveRushAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _rushCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _rushes[i].EndSec + 0.15f)
                        RemoveRushAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var playerPos = world.Player.PosXZ;
                var found = false;
                var bestPos = default(Vector2);
                var bestEntityId = 0UL;
                var bestScore = float.MaxValue;

                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var actor = ref actors[i];
                    if (actor.IsDead || actor.EventState == 0x04)
                        continue;

                    float weight;
                    if (actor.DataId == OidGoldSack)
                        weight = 1f;
                    else if (actor.DataId == OidSilverSack)
                        weight = 3f; // Gold is worth 3x silver.
                    else
                        continue;

                    var pos = actor.PosXZ;
                    if (IsInsideActiveRush(pos))
                        continue;

                    var score = Vector2.DistanceSquared(playerPos, pos) * weight;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestPos = pos;
                        bestEntityId = actor.EntityId;
                        found = true;
                    }
                }

                if (!found)
                    return;

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = bestPos,
                    RadiusYalms = 1f,
                    TargetEntityId = bestEntityId,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 10f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 10f,
                    DeadbandYalms = 0.5f,
                    IsMandatory = true
                });
            }

            private bool IsInsideActiveRush(Vector2 pos)
            {
                for (var i = 0; i < _rushCount; i++)
                {
                    ref readonly var r = ref _rushes[i];
                    var prim = HazardPrimitive.CreateRect(r.OriginXZ, r.FacingRad, r.Length, 4f, 0f, 0f, r.EndSec);
                    if (prim.SignedDistance(pos) <= 0f)
                        return true;
                }
                return false;
            }

            private void RemoveRushAt(int index)
            {
                var remaining = _rushCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_rushes, index + 1, _rushes, index, remaining);
                _rushes[--_rushCount] = default;
            }
        }
    }

    // 9. VaultBat (0x489E / 0x489F / 0x48A0)
    private sealed class VaultBatModule : MultiWaveRoomModule
    {
        private static readonly uint[] RoomOids =
        [
            0x489Eu, 0x489Fu, 0x48A0u,
            OidVaultOnion, OidVaultEggplant, OidVaultGarlic, OidVaultTomato, OidVaultQueen, OidGoldyCat, OidVaultkeeper
        ];

        private static readonly TargetPriorityEntry[] Priorities =
        [
            new(OidVaultOnion, 6),
            new(OidVaultEggplant, 5),
            new(OidVaultGarlic, 4),
            new(OidVaultTomato, 3),
            new(OidVaultQueen, 2),
            new(0x48A0u, 2), // VaultBat
            new(OidVaultkeeper, 1)
        ];

        public VaultBatModule() : base(RoomOids) => RegisterComponents();
        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/TreasureHunt/VaultOneiron/VaultBat.cs
            ActivatePersistentComponent(new VaultPriorityComponent(this, Priorities));
            RegisterMandragoraAoes(this);
            RegisterVaultkeeperAoes(this);
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43629u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43628u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43631u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43632u, HazardShape.Cone, 40f, MathF.PI / 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43627u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 4f, actionId: 43630u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 43633u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    // 10. GildedSentry (0x48B0)
    private sealed class GildedSentryModule : EncounterModule
    {
        private static readonly TargetPriorityEntry[] Priorities =
        [
            new(OidGoldyCat, 2),
            new(OidVaultkeeper, 1)
        ];

        public GildedSentryModule() : base(SharedArena) => RegisterComponents();
        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/TreasureHunt/VaultOneiron/GildedSentry.cs
            ActivatePersistentComponent(new VaultPriorityComponent(this, Priorities));
            RegisterVaultkeeperAoes(this);
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43728u, HazardShape.Rect, 75f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43719u, HazardShape.Cross, 50f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43721u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 43723u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 43725u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    // 11. Gwyddneu (0x48A4)
    private sealed class GwyddneuModule : EncounterModule
    {
        public GwyddneuModule() : base(SharedArena) => RegisterComponents();
        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/TreasureHunt/VaultOneiron/Gwyddneu.cs
            ActivatePersistentComponent(new VaultPriorityComponent(this, StandardBonusPriorities));
            RegisterMandragoraAoes(this);
            RegisterVaultkeeperAoes(this);
            ActivatePersistentComponent(new ShockElectrifyComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43652u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 43650u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43645u, HazardShape.Cone, 70f, MathF.PI / 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 43648u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 43654u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ShockElectrifyComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidBallBig = 0x48A7u;
            private const uint OidBallSmall = 0x48A6u;
            private const uint AidShock = 43655u;
            private const uint AidElectrify = 43656u;
            private const int MaxOrbs = 16;

            private struct OrbEntry
            {
                public ulong EntityId;
                public Vector2 OriginXZ;
                public float Radius;
                public float StartSec;
                public float EndSec;
            }

            private readonly OrbEntry[] _orbs = new OrbEntry[MaxOrbs];
            private readonly ulong[] _seenIds = new ulong[64];
            private int _seenCount;
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_orbs, 0, _count);
                Array.Clear(_seenIds, 0, _seenCount);
                _seenCount = 0;
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidShock);
                sink.RegisterOwnedActionId(AidElectrify);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec) =>
                TryAddOrb(in actor, nowSec);

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidElectrify)
                {
                    Array.Clear(_orbs, 0, _count);
                    _count = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var actor = ref actors[i];
                    if (!actor.IsDead && (actor.DataId == OidBallBig || actor.DataId == OidBallSmall))
                        TryAddOrb(in actor, world.NowSec);
                }

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _orbs[i].EndSec + 3f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var o = ref _orbs[i];
                    var actionId = o.Radius > 10f ? AidElectrify : AidShock;
                    var id = actionId ^ unchecked((uint)o.EntityId);
                    sink.SubmitHazard(HazardSpec.Circle(o.OriginXZ, o.Radius, o.StartSec, o.EndSec, ownerEntityId: o.EntityId, id: id, actionId: actionId));
                }
            }

            private void TryAddOrb(in EncounterActor actor, float nowSec)
            {
                float radius;
                if (actor.DataId == OidBallBig)
                    radius = 16f;
                else if (actor.DataId == OidBallSmall)
                    radius = 8f;
                else
                    return;

                if (actor.EntityId == 0UL || _count >= MaxOrbs)
                    return;
                for (var i = 0; i < _seenCount; i++)
                {
                    if (_seenIds[i] == actor.EntityId)
                        return;
                }
                if (_seenCount < _seenIds.Length)
                    _seenIds[_seenCount++] = actor.EntityId;

                _orbs[_count++] = new OrbEntry
                {
                    EntityId = actor.EntityId,
                    OriginXZ = actor.PosXZ,
                    Radius = radius,
                    StartSec = nowSec,
                    EndSec = nowSec + 7.9f
                };
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_orbs, index + 1, _orbs, index, remaining);
                _orbs[--_count] = default;
            }
        }
    }

    // 12. SpiritOfThunder (0x48B5)
    private sealed class SpiritOfThunderModule : EncounterModule
    {
        public SpiritOfThunderModule() : base(SharedArena) => RegisterComponents();
        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/TreasureHunt/VaultOneiron/SpiritOfThunder.cs
            ActivatePersistentComponent(new VaultPriorityComponent(this, StandardBonusPriorities));
            RegisterVaultkeeperAoes(this);
            RegisterMandragoraAoes(this);
            ActivatePersistentComponent(new PowerLineComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 43784u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 43782u, 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43776u, HazardShape.Cone, 30f, MathF.PI / 12f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new GroupedSimpleAoeComponent(
                this,
                [43778u, 43779u, 43780u, 43781u],
                HazardShape.Rect,
                20f,
                10f,
                maxEmitted: 1,
                riskyWindowSec: 0.5f));
            ActivatePersistentComponent(new GroupedSimpleAoeComponent(
                this,
                [43773u, 43774u],
                HazardShape.Rect,
                20f,
                5f,
                maxEmitted: 4,
                riskyWindowSec: 1.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 43786u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class PowerLineComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidPortalOfLevin = 0x48B6u;
            private const uint AidPowerLine = 43788u;
            private const int MaxPortals = 16;

            private struct PortalEntry
            {
                public ulong EntityId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly PortalEntry[] _portals = new PortalEntry[MaxPortals];
            private readonly ulong[] _seenIds = new ulong[64];
            private int _seenCount;
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_portals, 0, _count);
                Array.Clear(_seenIds, 0, _seenCount);
                _seenCount = 0;
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) =>
                sink.RegisterOwnedActionId(AidPowerLine);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidPortalOfLevin)
                    TryAdd(in actor, nowSec);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidPowerLine)
                {
                    Array.Clear(_portals, 0, _count);
                    _count = 0;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var actor = ref actors[i];
                    if (actor.DataId == OidPortalOfLevin && !actor.IsDead)
                        TryAdd(in actor, world.NowSec);
                }

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _portals[i].EndSec + 3f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var p = ref _portals[i];
                    var id = AidPowerLine ^ unchecked((uint)p.EntityId);
                    sink.SubmitHazard(HazardSpec.Rect(p.OriginXZ, p.FacingRad, 40f, 5f, p.StartSec, p.EndSec, ownerEntityId: p.EntityId, id: id, actionId: AidPowerLine));
                }
            }

            private void TryAdd(in EncounterActor actor, float nowSec)
            {
                if (actor.EntityId == 0UL || _count >= MaxPortals)
                    return;
                for (var i = 0; i < _seenCount; i++)
                {
                    if (_seenIds[i] == actor.EntityId)
                        return;
                }
                if (_seenCount < _seenIds.Length)
                    _seenIds[_seenCount++] = actor.EntityId;

                _portals[_count++] = new PortalEntry
                {
                    EntityId = actor.EntityId,
                    OriginXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    StartSec = nowSec,
                    EndSec = nowSec + 7.7f
                };
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_portals, index + 1, _portals, index, remaining);
                _portals[--_count] = default;
            }
        }
    }

    // 13. VaultFluidSoul (0x4895 / 0x4896 / 0x4897)
    private sealed class VaultFluidSoulModule : MultiWaveRoomModule
    {
        private static readonly uint[] RoomOids =
        [
            0x4895u, 0x4896u, 0x4897u,
            OidVaultOnion, OidVaultEggplant, OidVaultGarlic, OidVaultTomato, OidVaultQueen, OidGoldyCat, OidVaultkeeper
        ];

        public VaultFluidSoulModule() : base(RoomOids) => RegisterComponents();
        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/TreasureHunt/VaultOneiron/VaultFluidSoul.cs
            ActivatePersistentComponent(new VaultPriorityComponent(this, StandardBonusPriorities));
            RegisterVaultkeeperAoes(this);
            RegisterMandragoraAoes(this);
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43609u, HazardShape.Cone, 39f, MathF.PI / 12f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43606u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43605u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43610u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43603u, HazardShape.Donut, 40f, 6f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43602u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 13f, MathF.PI / 4f, actionId: 43607u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 43608u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    // 14. Hexapod (0x48B3)
    private sealed class HexapodModule : EncounterModule
    {
        public HexapodModule() : base(SharedArena) => RegisterComponents();
        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/TreasureHunt/VaultOneiron/Hexapod.cs
            ActivatePersistentComponent(new VaultPriorityComponent(this, StandardBonusPriorities));
            RegisterVaultkeeperAoes(this);
            RegisterMandragoraAoes(this);
            var mines = ActivatePersistentComponent(new ElectromineComponent(this));
            ActivatePersistentComponent(new BrainjackComponent(this, mines));
            ActivatePersistentComponent(new PoleShiftComponent(this));
            ActivatePersistentComponent(new AccelerationBombComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 43768u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43759u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43769u, HazardShape.Cone, 30f, MathF.PI / 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43756u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43755u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 43770u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ElectromineComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidMine = 0x48B4u;
            private const uint AidElectromine = 43771u;
            private const int MaxMines = 16;

            private struct MineEntry
            {
                public ulong EntityId;
                public Vector2 OriginXZ;
                public float SpawnSec;
            }

            private readonly MineEntry[] _mines = new MineEntry[MaxMines];
            private readonly ulong[] _seenIds = new ulong[64];
            private int _seenCount;
            private int _count;

            public int MineCount => _count;
            public Vector2 GetMinePosition(int index) => _mines[index].OriginXZ;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_mines, 0, _count);
                Array.Clear(_seenIds, 0, _seenCount);
                _seenCount = 0;
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) =>
                sink.RegisterOwnedActionId(AidElectromine);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidMine)
                    TryAdd(in actor, nowSec);
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec) =>
                RemoveByEntity(actor.EntityId);

            public override void OnActorDeath(in EncounterActor actor, float nowSec) =>
                RemoveByEntity(actor.EntityId);

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidElectromine)
                    RemoveByEntity(caster.EntityId);
            }

            public override void Update(in EncounterWorldView world)
            {
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var actor = ref actors[i];
                    if (actor.DataId == OidMine && !actor.IsDead)
                        TryAdd(in actor, world.NowSec);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var m = ref _mines[i];
                    var id = AidElectromine ^ unchecked((uint)m.EntityId);
                    sink.SubmitHazard(HazardSpec.Circle(m.OriginXZ, 5f, m.SpawnSec, world.NowSec + 60f, ownerEntityId: m.EntityId, id: id, dangerWeight: 3f, actionId: AidElectromine));
                }
            }

            private void TryAdd(in EncounterActor actor, float nowSec)
            {
                if (actor.EntityId == 0UL)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_mines[i].EntityId == actor.EntityId)
                    {
                        _mines[i].OriginXZ = actor.PosXZ;
                        return;
                    }
                }
                for (var i = 0; i < _seenCount; i++)
                {
                    if (_seenIds[i] == actor.EntityId)
                        return;
                }
                if (_count >= MaxMines)
                    return;
                if (_seenCount < _seenIds.Length)
                    _seenIds[_seenCount++] = actor.EntityId;

                _mines[_count++] = new MineEntry
                {
                    EntityId = actor.EntityId,
                    OriginXZ = actor.PosXZ,
                    SpawnSec = nowSec
                };
            }

            private void RemoveByEntity(ulong entityId)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_mines[i].EntityId != entityId)
                        continue;

                    var remaining = _count - i - 1;
                    if (remaining > 0)
                        Array.Copy(_mines, i + 1, _mines, i, remaining);
                    _mines[--_count] = default;
                    return;
                }
            }
        }

        private sealed class AccelerationBombComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SidAccelerationBomb = 3802u;
            private const float StayLeadSec = 2.5f;

            private bool _active;
            private float _endSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _active = false;
                _endSec = 0f;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (!actor.IsLocalPlayer || status.StatusId != SidAccelerationBomb)
                    return;

                _active = true;
                _endSec = nowSec + MathF.Max(0.1f, status.RemainingSec);
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.IsLocalPlayer && status.StatusId == SidAccelerationBomb)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (world.TryGetStatus(world.Player.EntityId, SidAccelerationBomb, out var st))
                {
                    _active = true;
                    _endSec = world.NowSec + MathF.Max(0.1f, st.RemainingSec);
                }
                else if (_active && world.NowSec > _endSec + 0.1f)
                {
                    _active = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var startSec = MathF.Max(world.NowSec, _endSec - StayLeadSec);
                if (world.NowSec < startSec)
                    return;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Acceleration,
                    OriginXZ = world.Player.PosXZ,
                    StartSec = startSec,
                    EndSec = _endSec,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }
        }

        private sealed class BrainjackComponent(EncounterModule module, ElectromineComponent mines) : EncounterComponent(module)
        {
            private const uint SidForwardMarch = 2161u;
            private const uint SidAboutFace = 2162u;
            private const uint SidLeftFace = 2163u;
            private const uint SidRightFace = 2164u;
            private const float MarchDistanceYalms = 18f; // 3.0s * 6 y/s
            private const float MineAvoidRadiusSq = 5.5f * 5.5f;

            private bool _active;
            private uint _activeStatusId;
            private float _dirOffsetRad;
            private float _startSec;
            private float _endSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _active = false;
                _activeStatusId = 0u;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (!actor.IsLocalPlayer)
                    return;

                switch (status.StatusId)
                {
                    case SidForwardMarch:
                        Activate(status.StatusId, 0f, nowSec, status.RemainingSec);
                        break;
                    case SidAboutFace:
                        Activate(status.StatusId, MathF.PI, nowSec, status.RemainingSec);
                        break;
                    case SidLeftFace:
                        Activate(status.StatusId, MathF.PI * 0.5f, nowSec, status.RemainingSec);
                        break;
                    case SidRightFace:
                        Activate(status.StatusId, -MathF.PI * 0.5f, nowSec, status.RemainingSec);
                        break;
                }
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.IsLocalPlayer && _active && status.StatusId == _activeStatusId)
                {
                    _active = false;
                    _activeStatusId = 0u;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.1f)
                {
                    _active = false;
                    _activeStatusId = 0u;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var bestFacing = SolveOptimalFacing(in world);
                var travelDirRad = MechanicsMath.NormalizeSignedAngle(bestFacing + _dirOffsetRad);
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.ForcedMarch,
                    OriginXZ = world.Player.PosXZ,
                    DirectionRad = travelDirRad,
                    DistanceYalms = MarchDistanceYalms,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }

            private float SolveOptimalFacing(in EncounterWorldView world)
            {
                var arena = world.Arena.ToArenaBounds();
                var currentFacing = world.Player.FacingRad;
                var pos = world.Player.PosXZ;
                var mineCount = mines.MineCount;
                var bestFacing = MechanicsMath.NormalizeSignedAngle(currentFacing);
                var bestScore = float.NegativeInfinity;
                const int Samples = 24;

                for (var i = 0; i < Samples; i++)
                {
                    var candFacing = MechanicsMath.NormalizeSignedAngle(currentFacing + ((MechanicsMath.TwoPi / Samples) * i));
                    var marchDir = MechanicsMath.DirectionFromFacing(candFacing + _dirOffsetRad);
                    var landing = pos + (marchDir * MarchDistanceYalms);
                    var endSdf = arena.IsUnbounded ? 10f : arena.SignedDistanceInside(landing, applyPlayerInset: true);

                    var pathMinSdf = endSdf;
                    var hitsMine = false;
                    for (var s = 1; s <= 6; s++)
                    {
                        var pt = pos + (marchDir * (MarchDistanceYalms * (s / 6f)));
                        if (!arena.IsUnbounded)
                        {
                            var segSdf = arena.SignedDistanceInside(pt, applyPlayerInset: true);
                            if (segSdf < pathMinSdf)
                                pathMinSdf = segSdf;
                        }

                        if (!hitsMine)
                        {
                            for (var m = 0; m < mineCount; m++)
                            {
                                var minePos = mines.GetMinePosition(m);
                                if (Vector2.DistanceSquared(pos, minePos) <= 25f)
                                    continue; // Already inside this mine.
                                if (Vector2.DistanceSquared(pt, minePos) <= MineAvoidRadiusSq)
                                {
                                    hitsMine = true;
                                    break;
                                }
                            }
                        }
                    }

                    var turnPenalty = MathF.Abs(MechanicsMath.AngleDelta(currentFacing, candFacing)) * 0.15f;
                    var score = pathMinSdf - turnPenalty;
                    if (pathMinSdf >= 0f && endSdf >= 0f)
                        score += 100f;
                    if (hitsMine)
                        score -= 250f;

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestFacing = candFacing;
                    }
                }

                return bestFacing;
            }

            private void Activate(uint statusId, float offsetRad, float nowSec, float remainingSec)
            {
                _active = true;
                _activeStatusId = statusId;
                _dirOffsetRad = offsetRad;
                _startSec = nowSec;
                _endSec = nowSec + MathF.Max(0.5f, remainingSec);
            }
        }

        private sealed class PoleShiftComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidPoleShiftPlus = 43752u;
            private const uint AidPoleShiftMinus = 43754u;
            private const uint SidPositiveCharge = 4551u;
            private const uint SidNegativeCharge = 4552u;

            private bool _hasPositive;
            private bool _hasNegative;
            private bool _castActive;
            private uint _activeActionId;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _hasPositive = false;
                _hasNegative = false;
                _castActive = false;
                _activeActionId = 0u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidPoleShiftPlus);
                sink.RegisterOwnedActionId(AidPoleShiftMinus);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (!actor.IsLocalPlayer)
                    return;

                if (status.StatusId == SidPositiveCharge)
                    _hasPositive = true;
                else if (status.StatusId == SidNegativeCharge)
                    _hasNegative = true;
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (!actor.IsLocalPlayer)
                    return;

                if (status.StatusId == SidPositiveCharge)
                    _hasPositive = false;
                else if (status.StatusId == SidNegativeCharge)
                    _hasNegative = false;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidPoleShiftPlus && cast.ActionId != AidPoleShiftMinus)
                    return;

                _castActive = true;
                _activeActionId = cast.ActionId;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidPoleShiftPlus || cast.ActionId == AidPoleShiftMinus)
                    _castActive = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                var selfId = world.Player.EntityId;
                if (world.HasStatus(selfId, SidPositiveCharge))
                {
                    _hasPositive = true;
                    _hasNegative = false;
                }
                else if (world.HasStatus(selfId, SidNegativeCharge))
                {
                    _hasNegative = true;
                    _hasPositive = false;
                }

                if (_castActive && world.NowSec > _endSec + 0.15f)
                    _castActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_castActive)
                    return;

                var isPull = (_activeActionId == AidPoleShiftMinus && _hasPositive)
                    || (_activeActionId == AidPoleShiftPlus && _hasNegative);
                var isPush = (_activeActionId == AidPoleShiftMinus && _hasNegative)
                    || (_activeActionId == AidPoleShiftPlus && _hasPositive);
                if (!isPull && !isPush)
                    return;

                var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DistanceYalms = isPull ? -7f : 7f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = false,
                    TargetPartyMask = mask
                });

                if (isPull)
                {
                    // ShockCircle radius 10 + 7 pull + 1 safety margin.
                    sink.SubmitHazard(HazardSpec.Circle(_originXZ, 18f, _startSec, _endSec, id: _activeActionId ^ 0x50000000u, dangerWeight: 3f, targetPartyMask: mask, actionId: _activeActionId));
                }
            }
        }
    }

    // 15. MobileFortress (0x48B2)
    private sealed class MobileFortressModule : EncounterModule
    {
        public MobileFortressModule() : base(SharedArena) => RegisterComponents();
        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/TreasureHunt/VaultOneiron/MobileFortress.cs
            ActivatePersistentComponent(new VaultPriorityComponent(this, StandardBonusPriorities));
            RegisterMandragoraAoes(this);
            RegisterVaultkeeperAoes(this);
            ActivatePersistentComponent(new CarpetBombComponent(this));
            ActivatePersistentComponent(new QuietWorldComponent(this));
            ActivatePersistentComponent(new SystematicBombardmentComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 43742u, 6f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 46f, 5f, actionId: 43748u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43746u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 43744u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class CarpetBombComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidCarpetBomb1 = 43734u;
            private const uint AidCarpetBomb2 = 43735u;
            private const uint AidCarpetBomb3 = 43736u;
            private const uint AidCarpetBomb4 = 43737u;
            private const int MaxCasts = 16;

            private struct CastEntry
            {
                public ulong CasterId;
                public uint ActionId;
                public uint HazardId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly CastEntry[] _entries = new CastEntry[MaxCasts];
            private int _count;
            private bool _isDoublePattern;
            private uint _nextSeq = 1u;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _isDoublePattern = false;
                _nextSeq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCarpetBomb1);
                sink.RegisterOwnedActionId(AidCarpetBomb2);
                sink.RegisterOwnedActionId(AidCarpetBomb3);
                sink.RegisterOwnedActionId(AidCarpetBomb4);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!IsCarpetBomb(cast.ActionId) || _count >= MaxCasts)
                    return;

                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                var entry = new CastEntry
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    HazardId = cast.ActionId ^ (_nextSeq++ * 2654435761u),
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    StartSec = MathF.Max(nowSec, endSec - 0.35f),
                    EndSec = endSec
                };

                var insertAt = _count;
                while (insertAt > 0 && _entries[insertAt - 1].EndSec > entry.EndSec)
                {
                    _entries[insertAt] = _entries[insertAt - 1];
                    insertAt--;
                }
                _entries[insertAt] = entry;
                _count++;

                if (_count == 8)
                    _isDoublePattern = true;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!IsCarpetBomb(cast.ActionId))
                    return;

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].CasterId == caster.EntityId)
                        RemoveAt(i);
                }

                if (cast.ActionId == AidCarpetBomb4 || _count == 0)
                    _isDoublePattern = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_count == 8)
                    _isDoublePattern = true;

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.15f)
                        RemoveAt(i);
                }

                if (_count == 0)
                    _isDoublePattern = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var maxRisky = _isDoublePattern ? 2 : 1;
                var limit = maxRisky < _count ? maxRisky : _count;
                for (var i = 0; i < limit; i++)
                {
                    ref readonly var e = ref _entries[i];
                    sink.SubmitHazard(HazardSpec.Rect(e.OriginXZ, e.FacingRad, 10f, 20f, e.StartSec, e.EndSec, ownerEntityId: e.CasterId, id: e.HazardId, dangerWeight: 2f, actionId: e.ActionId));
                }
            }

            private static bool IsCarpetBomb(uint id) =>
                id is AidCarpetBomb1 or AidCarpetBomb2 or AidCarpetBomb3 or AidCarpetBomb4;

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }

        private sealed class QuietWorldComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidQuietWorld = 43732u;
            private const int MaxCasts = 16;

            private struct CastEntry
            {
                public ulong CasterId;
                public uint ActionId;
                public uint HazardId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly CastEntry[] _entries = new CastEntry[MaxCasts];
            private int _count;
            private uint _nextSeq = 1u;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _nextSeq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) =>
                sink.RegisterOwnedActionId(AidQuietWorld);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidQuietWorld || _count >= MaxCasts)
                    return;

                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 13.5f;
                var entry = new CastEntry
                {
                    CasterId = caster.EntityId,
                    HazardId = AidQuietWorld ^ (_nextSeq++ * 2654435761u),
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    StartSec = MathF.Max(nowSec, endSec - 0.35f),
                    EndSec = endSec
                };

                var insertAt = _count;
                while (insertAt > 0 && _entries[insertAt - 1].EndSec > entry.EndSec)
                {
                    _entries[insertAt] = _entries[insertAt - 1];
                    insertAt--;
                }
                _entries[insertAt] = entry;
                _count++;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidQuietWorld)
                    return;

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].CasterId == caster.EntityId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.15f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var deadline = _entries[0].EndSec + 3.5f;
                var rot0 = _entries[0].FacingRad;
                var rot1 = _count > 1 ? _entries[1].FacingRad : rot0;
                var emitted = 0;

                for (var i = 0; i < _count && emitted < 4; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (e.EndSec >= deadline)
                        break;
                    if (i > 1 && MathF.Abs(MechanicsMath.AngleDelta(e.FacingRad, rot0)) < 0.01f && MathF.Abs(MechanicsMath.AngleDelta(e.FacingRad, rot1)) < 0.01f)
                        break;

                    sink.SubmitHazard(HazardSpec.Rect(e.OriginXZ, e.FacingRad, 10f, 20f, e.StartSec, e.EndSec, ownerEntityId: e.CasterId, id: e.HazardId, actionId: AidQuietWorld));
                    emitted++;
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }

        private sealed class SystematicBombardmentComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidBomb1 = 43739u;
            private const uint AidBomb2 = 43740u;
            private const uint AidBomb3 = 43741u;
            private const int MaxCasts = 24;

            private struct CastEntry
            {
                public ulong CasterId;
                public uint ActionId;
                public uint HazardId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly CastEntry[] _entries = new CastEntry[MaxCasts];
            private int _count;
            private uint _nextSeq = 1u;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _nextSeq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBomb1);
                sink.RegisterOwnedActionId(AidBomb2);
                sink.RegisterOwnedActionId(AidBomb3);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!IsBombardment(cast.ActionId) || _count >= MaxCasts)
                    return;

                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                var entry = new CastEntry
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    HazardId = cast.ActionId ^ (_nextSeq++ * 2654435761u),
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    StartSec = MathF.Max(nowSec, endSec - 0.35f),
                    EndSec = endSec
                };

                var insertAt = _count;
                while (insertAt > 0 && _entries[insertAt - 1].EndSec > entry.EndSec)
                {
                    _entries[insertAt] = _entries[insertAt - 1];
                    insertAt--;
                }
                _entries[insertAt] = entry;
                _count++;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!IsBombardment(cast.ActionId) || _count == 0)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].CasterId == caster.EntityId)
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
                    if (world.NowSec > _entries[i].EndSec + 0.15f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var max = _count == 16 ? 9 : _count;
                var deadline = _entries[0].EndSec + 1f;
                var dangerWeight = _count > 7 ? 2f : 1f;
                for (var i = 0; i < max; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (e.EndSec >= deadline)
                        break;

                    sink.SubmitHazard(HazardSpec.Rect(e.OriginXZ, e.FacingRad, 10f, 5f, e.StartSec, e.EndSec, ownerEntityId: e.CasterId, id: e.HazardId, dangerWeight: dangerWeight, actionId: e.ActionId));
                }
            }

            private static bool IsBombardment(uint id) =>
                id is AidBomb1 or AidBomb2 or AidBomb3;

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }
    }
}
