using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O7nguardian;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 288 for duty 'o7nguardian' (Territory 750).
/// </summary>
public sealed class O7nguardianEncounterScript : EcsEncounterModule
{
    public const string Key = "o7nguardian";
    public const uint MapTerritoryId = 750u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O7nguardianEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Raid/O7NGuardian/O7NGuardian.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f));
        b.Oid(0x20CBu, 10, isBoss: true);
        b.SimpleAoe(10097u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10688u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10087u, HazardShape.Rect, 62.7f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10047u, HazardShape.Cone, 63.5f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10091u, HazardShape.Rect, 44.2f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10080u, HazardShape.Rect, 57.2f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10079u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10077u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10081u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 10687u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 10092u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 10094u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 10086u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
