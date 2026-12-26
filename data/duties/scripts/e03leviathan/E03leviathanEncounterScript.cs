using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E03leviathan;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 682 for duty 'e03leviathan' (Territory 851).
/// </summary>
public sealed class E03leviathanEncounterScript : EcsEncounterModule
{
    public const string Key = "e03leviathan";
    public const uint MapTerritoryId = 851u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E03leviathanEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Raid/E03Leviathan/E03Leviathan.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f, 0f));
        b.Oid(0x296Bu, 10, isBoss: true);
        b.SimpleAoe(16347u, HazardShape.Rect, 64f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16335u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16337u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16330u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16333u, HazardShape.Rect, 76f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16334u, HazardShape.Rect, 76f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 16324u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 17435u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 16332u, 6f, durationSec: 7f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 169u, 5f, durationSec: 7f, clearActionId: 16331u));
        ActivatePersistentComponent(new KnockbackComponent(this, 16339u, 18f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 50f, 3f, actionId: 16326u, iconId: 23u, tetherId: 0u, isTankBuster: false));
    }
}
