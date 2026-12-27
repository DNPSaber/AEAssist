using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Theexcitatron6000;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 819 for duty 'theexcitatron6000' (Territory 1000).
/// </summary>
public sealed class Theexcitatron6000EncounterScript : EcsEncounterModule
{
    public const string Key = "theexcitatron6000";
    public const uint MapTerritoryId = 1000u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Theexcitatron6000EncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, -460f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/TreasureHunt/TheExcitatron6000/LuckyFace.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, -460f), 19.5f));
        b.Oid(0x377Fu, 10, isBoss: true);
        b.SimpleAoe(6449u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6448u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6451u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6450u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(6452u, HazardShape.Circle, 6.84f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28001u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28000u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28190u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(28189u, HazardShape.Donut, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27998u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27996u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27992u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27994u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(27990u, HazardShape.Cone, 20f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 27981u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27982u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 28002u, 6f));
    }
}
