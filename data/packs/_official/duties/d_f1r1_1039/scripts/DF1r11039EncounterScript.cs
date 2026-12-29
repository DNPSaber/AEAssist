using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DF1r11039;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1 for duty 'd_f1r1_1039' (Territory 1039).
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

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Dungeon/D05Totorak/D053Graffias.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(215f, -145f), 20f));
        b.Oid(0x103u, 10, isBoss: true);
        b.SimpleAoe(730u, HazardShape.Circle, 7.05f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(701u, HazardShape.Rect, 18f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 702u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 698u, statusId: 0u, severity: 3, hintCode: "mitigation");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: 2000404u, dropActionId: 0u));
    }
}
