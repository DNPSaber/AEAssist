using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.HuntGunitt;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 2 for duty 'hunt_gunitt' (Territory 0).
/// </summary>
public sealed class HuntGunittEncounterScript : EcsEncounterModule
{
    public const string Key = "hunt_gunitt";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public HuntGunittEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Shadowbringers/Hunt/RankS/Gunitt.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x2852u, 10, isBoss: true);
        b.SimpleAoe(17351u, HazardShape.Cone, 20f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(17357u, HazardShape.Rect, 40f, 1f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.TankBuster, actionId: 17356u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Mitigation, actionId: 17351u, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 17358u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new Gaze(this, 17360u, invertLookAt: false));
    }
}
