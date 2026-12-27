using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A5nratfinxtwinkledinks;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 136 for duty 'a5nratfinxtwinkledinks' (Territory 520).
/// </summary>
public sealed class A5nratfinxtwinkledinksEncounterScript : EcsEncounterModule
{
    public const string Key = "a5nratfinxtwinkledinks";
    public const uint MapTerritoryId = 520u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A5nratfinxtwinkledinksEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, -195.5f), 18.5f, 14.5f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Raid/A5NRatfinxTwinkledinks/A5NRatfinxTwinkledinks.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, -195.5f), 18.5f, 14.5f, 0f));
        b.Oid(0x14E9u, 10, isBoss: true);
        b.SimpleAoe(5534u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 5522u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 5532u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2004363u, dropActionId: 0u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 8f, 0f, actionId: 5534u, iconId: 23u, tetherId: 0u, isTankBuster: false));
    }
}
