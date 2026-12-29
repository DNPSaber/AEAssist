using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.FateMicaTheMagicalMu;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1922 for duty 'fate_mica_the_magical_mu' (Territory 0).
/// </summary>
public sealed class FateMicaTheMagicalMuEncounterScript : EcsEncounterModule
{
    public const string Key = "fate_mica_the_magical_mu";
    public const uint MapTerritoryId = 0u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public FateMicaTheMagicalMuEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(791f, 593f), 20.5f, 19.5f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/FATE/MicaTheMagicalMu.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(791f, 593f), 20.5f, 19.5f, 0f));
        b.Oid(0x43EBu, 10, isBoss: true);
        b.SimpleAoe(38703u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 38707u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 38705u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 38692u, HazardShape.Rect, 42f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 4));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 38694u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 3, riskyWithSecondsLeft: 6f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 38695u, HazardShape.Cone, 40f, 0.524f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 3, riskyWithSecondsLeft: 6f));
    }
}
