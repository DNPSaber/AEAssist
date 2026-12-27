using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex7suzaku;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 597 for duty 'ex7suzaku' (Territory 811).
/// </summary>
public sealed class Ex7suzakuEncounterScript : EcsEncounterModule
{
    public const string Key = "ex7suzaku";
    public const uint MapTerritoryId = 811u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex7suzakuEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Extreme/Ex7Suzaku/Ex7Suzaku.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 19.5f));
        b.Oid(0x2464u, 10, isBoss: true);
        b.SimpleAoe(13040u, HazardShape.Rect, 55f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(13022u, HazardShape.Cone, 41f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankSwap, actionId: 13020u, statusId: 0u, severity: 5, hintCode: "tank_swap");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 139u, 6f, durationSec: 5.1f, clearActionId: 13024u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 139u, 6f, durationSec: 5.1f, clearActionId: 13024u));
        ActivatePersistentComponent(new KnockbackComponent(this, 13019u, 11f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAfterWall: true));
        ActivatePersistentComponent(new KnockbackComponent(this, 13018u, 11f, isRadial: true, ignoreImmunity: false, isDrawIn: true, stopAfterWall: true));
    }
}
