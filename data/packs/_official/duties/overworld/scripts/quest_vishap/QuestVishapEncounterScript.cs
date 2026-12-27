using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.QuestVishap;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 70127 for duty 'quest_vishap' (Territory 0).
/// </summary>
public sealed class QuestVishapEncounterScript : EcsEncounterModule
{
    public const string Key = "quest_vishap";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public QuestVishapEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 245f), 22f, 40f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Quest/MSQ/TheStepsOfFaith.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 245f), 22f, 40f, 0f));
        b.Oid(0x3A5Fu, 10, isBoss: true);
        b.SimpleAoe(31262u, HazardShape.Cone, 9f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26410u, HazardShape.Circle, 31f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30880u, HazardShape.Circle, 31f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30879u, HazardShape.Cone, 50f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30883u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30894u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 30892u, HazardShape.Cone, 6f, 1.047f, enemyOids: [0x3AB3u, 0x3AABu, 0x3AB6u, 0x3AC2u, 0x3AB8u], originAtTarget: false));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 30887u, HazardShape.Cone, 80f, 0.262f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 2));
        ActivatePersistentComponent(new KnockbackComponent(this, 26401u, 20f, isRadial: false, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30875u, 6f));
        ActivatePersistentComponent(new KnockbackComponent(this, 26408u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
    }
}
