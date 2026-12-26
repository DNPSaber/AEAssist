using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M02nhoneyblovely;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 987 for duty 'm02nhoneyblovely' (Territory 1227).
/// </summary>
public sealed class M02nhoneyblovelyEncounterScript : EcsEncounterModule
{
    public const string Key = "m02nhoneyblovely";
    public const uint MapTerritoryId = 1227u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M02nhoneyblovelyEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M02NHoneyBLovely/M02NHoneyBLovely.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x422Au, 10, isBoss: true);
        b.SimpleAoe(37239u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37238u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37237u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39526u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39525u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37235u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39617u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39737u, HazardShape.Rect, 60f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39739u, HazardShape.Rect, 60f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39738u, HazardShape.Donut, 30f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39740u, HazardShape.Donut, 30f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // Splinter poison cloud puddle spawn visual and 8y circle resolve
        b.Action(37229u, 100, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation);
        b.SimpleAoe(37230u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // Heart stack statuses restricting Fracture tower soaks
        b.Status(3918u, 200);
        b.Status(3919u, 201);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37243u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37234u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 39550u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37220u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 37231u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 37232u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new TowerComponent(this, 37240u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new StackWithCastComponent(this, 39821u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 37242u, 6f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 40f, 0.262f, actionId: 37224u, iconId: 230u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new VoidzoneComponent(this, 1f, entityDataId: 0x422Cu, dropActionId: 37244u));
    }
}
