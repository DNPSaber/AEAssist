using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T14chimera;

/// <summary>
/// Encounter script for A Relic Reborn: The Chimera (t14chimera, Territory 368 / CFC 74).
/// Verified against local Lumina Action tables (1102-1106, 1282, 1285, 1338-1339, 1342),
/// Coerthas Central Highlands r1f1 planmap.lgb (LVD_MapRange_02), and BMR CFC 74.
/// Strictly excludes unrelated/overworld/duplicate Chimera IDs (1101, 1107-1110, 1442, 1343-1344).
/// </summary>
public sealed class T14chimeraEncounterScript : EcsEncounterModule
{
    public const string Key = "t14chimera";
    public const uint MapTerritoryId = 368u;

    private const uint OidBoss = 0x6A3u;            // Dhorme Chimera

    private const uint AidRamsBreath = 1102u;       // Frontal cone (CT=3, ER=6+3.7, 2.0s, Omen=5)
    private const uint AidDragonsBreath = 1103u;    // Frontal cone (CT=3, ER=6+3.7, 2.0s, Omen=5)
    private const uint AidRamsVoice = 1104u;        // Point-blank circle (CT=5, ER=6+3.7, 3.0s, Omen=0)
    private const uint AidDragonsVoice = 1105u;     // Donut (CT=2, ER=30, inner=8, 4.5s, Omen=0)
    private const uint AidRamsKeeper = 1106u;       // Ground circle (CT=2, ER=6, 3.0s, Omen=1, TA=true)
    private const uint AidScorpionsSting = 1282u;   // Rear cone (CT=3, ER=6+3.7, 2.0s, Omen=4)
    private const uint AidRamsVoiceWide = 1285u;    // Wide raidwide cast (CT=5, ER=50, 2.5s, Omen=0)
    private const uint AidDragonsVoiceFast = 1338u; // Donut (CT=2, ER=30, inner=8, 2.0s, Omen=0)
    private const uint AidRamsKeeperFast = 1339u;   // Ground circle (CT=2, ER=6, 2.5s, Omen=1, TA=true)
    private const uint AidLionsBreath = 1342u;      // Instant frontal cone cleave (CT=3, ER=6+3.7, 0s)

    private static readonly uint[] BossOids = [OidBoss];

    private static readonly CombatHintRule[] HintRules =
    [
        new CombatHintRule
        {
            Kind = CombatHintKind.Raidwide,
            ActionId = AidRamsVoiceWide,
            StatusId = 0u,
            Severity = 3,
            HintCode = "raidwide"
        }
    ];

    // Confirmed inside r1f1 planmap.lgb LVD_MapRange_02 cylinder (532.4, -730.67) r=60.
    private static ArenaBoundsSpec CreateArenaBounds() =>
        ArenaBoundsSpec.Circle(new Vector2(535.5f, -744.3f), 24f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T14chimeraEncounterScript()
        : base(CreateArenaBounds())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(CreateArenaBounds());
        b.Oid(OidBoss, 10, isBoss: true);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit Lumina durations and origins (fixes default 4.0s on all 8 casts and
        // anchors self-origin circles/donuts/cones to SourceActor instead of CastLocation).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidRamsKeeper, HazardShape.Circle, 6f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidRamsKeeperFast, HazardShape.Circle, 6f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 2.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidDragonsVoiceFast, HazardShape.Donut, 30f, 8f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidDragonsVoice, HazardShape.Donut, 30f, 8f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 4.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidRamsVoice, HazardShape.Circle, 9.7f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidScorpionsSting, HazardShape.Cone, 9.7f, 0.785f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidRamsBreath, HazardShape.Cone, 9.7f, 1.047f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this, AidDragonsBreath, HazardShape.Cone, 9.7f, 1.047f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2.0f));

        // Scoped to Dhorme Chimera OID so orbs/adds do not emit spurious frontal cones.
        ActivatePersistentComponent(new CleaveComponent(
            this, AidLionsBreath, HazardShape.Cone, 9.7f, 1.047f, activeOnlyDuringCast: false, enemyOids: BossOids, originAtTarget: false));

        ActivatePersistentComponent(new CombatHintsComponent(this, HintRules));
    }
}
