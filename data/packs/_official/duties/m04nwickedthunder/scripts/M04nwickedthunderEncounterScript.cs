using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M04nwickedthunder;

/// <summary>
/// Verified encounter script for AAC Light-heavyweight M4 Normal ('m04nwickedthunder', T1231 / CFC 991).
/// Built from local Lumina geometry, FFLogs v2 normal kill logs (diff=100), and community cross-checks.
/// Strictly isolated from m4s savage IDs.
/// </summary>
public sealed class M04nwickedthunderEncounterScript : EcsEncounterModule
{
    public const string Key = "m04nwickedthunder";
    public const uint MapTerritoryId = 1231u;

    // Verified M4N Boss & Replica OIDs (never m4s 0x43AA/0x43AB/0x43AC/0x43AE).
    public const uint OidBoss = 0x4263u;                   // 16995 Wicked Thunder (Normal)
    public const uint OidReplica = 0x4264u;                // 16996 Wicked Replica (Normal)

    // Verified M4N core actions.
    public const uint AidWrathOfZeus = 37575u;             // Raidwide (5s, er=60)
    public const uint AidWickedJolt = 37576u;              // Linear tankbuster (5s, 60x5y, HM 471)
    public const uint AidWickedBoltShell = 37570u;         // 5-hit party stack cast shell (4s, HM 316)
    public const uint AidWickedBoltHit = 37571u;           // 5-hit party stack resolve (er=5)
    public const uint AidSoulLeapStack = 37569u;           // Stack resolve (er=6, HM 161, retained from Lumina)
    public const uint AidLightningStorm = 37573u;          // 8-player spread (8s, er=5, HM 345)
    public const uint AidWickedFire = 37574u;              // Ground circle (3s, er=5, Omen 1)
    public const uint AidBewitchingFlightShell = 36326u;   // Bewitching Flight boss shell (6s)
    public const uint AidBewitchingFlightLine = 37560u;    // No-Omen line (7s, 40x5y)
    public const uint AidShadowsSabbathShell = 39871u;     // Clone spawn shell (3s)

    // Stampeding Thunder (40x30y platform-cleave laser + 5 ticks).
    public const uint AidStampedingShell = 35334u;
    public const uint AidStampedingCast = 36150u;          // CastType=12, 40x30y, Omen 2 (7.3s)
    public const uint AidStampedingTick = 35335u;          // No-Omen resolve tick (40x30y, 5 hits)

    // Wicked Cannon / Multi-fold Blast shells & no-Omen resolves.
    public const uint AidThreefoldBlast = 37549u;
    public const uint AidFourfoldBlastA = 39759u;
    public const uint AidFourfoldBlastB = 39765u;
    public const uint AidFivefoldBlastA = 39766u;
    public const uint AidFivefoldBlastB = 39767u;
    public const uint AidRightRoll = 37547u;
    public const uint AidLeftRoll = 37548u;
    public const uint AidWickedCannonA = 20032u;           // No-Omen 40x10y
    public const uint AidWickedCannonB = 37550u;           // No-Omen 40x10y
    public const uint AidWickedCannonC = 37551u;           // No-Omen 40x10y
    public const uint AidWickedCannonD = 39852u;           // No-Omen 40x10y
    public const uint AidWickedCannonE = 39870u;           // No-Omen 40x10y

    // Wicked Special / Charged Cannon (5s cast -> sustained 40x10y laser pulses).
    public const uint AidChargedCannonA = 37553u;          // CastType=1, 5s
    public const uint AidChargedCannonB = 37554u;          // CastType=1, 5s
    public const uint AidChargedCannonTick = 37555u;       // No-Omen 40x10y (up to 10 ticks)

