using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A2ngobwalkers;

/// <summary>
/// Encounter script for Alexander - The Cuff of the Father (a2ngobwalkers, Territory 443, CFC 113).
/// Cross-checked against 3 live FFLogs v2 Normal kills (Zone 6 Enc 15 diff=100: p9Jcaht87vwyZmRb#5,
/// vqKAzf3MT9FHN6Wk#11, xy1Ka9c3rLCPwRnh#37), 5-kill coordinate hull, CN client Lumina tables,
/// and A2S blacklist (Zone 7 Enc 19: XkdxKGHbJF9A3y8Q#4).
/// No unverified runtime HeadmarkerId, TetherId, or MapEffect IDs are added.
/// </summary>
public sealed class A2ngobwalkersEncounterScript : EcsEncounterModule
{
    public const string Key = "a2ngobwalkers";
    public const uint MapTerritoryId = 443u;

    // Actor OIDs (verified in A2N FFLogs kills; A2S 0xF01..0xF0F strictly excluded).
    public const uint OidPrimaryMarker = 0x11ADu;      // 4525 (metadata.json primaryActorOid)
    public const uint OidHardhelm = 0xF10u;            // 3856 Gordian Hardhelm
    public const uint OidHardmind = 0xF11u;            // 3857 Gordian Hardmind
    public const uint OidSniper = 0xF12u;              // 3858 Gordian Sniper
    public const uint OidSniperAlt = 0x1337u;          // 4919 Gordian Sniper (A2N-2 wave variant)
    public const uint OidSoldier = 0xF13u;             // 3859 Gordian Soldier
    public const uint OidBoomtypeGobwalker = 0xF15u;   // 3861 Boomtype Magitek Gobwalker G-VII
    public const uint OidJagdDoll = 0xF16u;            // 3862 Jagd Doll
    public const uint OidGobwidow = 0xF17u;            // 3863 Magitek Gobwidow G-IX
    public const uint OidKingGobtank = 0xF18u;         // 3864 King Gobtank G-IV
    public const uint OidBomb = 0xF19u;                // 3865 Bomb

    // Action IDs (verified in all 3 A2N FFLogs kills and CN Lumina; A2S-only IDs strictly excluded).
    public const uint AidSniperShot = 4046u;           // 1.0s, CT=1, r=100, er=0
    public const uint AidGoblinRush = 4047u;           // 0.0s, CT=1, r=3, er=0
    public const uint AidCarpetBomb = 4058u;           // 0.0s, CT=1, r=0, er=0 (spawns Bomb 0xF19)
    public const uint AidBombExplosion = 4060u;        // 0.0s, CT=2, r=0, er=24, Omen=0 (Bomb fuse AoE, status 670)
    public const uint AidBodyhurtBreakblock = 4902u;   // 0.0s, CT=6, er=20 (applies NPC buff 899)
    public const uint AidBrainhurtBreakblock = 4903u;  // 0.0s, CT=6, er=20 (applies NPC buff 812)
    public const uint AidGobbieboom = 4905u;           // 0.0s, CT=5, er=30 (roomwide hit on Soldier death)
    public const uint AidMeltyspume = 4908u;           // 0.0s, CT=1, r=100, er=0 (applies Vuln Up 714)
    public const uint AidKaltstrahl = 4909u;           // 0.0s, CT=3, er=6, Omen=0 (Jagd Doll frontal cone cleave)
    public const uint AidBlitzstrahl = 4911u;          // 3.0s, CT=2, r=50, er=4, Omen=1:general_1bf, targetArea=true
    public const uint AidBangyzoom = 4912u;            // 2.0s, CT=6, er=20, Omen=0 (applies NPC buff 710 Charge)
    public const uint AidBrainshaker = 5071u;          // 0.0s, CT=1, r=3, er=0 (applies Healing Potency Down 933)

