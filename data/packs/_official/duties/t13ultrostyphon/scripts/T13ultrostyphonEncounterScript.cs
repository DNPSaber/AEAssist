using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T13ultrostyphon;

/// <summary>
/// Encounter script for The Dragon's Neck (t13ultrostyphon, Territory 142, CFC 81).
/// Verified against Lumina Action data (3117-3137, 3159), T142 planmap.lgb EventRange (r=21.0y),
/// and BossModReborn CFC 81 reference (neighbor-duty IDs excluded).
/// </summary>
public sealed class T13ultrostyphonEncounterScript : EcsEncounterModule
{
    public const string Key = "t13ultrostyphon";
    public const uint MapTerritoryId = 142u;

    // Verified T142 boss DataIds (Ultros 0xD27, Typhon 0xD26).
    private const uint OidUltros = 0xD27u;               // 3367: Primary boss (Ultros)
    private const uint OidTyphon = 0xD26u;               // 3366: Secondary boss (Typhon)

    // Verified T142 CT=1 shell casts and Imp Song transition (Lumina ChineseSimplified).
    private const uint AidSnortSpinShell = 3119u;        // 5.0s CT=1 ER=0 Snort Spin shell
    private const uint AidFourTonzeShell = 3130u;        // 2.5s CT=1 ER=0 shell for 3131
    private const uint AidImpSong = 3132u;               // Instant CT=6 ER=40 transformation raidwide

    // Verified T142 mechanics (Lumina ChineseSimplified + BMR CFC 81).
    private const uint AidSevereSnort = 3117u;           // 10.0s CT=6 ER=40 15y radial knockback
    private const uint AidFungahSpread = 3122u;          // 3.0s CT=1 spread (paired with 3123 ER=8)
    private const uint AidTyphonCleave = 3125u;          // Instant CT=3 ER=8 (+4.5y = 12.5y) Typhon cleave
    private const uint AidTyphonFungahCone = 3126u;      // 2.5s CT=3 ER=8 (+4.5y = 12.5y) cone + 20y KB
    private const uint AidFireball = 3127u;              // 3.5s CT=2 ER=8 circle (Omen 1)
    private const uint AidFourTonzeWeight = 3131u;       // 2.5s CT=2 ER=4 circle (Omen 1)
    private const uint AidAquaBreath = 3133u;            // Instant CT=3 ER=8 (+5.1y = 13.1y) Ultros cleave
    private const uint AidMegavolt = 3134u;              // 3.5s CT=5 ER=6 (+5.1y = 11.1y) circle (Omen 1)
    private const uint AidWallop = 3136u;                // 3.0s CT=4 ER=19 XA=8 rect (26.2x4) (Omen 2)
    private const uint AidSweep = 3137u;                 // 3.5s CT=3 ER=13 120-deg cone (20.2) (Omen 5)
    private const uint AidSnort = 3159u;                 // 3.0s CT=5 ER=40 5y radial knockback

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T13ultrostyphonEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(-258.08f, 18.11f), 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Arena verified against T142 planmap.lgb EventRange cylinder at (-257.88, 18.16), r=21.0y (inset 1.5y).
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(-258.08f, 18.11f), 19.5f));
        b.Oid(OidUltros, 10, isBoss: true);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new UltrosOwnershipComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidSweep, HazardShape.Cone, 20.2f, 1.047f, 0f,
            AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidWallop, HazardShape.Rect, 26.2f, 4f, 0f,
            AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidFourTonzeWeight, HazardShape.Circle, 4f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidFireball, HazardShape.Circle, 8f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidTyphonFungahCone, HazardShape.Cone, 12.5f, 0.785f, 0f,
            AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidMegavolt, HazardShape.Circle, 11.1f, 0f, 0f,
            AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.5f));
        ActivatePersistentComponent(new CleaveComponent(
            this, AidAquaBreath, HazardShape.Cone, 13.1f, 0.785f,
            activeOnlyDuringCast: false, enemyOids: [OidUltros], originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(
            this, AidTyphonCleave, HazardShape.Cone, 12.5f, 0.785f,
            activeOnlyDuringCast: false, enemyOids: [OidTyphon], originAtTarget: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidFungahSpread, 8f, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidSnort, 5f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidSevereSnort, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidTyphonFungahCone, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
    }

    private sealed class UltrosOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Verified T142 shell casts and Imp Song transition (no ground dodge telegraph).
            sink.RegisterOwnedActionId(AidSnortSpinShell);
            sink.RegisterOwnedActionId(AidFourTonzeShell);
            sink.RegisterOwnedActionId(AidImpSong);
        }
    }
}
