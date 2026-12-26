using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Paladin;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 270 for duty 'paladin' (Territory 706).
/// </summary>
public sealed class PaladinEncounterScript : EcsEncounterModule
{
    public const string Key = "paladin";
    public const uint MapTerritoryId = 706u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public PaladinEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-89.3f, 0f), 20.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Quest/Job/Paladin/RaisingTheSword.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-89.3f, 0f), 20.5f));
        b.Oid(0x1B51u, 10, isBoss: true);
        b.SimpleAoe(8137u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8134u, HazardShape.Cone, 6.5f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8141u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 6994u, dropActionId: 0u));
    }
}
