using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T05yojimbo;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 595 for duty 't05yojimbo' (Territory 806).
/// </summary>
public sealed class T05yojimboEncounterScript : EcsEncounterModule
{
    public const string Key = "t05yojimbo";
    public const uint MapTerritoryId = 806u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T05yojimboEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Trial/T05Yojimbo/T05Yojimbo.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x25FDu, 10, isBoss: true);
        b.SimpleAoe(14403u, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(14400u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(14382u, HazardShape.Cone, 10f, 0.785f, 0f, AoeOriginSource.SourceActor, isCharge: false);
        b.SimpleAoe(14386u, HazardShape.Rect, 44.5f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 14404u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 14397u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 14376u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 87u, 25f, durationSec: 6f, clearActionId: 0u));
    }
}
