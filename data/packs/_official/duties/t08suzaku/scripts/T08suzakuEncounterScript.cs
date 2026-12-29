using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T08suzaku;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 596 for duty 't08suzaku' (Territory 810).
/// </summary>
public sealed class T08suzakuEncounterScript : EcsEncounterModule
{
    public const string Key = "t08suzaku";
    public const uint MapTerritoryId = 810u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T08suzakuEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Trial/T08Suzaku/T08Suzaku.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x2459u, 10, isBoss: true);
        b.SimpleAoe(12837u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(12854u, HazardShape.Rect, 41f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(12859u, HazardShape.Rect, 55f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(12835u, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(12851u, HazardShape.Cone, 41f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 12849u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 12832u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 12844u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 12831u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 12852u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 12833u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x245Bu], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x245Au], priority: 10));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 139u, 6f, durationSec: 5f, clearActionId: 12853u));
        ActivatePersistentComponent(new KnockbackComponent(this, 12848u, 8f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }
}
