using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex1susano;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 244 for duty 'ex1susano' (Territory 677).
/// </summary>
public sealed class Ex1susanoEncounterScript : EcsEncounterModule
{
    public const string Key = "ex1susano";
    public const uint MapTerritoryId = 677u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex1susanoEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Extreme/Ex1Susano/Ex1Susano.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x1B9Cu, 10, isBoss: true);
        b.StayMoveStatus(1270u, StatusFactPolarity.Pyretic);
        b.SimpleAoe(8588u, HazardShape.Rect, 65f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8257u, HazardShape.Rect, 65f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8238u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 9506u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 8245u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8246u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 23.5f, 2f, actionId: 8243u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 8240u, 6f, durationSec: 5.1f));
    }
}
