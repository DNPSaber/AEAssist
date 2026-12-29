using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O2ncatastrophe;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 253 for duty 'o2ncatastrophe' (Territory 692).
/// </summary>
public sealed class O2ncatastropheEncounterScript : EcsEncounterModule
{
    public const string Key = "o2ncatastrophe";
    public const uint MapTerritoryId = 692u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O2ncatastropheEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Stormblood/Raid/O2NCatastrophe/O2NCatastrophe.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(0x1E5Du, 10, isBoss: true);
        b.SimpleAoe(9616u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 9487u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 9471u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 9467u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 9488u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithIconComponent(this, 113u, 9478u, 7f, durationSec: 5.2f));
        ActivatePersistentComponent(new CleaveComponent(this, 9486u, HazardShape.Cone, 10f, 1.047f, activeOnlyDuringCast: false, originAtTarget: false));
        ActivatePersistentComponent(new Gaze(this, 9485u, invertLookAt: false));
    }
}
