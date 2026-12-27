using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestVitusQuoMessalla;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 68802 for duty 'quest_vitus_quo_messalla' (Territory 0).
/// </summary>
public sealed class QuestVitusQuoMessallaEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_vitus_quo_messalla";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestVitusQuoMessallaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-266f, -507f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Quest/Job/Gunbreaker/SteelAgainstSteel.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-266f, -507f), 19.5f));
        b.Oid(0x2A45u, 10, isBoss: true);
        b.SimpleAoe(17559u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17565u, HazardShape.DonutSector, 17f, 12f, 1.571f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17564u, HazardShape.DonutSector, 12f, 7f, 1.571f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17563u, HazardShape.DonutSector, 7f, 2f, 1.571f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17569u, HazardShape.Cone, 20f, 2.094f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17574u, HazardShape.Rect, 45f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17575u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17553u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 17573u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 17571u, HazardShape.Cone, 6f, 0.785f, originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 17570u, HazardShape.Cone, 8f, 0.785f, originAtTarget: false));
        ActivatePersistentComponent(new StackWithCastComponent(this, 17558u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 17561u, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 4));
    }
}
