using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P1serichthonios;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 809 for duty 'p1serichthonios' (Territory 1003).
/// </summary>
public sealed class P1serichthoniosEncounterScript : EcsEncounterModule
{
    public const string Key = "p1serichthonios";
    public const uint MapTerritoryId = 1003u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P1serichthoniosEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P1SErichthonios/P1S.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x3522u, 10, isBoss: true);

        // Gaoler's Flail and Aetherflail casts (visual sequence cues)
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26102u, severity: 2, hintCode: "gaoler_flail_rl");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26103u, severity: 2, hintCode: "gaoler_flail_lr");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26104u, severity: 2, hintCode: "gaoler_flail_io1");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26105u, severity: 2, hintCode: "gaoler_flail_io2");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26106u, severity: 2, hintCode: "gaoler_flail_oi1");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26107u, severity: 2, hintCode: "gaoler_flail_oi2");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26114u, severity: 2, hintCode: "aetherflail_rx");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26115u, severity: 2, hintCode: "aetherflail_lx");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26116u, severity: 2, hintCode: "aetherflail_il");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26117u, severity: 2, hintCode: "aetherflail_ir");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26118u, severity: 2, hintCode: "aetherflail_ol");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26119u, severity: 2, hintCode: "aetherflail_or");
        // Gaoler's Flail resolved hits (270-deg cones range 60 -> halfAngle 135 deg = 2.356 rad, inner circle 12, outer donut 12-60)
        b.SimpleAoe(28070u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
        b.SimpleAoe(28071u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
        b.SimpleAoe(28072u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
        b.SimpleAoe(28073u, HazardShape.Donut, 60f, 12f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
        b.SimpleAoe(28074u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
        b.SimpleAoe(28075u, HazardShape.Cone, 60f, 2.356f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
        b.SimpleAoe(28076u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
        b.SimpleAoe(28077u, HazardShape.Donut, 60f, 12f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
        // Pitiless Flail (KnockbackPurge) tankbuster + TrueFlare proximity
        b.CombatHint(CombatHintKind.TankBuster, actionId: 26127u, severity: 5, hintCode: "knockback_purge");
        b.SimpleAoe(26131u, HazardShape.Circle, 50f, 0f, 0f, AoeOriginSource.TargetActor, defaultDurationSec: 2f);
        // Intemperance torment order cues and Painful Flux separator
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26143u, severity: 3, hintCode: "intemperate_torment_up");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26144u, severity: 3, hintCode: "intemperate_torment_down");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26148u, severity: 3, hintCode: "painful_flux");
        // Status debuffs: AetherExplosion, Cold/HotSpell, Shackles of Time, Companionship, Loneliness
        b.Status(2195u, 1195); // AetherExplosion
        b.Status(2739u, 1239); // ColdSpell
        b.Status(2740u, 1240); // HotSpell
        b.Status(2741u, 1241); // ShacklesOfTime
        b.Status(2742u, 1242); // ShacklesOfCompanionship0
        b.Status(2743u, 1243); // ShacklesOfLoneliness0
        b.Status(2744u, 1244); // InescapableCompanionship
        b.Status(2745u, 1245); // InescapableLoneliness
        b.Status(2885u, 1285); // ShacklesOfCompanionship1
        b.Status(2886u, 1286); // ShacklesOfCompanionship2
        b.Status(2887u, 1287); // ShacklesOfCompanionship3
        b.Status(2888u, 1288); // ShacklesOfLoneliness1
        b.Status(2889u, 1289); // ShacklesOfLoneliness2
        b.Status(2890u, 1290); // ShacklesOfLoneliness3
        b.Status(2923u, 1293); // ShacklesOfCompanionship4
        b.Status(2924u, 1294); // ShacklesOfLoneliness4
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 26130u, iconId: 0u));
    }
}
