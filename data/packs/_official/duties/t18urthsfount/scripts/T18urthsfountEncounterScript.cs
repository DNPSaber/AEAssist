using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T18urthsfount;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 82 for duty 't18urthsfount' (Territory 394).
/// </summary>
public sealed class T18urthsfountEncounterScript : EcsEncounterModule
{
    public const string Key = "t18urthsfount";
    public const uint MapTerritoryId = 394u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T18urthsfountEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(623f, 79.25f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Trial/T18UrthsFount/T18UrthsFount.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(623f, 79.25f), 19.5f));
        b.Oid(0xD35u, 10, isBoss: true);
        b.SimpleAoe(3148u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3145u, HazardShape.Circle, 10.2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 3155u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 561u, severity: 4, hintCode: "cleanse");
        b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: 273u, severity: 4, hintCode: "cleanse");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 3144u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 3141u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0xD36u], priority: 10));
    }
}
