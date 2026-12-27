using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T06golbez;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 949 for duty 't06golbez' (Territory 1140).
/// </summary>
public sealed class T06golbezEncounterScript : EcsEncounterModule
{
    public const string Key = "t06golbez";
    public const uint MapTerritoryId = 1140u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T06golbezEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Trial/T06Golbez/T06Golbez.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f));
        b.Oid(0x3F54u, 10, isBoss: true);
        b.SimpleAoe(33953u, HazardShape.Rect, 50f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33974u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34699u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33936u, HazardShape.Donut, 22f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33935u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33897u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33888u, HazardShape.Rect, 15f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33899u, HazardShape.Cone, 22f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33927u, HazardShape.Cone, 22f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33893u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33907u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33970u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new TowerComponent(this, 33947u, defaultRadiusYalms: 4f, defaultMinSoakers: 3, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new TowerComponent(this, 33946u, defaultRadiusYalms: 4f, defaultMinSoakers: 2, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new TowerComponent(this, 33945u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 33967u, iconId: 344u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33941u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 33939u, 5f));
    }
}
