using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestSecondOrderRocksplitter;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69551 for duty 'quest_second_order_rocksplitter' (Territory 0).
/// </summary>
public sealed class QuestSecondOrderRocksplitterEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_second_order_rocksplitter";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestSecondOrderRocksplitterEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 26.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/MSQ/TheGreatShipVylbrand.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 26.5f));
        b.Oid(0x3187u, 10, isBoss: true);
        b.SimpleAoe(22959u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(23501u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22950u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22949u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(23362u, HazardShape.Cone, 8f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new TetherComponent(this, 97u, TetherMechanicKind.InterceptTether,
            actionId: 22952u, tanksOnlyIntercept: false, aoeShape: HazardShape.Circle,
            aoeParam1: 6f, untetherGraceSec: 0.35f)
        { ProtectedTargetDataId = 0x30FEu });
    }
}
