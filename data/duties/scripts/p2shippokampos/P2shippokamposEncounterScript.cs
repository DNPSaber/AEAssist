using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P2shippokampos;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 811 for duty 'p2shippokampos' (Territory 1005).
/// </summary>
public sealed class P2shippokamposEncounterScript : EcsEncounterModule
{
    public const string Key = "p2shippokampos";
    public const uint MapTerritoryId = 1005u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P2shippokamposEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 17.5f, 22.5f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P2SHippokampos/P2S.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 17.5f, 22.5f, 0f));
        b.Oid(0x359Bu, 10, isBoss: true);
        b.SimpleAoe(26673u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 26674u, iconId: 0u));
    }
}
