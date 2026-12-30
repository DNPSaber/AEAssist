using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.TS1fa1046;

/// <summary>
/// Encounter script for The Navel (4p MSQ, t_s1fa_1046, Territory 1046, CFC 57).
/// Cross-checked against CN client Lumina actions (641..646, 650..655, 973), read-only flow.json,
/// T1046 planmap.lgb, and blacklists for 8p t07titanh (T293) and ex3titan (T296).
/// No standalone FFLogs Zone; no unverified runtime MapEffect/Icon/Tether IDs added.
/// </summary>
public sealed class TS1fa1046EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t_s1fa_1046";
    public const uint MapTerritoryId = 1046u;

    // Actor OIDs (verified in flow.json primaryBossDataId=246 and BMR CFC 57; 8p 0xF7u and EX3 0xF8u excluded).
    public const uint OidTitan = 0xF6u;             // 246 Boss (Titan Normal)
    public const uint OidGraniteGaol = 0x5A4u;      // 1444 Granite Gaol
    public const uint OidTitansHeart = 0x5E3u;      // 1507 Titan's Heart

    // Action IDs (verified in CN Lumina 641..646, 650..655, 973; t07titanh 643/1052/1360..1366 and EX3 1463..1470 excluded).
    public const uint AidRockBuster = 641u;         // 0.0s, CT=3, er=6, Omen=0 (boss frontal cleave)
    public const uint AidTumult = 642u;             // 0.0s, CT=2, er=100 (instant raidwide pulse)
    public const uint AidWeightCastShell = 644u;    // 3.0s, CT=1, r=100 (triggers 973u)
    public const uint AidGraniteGaol = 645u;        // 0.0s, CT=1, r=100 (gaol capture)
    public const uint AidBombRockTrigger = 646u;    // 0.0s, CT=1 (bomb rock spawn trigger)
    public const uint AidLandslide = 650u;          // 3.0s, CT=4, er=35, xa=6, Omen=9
    public const uint AidGeocrush = 651u;           // 4.5s, CT=2, er=27, Omen=152
    public const uint AidEarthenFury = 652u;        // 0.0s, CT=2, er=100 (Heart enrage raidwide)
    public const uint AidWeightOfTheLand = 973u;    // 3.5s, CT=2, r=100, er=6, Omen=8, ta=true

    // Verified against read-only flow.json boss_1 (Circle (0,0), r=20) inside planmap.lgb LVD_MapRange_01 (0,0, r=30).
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public TS1fa1046EncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidGraniteGaol], priority: 30, reasonCode: "granite_gaol"));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidTitansHeart], priority: 20, reasonCode: "titans_heart"));
        ActivatePersistentComponent(new HeartEnrageHintComponent(this));
        // Explicit SimpleAoeComponent durations aligned to CN Lumina (fixes legacy default 4.0s on all three).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidWeightOfTheLand,
            HazardShape.Circle,
            6f,
            0f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 3.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidLandslide,
            HazardShape.Rect,
            40f,
            3f,
            0f,
            AoeOriginSource.SourceActor,
            isChargeRect: false,
            defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidGeocrush,
            HazardShape.Circle,
            18f,
            0f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 4.5f));
        // Scope Rock Buster (641u) cleave to OidTitan so Granite Gaol / Heart do not emit fake 11.25y cones.
        ActivatePersistentComponent(new CleaveComponent(
            this,
            AidRockBuster,
            HazardShape.Cone,
            11.25f,
            1.047f,
            activeOnlyDuringCast: false,
            enemyOids: [OidTitan],
            originAtTarget: false));
        ActivatePersistentComponent(new TitanNormalOwnershipComponent(this));
    }

    /// <summary>
    /// Owns verified 4p Navel shell/instant/transition actions from CN Lumina (642, 644..646, 652..655).
    /// 8p Hard action 643u (Mountain Buster) is strictly excluded.
    /// </summary>
    private sealed class TitanNormalOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedActionIds =
        [
            AidTumult,
            AidWeightCastShell,
            AidGraniteGaol,
            AidBombRockTrigger,
            AidEarthenFury,
            653u,
            654u,
            655u
        ];

        public TitanNormalOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedActionIds.Length; i++)
                sink.RegisterOwnedActionId(OwnedActionIds[i]);
        }
    }

    /// <summary>Emits an enrage countdown hint while Titan's Heart is active.</summary>
    private sealed class HeartEnrageHintComponent(EncounterModule module) : EncounterComponent(module)
    {
        private float _enrageAtSec;

        public override void Reset() => _enrageAtSec = 0f;

        public override void Update(in EncounterWorldView world)
        {
            var alive = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == OidTitansHeart && a.IsTargetable && !a.IsDead)
                {
                    alive = true;
                    break;
                }
            }

            if (alive && _enrageAtSec <= 0f)
                _enrageAtSec = world.NowSec + 62f;
            else if (!alive)
                _enrageAtSec = 0f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_enrageAtSec <= 0f)
                return;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Raidwide,
                ActionOrStatusId = AidEarthenFury,
                TriggerAtSec = _enrageAtSec,
                Severity = 5,
                HintCode = "heart_enrage"
            });
        }
    }
}
