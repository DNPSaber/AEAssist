using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestAethericShadow;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68790 for duty 'quest_aetheric_shadow' (Territory 0).
/// </summary>
public sealed class QuestAethericShadowEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_aetheric_shadow";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestAethericShadowEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(73.6f, -743.6f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/Job/Dancer/SaveTheLastDanceForMe.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(73.6f, -743.6f), 20f));
        b.Oid(0x2AC7u, 10, isBoss: true);
        b.SimpleAoe(15650u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17476u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x2AC8u], priority: 10));
        ActivatePersistentComponent(new StackWithCastComponent(this, 17487u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: 10955u, dropActionId: 0u));
    }
}
