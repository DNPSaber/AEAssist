using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestRanjit;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68841 for duty 'quest_ranjit' (Territory 0).
/// </summary>
public sealed class QuestRanjitEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_ranjit";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestRanjitEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(126.75f, -311.25f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/MSQ/TheOracleOfLight.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(126.75f, -311.25f), 20f));
        b.Oid(0x299Du, 10, isBoss: true);
        b.SimpleAoe(17823u, HazardShape.Rect, 60.5f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17621u, HazardShape.Rect, 60.5f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17622u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 18036u, 20f, isRadial: false, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 18035u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 8));
    }
}