    // Verified headmarkers (from FFLogs J8w2kHzAYpnBcGfC#1 & 3dQ1gtwBc7yxaNC4#5).
    public const uint IconSoulLeapStack = 161u;            // 0x00A1 (retained with 37569u)
    public const uint IconWickedBoltStack = 316u;          // 0x013C (5-hit party stack 37570/37571)
    public const uint IconLightningStormSpread = 345u;     // 0x0159 (8-player spread 37573)
    public const uint IconWickedJoltTankbuster = 471u;     // 0x01D7 (linear tankbuster 37576)

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M04nwickedthunderEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidReplica, 8, isBoss: false);
        b.SimpleAoe(AidWickedFire, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidBewitchingFlightLine, HazardShape.Rect, 40f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidWrathOfZeus, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidWickedJolt, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Lightning Storm: 8-player 5y spread with Headmarker 345 (0x0159).
        ActivatePersistentComponent(new SpreadFromCastComponent(
            this, AidLightningStorm, 5f, suppressHeadmarkerId: IconLightningStormSpread));
        // Soul Leap: retained stack component with Headmarker 161 (Lumina verified 37569u er=6).
        ActivatePersistentComponent(new StackWithIconComponent(
            this, IconSoulLeapStack, AidSoulLeapStack, 6f, durationSec: 5.4f));
        // Wicked Bolt: 5-hit party stack with Headmarker 316 (0x013C).
        ActivatePersistentComponent(new StackWithIconComponent(
            this, IconWickedBoltStack, AidWickedBoltHit, 5f, repeatCount: 5, durationSec: 9.5f));
        // Wicked Jolt: linear tankbuster (60x5y -> halfWidth 2.5y) with Headmarker 471 (0x01D7).
        ActivatePersistentComponent(new BaitAwayComponent(
            this, HazardShape.Rect, 60f, 2.5f,
            actionId: AidWickedJolt, iconId: IconWickedJoltTankbuster,
            isTankBuster: true, defaultDurationSec: 5.2f));
        // Stampeding Thunder: 40x30y cast + 5-tick no-Omen beam hold.
        ActivatePersistentComponent(new StampedingThunderComponent(this));
        // Charged Cannon + Multi-fold Blast shells & no-Omen beam ownership.
        ActivatePersistentComponent(new CannonAndShellComponent(this));
    }

    /// <summary>
    /// Tracks Stampeding Thunder (35334 shell, 36150 40x30y cast, 35335 5-hit no-Omen beam)
    /// so the 30y-wide beam stays enforced across all 5 resolve ticks with delayed snapshot StartSec.
    /// </summary>
    private sealed class StampedingThunderComponent : EncounterComponent
    {
        private const float BeamLengthYalms = 40f;
        private const float BeamHalfWidthYalms = 15f;
        private const float SnapshotWindowSec = 0.35f;
        private const float HoldAfterTickSec = 1.4f;
        private const int MaxExpectedTicks = 5;

        private bool _active;
        private ulong _casterId;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _endSec;
        private int _ticksSeen;

        public StampedingThunderComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _active = false;
            _casterId = 0UL;
            _originXZ = Vector2.Zero;
            _facingRad = 0f;
            _endSec = 0f;
            _ticksSeen = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidStampedingShell);
            sink.RegisterOwnedActionId(AidStampedingCast);
            sink.RegisterOwnedActionId(AidStampedingTick);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidStampedingCast)
                return;
            _active = true;
            _casterId = caster.EntityId;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _facingRad = cast.RotationRad;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.3f;
            _ticksSeen = 0;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidStampedingTick)
                return;
            _active = true;
            _casterId = caster.EntityId;
            if (cast.HasLocation)
                _originXZ = cast.LocationXZ;
            else if (_originXZ == Vector2.Zero)
                _originXZ = caster.PosXZ;
            if (MathF.Abs(cast.RotationRad) > 1e-5f || !_active)
                _facingRad = cast.RotationRad;
            _ticksSeen++;
            if (_ticksSeen >= MaxExpectedTicks)
                Reset();
            else
                _endSec = nowSec + HoldAfterTickSec;
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidStampedingCast)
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
            var startSec = _ticksSeen > 0
                ? world.NowSec
                : MathF.Max(world.NowSec, _endSec - SnapshotWindowSec);
            var endSec = MathF.Max(startSec + 0.1f, _endSec);
            sink.SubmitHazard(HazardSpec.Rect(
                originXZ: _originXZ,
                facingRad: _facingRad,
                lengthYalms: BeamLengthYalms,
                halfWidthYalms: BeamHalfWidthYalms,
                startSec: startSec,
                endSec: endSec,
                ownerEntityId: _casterId,
                dangerWeight: 4f,
                actionId: _ticksSeen > 0 ? AidStampedingTick : AidStampedingCast));
        }
    }

    /// <summary>
    /// Owns Wicked Bolt cast shell (37570), Bewitching Flight / Shadows Sabbath shells,
    /// Multi-fold Blast shells, and no-Omen 40x10y cannon resolves (emitting an active beam
    /// during sustained Charged Cannon ticks 37555). Does not fabricate unverified cannon-tilt MapEffects.
    /// </summary>
    private sealed class CannonAndShellComponent : EncounterComponent
    {
        private const float CannonLengthYalms = 40f;
        private const float CannonHalfWidthYalms = 5f;
        private const float HoldAfterTickSec = 1.3f;

        private bool _beamActive;
        private ulong _beamCasterId;
        private Vector2 _beamOriginXZ;
        private float _beamFacingRad;
        private float _beamEndSec;
        private uint _beamActionId;

        public CannonAndShellComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _beamActive = false;
            _beamCasterId = 0UL;
            _beamOriginXZ = Vector2.Zero;
            _beamFacingRad = 0f;
            _beamEndSec = 0f;
            _beamActionId = 0u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWickedBoltShell);
            sink.RegisterOwnedActionId(AidBewitchingFlightShell);
            sink.RegisterOwnedActionId(AidShadowsSabbathShell);
            sink.RegisterOwnedActionId(AidThreefoldBlast);
            sink.RegisterOwnedActionId(AidFourfoldBlastA);
            sink.RegisterOwnedActionId(AidFourfoldBlastB);
            sink.RegisterOwnedActionId(AidFivefoldBlastA);
            sink.RegisterOwnedActionId(AidFivefoldBlastB);
            sink.RegisterOwnedActionId(AidRightRoll);
            sink.RegisterOwnedActionId(AidLeftRoll);
            sink.RegisterOwnedActionId(AidWickedCannonA);
            sink.RegisterOwnedActionId(AidWickedCannonB);
            sink.RegisterOwnedActionId(AidWickedCannonC);
            sink.RegisterOwnedActionId(AidWickedCannonD);
            sink.RegisterOwnedActionId(AidWickedCannonE);
            sink.RegisterOwnedActionId(AidChargedCannonA);
            sink.RegisterOwnedActionId(AidChargedCannonB);
            sink.RegisterOwnedActionId(AidChargedCannonTick);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidChargedCannonTick)
                return;
            _beamActive = true;
            _beamCasterId = caster.EntityId;
            _beamOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _beamFacingRad = cast.RotationRad;
            _beamEndSec = nowSec + HoldAfterTickSec;
            _beamActionId = AidChargedCannonTick;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_beamActive && world.NowSec > _beamEndSec + 0.2f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_beamActive)
                return;
            sink.SubmitHazard(HazardSpec.Rect(
                originXZ: _beamOriginXZ,
                facingRad: _beamFacingRad,
                lengthYalms: CannonLengthYalms,
                halfWidthYalms: CannonHalfWidthYalms,
                startSec: world.NowSec,
                endSec: MathF.Max(world.NowSec + 0.1f, _beamEndSec),
                ownerEntityId: _beamCasterId,
                dangerWeight: 3f,
                actionId: _beamActionId));
        }
    }
}
