using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E04titan;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 689 for duty 'e04titan' (Territory 852).
/// </summary>
public sealed class E04titanEncounterScript : EcsEncounterModule
{
    public const string Key = "e04titan";
    public const uint MapTerritoryId = 852u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E04titanEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Raid/E04Titan/E04Titan.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f, 0f));
        b.Oid(0x298Cu, 10, isBoss: true);
        b.SimpleAoe(16644u, HazardShape.Donut, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16642u, HazardShape.Rect, 20f, 5f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(16629u, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16621u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16639u, HazardShape.Rect, 21f, 38.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16640u, HazardShape.Rect, 21f, 38.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16638u, HazardShape.Cross, 32f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16624u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16636u, HazardShape.Rect, 42f, 11f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16635u, HazardShape.Rect, 42f, 11f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16626u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16619u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16623u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16820u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 17382u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 16631u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new KnockbackComponent(this, 16630u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 16633u, iconId: 0u, tetherId: 0u, isTankBuster: false));
    }
}
