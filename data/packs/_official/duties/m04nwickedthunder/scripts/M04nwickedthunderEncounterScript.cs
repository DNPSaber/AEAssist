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
    public const uint AidBewitchingFlightShellB = 36324u;  // Bewitching Flight boss shell variant (6s)
    public const uint AidBewitchingFlightLine = 37560u;    // No-Omen line (7s, 40x5y)
    public const uint AidShadowsSabbathShell = 39871u;     // Clone spawn shell (3s)
    public const uint AidShadowsSabbathSparkR = 39429u;    // Clone 180-deg cleave (0.7s, timeline 0x11D6/0x11D7)
    public const uint AidShadowsSabbathSparkL = 39439u;    // Clone 180-deg cleave (0.7s, timeline 0x11D8/0x11D9)

    // Stampeding Thunder (40x30y platform-cleave laser + 5 ticks + floor collapse).
    public const uint AidStampedingShell = 35334u;
    public const uint AidStampedingCast = 36150u;          // CastType=12, 40x30y, Omen 2 (7.0s)
    public const uint AidStampedingTick = 35335u;          // No-Omen resolve tick (40x30y, 5 hits)

    // Wicked Cannon / Multi-fold Blast shells & no-Omen resolves.
    public const uint AidThreefoldBlast = 37549u;
    public const uint AidThreefoldBlastB = 37552u;
    public const uint AidFourfoldBlastA = 39759u;
    public const uint AidFourfoldBlastB = 39765u;
    public const uint AidFivefoldBlastA = 39766u;
    public const uint AidFivefoldBlastB = 39767u;
    public const uint SidCannonDirection = 2970u;
    public const ushort CannonParamNorth = 723;            // 0x02D3 -> face north (PI), covers Z <= 100
    public const ushort CannonParamSouth = 724;            // 0x02D4 -> face south (0), covers Z >= 100
    public const uint AidRightRoll = 37547u;
    public const uint AidLeftRoll = 37548u;
    public const uint AidWickedCannonA = 20032u;           // No-Omen 40x10y
    public const uint AidWickedCannonB = 37550u;           // No-Omen 40x10y
    public const uint AidWickedCannonC = 37551u;           // No-Omen 40x10y
    public const uint AidWickedCannonD = 39852u;           // No-Omen 40x10y
    public const uint AidWickedCannonE = 39870u;           // No-Omen 40x10y

    // Wicked Special / Charged Cannon (5s cast -> unavoidable full-platform 40x10y raidwide pulses).
    public const uint AidChargedCannonHelper = 37102u;     // Helper telegraph action
    public const uint AidChargedCannonA = 37553u;          // CastType=1, 5s raidwide laser
    public const uint AidChargedCannonB = 37554u;          // CastType=1, 5s raidwide laser
    public const uint AidChargedCannonTick = 37555u;       // Unavoidable full-strip tick (up to 10 ticks)

    internal const ushort ModIdStampedingSplit = 1;
    internal const short ModPrioStampedingSplit = 10;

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
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidChargedCannonA, statusId: 0u, severity: 3, hintCode: "raidwide", resolveActionId: AidChargedCannonTick);
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidChargedCannonB, statusId: 0u, severity: 3, hintCode: "raidwide", resolveActionId: AidChargedCannonTick);
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidWickedJolt, statusId: 0u, severity: 4, hintCode: "tankbuster");
    }

    internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds)
    {
        SetArenaModifier(modifierId, priority, op, in bounds);
        TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, float.NaN);
        MechWorld.FlushDestroyQueue();
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
    }

    internal void ClearArenaModifierSynced(ushort modifierId)
    {
        ClearArenaModifier(modifierId);
        var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
        if (idx >= 0)
        {
            MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
            MechWorld.FlushDestroyQueue();
        }
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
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
        // Stampeding Thunder: 37547/37548 early telegraph + 40x30y cast + 5-tick hold + dynamic floor collapse.
        ActivatePersistentComponent(new StampedingThunderComponent(this));
        // Shadows' Sabbath: Wicked Replica PlayActionTimeline 4566/4568 -> 39429/39439 180-deg clone cleaves.
        ActivatePersistentComponent(new ShadowsSabbathComponent(this));
        // Multi-fold Blast (Threefold/Fourfold/Fivefold): Status 2970 ExtraParam 723 (N) / 724 (S) -> sequential 40x10y beams.
        ActivatePersistentComponent(new MultiFoldBlastComponent(this));
        // Charged Cannon + shell ownership (Wicked Bolt / Bewitching Flight).
        ActivatePersistentComponent(new CannonAndShellComponent(this));
    }

    /// <summary>
    /// Tracks Stampeding Thunder (37547/37548 telegraph, 35334 shell, 36150 40x30y cast, 35335 5-hit no-Omen beam)
    /// and dynamic floor collapse/restore via MapEffect (0x00200010 / 0x00020001 -> 10y strip; 0x00400004 / 0x00800004 -> full).
    /// </summary>
    private sealed class StampedingThunderComponent : EncounterComponent
    {
        private const float BeamLengthYalms = 40f;
        private const float BeamHalfWidthYalms = 15f;
        private const float SnapshotWindowSec = 0.35f;
        private const float HoldAfterTickSec = 1.4f;

        private bool _active;
        private bool _arenaShrunk;
        private ulong _casterId;
        private Vector2 _originXZ;
        private float _facingRad;
        private float _firstTickSec;
        private float _castEndSec;
        private int _ticksSeen;

        public StampedingThunderComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _active = false;
            _casterId = 0UL;
            _originXZ = Vector2.Zero;
            _facingRad = 0f;
            _firstTickSec = 0f;
            _castEndSec = 0f;
            _ticksSeen = 0;
            ClearFloorCollapse();
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRightRoll);
            sink.RegisterOwnedActionId(AidLeftRoll);
            sink.RegisterOwnedActionId(AidStampedingShell);
            sink.RegisterOwnedActionId(AidStampedingCast);
            sink.RegisterOwnedActionId(AidStampedingTick);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x00)
                return;
            if (mapEffect.State == 0x00200010u)
            {
                _active = false;
                ApplyFloorCollapse(isEastSafe: true);
            }
            else if (mapEffect.State == 0x00020001u)
            {
                _active = false;
                ApplyFloorCollapse(isEastSafe: false);
            }
            else if (mapEffect.State is 0x00400004u or 0x00800004u)
            {
                ClearFloorCollapse();
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidStampedingCast)
                return;
            var wasActive = _active;
            _active = true;
            _casterId = caster.EntityId;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _facingRad = cast.RotationRad;
            _castEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.0f;
            _firstTickSec = wasActive
                ? MathF.Min(_firstTickSec, nowSec + 0.25f)
                : nowSec + 0.25f;
            if (!wasActive)
                _ticksSeen = 0;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidStampedingCast)
                return;
            var isEastSafe = _originXZ.X < 100f;
            _active = false;
            ApplyFloorCollapse(isEastSafe);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidRightRoll or AidLeftRoll)
            {
                var offsetX = cast.ActionId == AidRightRoll ? -5f : 5f;
                _active = true;
                _casterId = caster.EntityId;
                _originXZ = new Vector2(caster.PosXZ.X + offsetX, caster.PosXZ.Y);
                _facingRad = cast.RotationRad;
                _firstTickSec = nowSec + 2.35f;
                _castEndSec = nowSec + 9.4f;
                _ticksSeen = 0;
                return;
            }

            if (cast.ActionId == AidStampedingCast)
            {
                var isEastSafe = _originXZ.X < 100f;
                _active = false;
                ApplyFloorCollapse(isEastSafe);
                return;
            }

            if (cast.ActionId != AidStampedingTick)
                return;

            var wasActive = _active;
            _active = true;
            _casterId = caster.EntityId;
            if (cast.HasLocation)
                _originXZ = cast.LocationXZ;
            else if (_originXZ == Vector2.Zero)
                _originXZ = caster.PosXZ;
            if (MathF.Abs(cast.RotationRad) > 1e-5f || !wasActive)
                _facingRad = cast.RotationRad;
            _ticksSeen++;
            // Hold beam through all 5 ticks until 36150 finishes and floor collapses.
            _castEndSec = MathF.Max(_castEndSec, nowSec + HoldAfterTickSec);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidStampedingCast)
            {
                _active = false;
                _ticksSeen = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _castEndSec + 1.0f)
            {
                _active = false;
                _ticksSeen = 0;
            }
            if (_arenaShrunk && (!world.Player.InCombat || (world.HasPrimaryBoss && world.PrimaryBoss.IsDead)))
            {
                ClearFloorCollapse();
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            var startSec = _ticksSeen > 0
                ? world.NowSec
                : MathF.Max(world.NowSec, _firstTickSec - SnapshotWindowSec);
            var endSec = MathF.Max(startSec + 0.1f, MathF.Max(world.NowSec + 1.5f, _castEndSec));
            sink.SubmitHazard(HazardSpec.Rect(
                originXZ: _originXZ,
                facingRad: _facingRad,
                lengthYalms: BeamLengthYalms,
                halfWidthYalms: BeamHalfWidthYalms,
                startSec: startSec,
                endSec: endSec,
                ownerEntityId: _casterId,
                id: AidStampedingCast,
                dangerWeight: 4f,
                actionId: _ticksSeen > 0 ? AidStampedingTick : AidStampedingCast));
        }

        private void ApplyFloorCollapse(bool isEastSafe)
        {
            _arenaShrunk = true;
            if (Module is M04nwickedthunderEncounterScript script)
            {
                var splitBounds = ArenaBoundsSpec.Rect(new Vector2(isEastSafe ? 115f : 85f, 100f), 5f, 20f);
                script.SetArenaModifierSynced(ModIdStampedingSplit, ModPrioStampedingSplit, ArenaModifierOp.ReplaceOuter, in splitBounds);
            }
        }

        private void ClearFloorCollapse()
        {
            _arenaShrunk = false;
            if (Module is M04nwickedthunderEncounterScript script)
                script.ClearArenaModifierSynced(ModIdStampedingSplit);
        }
    }

    /// <summary>
    /// Tracks Shadows' Sabbath Wicked Replica 180-degree cleaves via PlayActionTimeline (4566/4568 -> 39429/39439).
    /// </summary>
    private sealed class ShadowsSabbathComponent : EncounterComponent
    {
        private const float HalfPi = MathF.PI * 0.5f;
        private const float SnapshotWindowSec = 0.35f;

        private struct CloneCleave
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly CloneCleave[] _cones = new CloneCleave[8];
        private int _count;

        public ShadowsSabbathComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidShadowsSabbathShell);
            sink.RegisterOwnedActionId(AidShadowsSabbathSparkR);
            sink.RegisterOwnedActionId(AidShadowsSabbathSparkL);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (actor.DataId != OidReplica)
                return;

            int offset;
            float delay;
            switch (timelineId)
            {
                case 0x11D6: offset = -1; delay = 7.1f; break;
                case 0x11D7: offset = -1; delay = 15.2f; break;
                case 0x11D8: offset = 1; delay = 7.1f; break;
                case 0x11D9: offset = 1; delay = 15.2f; break;
                default: return;
            }

            if (_count >= _cones.Length)
                return;
            var endSec = nowSec + delay;
            var insertAt = _count;
            while (insertAt > 0 && _cones[insertAt - 1].EndSec > endSec)
            {
                _cones[insertAt] = _cones[insertAt - 1];
                insertAt--;
            }
            _cones[insertAt] = new CloneCleave
            {
                CasterId = actor.EntityId,
                ActionId = offset < 0 ? AidShadowsSabbathSparkR : AidShadowsSabbathSparkL,
                OriginXZ = actor.PosXZ,
                FacingRad = MechanicsMath.NormalizeSignedAngle(actor.FacingRad + (offset * HalfPi)),
                EndSec = endSec
            };
            _count++;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidShadowsSabbathSparkR or AidShadowsSabbathSparkL))
                return;
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 0.7f;
            for (var i = 0; i < _count; i++)
            {
                if (_cones[i].CasterId == caster.EntityId)
                {
                    _cones[i].ActionId = cast.ActionId;
                    _cones[i].OriginXZ = origin;
                    _cones[i].FacingRad = cast.RotationRad;
                    _cones[i].EndSec = endSec;
                    return;
                }
            }
            if (_count < _cones.Length)
            {
                _cones[_count++] = new CloneCleave
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    OriginXZ = origin,
                    FacingRad = cast.RotationRad,
                    EndSec = endSec
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidShadowsSabbathSparkR or AidShadowsSabbathSparkL)
                RemoveMatching(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidShadowsSabbathSparkR or AidShadowsSabbathSparkL)
                RemoveMatching(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidShadowsSabbathSparkR or AidShadowsSabbathSparkL)
                RemoveMatching(caster.EntityId, cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
        }

        public override void Update(in EncounterWorldView world)
        {
            while (_count > 0 && world.NowSec > _cones[0].EndSec + 1.5f)
                RemoveAt(0);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count <= 0)
                return;

            var waveCutoff = _cones[0].EndSec + 1.0f;
            var activeEnd = 0;
            while (activeEnd < _count && _cones[activeEnd].EndSec <= waveCutoff)
            {
                ref readonly var c = ref _cones[activeEnd];
                var endSec = MathF.Max(world.NowSec + 0.1f, c.EndSec);
                var startSec = MathF.Max(world.NowSec, endSec - SnapshotWindowSec);
                sink.SubmitHazard(HazardSpec.Cone(
                    c.OriginXZ, c.FacingRad, 60f, HalfPi, startSec, endSec,
                    ownerEntityId: c.CasterId,
                    id: c.ActionId ^ unchecked((uint)(activeEnd + 1)),
                    dangerWeight: 3f,
                    actionId: c.ActionId));
                activeEnd++;
            }

            if (activeEnd < _count)
            {
                var nextCutoff = _cones[activeEnd].EndSec + 1.0f;
                for (var i = activeEnd; i < _count && _cones[i].EndSec <= nextCutoff; i++)
                {
                    ref readonly var c = ref _cones[i];
                    var endSec = MathF.Max(world.NowSec + 0.1f, c.EndSec);
                    var startSec = MathF.Max(world.NowSec, endSec - SnapshotWindowSec);
                    sink.SubmitFutureHazard(HazardSpec.Cone(
                        c.OriginXZ, c.FacingRad, 60f, HalfPi, startSec, endSec,
                        ownerEntityId: c.CasterId,
                        id: c.ActionId ^ unchecked((uint)(i + 1)),
                        dangerWeight: 2.5f,
                        actionId: c.ActionId));
                }
            }
        }

        private void RemoveMatching(ulong casterId, Vector2 pos)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_cones[i].CasterId == casterId || Vector2.DistanceSquared(_cones[i].OriginXZ, pos) <= 4f)
                {
                    RemoveAt(i);
                    return;
                }
            }
        }

        private void RemoveAt(int idx)
        {
            _count--;
            for (var i = idx; i < _count; i++)
                _cones[i] = _cones[i + 1];
        }
    }

    /// <summary>
    /// Tracks Threefold/Fourfold/Fivefold Blast (37549/37552/39759/39765/39766/39767).
    /// Direction is telegraphed via Boss Status 2970: ExtraParam 723 (north, PI) / 724 (south, 0).
    /// Each resolve fires a 40x10y strip (halfWidth 5y): first 20032, middle 39852 (N) / 39870 (S), final 37551 (N) / 37550 (S).
    /// </summary>
    private sealed class MultiFoldBlastComponent : EncounterComponent
    {
        private const float BeamLengthYalms = 40f;
        private const float BeamHalfWidthYalms = 5f;
        private const float SnapshotWindowSec = 0.35f;
        private const float CastEndToFirstShotSec = 0.75f;
        private const float CastFinishToFirstShotSec = 0.45f;
        private const float FirstToSecondShotSec = 1.44f;
        private const float SubsequentShotIntervalSec = 1.84f;
        private const float StatusDedupeSec = 1.0f;
        private const float PopDedupeSec = 0.6f;
        private const float ShotExpiryGraceSec = 2.5f;

        private struct BlastShot
        {
            public float FacingRad;
            public float EndSec;
            public uint ActionId;
        }

        private readonly BlastShot[] _shots = new BlastShot[8];
        private int _count;
        private int _expectedCount;
        private bool _castActive;
        private ulong _casterId;
        private Vector2 _originXZ;
        private float _firstShotSec;
        private float _lastStatusSec = -100f;
        private float _lastPopSec = -100f;

        public MultiFoldBlastComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _count = 0;
            _expectedCount = 0;
            _castActive = false;
            _casterId = 0UL;
            _originXZ = Vector2.Zero;
            _firstShotSec = 0f;
            _lastStatusSec = -100f;
            _lastPopSec = -100f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidThreefoldBlast);
            sink.RegisterOwnedActionId(AidThreefoldBlastB);
            sink.RegisterOwnedActionId(AidFourfoldBlastA);
            sink.RegisterOwnedActionId(AidFourfoldBlastB);
            sink.RegisterOwnedActionId(AidFivefoldBlastA);
            sink.RegisterOwnedActionId(AidFivefoldBlastB);
            sink.RegisterOwnedActionId(AidWickedCannonA);
            sink.RegisterOwnedActionId(AidWickedCannonB);
            sink.RegisterOwnedActionId(AidWickedCannonC);
            sink.RegisterOwnedActionId(AidWickedCannonD);
            sink.RegisterOwnedActionId(AidWickedCannonE);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!TryGetShellInfo(cast.ActionId, out var expectedCount, out var defaultCastSec))
                return;

            _count = 0;
            _expectedCount = expectedCount;
            _castActive = true;
            _casterId = caster.EntityId;
            _originXZ = caster.PosXZ;
            var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + defaultCastSec;
            _firstShotSec = castEnd + CastEndToFirstShotSec;
            _lastStatusSec = -100f;
            _lastPopSec = -100f;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidCannonDirection)
                return;
            if (status.ExtraParam is not (CannonParamNorth or CannonParamSouth))
                return;
            if (actor.DataId != OidBoss && (_casterId == 0UL || actor.EntityId != _casterId))
                return;
            if (nowSec - _lastStatusSec < StatusDedupeSec)
                return;

            if (!_castActive && _count == 0)
            {
                _casterId = actor.EntityId;
                _originXZ = actor.PosXZ;
                _firstShotSec = nowSec + 9.5f;
                _expectedCount = 5;
            }

            _originXZ = actor.PosXZ;
            _lastStatusSec = nowSec;
            if (_count >= _shots.Length)
                return;

            var idx = _count;
            var isNorth = status.ExtraParam == CannonParamNorth;
            var actionId = idx == 0
                ? AidWickedCannonA
                : idx == _expectedCount - 1
                    ? (isNorth ? AidWickedCannonC : AidWickedCannonB)
                    : (isNorth ? AidWickedCannonD : AidWickedCannonE);

            _shots[_count++] = new BlastShot
            {
                FacingRad = isNorth ? MathF.PI : 0f,
                EndSec = ComputeShotEndSec(_firstShotSec, idx),
                ActionId = actionId
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!TryGetShellInfo(cast.ActionId, out _, out _))
                return;

            _castActive = false;
            _firstShotSec = nowSec + CastFinishToFirstShotSec;
            for (var i = 0; i < _count; i++)
                _shots[i].EndSec = ComputeShotEndSec(_firstShotSec, i);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (TryGetShellInfo(cast.ActionId, out _, out _))
                Reset();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!IsCannonResolveAction(cast.ActionId))
                return;
            if (nowSec - _lastPopSec < PopDedupeSec)
                return;

            if (cast.ActionId == AidWickedCannonA)
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;

            if (_count <= 0)
                return;

            _lastPopSec = nowSec;
            if (cast.ActionId is AidWickedCannonB or AidWickedCannonC)
            {
                _count = 0;
                _castActive = false;
                return;
            }

            RemoveAt(0);
            if (_count > 0)
            {
                var nextDelta = cast.ActionId == AidWickedCannonA
                    ? FirstToSecondShotSec
                    : SubsequentShotIntervalSec;
                for (var i = 0; i < _count; i++)
                    _shots[i].EndSec = nowSec + nextDelta + (i * SubsequentShotIntervalSec);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!world.Player.InCombat || (world.HasPrimaryBoss && world.PrimaryBoss.IsDead))
            {
                Reset();
                return;
            }

            if (_count > 0 && world.NowSec > _shots[0].EndSec + ShotExpiryGraceSec)
                RemoveAt(0);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count <= 0)
                return;

            ref readonly var current = ref _shots[0];
            var end0 = MathF.Max(world.NowSec + 0.1f, current.EndSec);
            var start0 = MathF.Max(world.NowSec, end0 - SnapshotWindowSec);
            sink.SubmitHazard(HazardSpec.Rect(
                _originXZ,
                current.FacingRad,
                BeamLengthYalms,
                BeamHalfWidthYalms,
                start0,
                end0,
                ownerEntityId: _casterId,
                id: AidWickedCannonA ^ 1u,
                dangerWeight: 4f,
                actionId: current.ActionId));

            if (_count > 1)
            {
                ref readonly var next = ref _shots[1];
                var end1 = MathF.Max(end0 + 0.1f, next.EndSec);
                var start1 = MathF.Max(world.NowSec, end1 - SnapshotWindowSec);
                sink.SubmitFutureHazard(HazardSpec.Rect(
                    _originXZ,
                    next.FacingRad,
                    BeamLengthYalms,
                    BeamHalfWidthYalms,
                    start1,
                    end1,
                    ownerEntityId: _casterId,
                    id: AidWickedCannonA ^ 2u,
                    dangerWeight: 3f,
                    actionId: next.ActionId));
            }
        }

        private static bool TryGetShellInfo(uint actionId, out int expectedCount, out float defaultCastSec)
        {
            switch (actionId)
            {
                case AidThreefoldBlast:
                case AidThreefoldBlastB:
                    expectedCount = 3;
                    defaultCastSec = 10.7f;
                    return true;
                case AidFourfoldBlastA:
                case AidFourfoldBlastB:
                    expectedCount = 4;
                    defaultCastSec = 13.2f;
                    return true;
                case AidFivefoldBlastA:
                case AidFivefoldBlastB:
                    expectedCount = 5;
                    defaultCastSec = 15.7f;
                    return true;
                default:
                    expectedCount = 0;
                    defaultCastSec = 0f;
                    return false;
            }
        }

        private static bool IsCannonResolveAction(uint actionId) =>
            actionId is AidWickedCannonA or AidWickedCannonB or AidWickedCannonC or AidWickedCannonD or AidWickedCannonE;

        private static float ComputeShotEndSec(float firstShotSec, int index)
        {
            if (index <= 0)
                return firstShotSec;
            return firstShotSec + FirstToSecondShotSec + ((index - 1) * SubsequentShotIntervalSec);
        }

        private void RemoveAt(int idx)
        {
            _count--;
            for (var i = idx; i < _count; i++)
                _shots[i] = _shots[i + 1];
        }
    }

    /// <summary>
    /// Owns Wicked Bolt cast shell (37570), Bewitching Flight shells (36324/36326), and Charged Cannon raidwide laser IDs
    /// (37102/37553/37554/37555 cover 100% of the shrunk 10y strip and must not emit dodgeable rects).
    /// Continuously submits Raidwide CombatHint for 37555 across all ~10 ticks so unplanned-hit tracking suppresses false positives.
    /// </summary>
    private sealed class CannonAndShellComponent : EncounterComponent
    {
        private const float ChargedCannonDurationAfterCastSec = 12f;
        private const float ChargedCannonTickExtendSec = 2.5f;
        private const float ChargedCannonMaxWindowAfterCastSec = 14f;

        private bool _chargedCannonActive;
        private ulong _chargedCannonSourceId;
        private float _chargedCannonUntilSec;
        private float _chargedCannonMaxEndSec;

        public CannonAndShellComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _chargedCannonActive = false;
            _chargedCannonSourceId = 0UL;
            _chargedCannonUntilSec = 0f;
            _chargedCannonMaxEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidWickedBoltShell);
            sink.RegisterOwnedActionId(AidBewitchingFlightShell);
            sink.RegisterOwnedActionId(AidBewitchingFlightShellB);
            sink.RegisterOwnedActionId(AidChargedCannonHelper);
            sink.RegisterOwnedActionId(AidChargedCannonA);
            sink.RegisterOwnedActionId(AidChargedCannonB);
            sink.RegisterOwnedActionId(AidChargedCannonTick);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidChargedCannonA or AidChargedCannonB))
                return;

            var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            _chargedCannonActive = true;
            _chargedCannonSourceId = caster.EntityId;
            _chargedCannonUntilSec = castEnd + ChargedCannonDurationAfterCastSec;
            _chargedCannonMaxEndSec = castEnd + ChargedCannonMaxWindowAfterCastSec;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidChargedCannonA or AidChargedCannonB))
                return;

            _chargedCannonActive = true;
            _chargedCannonSourceId = caster.EntityId;
            _chargedCannonUntilSec = nowSec + ChargedCannonDurationAfterCastSec;
            _chargedCannonMaxEndSec = nowSec + ChargedCannonMaxWindowAfterCastSec;
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidChargedCannonA or AidChargedCannonB)
                Reset();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidChargedCannonTick)
                return;

            if (!_chargedCannonActive)
            {
                _chargedCannonActive = true;
                _chargedCannonSourceId = caster.EntityId;
                _chargedCannonMaxEndSec = nowSec + ChargedCannonMaxWindowAfterCastSec;
            }
            var extended = nowSec + ChargedCannonTickExtendSec;
            _chargedCannonUntilSec = MathF.Min(_chargedCannonMaxEndSec, MathF.Max(_chargedCannonUntilSec, extended));
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_chargedCannonActive)
                return;

            if (!world.Player.InCombat || (world.HasPrimaryBoss && world.PrimaryBoss.IsDead) || world.NowSec > _chargedCannonUntilSec)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_chargedCannonActive)
                return;

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Raidwide,
                SourceEntityId = _chargedCannonSourceId,
                ActionOrStatusId = AidChargedCannonTick,
                TriggerAtSec = world.NowSec + 1f,
                Severity = 3,
                HintCode = "raidwide"
            });
        }
    }
}
