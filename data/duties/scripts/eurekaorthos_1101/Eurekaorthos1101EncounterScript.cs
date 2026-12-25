using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Eurekaorthos1101;

/// <summary>
/// Generated from BossModReborn CFC 899 for duty 'eurekaorthos_1101' (Territory 1101).
/// </summary>
public sealed class Eurekaorthos1101EncounterScript : EcsEncounterModule
{
    public const string Key = "eurekaorthos_1101";
    public const uint MapTerritoryId = 1101u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Eurekaorthos1101EncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(-300f, -300f), 19.5f, 19.5f))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-300f, -300f), 19.5f, 19.5f));
        b.SimpleAoe(31844u, HazardShape.Rect, 40f, 8f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(31846u, HazardShape.Rect, 40f, 8f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(31850u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Source: Endwalker/DeepDungeon/EurekaOrthos/DD30TiamatsClone.cs
        ActivatePersistentComponent(new ChasingAoeComponent(this, firstActionId: 31847u, repeatActionId: 31848u, radiusYalms: 6f, intervalSec: 2f, numHits: 5, iconId: 197u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 2f, entityDataId: 15771u, dropActionId: 0u));
    }
}
