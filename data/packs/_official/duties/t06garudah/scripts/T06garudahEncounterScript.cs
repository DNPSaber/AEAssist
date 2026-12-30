using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T06garudah;

/// <summary>
/// Encounter script for The Howling Eye (Hard) (t06garudah, Territory 294, CFC 61).
/// Cross-checked against CN client Lumina action block (1379..1390), T294 planmap.lgb,
/// existing BMR CFC 61 stub, EX2 Garuda blacklist (ex2garuda, T297), and 4p story Garuda blacklist (t_r1fa_1047, T1047).
/// No standalone FFLogs Normal Trial Zone; no unverified runtime Icon/Tether/MapEffect/monolith OIDs added.
/// </summary>
public sealed class T06garudahEncounterScript : EcsEncounterModule
{
    public const string Key = "t06garudah";
    public const uint MapTerritoryId = 294u;

    // Actor OID (preserved from BMR CFC 61; EX2 0xF5u and 4p story 0xEDu/0xEEu/0x2B0u/0x622u strictly excluded).
    public const uint OidGaruda = 0xF2u;

    // Action IDs (verified contiguous CN Lumina block 1379..1390; EX2 1549..1777 and 4p story 656..667 strictly excluded).
    public const uint AidFriction = 1379u;           // 0.0s, CT=2, r=50, er=5 (instant splash)
    public const uint AidDownburst = 1380u;          // 0.0s, CT=3, er=10 (boss frontal cleave)
    public const uint AidWickedWheel = 1381u;        // 0.0s, CT=5, er=7 (instant PBAoE)
    public const uint AidSlipstream = 1382u;         // 2.5s, CT=3, er=10, Omen=0 (frontal stun cone)
    public const uint AidMistralSongCone = 1383u;    // 3.0s, CT=3, er=30, Omen=0 (LoS directional variant)
    public const uint AidMistralShriek = 1384u;      // 3.0s, CT=5, er=23, Omen=0 (LoS radial)
    public const uint AidAerialBlast = 1385u;        // 4.0s, CT=6, er=50 (Raidwide)
    public const uint AidGreatWhirlwind = 1386u;     // 3.0s, CT=2, r=100, er=8, Omen=23
    public const uint AidEyeOfTheStorm = 1387u;      // 3.0s, CT=2, er=25, Omen=22 (donut)
    public const uint AidFeatherlance = 1388u;       // 0.0s, CT=2, er=8 (plume detonation)
    public const uint AidThermalTumult = 1389u;      // 0.0s, CT=2, er=6 (plume splash)
    public const uint AidMistralSongRadial = 1390u;  // 3.0s, CT=5, er=30, Omen=0 (LoS radial)

    // Verified against planmap.lgb LVD_maprange_01 Cylinder center=(0.04, -0.31), r=24.9
    // and matching ex2garuda Circle(0,0,22f) (2.9y inset from cliff rim).
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 22f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T06garudahEncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseBounds);
        b.Oid(OidGaruda, 10, isBoss: true);
        // Raidwide 1385u is registered in OwnedActionIds by CombatHintsComponent.
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAerialBlast, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit SimpleAoeComponent fixes legacy b.SimpleAoe default 4.0s durations (Lumina castSec verified).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidEyeOfTheStorm,
            HazardShape.Donut,
            25f,
            12f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidGreatWhirlwind,
            HazardShape.Circle,
            8f,
            0f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 3.0f));
        // Slipstream (1382u): Lumina cast=2.5s, CT=3 frontal cone (SourceActor origin).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidSlipstream,
            HazardShape.Cone,
            11.7f,
            0.785f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 2.5f));

        // Explicit 3.0s LoS durations (fixes legacy default 7.0s bloat); monolith DataIds deferred to live log.
        ActivatePersistentComponent(new LineOfSightAoeComponent(this, AidMistralSongRadial, 31.7f, [], mode: LineOfSightMode.Radial, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new LineOfSightAoeComponent(this, AidMistralSongCone, 31.7f, [], mode: LineOfSightMode.Radial, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new LineOfSightAoeComponent(this, AidMistralShriek, 24.7f, [], mode: LineOfSightMode.Radial, defaultDurationSec: 3.0f));

        // Scope Downburst (1380u) to OidGaruda so adds/plumes do not emit fake 11.7y cones.
        ActivatePersistentComponent(new CleaveComponent(
            this,
            AidDownburst,
            HazardShape.Cone,
            11.7f,
            1.047f,
            activeOnlyDuringCast: false,
            enemyOids: [OidGaruda],
            originAtTarget: false));
        ActivatePersistentComponent(new GarudaOwnershipComponent(this));
    }

    /// <summary>
    /// Owns verified instant Garuda (Hard) actions (1379, 1381, 1388, 1389) from CN Lumina block 1379..1390.
    /// </summary>
    private sealed class GarudaOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedActionIds =
        [
            AidFriction,
            AidWickedWheel,
            AidFeatherlance,
            AidThermalTumult
        ];

        public GarudaOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedActionIds.Length; i++)
                sink.RegisterOwnedActionId(OwnedActionIds[i]);
        }
    }
}
