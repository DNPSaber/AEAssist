using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestPhronesis;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69164 for duty 'quest_phronesis' (Territory 0).
/// </summary>
public sealed class QuestPhronesisEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_phronesis";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestPhronesisEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-256f, -284f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/Role/ATearfulReunion.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-256f, -284f), 20f));
        b.Oid(0x29C5u, 10, isBoss: true);
        b.SimpleAoe(17047u, HazardShape.Donut, 20f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17044u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17045u, HazardShape.Cone, 40.5f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17036u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 17039u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 17038u, 10f));
        ActivatePersistentComponent(new TetherComponent(this, 1u, TetherMechanicKind.Chains, distanceYalms: 5f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 10694u, dropActionId: 0u));
    }
}
