using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P1nerichthonios;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 808 for duty 'p1nerichthonios' (Territory 1002).
/// </summary>
public sealed class P1nerichthoniosEncounterScript : EcsEncounterModule
{
    public const string Key = "p1nerichthonios";
    public const uint MapTerritoryId = 1002u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P1nerichthoniosEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Raid/P1NErichthonios/P1NErichthonios.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x3521u, 10, isBoss: true);
        b.SimpleAoe(28067u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28066u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26100u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 26099u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26090u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26089u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 26087u, 6f, durationSec: 5.1f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 3f, actionId: 26085u, iconId: 0u, tetherId: 0u, isTankBuster: false));
    }
}
