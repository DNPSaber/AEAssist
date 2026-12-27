using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Eurekaorthos;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 897 for duty 'eurekaorthos' (Territory 1099).
/// </summary>
public sealed class EurekaorthosEncounterScript : EcsEncounterModule
{
    public const string Key = "eurekaorthos";
    public const uint MapTerritoryId = 1099u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public EurekaorthosEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(-300f, -300f), 19.5f, 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/DeepDungeon/EurekaOrthos/DD10Gancanagh.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-300f, -300f), 19.5f, 19.5f));
        b.Oid(0x3D54u, 10, isBoss: true);
        b.SimpleAoe(31479u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31478u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SimpleAoeComponent(this, 32700u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 6));
    }
}
