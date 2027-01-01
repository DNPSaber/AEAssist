using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T07zurvan;

/// <summary>
/// Encounter script for Containment Bay Z1T9 (t07zurvan, Territory 637, CFC 223).
/// Cross-checked against CN client Lumina action tables (7710..7744), planmap.lgb/bg.lgb terrain,
/// existing BMR CFC 223 stub, and EX7 Zurvan blacklist (ex7zurvan, Territory 638).
/// No standalone FFLogs Normal Trial Zone; no unverified runtime MapEffect/Icon/Tether IDs added.
/// </summary>
public sealed class T07zurvanEncounterScript : EcsEncounterModule
{
    public const string Key = "t07zurvan";
    public const uint MapTerritoryId = 637u;

    // Actor OIDs (preserved from BMR CFC 223; EX7 0x1930..0x1936u strictly excluded).
    public const uint OidZurvan = 0x1996u;           // 6550 Boss (Zurvan Normal)
    public const uint OidWitAdd = 0x1997u;           // 6551 Normal add (Metal Cutter / Flare)

    // Action IDs (verified in CN Lumina Normal block 7710..7744; EX7 7247..7283 and 7743 strictly excluded).
    // Clean Omen/Gaze actions 7721 (Omen=15 270deg cone), 7722 (Omen=1 r=15), 7734 (VFX=25 gaze),
    // and 7740 (Omen=129 line) are intentionally left unowned for AutoHazardSensor.
    public const uint AidFlareStar = 7711u;          // 3.6s, CT=2, r=100, er=6, Omen=39
    public const uint AidPurge = 7712u;              // 0.0s, CT=2, er=100 (P1 platform transition marker; already owned below)
    public const uint AidSoarCharge1 = 7714u;        // 4.0s, CT=8, r=100, xa=10, Omen=130
    public const uint AidSoarCharge2 = 7715u;        // 4.0s, CT=8, r=100, xa=10, Omen=130
    public const uint AidFlameHalberd = 7716u;       // 0.0s, CT=2, er=12 (resolves HM 44u)
    public const uint AidDemonicDive = 7717u;        // 0.0s, CT=2, er=7 (resolves HM 62u)
    public const uint AidCiclicleDonut = 7723u;      // 5.0s, CT=2, er=20, Omen=108 (donut)
    public const uint AidSouthernCross = 7725u;      // 3.0s, CT=2, er=6, Omen=1
    public const uint AidMeracydianMeteor = 7731u;   // 20.0s, CT=2, er=100, Omen=0 (Mitigation; manually owned)
    public const uint AidComet = 7732u;              // 2.0s, CT=2, er=4, Omen=1
    public const uint AidTyrfing = 7735u;            // 3.0s, CT=1, r=100 (TankBuster)
    public const uint AidAddFlare = 7737u;           // 0.0s, CT=2, er=5 (OidWitAdd)
    public const uint AidAddMetalCutter = 7738u;     // 0.0s, CT=3, er=30 (OidWitAdd)
    public const uint AidWaveCannonNoOmen = 7741u;   // 5.0s, CT=4, er=50, xa=10, Omen=0 (AutoHazardSensor blind spot)
    public const uint AidMetalCutter = 7744u;        // 0.0s, CT=3, er=30 (OidZurvan cleave; EX7 uses 7743u)

    // Headmarker IDs (preserved from BMR CFC 223).
    public const uint IconFlameHalberd = 44u;        // -> 7716u
    public const uint IconDemonicDiveStack = 62u;    // -> 7717u

    // Voidzone EventObj DataIds (preserved from BMR CFC 223; shared with EX7 layout).
    public const uint VoidzoneDataId1 = 2007716u;    // 8y
    public const uint VoidzoneDataId2 = 2007717u;    // 5y
    public const uint VoidzoneDataId3 = 2007718u;    // 6y

