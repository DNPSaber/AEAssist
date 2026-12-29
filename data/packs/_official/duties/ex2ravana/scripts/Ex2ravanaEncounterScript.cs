using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex2ravana;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 87 for duty 'ex2ravana' (Territory 446).
/// </summary>
public sealed class Ex2ravanaEncounterScript : EcsEncounterModule
{
    public const string Key = "ex2ravana";
    public const uint MapTerritoryId = 446u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex2ravanaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Extreme/Ex2Ravana/Ex2Ravana.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0xEB5u, 10, isBoss: true);
        b.SimpleAoe(3776u, HazardShape.Cone, 43.5f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5052u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3772u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3771u, HazardShape.Rect, 43.5f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3768u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3759u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(3758u, HazardShape.Donut, 20f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 3763u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 3756u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 3751u, statusId: 0u, severity: 3, hintCode: "mitigation");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new DirectionalParryComponent(this, 680u));
        ActivatePersistentComponent(new CleaveComponent(this, 3743u, HazardShape.Cone, 10.5f, 0.785f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 3776u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 57u, 12f, durationSec: 7.3f, clearActionId: 0u));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 3767u, iconId: 0u, tetherId: 17u, isTankBuster: false));
        ActivatePersistentComponent(new StackWithIconComponent(this, 32u, 3769u, 6f, durationSec: 5.1f));
        ActivatePersistentComponent(new KnockbackComponent(this, 3768u, 40f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        ActivatePersistentComponent(new KnockbackComponent(this, 3759u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
    }
}
