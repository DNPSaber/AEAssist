using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex4barbariccia;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 871 for duty 'ex4barbariccia' (Territory 1072).
/// Backfilled with full Ex4Barbariccia mechanics (SavageBarbery, HairRaid, HairSpray/DeadlyTwist,
/// HairFlay/Upbraid, SecretBreezeProtean, BrutalRush, WindingGale, BoldBoulder/Trample, Tangle, Raidwides).
/// </summary>
public sealed class Ex4barbaricciaEncounterScript : EcsEncounterModule
{
    public const string Key = "ex4barbariccia";
    public const uint MapTerritoryId = 1072u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex4barbaricciaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Extreme/Ex4Barbariccia/Ex4Barbariccia.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x39CEu, 10, isBoss: true);

        // Existing verified SimpleAOEs
        b.SimpleAoe(30065u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(30085u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30087u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30089u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(30109u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30092u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30093u, HazardShape.Donut, 20f, 11f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30102u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30112u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30123u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(29717u, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30096u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30100u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Savage Barbery (donut 6-20, rect 40x12 -> halfWidth 6, sword 20y circle)
        b.SimpleAoe(30068u, HazardShape.Donut, 20f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30069u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30074u, HazardShape.Rect, 40f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30075u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Hair Raid (cone 40y 120-deg -> halfAngle 1.047, donut 6-20)
        b.SimpleAoe(30077u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30079u, HazardShape.Donut, 20f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Winding Gale spiral arm (donut sector 9-11, 180-deg -> halfAngle pi/2)
        b.SimpleAoe(29830u, HazardShape.DonutSector, 11f, 9f, 1.571f, AoeOriginSource.CastLocation, isCharge: false);

        // Raidwides
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30066u, statusId: 0u, severity: 3, hintCode: "raging_storm");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30070u, statusId: 0u, severity: 3, hintCode: "catabasis");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30131u, statusId: 0u, severity: 3, hintCode: "curling_iron");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30104u, statusId: 0u, severity: 4, hintCode: "knuckle_drum");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30105u, statusId: 0u, severity: 4, hintCode: "knuckle_drum_last");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30101u, statusId: 0u, severity: 3, hintCode: "blow_away");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30099u, statusId: 0u, severity: 3, hintCode: "dry_blows");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 29781u, statusId: 0u, severity: 3, hintCode: "iron_out");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Existing verified components
        ActivatePersistentComponent(new VoidzoneComponent(this, 1f, entityDataId: 14800u, dropActionId: 0u));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 5f, actionId: 29571u, iconId: 0u));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30110u, 5f));
        ActivatePersistentComponent(new KnockbackComponent(this, 30113u, 6f, isRadial: true, ignoreImmunity: false, isDrawIn: false));

        // HairSpray / DeadlyTwist (5y spread / 6y stack)
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30118u, 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30119u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));

        // HairFlay / Upbraid (10y spread / 3y pair stack)
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 29715u, 10f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30120u, 3f, isDonutStack: false, donutInnerRadiusYalms: 0f));

        // Secret Breeze protean (40y 45-deg cone -> halfAngle 0.393)
        ActivatePersistentComponent(new Protean(this, 30081u, 40f, 0.393f));

        // BoldBoulder flare spread (20y) & Trample stack (6y)
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30107u, 20f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30114u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));

        // Brutal Rush tether (17) and Tangle tether (199)
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 40f, 2f, actionId: 0u, iconId: 0u, tetherId: 17u, isTankBuster: false));
        ActivatePersistentComponent(new TetherComponent(this, 199u, TetherMechanicKind.Chains, distanceYalms: 8f, durationSec: 12f));
    }
}
