using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestSlickshellCaptain;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68563 for duty 'quest_slickshell_captain' (Territory 0).
/// </summary>
public sealed class QuestSlickshellCaptainEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_slickshell_captain";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestSlickshellCaptainEncounterScript()
        : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(464.25f, 320.19f), new Vector2(455.65f, 313.35f), new Vector2(457.72f, 308.2f), new Vector2(445f, 292.92f), new Vector2(468.13f, 283.56f), new Vector2(495.55f, 299.63f), new Vector2(487.19f, 313.73f) }])))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/MSQ/HisForgottenHome.cs
        b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(464.25f, 320.19f), new Vector2(455.65f, 313.35f), new Vector2(457.72f, 308.2f), new Vector2(445f, 292.92f), new Vector2(468.13f, 283.56f), new Vector2(495.55f, 299.63f), new Vector2(487.19f, 313.73f) }])));
        b.Oid(0x213Au, 10, isBoss: true);
        b.SimpleAoe(8585u, HazardShape.Cone, 7.6f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5831u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 0u, dropActionId: 1087u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 0u, iconId: 26u, tetherId: 0u, isTankBuster: false));
    }
}
