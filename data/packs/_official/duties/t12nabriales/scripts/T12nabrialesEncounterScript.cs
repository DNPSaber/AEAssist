using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T12nabriales;

/// <summary>
/// Encounter script for The Chrysalis / t12nabriales (Territory 426 / CFC 84).
/// Verified against CN Lumina (3419..3437, 3443..3444), planmap.lgb LVD_gimmick_01
/// dual cylinders ((0,0) r=28 and (220,0) r=28), and preserved BMR CFC 84 semantics.
/// </summary>
public sealed class T12nabrialesEncounterScript : MultiBossEncounterScript
{
    public const string Key = "t12nabriales";
    public const uint MapTerritoryId = 426u;

    // Verified dual-arena cylinders from planmap.lgb LVD_gimmick_01 (r=28y, 1.0y inset -> 27f)
    public static readonly Vector2 MainArenaCenterXZ = Vector2.Zero;
    public static readonly Vector2 RiftArenaCenterXZ = new(220f, 0f);
    public const float ArenaRadiusYalms = 27f;

    // Boss OIDs (BMR CFC 84; metadata.json primaryActorOid=3649)
    public const uint OidNabriales = 0xE41u;     // 3649
    public const uint OidAetherialTear = 0xE48u; // 3656

    // Lumina-verified t12nabriales ActionIds (no Extreme/Savage variant exists)
    public const uint AidAetherSplit = 3419u;    // 0xD5B instant CT=1 ER=0
    public const uint AidDarkIV = 3420u;         // 0xD5C instant raidwide (ER=50)
    public const uint AidOrbBurst1 = 3421u;      // 0xD5D instant CT=5 ER=5
    public const uint AidOrbBurst2 = 3422u;      // 0xD5E instant CT=5 ER=10
    public const uint AidOrbBurst3 = 3423u;      // 0xD5F instant CT=5 ER=8
    public const uint AidEndOfDaysCone = 3424u;  // 0xD60 2.5s Cone ER=50 Omen=3
    public const uint AidTimeDelay = 3425u;      // 0xD61 instant CT=1 ER=0
    public const uint AidDrawIn = 3427u;         // 0xD63 instant CT=2 ER=50
    public const uint AidGreatDrawIn = 3428u;    // 0xD64 instant CT=2 ER=50
    public const uint AidComet = 3429u;          // 0xD65 instant CT=2 ER=50
    public const uint AidMeteor = 3430u;         // 0xD66 instant CT=2 ER=50
    public const uint AidDarkFire = 3431u;       // 0xD67 instant CT=1 ER=5
    public const uint AidSpark = 3432u;          // 0xD68 3.0s TankBuster
    public const uint AidSparkFollow = 3433u;    // 0xD69 instant Double/Triple Spark hit
    public const uint AidEndOfDaysLine = 3434u;  // 0xD6A 2.5s Rect ER=50 XA=8 Omen=2
    public const uint AidTeleportShell = 3436u;  // 0xD6C instant CT=1 ER=0
    public const uint AidQuake = 3437u;          // 0xD6D 3.5s Raidwide (ER=55)
    public const uint AidDouble = 3443u;         // 0xD73 2.0s CT=1 ER=0 cast modifier
    public const uint AidTriple = 3444u;         // 0xD74 2.0s CT=1 ER=0 cast modifier

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T12nabrialesEncounterScript()
    {
        RegisterBoss(new T12NabrialesModule(), [OidNabriales]);
        RegisterBoss(new T12NabrialesRiftModule(), [OidAetherialTear]);
    }

    private sealed class T12NabrialesModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public T12NabrialesModule()
            : base(ArenaBoundsSpec.Circle(MainArenaCenterXZ, ArenaRadiusYalms))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Circle(MainArenaCenterXZ, ArenaRadiusYalms));
            b.Oid(OidNabriales, 10, isBoss: true);

            // Combat hints (auto-registered in OwnedActionIds by CombatHintsComponent)
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidDarkIV, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidQuake, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: AidSpark, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Explicit SimpleAoeComponent durations aligned to CN Lumina cast100ms
            // (fixes default 4.0s blueprint durations -> 2.5s; 3424 origin corrected to SourceActor)
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, AidEndOfDaysCone, HazardShape.Cone, 50.8f, 0.524f,
                originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, AidEndOfDaysLine, HazardShape.Rect, 51f, 4f,
                originSource: AoeOriginSource.CastLocation, defaultDurationSec: 2.5f));

            // Verified non-hazard shells and unavoidable pulses (3426 and 3435 left to AutoHazardSensor)
            ActivatePersistentComponent(new NabrialesOwnershipComponent(this));
        }
    }

    private sealed class T12NabrialesRiftModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public T12NabrialesRiftModule()
            : base(ArenaBoundsSpec.Circle(RiftArenaCenterXZ, ArenaRadiusYalms))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Circle(RiftArenaCenterXZ, ArenaRadiusYalms));
            b.Oid(OidAetherialTear, 10, isBoss: true);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new RiftOwnershipComponent(this));
        }
    }

    /// <summary>Registers verified main-stage t12nabriales shell and unavoidable pulse action IDs.</summary>
    private sealed class NabrialesOwnershipComponent : EncounterComponent
    {
        public NabrialesOwnershipComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAetherSplit);
            sink.RegisterOwnedActionId(AidOrbBurst1);
            sink.RegisterOwnedActionId(AidOrbBurst2);
            sink.RegisterOwnedActionId(AidOrbBurst3);
            sink.RegisterOwnedActionId(AidTimeDelay);
            sink.RegisterOwnedActionId(AidDrawIn);
            sink.RegisterOwnedActionId(AidGreatDrawIn);
            sink.RegisterOwnedActionId(AidComet);
            sink.RegisterOwnedActionId(AidMeteor);
            sink.RegisterOwnedActionId(AidDarkFire);
            sink.RegisterOwnedActionId(AidSparkFollow);
            sink.RegisterOwnedActionId(AidTeleportShell);
            sink.RegisterOwnedActionId(AidDouble);
            sink.RegisterOwnedActionId(AidTriple);
        }
    }

    /// <summary>Registers verified rift-stage Comet/Meteor pulse IDs.</summary>
    private sealed class RiftOwnershipComponent : EncounterComponent
    {
        public RiftOwnershipComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidComet);
            sink.RegisterOwnedActionId(AidMeteor);
        }
    }
}
