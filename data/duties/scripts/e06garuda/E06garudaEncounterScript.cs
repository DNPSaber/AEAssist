using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E06garuda;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 719 for duty 'e06garuda' (Territory 903).
/// </summary>
public sealed class E06garudaEncounterScript : EcsEncounterModule
{
    public const string Key = "e06garuda";
    public const uint MapTerritoryId = 903u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E06garudaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Raid/E06Garuda/E06Garuda.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19.5f));
        b.Oid(0x2D0Eu, 10, isBoss: true);
        b.SimpleAoe(19438u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19436u, HazardShape.Rect, 37f, 40f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19442u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19444u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19432u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19424u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19430u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19419u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19420u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(19418u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 19437u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 19441u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 19415u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 40f, 3f, actionId: 0u, iconId: 0u, tetherId: 106u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 40f, 3f, actionId: 19433u, iconId: 0u, tetherId: 104u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 40f, 0.262f, actionId: 0u, iconId: 0u, tetherId: 109u, isTankBuster: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 19488u, 7f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new StackWithCastComponent(this, 19417u, 4f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
