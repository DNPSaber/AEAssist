using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O10nmidgardsormr;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 588 for duty 'o10nmidgardsormr' (Territory 799).
/// </summary>
public sealed class O10nmidgardsormrEncounterScript : EcsEncounterModule
{
    public const string Key = "o10nmidgardsormr";
    public const uint MapTerritoryId = 799u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O10nmidgardsormrEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Raid/O10NMidgardsormr/O10NMidgardsormr.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x2448u, 10, isBoss: true);
        b.SimpleAoe(13867u, HazardShape.Rect, 81f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(12865u, HazardShape.Rect, 50f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(12755u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 13865u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 12741u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 13295u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new CleaveComponent(this, 13294u, HazardShape.Cone, 20f, 0.785f, enemyOids: [0x244Cu], originAtTarget: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 13874u, iconId: 67u, tetherId: 0u, isTankBuster: false, centerAtTarget: true));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 12754u, 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 12742u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 0.262f, actionId: 12753u, iconId: 40u, tetherId: 0u, isTankBuster: false));
    }
}
