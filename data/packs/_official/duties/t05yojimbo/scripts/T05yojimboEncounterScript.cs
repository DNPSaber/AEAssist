using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T05yojimbo;

/// <summary>
/// Encounter script for Kugane Ohashi (t05yojimbo, Territory 806, CFC 595).
/// Cross-checked against CN client Lumina action tables (14375..14410), planmap.lgb, and existing BMR CFC 595 stub.
/// No Extreme or Savage variant exists for this duty; no unverified runtime Icon/Tether/MapEffect IDs were added.
/// </summary>
public sealed class T05yojimboEncounterScript : EcsEncounterModule
{
    public const string Key = "t05yojimbo";
    public const uint MapTerritoryId = 806u;

    // Actor OIDs (existing BMR CFC 595; both forms referenced by CleaveComponent).
    public const uint OidYojimbo = 0x25FDu;
    public const uint OidGilgamesh = 0x25FFu;

    // Action IDs (verified in CN client Lumina 14375..14410; adjacent unrelated IDs 14365..14374 and 14411+ excluded).
    public const uint AidGekkoComboRaidwide = 14376u;  // 3.0s, CT=2, ER=80 raidwide
    public const uint AidBitterEnd = 14382u;           // instant, CT=3, ER=8 frontal tank cleave
    public const uint AidYukikaze = 14386u;            // 3.0s, CT=4, ER=44, XA=4, Omen=73
    public const uint AidAmeNoMurakumo = 14397u;       // 4.0s, CT=2, ER=100 raidwide
    public const uint AidElectrocute = 14400u;         // 2.0s, CT=2, ER=8, Omen=1
    public const uint AidMasamune = 14403u;            // 2.5s, CT=8, XA=8, Omen=2, targetArea=true
    public const uint AidZanmato = 14404u;             // 3.0s, CT=2, ER=80 raidwide

    // Headmarker IDs (preserved from existing BMR CFC 595; clear/resolve bindings deferred to live combat-log-v1).
    public const uint IconTinySongStack = 55u;         // 0x0037
    public const uint IconGigaJumpFlare = 87u;         // 0x0057

    // Arena lies inside planmap.lgb LVD_maprange_001 Box (100,100, hw=40, hl=40); BMR playable bridge Rect(20,20) preserved.
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T05yojimboEncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseBounds);
        b.Oid(OidYojimbo, 10, isBoss: true);
        b.Oid(OidGilgamesh, 11, isBoss: true);

        // Explicit Lumina radii and cast durations (fixes 14400 radius 5->8f and default 4.0s durations on 14403/14400/14386).
        // Clean Omen-backed actions 14378 (Omen=1), 14388 (CT=10, Omen=208), 14405 (Omen=138), and 14409 (Omen=209)
        // are intentionally left unowned for AutoHazardSensor.
        b.SimpleAoe(AidMasamune, HazardShape.Rect, 20f, 4f, 0f, AoeOriginSource.SourceActor, isCharge: true, defaultDurationSec: 2.5f);
        b.SimpleAoe(AidElectrocute, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.0f);
        b.SimpleAoe(AidYukikaze, HazardShape.Rect, 44.5f, 2f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidZanmato, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAmeNoMurakumo, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidGekkoComboRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconGigaJumpFlare, 25f, durationSec: 6f, clearActionId: 0u));
        ActivatePersistentComponent(new CleaveComponent(this, AidBitterEnd, HazardShape.Cone, 10f, 0.785f, activeOnlyDuringCast: false, enemyOids: [OidYojimbo, OidGilgamesh], originAtTarget: false));
        ActivatePersistentComponent(new StackTogetherComponent(this, IconTinySongStack, statusId: 0u, radiusYalms: 1f, durationSec: 5f, resolveActionId: 0u));
        ActivatePersistentComponent(new YojimboOwnershipComponent(this));
    }

    /// <summary>
    /// Registers verified CT=1, ER=0 non-hazard animation/transition shells in 14375..14402 from CN Lumina.
    /// </summary>
    private sealed class YojimboOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedShellActionIds =
        [
            14375u, 14377u, 14379u, 14380u, 14381u, 14383u, 14384u, 14385u,
            14390u, 14391u, 14393u, 14394u, 14395u, 14399u, 14402u
        ];

        public YojimboOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedShellActionIds.Length; i++)
                sink.RegisterOwnedActionId(OwnedShellActionIds[i]);
        }
    }
}
