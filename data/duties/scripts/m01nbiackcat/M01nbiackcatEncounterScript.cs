using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M01nbiackcat;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 985 for duty 'm01nbiackcat' (Territory 1225).
/// </summary>
public sealed class M01nbiackcatEncounterScript : EcsEncounterModule
{
    public const string Key = "m01nbiackcat";
    public const uint MapTerritoryId = 1225u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M01nbiackcatEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M01NBIackCat/M01NBIackCat.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x429Cu, 10, isBoss: true);
        b.Oid(0x429Du, 11);
        b.Oid(0x429Eu, 12);
        b.Status(2056u, 200);
        b.Status(2193u, 201);
        // OneTwoPaw half-room cones (range 60, 180 deg)
        b.SimpleAoe(37642u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37643u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37645u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37646u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // BlackCatCrossing cones (range 60, 45 deg)
        b.SimpleAoe(37649u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37650u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // Mouser tile telegraphs and resolution (range 10, width 10)
        b.SimpleAoe(37653u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39275u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38053u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // ElevateAndEviscerate follow-up tile impact (5+5 length, half-width 5)
        b.Action(39250u, 100, HazardShape.Rect, 5f, 5f, 5f, AoeOriginSource.CastLocation);
        // LeapingOneTwoPaw visuals (shape metadata only) and resolves (range 60, 180 deg)
        b.Action(37663u, 101, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor);
        b.Action(37664u, 102, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor);
        b.Action(37665u, 103, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor);
        b.Action(37666u, 104, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.SourceActor);
        b.SimpleAoe(37668u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37669u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37671u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37672u, HazardShape.Cone, 60f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // LeapingBlackCatCrossing visuals (shape metadata only) and resolves (range 60, 45 deg)
        b.Action(37673u, 105, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.SourceActor);
        b.Action(38928u, 106, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.SourceActor);
        b.Action(37674u, 107, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.SourceActor);
        b.Action(37675u, 108, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.SourceActor);
        b.SimpleAoe(37676u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37677u, HazardShape.Cone, 60f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // PredaceousPounce charge telegraphs (width 6) and circles (radius 11)
        b.SimpleAoe(37682u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(37684u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(37686u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(37688u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(37690u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(39630u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(39268u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(39702u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(37683u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37685u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37687u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37689u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37691u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39631u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37681u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39703u, HazardShape.Circle, 11f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 37706u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37696u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 37658u, lengthYalms: 60f, halfWidthYalms: 2.5f, durationSec: 5.3f, castActionId: 26708u));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 37695u, 5f));
        ActivatePersistentComponent(new KnockbackComponent(this, 37662u, 18f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 37655u, 10f, isRadial: true, ignoreImmunity: true, isDrawIn: false));
        ActivatePersistentComponent(new TetherComponent(this, 267u, TetherMechanicKind.StretchTether, distanceYalms: 10f, durationSec: 8f));
        ActivatePersistentComponent(new TetherComponent(this, 268u, TetherMechanicKind.StretchTether, distanceYalms: 10f, durationSec: 8f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 37693u, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f));
    }
}
