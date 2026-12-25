using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DF1r11039;

/// <summary>
/// Generated from BossModReborn CFC 1 for duty 'd_f1r1_1039' (Territory 1039).
/// </summary>
public sealed class DF1r11039EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "d_f1r1_1039";
    public const uint MapTerritoryId = 1039u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public DF1r11039EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(215f, -145f), 20f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: RealmReborn/Dungeon/D05Totorak/D053Graffias.cs
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x10Au], priority: 20, reasonCode: "graffias_tail"));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x104u], priority: 15, reasonCode: "comesmite"));
        ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 2000404u, dropActionId: 0u));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 730u, HazardShape.Circle, 7.05f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 701u, HazardShape.Rect, 18f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 702u, StatusId = 0u, Severity = 2, HintCode = "deadly_thrust_voidzone" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 698u, StatusId = 0u, Severity = 2, HintCode = "sticky_web_pod" },
        ]));
    }
}
