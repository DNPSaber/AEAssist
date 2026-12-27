using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.RemovedUnrealUn2sephirot;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 875 for duty 'removed_unreal_un2sephirot' (Territory 0).
/// </summary>
public sealed class RemovedUnrealUn2sephirotEncounterScript : EcsEncounterModule
{
    public const string Key = "removed_unreal_un2sephirot";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public RemovedUnrealUn2sephirotEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Unreal/Un2Sephirot/Un2Sephirot.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x39DAu, 10, isBoss: true);
        b.SimpleAoe(30379u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30358u, HazardShape.Rect, 50f, 22.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30382u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 30355u, HazardShape.Cone, 18.5f, 0.524f, originAtTarget: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 30382u, 17f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 30383u, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
