using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O1nalteroite;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 252 for duty 'o1nalteroite' (Territory 691).
/// </summary>
public sealed class O1nalteroiteEncounterScript : EcsEncounterModule
{
    public const string Key = "o1nalteroite";
    public const uint MapTerritoryId = 691u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O1nalteroiteEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Raid/O1NAlteRoite/O1NAlteRoite.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x1A6Fu, 10, isBoss: true);
        b.SimpleAoe(9176u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9186u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 9175u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9179u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9180u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 9185u, 6f, durationSec: 5f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 108u, 6f, durationSec: 5f, clearActionId: 9178u));
        ActivatePersistentComponent(new KnockbackComponent(this, 9186u, 20f, isRadial: false, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        ActivatePersistentComponent(new ThinIceComponent(this, 911u, slideDistanceYalms: 15f, stopAtWall: true, createForbiddenZones: true));
    }
}
