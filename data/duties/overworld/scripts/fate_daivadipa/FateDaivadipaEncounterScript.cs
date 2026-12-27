using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.FateDaivadipa;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1763 for duty 'fate_daivadipa' (Territory 0).
/// </summary>
public sealed class FateDaivadipaEncounterScript : EcsEncounterModule
{
    public const string Key = "fate_daivadipa";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public FateDaivadipaEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(-608f, 811f), 24.5f, 24.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/FATE/Daivadipa.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-608f, 811f), 24.5f, 24.5f));
        b.Oid(0x356Du, 10, isBoss: true);
        b.SimpleAoe(26516u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26514u, HazardShape.Cone, 60f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26512u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26513u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26508u, HazardShape.Cone, 65f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26509u, HazardShape.Cone, 65f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26517u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 26510u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ForcedMarchComponent(this, 1958u, backwardStatusId: 1959u, leftStatusId: 1960u, rightStatusId: 1961u, marchDistanceYalms: 12f));
    }
}
