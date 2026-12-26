using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M08nhowlingblade;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1025 for duty 'm08nhowlingblade' (Territory 1262).
/// </summary>
public sealed class M08nhowlingbladeEncounterScript : EcsEncounterModule
{
    public const string Key = "m08nhowlingblade";
    public const uint MapTerritoryId = 1262u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M08nhowlingbladeEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 17f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M08NHowlingBlade/M08NHowlingBlade.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 17f));
        b.Oid(0x4722u, 10, isBoss: true);
        b.SimpleAoe(41893u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(41895u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43401u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43405u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43317u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(41861u, HazardShape.Rect, 46f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(41864u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43397u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43393u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(41844u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43388u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43389u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(41847u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(41846u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43380u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43381u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43382u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43379u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43302u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43303u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43304u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43311u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43368u, HazardShape.Rect, 28f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43384u, HazardShape.Rect, 36f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // WolvesReign teleport prep (metadata) and 120-deg cone resolves, Towerfall rect (30x6)
        b.Action(41841u, 100, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation);
        b.Action(43383u, 101, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation);
        b.SimpleAoe(42928u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43386u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(43315u, HazardShape.Rect, 30f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 41855u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 42830u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 42832u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 41858u, 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 41859u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 41866u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new StackWithIconComponent(this, 316u, 42211u, 6f, durationSec: 5f, repeatCount: 5));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 5f, actionId: 41869u, iconId: 0u));
    }
}
