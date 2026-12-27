using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestRanjit3;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 69167 for duty 'quest_ranjit_3' (Territory 0).
/// </summary>
public sealed class QuestRanjit3EncounterScript : EcsEncounterModule
{
    public const string Key = "quest_ranjit_3";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestRanjit3EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 18f), 15f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/MSQ/AFeastOfLies.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 18f), 15f));
        b.Oid(0x295Au, 10, isBoss: true);
        b.SimpleAoe(16286u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16296u, HazardShape.Rect, 45f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16276u, HazardShape.Rect, 45f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16285u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16277u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16297u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16298u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16284u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16283u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16275u, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16274u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x29E8u], priority: 10));
        ActivatePersistentComponent(new KnockbackComponent(this, 16292u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 16290u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 5));
    }
}
