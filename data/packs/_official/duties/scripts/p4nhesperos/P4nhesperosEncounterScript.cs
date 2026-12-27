using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P4nhesperos;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 800 for duty 'p4nhesperos' (Territory 1008).
/// </summary>
public sealed class P4nhesperosEncounterScript : EcsEncounterModule
{
    public const string Key = "p4nhesperos";
    public const uint MapTerritoryId = 1008u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P4nhesperosEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Raid/P4NHesperos/P4NHesperos.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x3602u, 10, isBoss: true);
        b.SimpleAoe(27214u, HazardShape.Cone, 60f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27215u, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27217u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27200u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 27193u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 27192u, 5f));
        ActivatePersistentComponent(new KnockbackComponent(this, 28082u, 25f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 27216u, iconId: 0u, tetherId: 0u, isTankBuster: true));
    }
}
