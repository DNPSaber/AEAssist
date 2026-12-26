using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex7emeraldweapon;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 763 for duty 'ex7emeraldweapon' (Territory 935).
/// Backfilled with DivideEtImpera protean, MagitekMagnetism, and AetheroplasmProduction tells.
/// </summary>
public sealed class Ex7emeraldweaponEncounterScript : EcsEncounterModule
{
    public const string Key = "ex7emeraldweapon";
    public const uint MapTerritoryId = 935u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex7emeraldweaponEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Extreme/Ex7EmeraldWeapon/Ex7EmeraldWeapon.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x3041u, 10, isBoss: true);

        // Existing verified SimpleAOEs and hints
        b.SimpleAoe(21963u, HazardShape.Cross, 25f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21966u, HazardShape.Cross, 25f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21965u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21943u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21941u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21939u, HazardShape.Rect, 53f, 16f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21914u, HazardShape.Rect, 50f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21904u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21905u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21969u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21902u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21903u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21968u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21894u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21895u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21896u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21897u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21972u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21973u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21891u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21892u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21974u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(23507u, HazardShape.Cone, 25f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20503u, HazardShape.Donut, 25f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20504u, HazardShape.Donut, 20f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21887u, HazardShape.Donut, 23f, 16f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21885u, HazardShape.Donut, 17f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21883u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 21936u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 21937u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 21938u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 23298u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 21950u, statusId: 0u, severity: 3, hintCode: "raidwide");

        // Tells for magnetism, aetheroplasm orbs, and divide et impera visual
        b.Action(21908u, 100); // MagitekMagnetism1
        b.Action(21909u, 101); // MagitekMagnetism2
        b.Action(21930u, 102); // AetheroplasmProduction1
        b.Action(21931u, 103); // AetheroplasmProduction2
        b.Action(21851u, 104); // DivideEtImperaVisual
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Existing verified components
        ActivatePersistentComponent(new KnockbackComponent(this, 21891u, 18f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 21892u, 18f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 21974u, 18f, isRadial: true, ignoreImmunity: false, isDrawIn: false));

        // DivideEtImpera protean (40y 30-deg cone -> halfAngle 15 deg = 0.262 rad)
        ActivatePersistentComponent(new Protean(this, 21977u, 40f, 0.262f));
    }
}
