using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P6shegemone;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 881 for duty 'p6shegemone' (Territory 1084).
/// </summary>
public sealed class P6shegemoneEncounterScript : EcsEncounterModule
{
    public const string Key = "p6shegemone";
    public const uint MapTerritoryId = 1084u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P6shegemoneEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P6SHegemone/P6S.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x3A37u, 10, isBoss: true);
        b.SimpleAoe(30860u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30862u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30866u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30864u, 10f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30847u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30848u, 10f));
    }
}
