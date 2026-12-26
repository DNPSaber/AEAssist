using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P7sagdistis;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 877 for duty 'p7sagdistis' (Territory 1086).
/// </summary>
public sealed class P7sagdistisEncounterScript : EcsEncounterModule
{
    public const string Key = "p7sagdistis";
    public const uint MapTerritoryId = 1086u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P7sagdistisEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P7SAgdistis/P7S.cs
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(0x3A2Du, 10, isBoss: true);
        b.SimpleAoe(30754u, HazardShape.Circle, 19f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30757u, HazardShape.Rect, 50f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30759u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30752u, HazardShape.Donut, 30f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(30751u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Dispersed/Condensed Aero tankbusters
        b.CombatHint(CombatHintKind.TankBuster, actionId: 30774u, severity: 5, hintCode: "condensed_aero");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 30775u, severity: 5, hintCode: "dispersed_aero_aoe");
        // Inviolate Bonds and Purgation status debuffs
        b.Status(3308u, 1308); // InviolateWinds1
        b.Status(3309u, 1309); // HolyBonds1
        b.Status(3310u, 1310); // PurgatoryWinds1
        b.Status(3311u, 1311); // HolyPurgation1
        b.Status(3391u, 1391); // PurgatoryWinds2
        b.Status(3392u, 1392); // PurgatoryWinds3
        b.Status(3393u, 1393); // PurgatoryWinds4
        b.Status(3394u, 1394); // HolyPurgation2
        b.Status(3395u, 1395); // HolyPurgation3
        b.Status(3396u, 1396); // HolyPurgation4
        b.Status(3397u, 1397); // InviolateWinds2
        b.Status(3398u, 1398); // HolyBonds2
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithCastComponent(this, 30779u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new KnockbackComponent(this, 30772u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30770u, 6f));
        ActivatePersistentComponent(new KnockbackComponent(this, 31243u, 16f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new StackWithCastComponent(this, 30748u, 6f));
        ActivatePersistentComponent(new ExaflareComponent(this, 30767u, 30768u, radiusYalms: 7f, stepDistanceYalms: 7f, intervalSec: 2f, totalExplosions: 5));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 30776u, iconId: 0u));
    }
}
