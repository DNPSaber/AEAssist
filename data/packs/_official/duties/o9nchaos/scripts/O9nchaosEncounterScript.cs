using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O9nchaos;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 587 for duty 'o9nchaos' (Territory 798).
/// </summary>
public sealed class O9nchaosEncounterScript : EcsEncounterModule
{
    public const string Key = "o9nchaos";
    public const uint MapTerritoryId = 798u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O9nchaosEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Raid/O9NChaos/O9NChaos.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x2435u, 10, isBoss: true);
        b.SimpleAoe(12640u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(12639u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(12641u, HazardShape.Rect, 20f, 1.5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(12624u, HazardShape.Rect, 64.5f, 30f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 12649u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 12648u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 12646u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 12647u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 12645u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 12636u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 12623u, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 13336u, 15f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 12653u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 10f, 5f, actionId: 12652u, iconId: 153u, tetherId: 0u, isTankBuster: false, centerAtTarget: true));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 15f, 0f, actionId: 12638u, iconId: 87u, tetherId: 0u, isTankBuster: false, centerAtTarget: true));
        ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 12637u, 6f, durationSec: 6.1f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 96u, 5f, durationSec: 5.5f, clearActionId: 12651u));
    }
}