    // Symmetric 8-vertex chamfered arena verified by 5-kill FFLogs player coordinate hull
    // (3373/3381 = 99.76% inside; restores east alcove vertices (29,-90) and (29,-60) missing from legacy BMR 6-vertex stub).
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.ConvexPolygon(
    [
        new Vector2(-24f, -95f),
        new Vector2(24f, -95f),
        new Vector2(29f, -90f),
        new Vector2(29f, -60f),
        new Vector2(24f, -55f),
        new Vector2(-24f, -55f),
        new Vector2(-29f, -60f),
        new Vector2(-29f, -90f)
    ]);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A2ngobwalkersEncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseBounds);
        b.Oid(OidPrimaryMarker, 10, isBoss: true);
        // CombatHintsComponent.RegisterOwnedIds does not register Mitigation actionIds; 4912u is manually owned in A2nOwnershipComponent.
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidBangyzoom, statusId: 0u, severity: 3, hintCode: "mitigation");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit SimpleAoeComponent fixes legacy b.SimpleAoe default 4.0s duration (Lumina castSec = 3.0s).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidBlitzstrahl,
            HazardShape.Circle,
            4f,
            0f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new CleaveComponent(
            this,
            AidKaltstrahl,
            HazardShape.Cone,
            8f,
            0.785f,
            activeOnlyDuringCast: false,
            enemyOids: [OidJagdDoll],
            originAtTarget: false));
        ActivatePersistentComponent(new BombExplosionComponent(this));
        ActivatePersistentComponent(new A2nOwnershipComponent(this));
    }

    /// <summary>
    /// Tracks live Bomb actors (0xF19) for the cast=0s, Omen=0 Explosion (4060u, ER=24) blind spot.
    /// Emits a continuous 24y circle while each undetonated Bomb is alive and clears on ActionEffect(4060u),
    /// death, destroy, or Reset().
    /// </summary>
    private sealed class BombExplosionComponent : EncounterComponent
    {
        private const int MaxActiveBombs = 8;
        private const int MaxDetonatedIds = 16;
        private const float BombRadiusYalms = 24f;
        private const float RollingWindowSec = 1.0f;

        private readonly ulong[] _detonatedIds = new ulong[MaxDetonatedIds];
        private int _detonatedCount;

        public BombExplosionComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_detonatedIds, 0, _detonatedCount);
            _detonatedCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBombExplosion);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBombExplosion && caster.EntityId != 0UL)
                MarkDetonated(caster.EntityId);
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidBomb && actor.EntityId != 0UL)
                MarkDetonated(actor.EntityId);
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.EntityId == 0UL)
                return;
            for (var i = _detonatedCount - 1; i >= 0; i--)
            {
                if (_detonatedIds[i] != actor.EntityId)
                    continue;
                _detonatedIds[i] = _detonatedIds[--_detonatedCount];
                _detonatedIds[_detonatedCount] = 0UL;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var emitted = 0;
            var actors = world.Actors;
            for (var i = 0; i < actors.Length && emitted < MaxActiveBombs; i++)
            {
                ref readonly var actor = ref actors[i];
                if (actor.DataId != OidBomb || actor.IsDead || actor.EntityId == 0UL)
                    continue;
                if (IsDetonated(actor.EntityId))
                    continue;

                sink.SubmitHazard(HazardSpec.Circle(
                    actor.PosXZ,
                    BombRadiusYalms,
                    world.NowSec,
                    world.NowSec + RollingWindowSec,
                    HazardCertainty.DeterministicStatic,
                    ownerEntityId: actor.EntityId,
                    id: 0x40600001u + (uint)emitted,
                    dangerWeight: 2.0f,
                    actionId: AidBombExplosion));
                emitted++;
            }
        }

        private bool IsDetonated(ulong entityId)
        {
            for (var i = 0; i < _detonatedCount; i++)
            {
                if (_detonatedIds[i] == entityId)
                    return true;
            }
            return false;
        }

        private void MarkDetonated(ulong entityId)
        {
            if (IsDetonated(entityId))
                return;
            if (_detonatedCount >= MaxDetonatedIds)
            {
                Array.Copy(_detonatedIds, 1, _detonatedIds, 0, MaxDetonatedIds - 1);
                _detonatedCount = MaxDetonatedIds - 1;
            }
            _detonatedIds[_detonatedCount++] = entityId;
        }
    }

    /// <summary>
    /// Manually owns Bangyzoom (4912u, Mitigation hint is skipped by CombatHintsComponent.RegisterOwnedIds)
    /// plus verified instant/non-AoE A2N actions from FFLogs v2 and CN Lumina.
    /// Auto-attacks (870, 871, 4049, 4055) remain unowned.
    /// </summary>
    private sealed class A2nOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedActionIds =
        [
            AidSniperShot,
            AidGoblinRush,
            AidCarpetBomb,
            AidBodyhurtBreakblock,
            AidBrainhurtBreakblock,
            AidGobbieboom,
            AidMeltyspume,
            AidBangyzoom,
            AidBrainshaker
        ];

        public A2nOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedActionIds.Length; i++)
                sink.RegisterOwnedActionId(OwnedActionIds[i]);
        }
    }
}
