using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestRegulaVanHydrus;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 67203 for duty 'quest_regula_van_hydrus' (Territory 0).
/// </summary>
public sealed class QuestRegulaVanHydrusEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_regula_van_hydrus";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestRegulaVanHydrusEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(252.75f, 553f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Quest/MSQ/CloseEncountersOfTheVIthKind.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(252.75f, 553f), 19.5f));
        b.Oid(0xF1Cu, 10, isBoss: true);
        b.SimpleAoe(4000u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 2001141u, dropActionId: 0u));
    }
}
