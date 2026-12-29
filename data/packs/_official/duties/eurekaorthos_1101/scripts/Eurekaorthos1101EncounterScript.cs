using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Eurekaorthos1101;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 899 for duty 'eurekaorthos_1101' (Territory 1101).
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

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/DeepDungeon/EurekaOrthos/DD30TiamatsClone.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-300f, -300f), 19.5f, 19.5f));
        b.Oid(0x3D9Au, 10, isBoss: true);
        b.SimpleAoe(31850u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31844u, HazardShape.Rect, 40f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(31846u, HazardShape.Rect, 40f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 2f, entityDataId: 15771u, dropActionId: 0u, moveHintLength: 6f));
        ActivatePersistentComponent(new ChasingAoeComponent(this, 31847u, 31848u, 6f, intervalSec: 2f, numHits: 5, iconId: 197u, tetherId: 0u, initialDelaySec: 0f, moveDistanceYalms: 6f, shape: HazardShape.Circle, param2: 0f));
    }
}
