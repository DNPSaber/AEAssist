using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O5sphantomtrain;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 292 for duty 'o5sphantomtrain' (Territory 752).
/// </summary>
public sealed class O5sphantomtrainEncounterScript : EcsEncounterModule
{
    public const string Key = "o5sphantomtrain";
    public const uint MapTerritoryId = 752u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O5sphantomtrainEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 4f), 10f, 20f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Savage/O5SPhantomTrain/O5SPhantomTrain.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 4f), 10f, 20f, 0f));
        b.Oid(0x2141u, 10, isBoss: true);
        b.SimpleAoe(10413u, HazardShape.Rect, 25f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10422u, HazardShape.Rect, 8f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(10423u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 10417u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 1u, 6f, durationSec: 11.2f, clearActionId: 10420u));
    }
}
