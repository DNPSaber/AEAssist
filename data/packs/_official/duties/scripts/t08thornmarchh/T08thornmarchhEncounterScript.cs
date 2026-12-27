using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T08thornmarchh;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 66 for duty 't08thornmarchh' (Territory 1067).
/// </summary>
public sealed class T08thornmarchhEncounterScript : EcsEncounterModule
{
    public const string Key = "t08thornmarchh";
    public const uint MapTerritoryId = 1067u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T08thornmarchhEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Trial/T08ThornmarchH/T08ThornmarchH.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21f));
        b.Oid(0x391Cu, 10, isBoss: true);
        b.SimpleAoe(29208u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(29199u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(29213u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(29215u, HazardShape.Cone, 20f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(29216u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 29209u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 29210u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 29217u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 29214u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 29211u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 29206u, iconId: 0u));
        ActivatePersistentComponent(new StackWithCastComponent(this, 29204u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2002791u, dropActionId: 29207u));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 29192u, 6f));
    }
}
