using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T03hades;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 687 for duty 't03hades' (Territory 847).
/// </summary>
public sealed class T03hadesEncounterScript : EcsEncounterModule
{
    public const string Key = "t03hades";
    public const uint MapTerritoryId = 847u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T03hadesEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Trial/T03Hades/T03Hades.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x2949u, 10, isBoss: true);
        b.SimpleAoe(16741u, HazardShape.Rect, 40f, 20f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16739u, HazardShape.Cone, 100f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16740u, HazardShape.Cone, 100f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16732u, HazardShape.Rect, 100f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16754u, HazardShape.Rect, 100f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16753u, HazardShape.Rect, 100f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17813u, HazardShape.Rect, 40f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16718u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16726u, HazardShape.Cone, 40f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16727u, HazardShape.Cone, 40f, 0.262f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16722u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16715u, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(16716u, HazardShape.Rect, 20f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 16730u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 16757u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 16759u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 16748u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 16768u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 17815u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 16755u, iconId: 0u, tetherId: 17u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 8f, 0f, actionId: 16745u, iconId: 120u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 100f, 0.524f, actionId: 16751u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 16738u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 17811u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new StackWithCastComponent(this, 17812u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 16723u, iconId: 139u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 16728u, iconId: 0u, tetherId: 0u, isTankBuster: true));
    }
}
