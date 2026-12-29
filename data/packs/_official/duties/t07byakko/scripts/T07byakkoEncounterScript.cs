using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T07byakko;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 290 for duty 't07byakko' (Territory 746).
/// </summary>
public sealed class T07byakkoEncounterScript : EcsEncounterModule
{
    public const string Key = "t07byakko";
    public const uint MapTerritoryId = 746u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T07byakkoEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Trial/T07Byakko/T07Byakko.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x20F7u, 10, isBoss: true);
        b.SimpleAoe(10800u, HazardShape.Donut, 25f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10796u, HazardShape.Rect, 50f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10801u, HazardShape.Rect, 50f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10819u, HazardShape.Rect, 44.75f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10822u, HazardShape.Donut, 25f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10798u, HazardShape.Cone, 28.5f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 10827u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 10797u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 10799u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 2f, entityDataId: 8441u, dropActionId: 0u, moveHintLength: 2f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2002601u, dropActionId: 10793u));
        ActivatePersistentComponent(new CleaveComponent(this, 10802u, HazardShape.Cone, 17.75f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x20F8u], originAtTarget: false));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 87u, 15f, durationSec: 5.2f, clearActionId: 10828u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 101u, 6f, durationSec: 8.1f, clearActionId: 10811u));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 10797u, 3f));
    }
}
