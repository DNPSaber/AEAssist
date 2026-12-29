using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T15hydra;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 75 for duty 't15hydra' (Territory 369).
/// </summary>
public sealed class T15hydraEncounterScript : EcsEncounterModule
{
    public const string Key = "t15hydra";
    public const uint MapTerritoryId = 369u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T15hydraEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-257.04f, 17.44f), 30f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: RealmReborn/Trial/T15Hydra/T15Hydra.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-257.04f, 17.44f), 30f));
        b.Oid(0x6A1u, 10, isBoss: true);
        b.SimpleAoe(1280u, HazardShape.Donut, 58f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(689u, HazardShape.Donut, 20f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(685u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(687u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(1279u, HazardShape.Cone, 10f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(683u, HazardShape.Cone, 14f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Interrupt, actionId: 1281u, statusId: 0u, severity: 4, hintCode: "interrupt");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 1277u, HazardShape.Rect, 17.88f, 5.5f, activeOnlyDuringCast: false, enemyOids: [0x6A2u], originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(this, 1278u, HazardShape.Cone, 13f, 0.873f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 1279u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
