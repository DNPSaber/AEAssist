using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E01edenprime;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 653 for duty 'e01edenprime' (Territory 849).
/// </summary>
public sealed class E01edenprimeEncounterScript : EcsEncounterModule
{
    public const string Key = "e01edenprime";
    public const uint MapTerritoryId = 849u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E01edenprimeEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 19.5f, 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Raid/E01EdenPrime/E01EdenPrime.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 19.5f, 19.5f));
        b.Oid(0x2499u, 10, isBoss: true);
        b.SimpleAoe(15776u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15774u, HazardShape.Rect, 60f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17645u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17644u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15767u, HazardShape.Donut, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15785u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(15779u, HazardShape.Rect, 60f, 30f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 15777u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 15778u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 15772u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 15783u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Interrupt, actionId: 15783u, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 15764u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 15780u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 15785u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 96u, 5f, durationSec: 5f, clearActionId: 17643u));
        ActivatePersistentComponent(new CleaveComponent(this, 15782u, HazardShape.Cone, 15f, 0.785f, activeOnlyDuringCast: false, enemyOids: [0x249Au], originAtTarget: false));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x249Au], priority: 10));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 100f, 3f, actionId: 17639u, iconId: 172u, tetherId: 17u, isTankBuster: true, defaultDurationSec: 8.5f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2010656u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 28u, 5f, durationSec: 6.5f, clearActionId: 17640u));
    }
}
