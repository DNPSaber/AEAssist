using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T01ravana;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 86 for duty 't01ravana' (Territory 432).
/// </summary>
public sealed class T01ravanaEncounterScript : EcsEncounterModule
{
    public const string Key = "t01ravana";
    public const uint MapTerritoryId = 432u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T01ravanaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Trial/T01Ravana/T01Ravana.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0xEB4u, 10, isBoss: true);
        b.SimpleAoe(4770u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3723u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3740u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5052u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3722u, HazardShape.Donut, 20f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5059u, HazardShape.Donut, 20f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5066u, HazardShape.Donut, 20f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3719u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Interrupt, actionId: 3730u, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 3741u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 3738u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 3731u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0xEB6u, 0xEB8u, 0xEBCu, 0x10A1u, 0xEBAu], priority: 10));
        ActivatePersistentComponent(new CleaveComponent(this, 3715u, HazardShape.Cone, 10.5f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 3737u, iconId: 0u, tetherId: 17u, isTankBuster: false));
        ActivatePersistentComponent(new DirectionalParryComponent(this, 680u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 57u, 12f, durationSec: 7.3f, clearActionId: 3726u));
        ActivatePersistentComponent(new KnockbackComponent(this, 3738u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
