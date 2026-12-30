using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O1nalteroite;

/// <summary>
/// Encounter script for Deltascape V1.0 (o1nalteroite, Territory 691, CFC 252).
/// Verified against 3 CN FFLogs v2 clears (Zone 16 / Enc 38 / diff=100), Lumina action tables, and planmap.lgb.
/// </summary>
public sealed class O1nalteroiteEncounterScript : EcsEncounterModule
{
    public const string Key = "o1nalteroite";
    public const uint MapTerritoryId = 691u;

    public const uint OidBoss = 0x1A6Fu;                    // 6767 Alte Roite

    // Action IDs (strictly O1N + shared Downburst 7896-7898; O1S 7887-7895/7900-7902 excluded).
    public const uint AidDownburstCast = 7896u;             // 5.0s, CT=1 shell (triggers 7898 ~6.17s after begincast)
    public const uint AidDownburstCenterHit = 7897u;        // instant, CT=2, ER=5 center hit
    public const uint AidDownburstKnockbackHit = 7898u;     // instant, CT=6, ER=21 radial KB (~12.82y observed)
    public const uint AidTwinBoltCast = 9175u;              // 5.0s, CT=1 tankbuster cast shell
    public const uint AidTwinBoltHit = 9176u;               // instant, CT=6, ER=0 twin tankbuster hit (not 5y AoE)
    public const uint AidLevinboltCast = 9177u;             // 5.0s, CT=1 spread cast shell
    public const uint AidLevinboltHit = 9178u;              // instant, CT=2, ER=6 spread (~6.23s after HM 108)
    public const uint AidCharybdis = 9179u;                 // 5.0s, CT=2, ER=100 raidwide (HP to 1)
    public const uint AidRoar = 9180u;                      // 4.0s, CT=2, ER=100 raidwide
    public const uint AidBlaze = 9185u;                     // 5.0s, CT=2, ER=6 stack (~5.12s cast / 6.28s dmg after HM 62)
    public const uint AidClamp = 9186u;                     // 3.0s, CT=4, ER=9, XA=10 (9x5y rect + 20y KB)

    // Headmarker / Tether / Status IDs (all verified in 3/3 FFLogs clears).
    public const uint IconBlaze = 62u;                      // 0x003E 6y party stack (~5.12s-6.28s)
    public const uint IconLevinbolt = 108u;                 // 0x006C 6y all-8 spread (~6.23s)
    public const uint TetherTwinBolt = 21u;                 // 0x0015 Player -> Player Twin Bolt link
    public const uint SidThinIce = 911u;                    // Thin Ice sliding floor

    // Arena verified Circle(0,0,20f): planmap.lgb Cylinder r=40 + 3/3 FFLogs clears maxR=19.47..19.49, ptsBeyondR20=0.
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O1nalteroiteEncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseBounds);
        b.Oid(OidBoss, 10, isBoss: true);

        // Clamp is CT=4, ER=9, XA=10 (9x5y directional rect, 3.0s) -- fixes previous Circle 5f / 4.0s stub bug.
        // Removed phantom Circle 5f SimpleAoe on 9176 (instant CT=6 ER=0 Twin Bolt hit).
        // Clean Omen=1 action 9173 (Flame, 1.0s, ER=8) is intentionally left to AutoHazardSensor.
        b.SimpleAoe(AidClamp, HazardShape.Rect, 9f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);

        b.CombatHint(CombatHintKind.TankBuster, actionId: AidTwinBoltCast, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCharybdis, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRoar, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Raised from 5.0s to 6.5s to cover observed 5.12s cast / 6.28s damage (HM 62) and 6.23s (HM 108) windows.
        ActivatePersistentComponent(new StackWithIconComponent(this, IconBlaze, AidBlaze, 6f, durationSec: 6.5f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconLevinbolt, 6f, durationSec: 6.5f, clearActionId: AidLevinboltHit));
        ActivatePersistentComponent(new KnockbackComponent(this, AidClamp, 20f, isRadial: false, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
        ActivatePersistentComponent(new ThinIceComponent(this, SidThinIce, slideDistanceYalms: 15f, stopAtWall: true, createForbiddenZones: true));
        ActivatePersistentComponent(new DownburstKnockbackComponent(this));
        ActivatePersistentComponent(new AlteRoiteOwnershipComponent(this));
    }

    /// <summary>
    /// Tracks Downburst radial knockback from center (0,0) across the full 6.17s window from 7896 CastStarted
    /// until 7898 EventCast (observed 12.82y radial displacement, wall-clamped at r=19.5y).
    /// </summary>
    private sealed class DownburstKnockbackComponent : EncounterComponent
    {
        private const float KnockbackDistanceYalms = 13f;
        private const float DurationSec = 6.3f;

        private bool _active;
        private ulong _casterId;
        private float _startSec;
        private float _endSec;

        public DownburstKnockbackComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            _active = false;
            _casterId = 0UL;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDownburstCast);
            sink.RegisterOwnedActionId(AidDownburstKnockbackHit);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDownburstCast)
                return;
            _active = true;
            _casterId = caster.EntityId;
            _startSec = nowSec;
            _endSec = nowSec + DurationSec;
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDownburstCast)
                Reset();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDownburstKnockbackHit)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                ActionId = AidDownburstKnockbackHit,
                SourceEntityId = _casterId,
                OriginXZ = Vector2.Zero,
                DirectionRad = 0f,
                DistanceYalms = KnockbackDistanceYalms,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8,
                StopAtWall = true
            });
        }
    }

    /// <summary>
    /// Registers verified non-hazard O1N cast shells/instant hits and Twin Bolt player tether 21
    /// so AutoHazardSensor does not emit spurious 2y capsule walls or duplicate warnings.
    /// </summary>
    private sealed class AlteRoiteOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedShellActions =
        [
            AidDownburstCenterHit, AidTwinBoltHit, AidLevinboltCast,
            9174u, 9181u, 9182u, 9183u, 9184u, 9603u
        ];

        public AlteRoiteOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedShellActions.Length; i++)
                sink.RegisterOwnedActionId(OwnedShellActions[i]);
            sink.RegisterOwnedTetherId(TetherTwinBolt);
        }
    }
}
