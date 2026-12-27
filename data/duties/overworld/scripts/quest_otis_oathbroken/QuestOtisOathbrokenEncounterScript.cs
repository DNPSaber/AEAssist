using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestOtisOathbroken;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70478 for duty 'quest_otis_oathbroken' (Territory 0).
/// </summary>
public sealed class QuestOtisOathbrokenEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_otis_oathbroken";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestOtisOathbrokenEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(349f, -14f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Quest/MSQ/TheProtectorAndTheDestroyer/E1OtisOathbroken.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(349f, -14f), 19.5f));
        b.Oid(0x4342u, 10, isBoss: true);
        b.SimpleAoe(38209u, HazardShape.Rect, 20f, 2.5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(38207u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38197u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38205u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 38201u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 38203u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 38202u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 38199u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 38198u, 6f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 38200u, HazardShape.Cone, 40f, 0.262f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6));
    }
}
