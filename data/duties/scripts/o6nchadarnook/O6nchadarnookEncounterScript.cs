using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O6nchadarnook;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 287 for duty 'o6nchadarnook' (Territory 749).
/// </summary>
public sealed class O6nchadarnookEncounterScript : EcsEncounterModule
{
    public const string Key = "o6nchadarnook";
    public const uint MapTerritoryId = 749u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O6nchadarnookEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 23f, 15f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Raid/O6NChadarnook/O6NChadarnook.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 23f, 15f, 0f));
        b.Oid(0x21D1u, 10, isBoss: true);
        b.SimpleAoe(10295u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10293u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 10987u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 10282u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 10284u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 10306u, 6f, durationSec: 6.3f));
        ActivatePersistentComponent(new ChasingAoeComponent(this, 10311u, 10312u, 3f, intervalSec: 1.05f, numHits: 5, iconId: 1u, tetherId: 0u, initialDelaySec: 8.1f, moveDistanceYalms: 5f, shape: HazardShape.Circle, param2: 0f));
    }
}
