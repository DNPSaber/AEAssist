using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P5sprotocarbuncle;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 873 for duty 'p5sprotocarbuncle' (Territory 1082).
/// </summary>
public sealed class P5sprotocarbuncleEncounterScript : EcsEncounterModule
{
    public const string Key = "p5sprotocarbuncle";
    public const uint MapTerritoryId = 1082u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P5sprotocarbuncleEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P5SProtoCarbuncle/P5S.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 15f));
        b.Oid(0x39EAu, 10, isBoss: true);
        b.SimpleAoe(30489u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30491u, HazardShape.Rect, 20f, 50f, 0f, AoeOriginSource.SourceActor, isCharge: true);

        // Starving Stampede / Jaws teleport cue (range 12 circle)
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30473u, severity: 2, hintCode: "jaws_teleport");
        b.SimpleAoe(31235u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 1.8f);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30793u, severity: 2, hintCode: "devour_bait");
        // Claw to Tail / Tail to Claw (range 45 180-deg cones -> halfAngle 1.571 rad)
        b.SimpleAoe(30479u, HazardShape.Cone, 45f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 6f);
        b.SimpleAoe(30480u, HazardShape.Cone, 45f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 1.5f);
        b.SimpleAoe(30481u, HazardShape.Cone, 45f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 1.5f);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30482u, severity: 2, hintCode: "tail_to_claw");
        b.SimpleAoe(31244u, HazardShape.Cone, 45f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 6f);
        b.SimpleAoe(30484u, HazardShape.Cone, 45f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 1.5f);
        b.SimpleAoe(30485u, HazardShape.Cone, 45f, 1.571f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 1.5f);
        // Venom Surge cue, Double Rush Return charge (width 100 -> halfWidth 50)
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30487u, severity: 2, hintCode: "venom_surge");
        b.SimpleAoe(30492u, HazardShape.Rect, 20f, 50f, 0f, AoeOriginSource.SourceActor, isCharge: true, defaultDurationSec: 2f);
        // Venomous Mass / Toxic Crunch tankbusters and Sonic Shatter rest raidwide
        b.CombatHint(CombatHintKind.TankBuster, actionId: 30493u, severity: 5, hintCode: "venomous_mass");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 30494u, severity: 5, hintCode: "venomous_mass_aoe");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 30495u, severity: 5, hintCode: "toxic_crunch_aoe");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 30498u, severity: 4, hintCode: "sonic_shatter_rest");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30488u, 5f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30490u, 5f));
    }
}
