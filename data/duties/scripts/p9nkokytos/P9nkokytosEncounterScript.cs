using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P9nkokytos;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 936 for duty 'p9nkokytos' (Territory 1147).
/// </summary>
public sealed class P9nkokytosEncounterScript : EcsEncounterModule
{
    public const string Key = "p9nkokytos";
    public const uint MapTerritoryId = 1147u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P9nkokytosEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Raid/P9NKokytos/P9NKokytos.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x3ED5u, 10, isBoss: true);
        b.SimpleAoe(34533u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34532u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34531u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34530u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33078u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33077u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33094u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33066u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33064u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33055u, HazardShape.Donut, 30f, 14f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33057u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 33073u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 33081u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33080u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33089u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33046u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 33087u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 33086u, 6f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2013313u, dropActionId: 0u));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 33075u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33072u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 33056u, 12f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 33054u, 6f));
        ActivatePersistentComponent(new KnockbackComponent(this, 33080u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
