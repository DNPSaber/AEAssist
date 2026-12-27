using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E11fatebreaker;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 751 for duty 'e11fatebreaker' (Territory 944).
/// </summary>
public sealed class E11fatebreakerEncounterScript : EcsEncounterModule
{
    public const string Key = "e11fatebreaker";
    public const uint MapTerritoryId = 944u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E11fatebreakerEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Raid/E11Fatebreaker/E11Fatebreaker.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x3070u, 10, isBoss: true);
        b.SimpleAoe(22093u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22075u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22076u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22065u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22063u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22086u, HazardShape.Rect, 80f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22060u, HazardShape.Rect, 80f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22062u, HazardShape.Rect, 80f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22064u, HazardShape.Rect, 80f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22083u, HazardShape.Rect, 80f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(22085u, HazardShape.Rect, 80f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 22077u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 22094u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 22096u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 22091u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 101u, 6f, durationSec: 8f, clearActionId: 22071u));
        ActivatePersistentComponent(new StackWithIconComponent(this, 100u, 22067u, 6f, durationSec: 8f));
    }
}
