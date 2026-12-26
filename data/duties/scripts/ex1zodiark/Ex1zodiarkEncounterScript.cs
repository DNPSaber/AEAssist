using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex1zodiark;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 803 for duty 'ex1zodiark' (Territory 993).
/// Backfilled with Adikia, Algedon, Ania, Styx, and Apomnemoneumata.
/// </summary>
public sealed class Ex1zodiarkEncounterScript : EcsEncounterModule
{
    public const string Key = "ex1zodiark";
    public const uint MapTerritoryId = 993u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex1zodiarkEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Extreme/Ex1Zodiark/Ex1Zodiark.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x324Du, 10, isBoss: true);

        // Existing verified SimpleAOE
        b.SimpleAoe(26602u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Adikia side smashes (21y circles)
        b.SimpleAoe(25513u, HazardShape.Circle, 21f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(26610u, HazardShape.Circle, 21f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Algedon diagonal cleave (60x30 rect -> halfWidth 15)
        b.SimpleAoe(26606u, HazardShape.Rect, 60f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Apomnemoneumata intermission raidwide
        b.CombatHint(CombatHintKind.Raidwide, actionId: 28027u, statusId: 0u, severity: 4, hintCode: "apomnemoneumata");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Ania tankbuster (3y circle bait)
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 3f, 0f, actionId: 27491u, iconId: 0u, tetherId: 0u, isTankBuster: true));

        // Styx multi-hit stack (5y circle, icon 316 -> 26612)
        ActivatePersistentComponent(new StackWithIconComponent(this, 316u, 26612u, 5f, durationSec: 5f, repeatCount: 6));
    }
}
