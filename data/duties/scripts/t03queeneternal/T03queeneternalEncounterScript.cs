using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T03queeneternal;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 984 for duty 't03queeneternal' (Territory 1202).
/// </summary>
public sealed class T03queeneternalEncounterScript : EcsEncounterModule
{
    public const string Key = "t03queeneternal";
    public const uint MapTerritoryId = 1202u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T03queeneternalEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Trial/T03QueenEternal/T03QueenEternal.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x41C0u, 10, isBoss: true);
        b.SimpleAoe(36647u, HazardShape.Cone, 100f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(40059u, HazardShape.Donut, 70f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.StayMoveStatus(4130u, StatusFactPolarity.Pyretic);
        b.SimpleAoe(36622u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(36633u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(36632u, HazardShape.Rect, 14f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 36612u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 36610u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 36606u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 36607u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 36608u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 36603u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 36602u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 12f, 0f, actionId: 39518u, iconId: 327u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 36612u, 20f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 36610u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
