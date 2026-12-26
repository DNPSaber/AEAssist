using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Eurekaorthos1103;

/// <summary>
/// Generated from BossModReborn CFC 901 for duty 'eurekaorthos_1103' (Territory 1103).
/// </summary>
public sealed class Eurekaorthos1103EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "eurekaorthos_1103";
    public const uint MapTerritoryId = 1103u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public Eurekaorthos1103EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-300f, -300f), 19.5f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Endwalker/DeepDungeon/EurekaOrthos/DD50ServomechanicalChimera14X.cs
        ActivatePersistentComponent(new CacophonyComponent(this));
        ActivatePersistentComponent(new TetherComponent(this, 17u, TetherMechanicKind.StretchTether, distanceYalms: 15f));
        ActivatePersistentComponent(new RamsDragonVoiceComponent(this));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 40f, 4f, actionId: 31856u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 40f, 4f, actionId: 31855u));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31863u, HazardShape.Cone, 40f, MathF.PI * 0.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 31861u, HazardShape.Cone, 40f, MathF.PI * 0.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false));
    }

    private sealed class RamsDragonVoiceComponent : EncounterComponent
    {
        private const uint OidBoss = 0x3D9Cu;
        private const uint AidSongsOfIceAndThunder = 31851u;
        private const uint AidSongsOfThunderAndIce = 31852u;
        private const uint AidTheDragonsVoice1 = 31853u;
        private const uint AidTheRamsVoice1 = 31854u;
        private const uint AidTheDragonsVoice2 = 32806u;
        private const uint AidTheRamsVoice2 = 32807u;
        private const float CircleRadius = 9f;
        private const float DonutInner = 8f;
        private const float DonutOuter = 40f;
        private const int MaxItems = 4;

        private struct VoiceItem
        {
            public uint HazardId;
            public bool IsDonut;
            public bool FollowBoss;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly VoiceItem[] _items = new VoiceItem[MaxItems];
        private int _count;
        private uint _nextSeq = 1u;

        public RamsDragonVoiceComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_items, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSongsOfIceAndThunder);
            sink.RegisterOwnedActionId(AidSongsOfThunderAndIce);
            sink.RegisterOwnedActionId(AidTheDragonsVoice1);
            sink.RegisterOwnedActionId(AidTheRamsVoice1);
            sink.RegisterOwnedActionId(AidTheDragonsVoice2);
            sink.RegisterOwnedActionId(AidTheRamsVoice2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var firstEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            switch (cast.ActionId)
            {
                case AidSongsOfIceAndThunder:
                    EnqueuePair(firstIsDonut: false, origin, followBoss: false, nowSec, firstEnd, firstEnd + 3f);
                    break;
                case AidSongsOfThunderAndIce:
                    EnqueuePair(firstIsDonut: true, origin, followBoss: false, nowSec, firstEnd, firstEnd + 3f);
                    break;
            }
        }

        public override void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
        {
            if (_count != 0 || actor.DataId != OidBoss)
                return;

            if (newState == 4)
                EnqueuePair(firstIsDonut: false, actor.PosXZ, followBoss: true, nowSec, nowSec + 2.4f, nowSec + 5.5f);
            else if (newState == 5)
                EnqueuePair(firstIsDonut: true, actor.PosXZ, followBoss: true, nowSec, nowSec + 2.4f, nowSec + 5.5f);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count == 0)
                return;

            switch (cast.ActionId)
            {
                case AidTheDragonsVoice1:
                case AidTheRamsVoice1:
                case AidTheDragonsVoice2:
                case AidTheRamsVoice2:
                case AidSongsOfIceAndThunder:
                case AidSongsOfThunderAndIce:
                    RemoveAt(0);
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _items[i].EndSec + 0.5f)
                {
                    RemoveAt(i);
                    continue;
                }
                if (_items[i].FollowBoss && world.HasPrimaryBoss)
                    _items[i].OriginXZ = world.PrimaryBoss.PosXZ;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var item = ref _items[i];
                var weight = i == 0 && _count > 1 ? 2.5f : 1f;
                var actionId = item.IsDonut ? AidTheDragonsVoice1 : AidTheRamsVoice1;
                var spec = item.IsDonut
                    ? HazardSpec.Donut(item.OriginXZ, DonutInner, DonutOuter, item.StartSec, item.EndSec, id: item.HazardId, dangerWeight: weight, actionId: actionId)
                    : HazardSpec.Circle(item.OriginXZ, CircleRadius, item.StartSec, item.EndSec, id: item.HazardId, dangerWeight: weight, actionId: actionId);
                sink.SubmitHazard(in spec);
            }
        }

        private void EnqueuePair(bool firstIsDonut, Vector2 origin, bool followBoss, float startSec, float firstEnd, float secondEnd)
        {
            if (_count + 2 > MaxItems)
                return;

            _items[_count++] = new VoiceItem
            {
                HazardId = AidSongsOfIceAndThunder ^ (_nextSeq++ * 2654435761u),
                IsDonut = firstIsDonut,
                FollowBoss = followBoss,
                OriginXZ = origin,
                StartSec = startSec,
                EndSec = firstEnd
            };
            _items[_count++] = new VoiceItem
            {
                HazardId = AidSongsOfThunderAndIce ^ (_nextSeq++ * 2654435761u),
                IsDonut = !firstIsDonut,
                FollowBoss = followBoss,
                OriginXZ = origin,
                StartSec = firstEnd,
                EndSec = secondEnd
            };
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_items, index + 1, _items, index, remaining);
            _items[--_count] = default;
        }
    }

    private sealed class CacophonyComponent : EncounterComponent
    {
        private const uint OidCacophony = 0x3D9Du;
        private const uint AidChaoticChorus = 31865u;
        private const float CapsuleLength = 10f;
        private const float OrbRadius = 6f;
        private const int MaxOrbs = 8;

        private readonly ulong[] _orbs = new ulong[MaxOrbs];
        private int _count;

        public CacophonyComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_orbs, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidChaoticChorus);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (source.DataId != OidCacophony)
                return;

            for (var i = 0; i < _count; i++)
            {
                if (_orbs[i] == source.EntityId)
                    return;
            }
            if (_count < MaxOrbs)
                _orbs[_count++] = source.EntityId;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidChaoticChorus)
                RemoveEntity(caster.EntityId);
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidCacophony)
                RemoveEntity(actor.EntityId);
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidCacophony)
                RemoveEntity(actor.EntityId);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                if (!world.TryFindActor(_orbs[i], out var orb) || orb.IsDead)
                    continue;

                var endPos = orb.PosXZ + (MechanicsMath.DirectionFromFacing(orb.FacingRad) * CapsuleLength);
                sink.SubmitHazard(new HazardSpec
                {
                    Id = AidChaoticChorus ^ unchecked((uint)orb.EntityId),
                    Shape = HazardShape.Capsule,
                    Certainty = HazardCertainty.DeterministicStatic,
                    OriginXZ = orb.PosXZ,
                    SecondaryXZ = endPos,
                    Param1 = OrbRadius,
                    OwnerEntityId = orb.EntityId,
                    TargetPartyMask = PartyBitMask.All8,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 1.5f,
                    DangerWeight = 2f, ActionId = AidChaoticChorus
                });
            }
        }

        private void RemoveEntity(ulong entityId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_orbs[i] != entityId)
                    continue;
                var remaining = _count - i - 1;
                if (remaining > 0)
                    Array.Copy(_orbs, i + 1, _orbs, i, remaining);
                _orbs[--_count] = 0UL;
                return;
            }
        }
    }
}
