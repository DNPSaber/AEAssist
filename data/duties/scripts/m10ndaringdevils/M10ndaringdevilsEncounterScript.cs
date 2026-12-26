using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M10ndaringdevils;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1070 for duty 'm10ndaringdevils' (Territory 1322).
/// </summary>
public sealed class M10ndaringdevilsEncounterScript : EcsEncounterModule
{
    public const string Key = "m10ndaringdevils";
    public const uint MapTerritoryId = 1322u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M10ndaringdevilsEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M10NDaringDevils/M10NDaringDevils.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x4B53u, 10, isBoss: true);
        b.Oid(0x4B54u, 11, isBoss: true);
        b.Status(4974u, 200);
        b.Status(4975u, 201);
        b.SimpleAoe(46499u, HazardShape.Rect, 50f, 18f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46483u, HazardShape.Rect, 50f, 7.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46488u, HazardShape.Cone, 60f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46507u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // AlleyOopMaelstrom cones (30 deg / 15 deg) and InsaneAir snap cones (40 deg)
        b.SimpleAoe(46495u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46496u, HazardShape.Cone, 60f, 0.131f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46505u, HazardShape.Cone, 60f, 0.349f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(46506u, HazardShape.Cone, 60f, 0.349f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 46499u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 46555u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 47049u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 46462u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 46463u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 46467u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 46466u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithIconComponent(this, 659u, 46473u, 6f, durationSec: 5f));
        ActivatePersistentComponent(new KnockbackComponent(this, 46481u, 10f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new TowerComponent(this, 46476u, defaultRadiusYalms: 6f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 0x1EBF32u, dropActionId: 46475u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 0x1EBF31u, dropActionId: 46471u));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 46471u, 5f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.524f, actionId: 46479u, iconId: 664u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 46465u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 46464u, iconId: 0u));
    }
}
