using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T06arkveld;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1043 for duty 't06arkveld' (Territory 1300).
/// </summary>
public sealed class T06arkveldEncounterScript : EcsEncounterModule
{
    public const string Key = "t06arkveld";
    public const uint MapTerritoryId = 1300u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T06arkveldEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Trial/T06Arkveld/T06Arkveld.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x48E2u, 10, isBoss: true);
        b.SimpleAoe(43856u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43858u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(44808u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43857u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(44807u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(44804u, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43851u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45061u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45063u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43849u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43840u, HazardShape.Rect, 40f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43839u, HazardShape.Rect, 40f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45072u, HazardShape.Rect, 40f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45073u, HazardShape.Rect, 40f, 9f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43836u, HazardShape.Rect, 40f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45070u, HazardShape.Rect, 40f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43835u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43838u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45069u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45071u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43834u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43837u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45067u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45068u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43832u, HazardShape.Rect, 80f, 14f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43833u, HazardShape.Rect, 80f, 14f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45056u, HazardShape.Rect, 80f, 14f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45059u, HazardShape.Rect, 80f, 14f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43830u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43831u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45050u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45051u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45054u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45055u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45057u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(45058u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 43870u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 44790u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 44791u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 43886u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 45201u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new TowerComponent(this, 43854u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new TowerComponent(this, 43853u, defaultRadiusYalms: 2f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new StackWithIconComponent(this, 100u, 44811u, 6f, durationSec: 8.3f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 43866u, 6f));
    }
}
