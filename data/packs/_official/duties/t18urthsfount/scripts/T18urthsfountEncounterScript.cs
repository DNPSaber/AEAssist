using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T18urthsfount;

/// <summary>
/// Encounter script for Urth's Fount (t18urthsfount, Territory 394, CFC 82).
/// Verified against Lumina Action/Status data (3141-3155, Status 273/561), T394 planmap.lgb
/// FATE_ODIN_01 cylinder, and BossModReborn CFC 82 reference (open-world FATE Odin IDs excluded).
/// </summary>
public sealed class T18urthsfountEncounterScript : EcsEncounterModule
{
    public const string Key = "t18urthsfount";
    public const uint MapTerritoryId = 394u;

    // Verified T394 actor DataIds (Odin 0xD35, Gungnir spear add 0xD36).
    private const uint OidOdin = 0xD35u;                 // 3381: Primary boss
    private const uint OidGungnir = 0xD36u;              // 3382: Killable Gungnir spear add

    // Verified T394 trial ActionIds (open-world FATE Odin IDs excluded).
    private const uint AidSanngetall = 3141u;            // 3.0s CT=1 tankbuster
    private const uint AidSanngetallResolve = 3142u;     // Instant CT=1 tankbuster resolve
    private const uint AidEinherjar = 3144u;             // 2.5s CT=5 ER=40 raidwide
    private const uint AidValknut = 3145u;               // 3.0s CT=5 ER=6 (+4.2y = 10.2y) point-blank circle
    private const uint AidHallOfStoneShell = 3147u;      // 3.0s CT=1 ER=0 shell for 3148
    private const uint AidHallOfStone = 3148u;           // 3.0s CT=2 ER=6 circle (Omen 1, targetArea=true)
    private const uint AidHallOfLeadShell = 3149u;       // Instant CT=1 ER=0 shell for 3150 (Slow 561)
    private const uint AidGungnirShell = 3151u;          // Instant CT=1 ER=0 shell for 3153
    private const uint AidGagnrath = 3152u;              // 2.5s CT=4 ER=40 XA=8 line AoE (40x4y, Omen 2)
    private const uint AidShinZantetsuken = 3155u;       // 30.0s CT=6 ER=40 hard enrage / mitigation check

    // Verified cleanseable debuffs (Lumina canDispel=true).
    private const uint StatusBleed = 273u;               // Hall of Sorrow / Gungnir bleed
    private const uint StatusSlow = 561u;                // Hall of Lead slow

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T18urthsfountEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(623f, 79.25f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Arena Circle((623, 79.25), 19.5f) lies within T394 planmap.lgb FATE_ODIN_01 cylinder (619.83, 89.30), r=60.44y.
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(623f, 79.25f), 19.5f));
        b.Oid(OidOdin, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidShinZantetsuken, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: StatusSlow, severity: 4, hintCode: "cleanse");
        b.CombatHint(CombatHintKind.Cleanse, actionId: 0u, statusId: StatusBleed, severity: 4, hintCode: "cleanse");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEinherjar, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidSanngetall, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new OdinOwnershipComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidHallOfStone, HazardShape.Circle, 6f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidValknut, HazardShape.Circle, 10.2f, 0f, 0f,
            AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidGagnrath, HazardShape.Rect, 40f, 4f, 0f,
            AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidGungnir], priority: 10));
    }

    private sealed class OdinOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // CombatHintsComponent does not auto-register Mitigation action IDs.
            sink.RegisterOwnedActionId(AidShinZantetsuken);

            // Verified T394 shell/resolve casts with no ground dodge telegraph.
            sink.RegisterOwnedActionId(AidSanngetallResolve);
            sink.RegisterOwnedActionId(AidHallOfStoneShell);
            sink.RegisterOwnedActionId(AidHallOfLeadShell);
            sink.RegisterOwnedActionId(AidGungnirShell);
        }
    }
}
