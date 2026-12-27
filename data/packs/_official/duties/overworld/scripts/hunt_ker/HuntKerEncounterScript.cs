using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntKer;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 3 for duty 'hunt_ker' (Territory 0).
/// </summary>
public sealed class HuntKerEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_ker";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntKerEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Hunt/RankS/Ker.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x35CFu, 10, isBoss: true);
        b.StayMoveStatus(960u, StatusFactPolarity.Pyretic);
        b.SimpleAoe(27641u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27642u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27643u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27644u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27661u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27662u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27663u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27664u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27646u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27639u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27653u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27637u, HazardShape.Donut, 40f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27652u, HazardShape.Donut, 40f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27659u, HazardShape.Donut, 40f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27636u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Mitigation, actionId: 27645u, statusId: 0u, severity: 3, hintCode: "mitigation");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new Gaze(this, 27647u, invertLookAt: false));
        ActivatePersistentComponent(new Gaze(this, 27640u, invertLookAt: false));
        ActivatePersistentComponent(new Gaze(this, 27654u, invertLookAt: false));
        ActivatePersistentComponent(new MisdirectionComponent(this, 1422u));
    }
}
