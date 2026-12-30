using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T01susano;

/// <summary>
/// Verified ECS encounter script for The Pool of Tribute Normal ('t01susano', T674 / CFC 243).
/// Built from offline Lumina geometry, planmap.lgb / extract-terrain (Cylinder r=22 centered at (0,0)),
/// and BMR baseline cross-checked against ex1susano (T677).
/// Strictly isolated from EX1 extreme-only IDs (0x1B9C, 8236-8261, 1270).
/// </summary>
public sealed class T01susanoEncounterScript : EcsEncounterModule
{
    public const string Key = "t01susano";
    public const uint MapTerritoryId = 674u;

    // Verified Normal boss OID (distinct from EX1 0x1B9Cu).
    public const uint OidBoss = 0x1AF7u; // 6903 Susano (Normal)

    // Verified T01 Normal hazardous and hint actions (Lumina 8220-8235 plus shared 8588/9506 and Normal 9631).
    public const uint AidRasenKaikyo = 8222u;         // 3.0s, Circle 6y (Omen 150)
    public const uint AidBrightstorm = 8224u;         // 0s resolve, ER=6y stack paired with HM 62 (5.1s)
    public const uint AidSwordPressure = 8225u;       // 0s, Raidwide (ER=40)
    public const uint AidAmeNoMurakumoBurst = 8226u;  // 0s, Raidwide (ER=40)
    public const uint AidStormsplitter = 8227u;       // 5.0s, Rect 23.5x2 tankbuster
    public const uint AidUkehi = 8230u;               // 4.0s, Raidwide (ER=40)
    public const uint AidAmeNoMurakumoLine = 8588u;   // 4.0s, Rect 40.5x3 (Omen 149, shared with EX1)
    public const uint AidAmeNoMurakumoPhase = 9506u;  // 24.0s, Mitigation hint (shared, manual ownership required)
    public const uint AidLevinboltLine = 9631u;       // 3.5s, Rect 53x5 (Omen 147, Normal counterpart of EX1 8257)

    // Verified Normal stack headmarker (BMR CFC 243 baseline; zero fabricated icons/tethers/MapEffects).
    public const uint IconBrightstorm = 62u; // -> 8224 Brightstorm (5.1s)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T01susanoEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Real circular arena confirmed by planmap.lgb LVD_maprange_01 (Cylinder center=(0,0) r=22),
        // extract-terrain water_btl at (0,0,0), pushPlayerOut trench colBox (2 x 20.5) at (0,-0.794,0),
        // and ex1susano parity.
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f));
        b.Oid(OidBoss, 10, isBoss: true);

        // Explicit Lumina cast durations (fixing SimpleAoe 4.0s default bloat on 9631 and 8222).
        // Clean Omen action 8232 (Seasplitter, 3.0s, Omen 148) stays unowned for AutoHazardSensor.
        b.SimpleAoe(AidAmeNoMurakumoLine, HazardShape.Rect, 40.5f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidLevinboltLine, HazardShape.Rect, 53f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.5f);
        b.SimpleAoe(AidRasenKaikyo, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);

        // Hints (Mitigation 9506 is manually registered in SusanoOwnershipComponent).
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidSwordPressure, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidAmeNoMurakumoPhase, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAmeNoMurakumoBurst, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidUkehi, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Rect, 23.5f, 2f, actionId: AidStormsplitter, iconId: 0u, tetherId: 0u,
            isTankBuster: true, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new StackWithIconComponent(this, IconBrightstorm, AidBrightstorm, 6f, durationSec: 5.1f));
        ActivatePersistentComponent(new SusanoOwnershipComponent(this));
    }

    /// <summary>
    /// Manually registers Mitigation visual ID (9506), belt-and-suspenders Raidwide IDs,
    /// and verified T01 Normal CastType=1 shells/instant follow-ups (all strictly in 8220-8235).
    /// Clean Omen action 8232 (Seasplitter) stays unowned for AutoHazardSensor.
    /// </summary>
    private sealed class SusanoOwnershipComponent : EncounterComponent
    {
        public SusanoOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Mitigation visual ID (not auto-registered by CombatHintsComponent).
            sink.RegisterOwnedActionId(AidAmeNoMurakumoPhase);

            // Belt-and-suspenders registration for Raidwide hint IDs.
            sink.RegisterOwnedActionId(AidSwordPressure);
            sink.RegisterOwnedActionId(AidAmeNoMurakumoBurst);
            sink.RegisterOwnedActionId(AidUkehi);

            // Verified T01 Normal non-hazard cast shells and instant helpers (8220-8235 block).
            sink.RegisterOwnedActionId(8220u); // Assail instant tankbuster (0s, CT=1)
            sink.RegisterOwnedActionId(8221u); // Rasen Kaikyo boss cast shell paired with 8222 (3s)
            sink.RegisterOwnedActionId(8223u); // Yata-no-Kagami shell (0s)
            sink.RegisterOwnedActionId(8228u); // Ama-no-Iwato shell (0s)
            sink.RegisterOwnedActionId(8229u); // The Sealed Gate shell (15s)
            sink.RegisterOwnedActionId(8231u); // Ukehi follow-up instant pulse (0s, ER=40)
            sink.RegisterOwnedActionId(8233u); // Seasplitter follow-up slice (0s)
            sink.RegisterOwnedActionId(8234u); // Seasplitter follow-up slice (0s)
            sink.RegisterOwnedActionId(8235u); // Seasplitter follow-up slice (0s)
        }
    }
}
