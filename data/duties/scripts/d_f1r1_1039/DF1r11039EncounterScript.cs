using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DF1r11039;

/// <summary>
/// Generated from BossModReborn CFC 1 for duty 'd_f1r1_1039' (Territory 1039).
/// </summary>
public sealed class DF1r11039EncounterScript : EcsEncounterModule
{
    public const string Key = "d_f1r1_1039";
    public const uint MapTerritoryId = 1039u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DF1r11039EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(215f, -145f), 20f))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(215f, -145f), 20f));
        b.SimpleAoe(730u, HazardShape.Circle, 7.05f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(701u, HazardShape.Rect, 18f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 702u, severity: 2, hintCode: "deadly_thrust_voidzone");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 698u, severity: 2, hintCode: "sticky_web_pod");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 697u, severity: 2, hintCode: "silkscreen");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Source: RealmReborn/Dungeon/D05Totorak/D053Graffias.cs
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x10Au], priority: 20, reasonCode: "graffias_tail"));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x104u], priority: 15, reasonCode: "comesmite"));
        ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 2000404u, dropActionId: 0u));
    }
}