    // P1 collapsing platforms (BMR Un4Zurvan P1Platforms and T637 combat log EAnim/EState cross-checked):
    // EAnim state = (p1 << 16) | p2; crack warning 0x00040008 resolves ~5s later with collapse 0x00100020.
    // Each platform corresponds to an outer 90-degree cone sector centered on the arena origin (radius 20y, half-angle 45 deg).
    public const uint PlatformEDataId = 2007690u;    // 0x1EA28A -> cone facing +90 deg (+X)
    public const uint PlatformNDataId = 2007691u;    // 0x1EA28B -> cone facing 180 deg (-Z)
    public const uint PlatformWDataId = 2007692u;    // 0x1EA28C -> cone facing -90 deg (-X)
    public const uint EAnimPlatformCrack = 0x00040008u;
    public const uint EAnimPlatformCollapse = 0x00100020u;

    // Broken Seal towers (BMR Un4Zurvan OID.FireTower = 0x1EA2A7 = 2007719 -> South Star 7772; OID.IceTower = 0x1EA2A8 = 2007720 -> North Star 7773):
    // Status 1143 (fire sigil) soaks a FireTower; status 1144 (ice sigil) soaks an IceTower, both within the tower's 2y circle.
    public const uint FireTowerDataId = 2007719u;
    public const uint IceTowerDataId = 2007720u;
    public const uint StatusFireSigil = 1143u;
    public const uint StatusIceSigil = 1144u;

