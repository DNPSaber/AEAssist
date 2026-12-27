using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A4nmanipulator;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 115 for duty 'a4nmanipulator' (Territory 445).
/// </summary>
public sealed class A4nmanipulatorEncounterScript : EcsEncounterModule
{
    public const string Key = "a4nmanipulator";
    public const uint MapTerritoryId = 445u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A4nmanipulatorEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 24f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Raid/A4NManipulator/A4NManipulator.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 24f));
        b.Oid(0xF3Eu, 10, isBoss: true);
        b.SimpleAoe(5096u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5072u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 3934u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 3938u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 4013u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 8.8f, entityDataId: 3907u, dropActionId: 0u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 3905u, dropActionId: 0u, moveHintLength: 3f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0xF42u, 0xF43u], priority: 10));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, 0f, actionId: 0u, iconId: 0u, tetherId: 17u, isTankBuster: false));
    }
}
