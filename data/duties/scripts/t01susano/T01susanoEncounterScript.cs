using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T01susano;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 243 for duty 't01susano' (Territory 674).
/// </summary>
public sealed class T01susanoEncounterScript : EcsEncounterModule
{
    public const string Key = "t01susano";
    public const uint MapTerritoryId = 674u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T01susanoEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Trial/T01Susano/T01Susano.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x1AF7u, 10, isBoss: true);
        b.SimpleAoe(8588u, HazardShape.Rect, 40.5f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(9631u, HazardShape.Rect, 53f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(8222u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8225u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 9506u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8226u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 8230u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 23.5f, 2f, actionId: 8227u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 8224u, 6f, durationSec: 5.1f));
    }
}
