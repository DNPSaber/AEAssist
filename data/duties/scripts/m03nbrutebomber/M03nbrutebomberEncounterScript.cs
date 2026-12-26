using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M03nbrutebomber;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 989 for duty 'm03nbrutebomber' (Territory 1229).
/// </summary>
public sealed class M03nbrutebomberEncounterScript : EcsEncounterModule
{
    public const string Key = "m03nbrutebomber";
    public const uint MapTerritoryId = 1229u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M03nbrutebomberEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M03NBruteBomber/M3NBruteBomber.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f));
        b.Oid(0x42C2u, 10, isBoss: true);
        b.Oid(0x42C3u, 11);
        b.Status(4015u, 200);
        b.Status(4016u, 201);
        b.Action(37814u, 100);
        b.SimpleAoe(37813u, HazardShape.Cone, 40f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(38541u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39638u, HazardShape.Rect, 50f, 17f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39639u, HazardShape.Rect, 50f, 17f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // LariatCombo visuals (metadata) and resolves (70/50 x 34 rect)
        b.Action(39644u, 101, HazardShape.Rect, 20f, 30f, 5f, AoeOriginSource.SourceActor);
        b.Action(39645u, 102, HazardShape.Rect, 20f, 30f, 5f, AoeOriginSource.SourceActor);
        b.Action(39646u, 103, HazardShape.Rect, 20f, 30f, 5f, AoeOriginSource.SourceActor);
        b.Action(39647u, 104, HazardShape.Rect, 20f, 30f, 5f, AoeOriginSource.SourceActor);
        b.SimpleAoe(39652u, HazardShape.Rect, 70f, 17f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39653u, HazardShape.Rect, 70f, 17f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39654u, HazardShape.Rect, 50f, 17f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39655u, HazardShape.Rect, 50f, 17f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // LitFuse SelfDestruct circles (radius 8)
        b.SimpleAoe(37816u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37817u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        // FireSpin / InfernalSpin initial cone telegraphs (range 40, 60 deg)
        b.SimpleAoe(39768u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(39770u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37846u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 37929u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 37845u, iconId: 0u));
        ActivatePersistentComponent(new TowerComponent(this, 37811u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        ActivatePersistentComponent(new KnockbackComponent(this, 37811u, 22f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new ConcentricAoeComponent(this, [37837u, 37838u, 37839u], [0f, 8f, 16f], [8f, 16f, 24f], intervalSec: 2.0f));
        ActivatePersistentComponent(new RotatingAoeComponent(this, 37840u, 39769u, HazardShape.Cone, 40f, 0.524f, -0.785f, 1.0f, 8));
        ActivatePersistentComponent(new RotatingAoeComponent(this, 37841u, 39769u, HazardShape.Cone, 40f, 0.524f, 0.785f, 1.0f, 8));
        ActivatePersistentComponent(new RotatingAoeComponent(this, 39746u, 39771u, HazardShape.Cone, 40f, 0.524f, -0.785f, 1.0f, 8));
        ActivatePersistentComponent(new RotatingAoeComponent(this, 39747u, 39771u, HazardShape.Cone, 40f, 0.524f, 0.785f, 1.0f, 8));
    }
}
