using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T10ramuhh;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 77 for duty 't10ramuhh' (Territory 374).
/// </summary>
public sealed class T10ramuhhEncounterScript : EcsEncounterModule
{
    public const string Key = "t10ramuhh";
    public const uint MapTerritoryId = 374u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T10ramuhhEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Trial/T10RamuhH/T10RamuhH.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 21.5f));
        b.Oid(0xBABu, 10, isBoss: true);
        b.SimpleAoe(2282u, HazardShape.Rect, 50f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(2277u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(2275u, HazardShape.Circle, 7.2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 2279u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 21u, 5f, durationSec: 4.1f, clearActionId: 2278u));
        ActivatePersistentComponent(new CleaveComponent(this, 2274u, HazardShape.Circle, 5f, 0f, originAtTarget: true));
    }
}
