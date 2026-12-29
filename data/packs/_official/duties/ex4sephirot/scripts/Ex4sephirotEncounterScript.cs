using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex4sephirot;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 135 for duty 'ex4sephirot' (Territory 524).
/// </summary>
public sealed class Ex4sephirotEncounterScript : EcsEncounterModule
{
    public const string Key = "ex4sephirot";
    public const uint MapTerritoryId = 524u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex4sephirotEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Heavensward/Extreme/Ex4Sephirot/Ex4Sephirot.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x14E2u, 10, isBoss: true);
        b.SimpleAoe(5502u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5481u, HazardShape.Rect, 50f, 22.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(5505u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 5478u, HazardShape.Cone, 18.5f, 0.524f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 5505u, 17f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 5506u, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
