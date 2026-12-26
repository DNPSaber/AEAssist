using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M04nwickedthunder;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 991 for duty 'm04nwickedthunder' (Territory 1231).
/// </summary>
public sealed class M04nwickedthunderEncounterScript : EcsEncounterModule
{
    public const string Key = "m04nwickedthunder";
    public const uint MapTerritoryId = 1231u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M04nwickedthunderEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M04NWickedThunder/M04NWickedThunder.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x4263u, 10, isBoss: true);
        b.Oid(0x4264u, 11);
        b.Status(2970u, 200);
        b.SimpleAoe(37574u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37560u, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // SidewiseSpark Burst (range 40, width 16) and half-room cones (range 60, 180 deg)
        b.SimpleAoe(37561u, HazardShape.Rect, 40f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37564u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37565u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37566u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37567u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39429u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39439u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // StampedingThunder West/East arena break warnings (range 40, width 30)
        b.Action(37547u, 100, HazardShape.Rect, 40f, 15f, 0f, AoeOriginSource.SourceActor);
        b.Action(37548u, 101, HazardShape.Rect, 40f, 15f, 0f, AoeOriginSource.SourceActor);
        // WitchHunt telegraphs and hits (radius 6)
        b.SimpleAoe(37557u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37558u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // Threefold/Fourfold/Fivefold Blast visual triggers and WickedCannon rects (range 40, width 10)
        b.Action(37549u, 102, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.SourceActor);
        b.Action(37552u, 103, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.SourceActor);
        b.Action(39759u, 104, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.SourceActor);
        b.Action(39765u, 105, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.SourceActor);
        b.Action(39766u, 106, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.SourceActor);
        b.Action(39767u, 107, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.SourceActor);
        b.SimpleAoe(20032u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37550u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37551u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39852u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39870u, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // WickedHypercannon platform beam (range 40, width 20 safe-strip raidwide)
        b.Action(37553u, 108, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.SourceActor);
        b.Action(37554u, 109, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.SourceActor);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37555u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37575u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 37573u, 6f));
        ActivatePersistentComponent(new StackWithIconComponent(this, 161u, 37569u, 6f, durationSec: 5.4f));
        ActivatePersistentComponent(new StackWithIconComponent(this, 316u, 37571u, 5f, durationSec: 5f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 2.5f, actionId: 37576u, iconId: 0u, tetherId: 0u, isTankBuster: true));
    }
}