    // Verified real origin-centered circular arena (NOT a placeholder):
    // planmap.lgb LVD_maprange_01 Box (0,0,0) hw=30 hl=30, LVD_planmap_01 Cylinders centered (0,0),
    // bg.lgb SE_a2fg_col02 centered (0,0), matching ex7zurvan Circle(0,0,20f).
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 20f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T07zurvanEncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseBounds);
        b.Oid(OidZurvan, 10, isBoss: true);
        // TankBuster 7735u is registered by CombatHintsComponent; Mitigation 7731u is manually owned in ZurvanOwnershipComponent.
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidTyrfing, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Mitigation, actionId: AidMeracydianMeteor, statusId: 0u, severity: 3, hintCode: "mitigation");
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
            AidWaveCannonNoOmen,
            HazardShape.Rect,
            55.3f,
            5f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidComet,
            HazardShape.Circle,
            4f,
            0f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 2.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidSouthernCross,
            HazardShape.Circle,
            6f,
            0f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidCiclicleDonut,
            HazardShape.Donut,
            20f,
            10f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidSoarCharge1,
            HazardShape.Rect,
            20f,
            5f,
            0f,
            AoeOriginSource.SourceActor,
            isChargeRect: true,
            defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidSoarCharge2,
            HazardShape.Rect,
            20f,
            5f,
            0f,
            AoeOriginSource.SourceActor,
            isChargeRect: true,
            defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidFlareStar,
            HazardShape.Circle,
            6f,
            0f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 3.6f));

        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: VoidzoneDataId3, dropActionId: 0u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: VoidzoneDataId2, dropActionId: 0u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: VoidzoneDataId1, dropActionId: 0u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconFlameHalberd, 12f, durationSec: 5.1f, clearActionId: AidFlameHalberd));
        ActivatePersistentComponent(new StackWithIconComponent(this, IconDemonicDiveStack, AidDemonicDive, 7f, durationSec: 5.2f));
        ActivatePersistentComponent(new CleaveComponent(this, AidAddFlare, HazardShape.Circle, 5f, 0f, activeOnlyDuringCast: false, enemyOids: [OidWitAdd], originAtTarget: true));
        ActivatePersistentComponent(new CleaveComponent(this, AidAddMetalCutter, HazardShape.Cone, 35.3f, 0.785f, activeOnlyDuringCast: false, enemyOids: [OidWitAdd], originAtTarget: false));
        // Scope boss Metal Cutter (7744u) to OidZurvan so add-phase enemies do not emit fake 37.4y cones.
        var p1MetalCutter = new CleaveComponent(this, AidMetalCutter, HazardShape.Cone, 37.4f, 0.785f, activeOnlyDuringCast: false, enemyOids: [OidZurvan], originAtTarget: false);
        ActivatePersistentComponent(p1MetalCutter);
        ActivatePersistentComponent(new ZurvanPlatformComponent(this, p1MetalCutter));
        ActivatePersistentComponent(new ZurvanBrokenSealComponent(this));
        ActivatePersistentComponent(new ZurvanOwnershipComponent(this));
    }

    /// <summary>
    /// Models P1 outer platform collapse sectors: crack warning emits a 5s snapshot Cone hazard so solver steps off the dropping floor,
    /// and collapsed platforms emit persistent broken-sector Cone hazards (in the degraded tile Voidzone ID band to exempt arena mismatch noise).
    /// Also disables P1 Metal Cutter once the third platform cracks or collapses, or on AidPurge (7712), matching BMR
    /// "no more cleaves after third platform becomes unsafe" and covering phase-skip transitions.
    /// </summary>
    private sealed class ZurvanPlatformComponent : EncounterComponent
    {
        private const int PlatformCount = 3;
        private const int PlatformWIndex = 2;
        private const float PlatformWarnDurationSec = 5.0f;
        private const float SnapshotLeadSec = 0.35f;
        private const float BrokenHorizonSec = 3600f;
        private const uint BrokenHazardIdBase = 0x7100_0000u;
        private const uint WarnHazardIdBase = 0x7100_1000u;

        private readonly CleaveComponent _p1MetalCutter;
        private readonly float[] _warnUntilSec = new float[PlatformCount];
        private readonly bool[] _isBroken = new bool[PlatformCount];

        public ZurvanPlatformComponent(EncounterModule module, CleaveComponent p1MetalCutter)
            : base(module)
        {
            _p1MetalCutter = p1MetalCutter;
        }

        public override void Reset()
        {
            Array.Clear(_warnUntilSec);
            Array.Clear(_isBroken);
            _p1MetalCutter.Enabled = true;
        }

        public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
        {
            if (!TryGetPlatformIndex(actor.DataId, out var index))
                return;

            var state = ((uint)param1 << 16) | param2;
            if (state == EAnimPlatformCrack)
            {
                _warnUntilSec[index] = nowSec + PlatformWarnDurationSec;
                _isBroken[index] = false;
                if (index == PlatformWIndex)
                    _p1MetalCutter.Enabled = false;
            }
            else if (state == EAnimPlatformCollapse)
            {
                _warnUntilSec[index] = 0f;
                _isBroken[index] = true;
                if (index == PlatformWIndex)
                    _p1MetalCutter.Enabled = false;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            // Phase-skip / packet-loss safety net: direct AidPurge transition (7712u) also ends P1 Metal Cutter cleaves.
            if (cast.ActionId == AidPurge)
                _p1MetalCutter.Enabled = false;
        }

        public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec)
        {
            if (!TryGetPlatformIndex(actor.DataId, out var index))
                return;

            // Lifecycle EState (e.g. state 16 restore at P1 phase cleanup) ends warning/broken state for this platform object.
            _warnUntilSec[index] = 0f;
            _isBroken[index] = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            // Promote timed-out crack warnings to broken state so a lost collapse EAnim never drops hole coverage.
            for (var i = 0; i < PlatformCount; i++)
            {
                if (!_isBroken[i] && _warnUntilSec[i] > 0f && world.NowSec >= _warnUntilSec[i])
                {
                    _warnUntilSec[i] = 0f;
                    _isBroken[i] = true;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            const float radius = 20f;
            var halfAngle = MathF.PI * 0.25f;
            for (var i = 0; i < PlatformCount; i++)
            {
                var facing = GetPlatformFacing(i);
                if (_isBroken[i])
                {
                    sink.SubmitHazard(HazardSpec.Cone(
                        Vector2.Zero,
                        facing,
                        radius,
                        halfAngle,
                        world.NowSec,
                        world.NowSec + BrokenHorizonSec,
                        dangerWeight: 5.0f,
                        id: BrokenHazardIdBase + (uint)i,
                        actionId: AidPurge) with { BlocksKnockbackTransit = true });
                }
                else if (_warnUntilSec[i] > world.NowSec)
                {
                    var startSec = MathF.Max(world.NowSec, _warnUntilSec[i] - SnapshotLeadSec);
                    sink.SubmitHazard(HazardSpec.Cone(
                        Vector2.Zero,
                        facing,
                        radius,
                        halfAngle,
                        startSec,
                        _warnUntilSec[i],
                        dangerWeight: 1.5f,
                        id: WarnHazardIdBase + (uint)i,
                        actionId: AidPurge));
                }
            }
        }

        private static float GetPlatformFacing(int index) => index switch
        {
            0 => MathF.PI * 0.5f,
            1 => MathF.PI,
            _ => -MathF.PI * 0.5f
        };

        private static bool TryGetPlatformIndex(uint dataId, out int index)
        {
            switch (dataId)
            {
                case PlatformEDataId: index = 0; return true;
                case PlatformNDataId: index = 1; return true;
                case PlatformWDataId: index = 2; return true;
                default: index = -1; return false;
            }
        }
    }

    /// <summary>
    /// Guides local player with fire/ice sigils (1143/1144) into the matching FireTower (2007719) / IceTower (2007720) circle before star resolution.
    /// Goal radius stays inside the 2y star circle and automatically stops as soon as the sigil status is removed.
    /// </summary>
    private sealed class ZurvanBrokenSealComponent : EncounterComponent
    {
        private const float RawSoakRadiusYalms = 1.8f; // GoalSpec safe soak inset reduces this to ~1.5y inside the 2y tower circle.
        private const float GoalHorizonSec = 3.0f; // Fallback deadline horizon when sigil RemainingSec is missing or non-positive.
        private const byte DespawnedEventState = 0x04;
        private const byte PooledInactiveEventState = 0x07;

        public ZurvanBrokenSealComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var playerId = world.Player.EntityId;
            if (playerId == 0UL)
                return;

            uint towerDataId;
            uint sigilStatusId;
            if (world.HasStatus(playerId, StatusIceSigil))
            {
                towerDataId = IceTowerDataId;
                sigilStatusId = StatusIceSigil;
            }
            else if (world.HasStatus(playerId, StatusFireSigil))
            {
                towerDataId = FireTowerDataId;
                sigilStatusId = StatusFireSigil;
            }
            else
                return;

            var playerPos = world.Player.PosXZ;
            var bestPos = Vector2.Zero;
            var bestDistSq = float.MaxValue;
            var found = false;
            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var actor = ref actors[i];
                if (actor.DataId != towerDataId || actor.EntityId == 0UL)
                    continue;
                if (actor.EventState == DespawnedEventState || actor.EventState == PooledInactiveEventState)
                    continue;
                var dSq = Vector2.DistanceSquared(actor.PosXZ, playerPos);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestPos = actor.PosXZ;
                    found = true;
                }
            }

            if (!found)
                return;

            var deadlineHorizonSec = GoalHorizonSec;
            if (world.TryGetStatus(playerId, sigilStatusId, out var sigilStatus)
                && sigilStatus.RemainingSec > 0f
                && float.IsFinite(sigilStatus.RemainingSec))
            {
                deadlineHorizonSec = sigilStatus.RemainingSec;
            }

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = bestPos,
                RadiusYalms = RawSoakRadiusYalms,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 12f,
                StartSec = world.NowSec,
                EndSec = world.NowSec + deadlineHorizonSec,
                IsMandatory = true
            });
        }
    }

    /// <summary>
    /// Manually owns Mitigation hint 7731u (skipped by CombatHintsComponent.RegisterOwnedIds)
    /// plus verified Normal 7710..7739 non-hazard/transition/follow-up shell actions from CN Lumina.
    /// Auto-attack 7742u and clean Omen/Gaze actions (7721, 7722, 7734, 7740) remain unowned.
    /// </summary>
    private sealed class ZurvanOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedActionIds =
        [
            7710u, 7712u, 7713u, 7718u, 7719u, 7720u, 7724u,
            7726u, 7727u, 7728u, 7729u, 7730u,
            AidMeracydianMeteor,
            7736u, 7739u
        ];

        public ZurvanOwnershipComponent(EncounterModule module)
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
