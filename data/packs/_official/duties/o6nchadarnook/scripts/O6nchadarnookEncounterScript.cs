using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O6nchadarnook;

/// <summary>
/// Encounter script for Sigmascape V2.0 (o6nchadarnook, Territory 749, CFC 287).
/// Verified against 3 CN FFLogs v2 clears (Zone 20 / Enc 48 / diff=100), Lumina action tables, and planmap.lgb.
/// </summary>
public sealed class O6nchadarnookEncounterScript : EcsEncounterModule
{
    public const string Key = "o6nchadarnook";
    public const uint MapTerritoryId = 749u;

    // Actor OIDs (verified in FFLogs Y9WmVHXZ7tRpgGyD#1).
    public const uint OidGoddess = 0x21D0u;        // 8656 Goddess Chadarnook
    public const uint OidBoss = 0x21D1u;           // 8657 Demon Chadarnook
    public const uint OidHaunt = 0x21D2u;          // 8658 Haunt shadow

    // Action IDs (strictly O6N; O6S 10275-10281/10283/10286/10288/10290/10292/10294/10296-10300/10302-10304/10307-10309/10313-10318/10985-10986/10988 excluded).
    public const uint AidDemonicShear = 10282u;    // 3.0s, CT=1, tankbuster
    public const uint AidDemonicHowl = 10284u;     // 3.0s, CT=2, ER=60 raidwide
    public const uint AidDemonicSpoutA = 10293u;   // 3.0s, CT=2, ER=4, Omen=1
    public const uint AidDemonicSpoutB = 10295u;   // 3.0s, CT=2, ER=4, Omen=1
    public const uint AidFlashGaleHit = 10306u;    // instant, CT=2, ER=6 stack (HM 62)
    public const uint AidDemonicStoneFirst = 10311u; // 5.0s, CT=2, ER=3 chasing AoE first hit
    public const uint AidDemonicStoneRest = 10312u;  // instant, CT=2, ER=3 chasing AoE repeats (x4)
    public const uint AidDemonicPain = 10987u;     // 6.0s, CT=1 mitigation (must register manually)

    // Headmarker & Tether IDs (all verified in 3/3 FFLogs clears).
    public const uint IconDemonicStone = 1u;       // 0x0001 chasing AoE marker (~8.11s to 10311)
    public const uint IconFlashGale = 62u;         // 0x003E 6y stack marker (~6.11s to 10306)
    public const uint TetherPainBreak = 1u;        // 0x0001 player -> boss stretched tether
    public const uint TetherPainStart = 57u;       // 0x0039 player -> boss Demonic Pain tether
    public const uint TetherPossession = 75u;      // 0x004B boss/haunt -> painting link

    // Arena verified via planmap.lgb LVD_maprange_01 (22.5x15.5) and 3/3 FFLogs envelopes ([-22.2..21.19] x [-14.6..14.79]).
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 23f, 15f, 0f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O6nchadarnookEncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseBounds);
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidGoddess, 11, isBoss: false);
        b.Oid(OidHaunt, 12, isBoss: false);

        // Explicit Lumina cast durations (fixes previous default 4.0s inflation on 3.0s spouts).
        // Clean Omen=1 action 10984 (Featherlance, 1.0s, ER=8) is intentionally left to AutoHazardSensor.
        b.SimpleAoe(AidDemonicSpoutB, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidDemonicSpoutA, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);

        b.CombatHint(CombatHintKind.Mitigation, actionId: AidDemonicPain, statusId: 0u, severity: 3, hintCode: "mitigation");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidDemonicShear, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDemonicHowl, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new StackWithIconComponent(this, IconFlashGale, AidFlashGaleHit, 6f, durationSec: 6.3f));
        ActivatePersistentComponent(new ChasingAoeComponent(
            this, AidDemonicStoneFirst, AidDemonicStoneRest, 3f, intervalSec: 1.05f, numHits: 5,
            iconId: IconDemonicStone, tetherId: 0u, initialDelaySec: 8.1f, moveDistanceYalms: 5f,
            shape: HazardShape.Circle, param2: 0f));
        ActivatePersistentComponent(new ChadarnookOwnershipComponent(this));
    }

    /// <summary>
    /// Manually registers Mitigation visual ID 10987 (CombatHintsComponent skips Mitigation),
    /// verified non-hazard O6N cast shells/instant echoes, and tethers 1/57/75 to prevent spurious capsule walls.
    /// </summary>
    private sealed class ChadarnookOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedActionIds =
        [
            AidDemonicPain,
            10242u, 10243u, 10244u, 10245u, 10249u, 10251u, 10257u, 10269u,
            10285u, 10287u, 10289u, 10291u, 10301u, 10305u, 10310u,
            10939u, 10944u, 10982u, 10983u, 11068u
        ];

        public ChadarnookOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedActionIds.Length; i++)
                sink.RegisterOwnedActionId(OwnedActionIds[i]);
            sink.RegisterOwnedTetherId(TetherPainBreak);
            sink.RegisterOwnedTetherId(TetherPainStart);
            sink.RegisterOwnedTetherId(TetherPossession);
        }
    }
}
