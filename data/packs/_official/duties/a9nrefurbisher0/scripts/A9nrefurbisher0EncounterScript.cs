using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A9nrefurbisher0;

/// <summary>
/// Encounter script for Alexander - The Eyes of the Creator (a9nrefurbisher0, Territory 580, CFC 186).
/// Verified against live FFLogs Zone 12 enc 30 (diff 100) kills dzbh2r3fmqBaKQDY#6 and ht1qGgJHF2PNv8a3#6 plus Lumina data.
/// </summary>
public sealed class A9nrefurbisher0EncounterScript : EcsEncounterModule
{
    public const string Key = "a9nrefurbisher0";
    public const uint MapTerritoryId = 580u;

    // Verified A9N actor DataIds (Zone 12 enc 30; Savage variants excluded).
    private const uint OidRefurbisher0 = 0x18CDu;        // 6349: Primary boss at (0, -250)
    private const uint OidScrapPile = 0x18D1u;           // 6353: LoS blocker pile for Scrap Burst (6926)
    private const uint OidFullMetalFaust = 0x18D2u;      // 6354: Faust add (7173/7174/7175)

    // Verified A9N action IDs (Savage-exclusive variants excluded).
    private const uint AidRightArmReassembly = 6702u;    // Instant CT=1 transition helper (d=0)
    private const uint AidScrapSpawnDoll = 6837u;        // Instant CT=1 Panzer Doll Scrap helper (d=0)
    private const uint AidScrapSpawnVangob = 6838u;      // Instant CT=1 Vangob Scrap helper (d=0)
    private const uint AidScrapSpawnGobtank = 6839u;     // Instant CT=1 Gobtank Scrap helper (d=0)
    private const uint AidStockpile = 6924u;             // 5.0s CT=2 ER=50 absorption cast (Mitigation hint)
    private const uint AidScrapCleave = 6925u;           // Instant CT=4 ER=30 XA=8 tank-aimed line cleave
    private const uint AidScrapBurst = 6926u;            // 3.0s CT=6 ER=50 LoS raidwide (hide behind 0x18D1)
    private const uint AidScrapline = 6928u;             // 5.0s CT=3 ER=30 270-deg cone (Omen 15: gl_fan270_0100af)
    private const uint AidDoubleScrapline = 6929u;       // 5.0s CT=2 ER=50 raidwide (Lumina A9N)
    private const uint AidPanzerVor = 7173u;             // 5.0s CT=5 ER=50 proximity (Omen 27: gl_shipimpact0f)
    private const uint AidKaltstrahl = 7174u;            // Instant CT=3 ER=6 Faust tank-aimed cone cleave

    // Verified A9N headmarker (observed 12x in both distinct FFLogs kills, 4 players ~7.1s before Scrap Burst 6926).
    private const uint IconScrapDrop = 23u;              // 0x17: Spread slightly to avoid overlapping scrap piles

    // Deliberately NOT owned:
    // - Auto-attacks: 871u, 4055u, 6910u
    // - Instant cast=0s events with no telegraph: 6922u (Energy Discharge), 7175u (Panzerschreck)
    // - Tethers 12u/41u (NPC->NPC) and 17u (NPC->Player scrap fixate; no AoE damage on break)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A9nrefurbisher0EncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, -250f), 19.5f, 19.5f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: A9N FFLogs Zone 12 enc 30 verification + Lumina + planmap.lgb
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, -250f), 19.5f, 19.5f));
        b.Oid(OidRefurbisher0, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidStockpile, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDoubleScrapline, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new RefurbisherOwnershipComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidPanzerVor, HazardShape.Circle, 15f, 0f, 0f,
            AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidScrapline, HazardShape.Cone, 30f, 2.356f, 0f,
            AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new LineOfSightAoeComponent(
            this, AidScrapBurst, 50f, [OidScrapPile], mode: LineOfSightMode.Radial, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new CleaveComponent(
            this, AidKaltstrahl, HazardShape.Cone, 8.5f, 0.785f,
            activeOnlyDuringCast: false, enemyOids: [OidFullMetalFaust], originAtTarget: false));
        ActivatePersistentComponent(new CleaveComponent(
            this, AidScrapCleave, HazardShape.Rect, 30f, 4f,
            activeOnlyDuringCast: false, enemyOids: [OidRefurbisher0], originAtTarget: false));
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this, IconScrapDrop, radiusYalms: 5f, durationSec: 5f));
    }

    private sealed class RefurbisherOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // CombatHintsComponent does not auto-register Mitigation action IDs.
            sink.RegisterOwnedActionId(AidStockpile);

            // Verified A9N non-avoidable transition/spawn helper casts (d=0 in both kills).
            sink.RegisterOwnedActionId(AidRightArmReassembly);
            sink.RegisterOwnedActionId(AidScrapSpawnDoll);
            sink.RegisterOwnedActionId(AidScrapSpawnVangob);
            sink.RegisterOwnedActionId(AidScrapSpawnGobtank);
        }
    }
}
