using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T04barbariccia;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 870 for duty 't04barbariccia' (Territory 1071).
/// </summary>
public sealed class T04barbaricciaEncounterScript : EcsEncounterModule
{
    public const string Key = "t04barbariccia";
    public const uint MapTerritoryId = 1071u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T04barbaricciaEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Trial/T04Barbariccia/T04Barbariccia.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x39D1u, 10, isBoss: true);
        b.SimpleAoe(30162u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30168u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(29803u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30163u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30160u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30167u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30155u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(29831u, HazardShape.DonutSector, 11f, 9f, 1.571f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30153u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30152u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30176u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30147u, HazardShape.Cone, 40f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30138u, HazardShape.Donut, 20f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30145u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30139u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30144u, HazardShape.Rect, 40f, 6f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30140u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30134u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 30169u, 6f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, 29805u, 7f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 29647u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 30149u, HazardShape.Cone, 40f, 0.262f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 8));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30172u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30171u, 4f));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 5f, actionId: 30135u, iconId: 0u));
    }
}
