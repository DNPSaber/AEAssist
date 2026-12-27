using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T06emeraldweapon;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 762 for duty 't06emeraldweapon' (Territory 934).
/// </summary>
public sealed class T06emeraldweaponEncounterScript : EcsEncounterModule
{
    public const string Key = "t06emeraldweapon";
    public const uint MapTerritoryId = 934u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T06emeraldweaponEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Trial/T06EmeraldWeapon/T06EmeraldWeapon.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x303Au, 10, isBoss: true);
        b.SimpleAoe(21866u, HazardShape.Cross, 25f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21869u, HazardShape.Cross, 25f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21868u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19262u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21855u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21871u, HazardShape.Cone, 40f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21832u, HazardShape.Rect, 50f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21823u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21824u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21825u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21826u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21820u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21821u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20381u, HazardShape.Cone, 25f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20380u, HazardShape.Donut, 30f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20503u, HazardShape.Donut, 25f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(20504u, HazardShape.Donut, 20f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21816u, HazardShape.Donut, 23f, 16f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21814u, HazardShape.Donut, 17f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(21812u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 23301u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 23302u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 21844u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 21845u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 23311u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 23298u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 21820u, 18f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        ActivatePersistentComponent(new KnockbackComponent(this, 21821u, 18f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
    }
}
