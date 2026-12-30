using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A7nquickthinx;

/// <summary>
/// Encounter script for Alexander - The Arm of the Son (a7nquickthinx, Territory 522, CFC 138).
/// Cross-checked against 3 live FFLogs v2 Normal kills (Zone 9 Enc 24 diff=100: AWwL9YCvhMj1DdQX#19,
/// VzW7axdH1BM4ARnc#9, h8dAfPxpGv3Z7TkF#3), CN client Lumina tables, planmap.lgb,
/// and A7S blacklist (Zone 10 Enc 28: HYyLrMxFCja9D2Q6#14).
/// No unverified runtime TetherId or MapEffect IDs are added.
/// </summary>
public sealed class A7nquickthinxEncounterScript : EcsEncounterModule
{
    public const string Key = "a7nquickthinx";
    public const uint MapTerritoryId = 522u;

    // Actor OIDs (verified in all 3 A7N FFLogs kills; A7S 0x15BC..0x15C7 strictly excluded).
    public const uint OidQuickthinx = 0x1505u;       // 5381 Boss
    public const uint OidVangob = 0x1506u;           // 5382 Lumbertype Magitek Vangob G-III
    public const uint OidShanoa = 0x1507u;           // 5383 Shanoa
    public const uint OidTrueHeart = 0x1508u;        // 5384 True Heart
    public const uint OidPanzerDoll = 0x150Au;       // 5386 Panzer Doll
    public const uint OidSturmDoll = 0x150Bu;        // 5387 Sturm Doll
    public const uint OidPadlock = 0x150Du;          // 5389 Padlock

    // Action IDs (verified in A7N FFLogs kills and CN Lumina; A7S-only IDs strictly excluded).
    public const uint AidUplanderDoom = 3821u;       // 2.0s, CT=1, r=15, er=0 (TankBuster cast)
    public const uint AidZoomdoom = 5566u;           // 3.0s, CT=2, r=0, er=6, Omen=0
    public const uint AidFlashthoom = 5567u;         // 0.0s, CT=2, r=100, er=6, Omen=0 (resolves HM 41u)
    public const uint AidGobbieGrab = 5568u;         // 0.0s, CT=2, er=6 (jail capture)
    public const uint AidGobbieLob = 5569u;          // 0.0s, CT=6, er=0 (jail toss)
    public const uint AidPerfectLanding = 5570u;     // 0.0s, CT=1, er=0 (boss jump landing)
    public const uint AidUndyingAffection = 5612u;   // 3.0s, CT=1, r=100 (Shanoa spawns True Heart)
    public const uint AidPunishment = 5613u;         // 3.0s, CT=2, r=100, er=8, Omen=110 (BMR stub)
    public const uint AidSizzlebeam = 5614u;         // 2.0s, CT=4, r=100, er=60, xa=6, Omen=0 (HM 24u)
    public const uint AidSizzlespark = 5615u;        // 4.0s, CT=2, er=80, Omen=0 (Raidwide)
    public const uint AidUplanderDoomFollowup = 5616u; // 0.0s, CT=1, r=15, er=0 (multi-hit TB follow-up)
    public const uint AidCermetDrill = 5812u;        // 0.0s, CT=4, er=6, xa=5, Omen=0 (Vangob cleave)
    public const uint AidPanzerfaust = 5813u;        // 0.0s, CT=1, r=50, er=0 (Panzer Doll hit)
    public const uint AidWeightOfTheWorld = 5814u;   // 0.0s, CT=1, r=100, er=0 (instant arena hit)
    public const uint AidKugelblitz = 5815u;         // 4.0s, CT=2, er=100, Omen=0 (Sturm Doll interruptible)

    // Headmarker IDs (verified in all 3 A7N FFLogs kills; A7S HM 25u excluded).
    public const uint IconSizzlebeam = 24u;          // 0x18 -> 5614u (5.41-5.93s after marker)
    public const uint IconFlashthoom = 41u;          // 0x29 -> 5567u (9.21-9.77s after marker)

    // Status IDs (verified in all 3 A7N FFLogs kills and CN Lumina).
    public const uint StatusPyretic = 1049u;         // Pyretic: damage on any movement/action

    // Verified against planmap.lgb LVD_Gimmick_Boss_nh (jail corners at +-23.2, hw=6.9 -> 30.1, outer walls +-29.7)
    // and 3-kill FFLogs player bounds X[-26.78, 26.99], Z[-25.09, 27.48].
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 29.5f, 29.5f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A7nquickthinxEncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseBounds);
        b.Oid(OidQuickthinx, 10, isBoss: true);
        // Interrupt, Raidwide, and TankBuster are registered in OwnedActionIds by CombatHintsComponent.
        b.CombatHint(CombatHintKind.Interrupt, actionId: AidKugelblitz, statusId: 0u, severity: 4, hintCode: "interrupt");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidSizzlespark, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidUplanderDoom, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit SimpleAoeComponent fixes legacy b.SimpleAoe default 4.0s duration (Lumina castSec = 3.0s for both).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidPunishment,
            HazardShape.Circle,
            8f,
            0f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidZoomdoom,
            HazardShape.Circle,
            6f,
            0f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new CleaveComponent(
            this,
            AidCermetDrill,
            HazardShape.Rect,
            8.1f,
            2.5f,
            activeOnlyDuringCast: false,
            enemyOids: [OidVangob],
            originAtTarget: false));
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this,
            IconFlashthoom,
            6f,
            durationSec: 9.3f,
            clearActionId: AidFlashthoom));
        // FFLogs 3-kill timing: HM 24 -> cast 5614 takes 5.41-5.93s; default 5.0f expired early.
        ActivatePersistentComponent(new BaitAwayComponent(
            this,
            HazardShape.Rect,
            64f,
            3f,
            actionId: AidSizzlebeam,
            iconId: IconSizzlebeam,
            tetherId: 0u,
            isTankBuster: false,
            defaultDurationSec: 6.0f));
        ActivatePersistentComponent(new StayMoveComponent(this, pyreticStatusId: StatusPyretic));
        ActivatePersistentComponent(new A7nOwnershipComponent(this));
    }

    /// <summary>
    /// Owns verified A7N instant/transition/non-AoE actions observed in FFLogs v2 and CN Lumina.
    /// Generic auto-attacks (871, 5565, 5933) remain unowned.
    /// </summary>
    private sealed class A7nOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedActionIds =
        [
            AidGobbieGrab,
            AidGobbieLob,
            AidPerfectLanding,
            AidUndyingAffection,
            AidUplanderDoomFollowup,
            AidPanzerfaust,
            AidWeightOfTheWorld
        ];

        public A7nOwnershipComponent(EncounterModule module)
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
