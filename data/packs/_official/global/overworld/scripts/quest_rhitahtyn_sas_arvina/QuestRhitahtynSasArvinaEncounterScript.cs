using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestRhitahtynSasArvina;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70057 for duty 'quest_rhitahtyn_sas_arvina' (Territory 0).
/// </summary>
public sealed class QuestRhitahtynSasArvinaEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_rhitahtyn_sas_arvina";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestRhitahtynSasArvinaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-689f, -815f), 14.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Quest/MSQ/OperationArchon.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-689f, -815f), 14.5f));
        b.Oid(0x38F5u, 10, isBoss: true);
        b.SimpleAoe(28876u, HazardShape.Rect, 30f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28877u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28874u, HazardShape.Rect, 30f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28870u, HazardShape.Rect, 30f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28869u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28865u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28871u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x38F7u, 0x38F6u], priority: 10));
        ActivatePersistentComponent(new DirectionalParryComponent(this, 680u));
    }
}
