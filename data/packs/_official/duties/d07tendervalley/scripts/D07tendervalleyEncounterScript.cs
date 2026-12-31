using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D07tendervalley;

/// <summary>
/// Encounter script for duty 'd07tendervalley' (Tender Valley, Territory 1203, CFC 834).
/// Verified against CN Lumina (T1203), planmap.lgb / bg.lgb geometry, and 3 live FFLogs v2
/// difficulty=10 clears (jdxA96tKCvQ3fw7J#9, 4rHyK7tCZkBW9Jbf#12, XnVtPjfZFvdmpYqc#8).
/// </summary>
public sealed class D07tendervalleyEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d07tendervalley";
    public const uint MapTerritoryId = 1203u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D07tendervalleyEncounterScript()
    {
        RegisterBoss(new D074GreatestSerpentOfTuralModule(), [0x4164u]);
        RegisterBoss(new D073YokHuyAttestantModule(), [0x4253u]);
        RegisterBoss(new D072AnthraciteModule(), [0x41BEu]);
        RegisterBoss(new D071BarreltenderModule(), [0x4234u]);
    }

    private sealed class D074GreatestSerpentOfTuralModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D074GreatestSerpentOfTuralModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-130f, -554f), 12f, 12f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: sgbg_x6d4_b3_gmc10.sgb collision box spans center (-130,-554) +/- 12.25;
            // live log confirms dZ=11.72 is safe while dZ=12.146 and dX=12.927 apply Bleed (3077).
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-130f, -554f), 12f, 12f));
            b.Oid(0x4164u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36748u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36745u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36756u, statusId: 0u, severity: 3, hintCode: "raidwide");
            // 36744u is the verified 4.5s cast shell preceding 36757u tankbuster resolution.
            b.CombatHint(CombatHintKind.TankBuster, actionId: 36744u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Lesser Serpent (0x41DE) directional rect (CT=12 ER=52 XA=5 -> hw=2.5, cast=7.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36750u, HazardShape.Rect, 52f, 2.5f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            // Lesser Serpent (0x41DE) self-centered circle (CT=2 ER=9, cast=7.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36749u, HazardShape.Circle, 9f, 0f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7.0f));
            // Targeted puddle AoE (CT=2 ER=6, cast=6.0s, targetArea=true).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36754u, HazardShape.Circle, 6f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f, maxCasts: 10));

            ActivatePersistentComponent(new SpreadFromIconComponent(this, 139u, 6f, durationSec: 5.1f, clearActionId: 36755u));
            ActivatePersistentComponent(new KnockbackComponent(this, 36756u, 15f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: 2013832u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 2013831u, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2013830u, dropActionId: 0u));
            ActivatePersistentComponent(new StackWithIconComponent(this, 543u, 39981u, 4f, durationSec: 4.6f));
            ActivatePersistentComponent(new StackWithIconComponent(this, 542u, 39982u, 5f, durationSec: 4.6f));
            ActivatePersistentComponent(new StackWithIconComponent(this, 62u, 39983u, 6f, durationSec: 4.6f));
            // Verified in FFLogs: icon 341u fires 5.4s before 36757u cast across all 3 clears.
            ActivatePersistentComponent(new BaitAwayComponent(
                this, HazardShape.Circle, 3f, 0f,
                actionId: 36757u, iconId: 341u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SludgePuddlePreviewAndCueOwnershipComponent(this));
        }
    }

    /// <summary>
    /// Owns the post-Labyrinth curse-clear cue (headmarker 503u) and water-serpent stack cast shells
    /// (36742/36751/36752/36753u), and projects target-centered sludge puddle previews after
    /// 39983/39982/39981u resolve until EventObj 2013830/2013831/2013832u spawns ~1.1-1.4s later.
    /// </summary>
    private sealed class SludgePuddlePreviewAndCueOwnershipComponent : EncounterComponent
    {
        public const uint IconCurseClearCue = 503u;
        public const uint AidStackShell0 = 36742u;
        public const uint AidStackShell1 = 36751u;
        public const uint AidStackShell2 = 36752u;
        public const uint AidStackShell3 = 36753u;
        public const uint AidStackResolve4 = 39981u;
        public const uint AidStackResolve5 = 39982u;
        public const uint AidStackResolve6 = 39983u;
        public const uint OidPuddle4 = 2013832u;
        public const uint OidPuddle5 = 2013831u;
        public const uint OidPuddle6 = 2013830u;

        private const int MaxSlots = 6;
        private const ushort DespawnEventState = 0x0004;
        private const float SpawnDelaySec = 1.0f;
        private const float ExpireWindowSec = 2.5f;
        private const float PreviewDurationSec = 15.0f;
        private const float HandOffDistanceSq = 2.5f * 2.5f;
        private const float DedupWindowSec = 0.5f;

        private struct PreviewSlot
        {
            public bool Active;
            public uint ActionId;
            public uint ExpectedEntityDataId;
            public ulong TargetEntityId;
            public Vector2 OriginXZ;
            public bool HasOrigin;
            public float Radius;
            public float CastAtSec;
            public float SpawnAtSec;
            public float ExpireAtSec;
        }

        private readonly PreviewSlot[] _slots = new PreviewSlot[MaxSlots];

        public SludgePuddlePreviewAndCueOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_slots);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconCurseClearCue);
            sink.RegisterOwnedActionId(AidStackShell0);
            sink.RegisterOwnedActionId(AidStackShell1);
            sink.RegisterOwnedActionId(AidStackShell2);
            sink.RegisterOwnedActionId(AidStackShell3);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            float radius;
            uint expectedDataId;
            switch (cast.ActionId)
            {
                case AidStackResolve6:
                    radius = 6f;
                    expectedDataId = OidPuddle6;
                    break;
                case AidStackResolve5:
                    radius = 5f;
                    expectedDataId = OidPuddle5;
                    break;
                case AidStackResolve4:
                    radius = 4f;
                    expectedDataId = OidPuddle4;
                    break;
                default:
                    return;
            }

            var origin = cast.HasLocation ? cast.LocationXZ : Vector2.Zero;
            var hasOrigin = cast.HasLocation && origin != Vector2.Zero;
            if (!hasOrigin && cast.TargetEntityId == 0UL)
                return;

            var slotIdx = -1;
            for (var i = 0; i < MaxSlots; i++)
            {
                if (_slots[i].Active &&
                    _slots[i].ActionId == cast.ActionId &&
                    MathF.Abs(nowSec - _slots[i].CastAtSec) < DedupWindowSec)
                {
                    slotIdx = i;
                    break;
                }
                if (slotIdx < 0 && !_slots[i].Active)
                    slotIdx = i;
            }

            if (slotIdx < 0)
            {
                slotIdx = 0;
                for (var i = 1; i < MaxSlots; i++)
                {
                    if (_slots[i].CastAtSec < _slots[slotIdx].CastAtSec)
                        slotIdx = i;
                }
            }

            _slots[slotIdx] = new PreviewSlot
            {
                Active = true,
                ActionId = cast.ActionId,
                ExpectedEntityDataId = expectedDataId,
                TargetEntityId = cast.TargetEntityId,
                OriginXZ = origin,
                HasOrigin = hasOrigin,
                Radius = radius,
                CastAtSec = nowSec,
                SpawnAtSec = nowSec + SpawnDelaySec,
                ExpireAtSec = nowSec + ExpireWindowSec
            };
        }

        public override void Update(in EncounterWorldView world)
        {
            var actors = world.Actors;
            for (var i = 0; i < MaxSlots; i++)
            {
                if (!_slots[i].Active)
                    continue;

                if (world.NowSec >= _slots[i].ExpireAtSec)
                {
                    _slots[i] = default;
                    continue;
                }

                // Never fall back to caster.PosXZ: the helper remains at the previous stack drop point.
                if (!_slots[i].HasOrigin &&
                    _slots[i].TargetEntityId != 0UL &&
                    world.TryFindActor(_slots[i].TargetEntityId, out var target))
                {
                    _slots[i].OriginXZ = target.PosXZ;
                    _slots[i].HasOrigin = true;
                }

                if (!_slots[i].HasOrigin)
                    continue;

                var expectedId = _slots[i].ExpectedEntityDataId;
                var origin = _slots[i].OriginXZ;
                for (var j = 0; j < actors.Length; j++)
                {
                    ref readonly var actor = ref actors[j];
                    if (actor.DataId != expectedId || actor.EventState == DespawnEventState)
                        continue;
                    if (Vector2.DistanceSquared(actor.PosXZ, origin) <= HandOffDistanceSq)
                    {
                        _slots[i] = default;
                        break;
                    }
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < MaxSlots; i++)
            {
                if (!_slots[i].Active || !_slots[i].HasOrigin)
                    continue;

                var startSec = MathF.Max(world.NowSec, _slots[i].SpawnAtSec);
                var endSec = _slots[i].SpawnAtSec + PreviewDurationSec;
                var id = 0xD074_0000u ^ (_slots[i].ActionId * 16777619u) ^ (uint)i;
                sink.SubmitHazard(HazardSpec.Circle(
                    _slots[i].OriginXZ,
                    _slots[i].Radius,
                    startSec,
                    endSec,
                    id: id,
                    dangerWeight: 5.0f,
                    actionId: _slots[i].ActionId) with
                {
                    BlocksKnockbackTransit = true
                });
            }
        }
    }

    private sealed class D073YokHuyAttestantModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        // Verified: planmap.lgb LVD_gimmick_03 (-130,-475.5) hw=20 hl=24 intersected with
        // FFLogs Blackened Statue (0x4254) walls at X=-147.5/-112.5 (+/-17.5y) and Z=[-494,-456.5].
        public D073YokHuyAttestantModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-130f, -475.5f), 17.5f, 24f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-130f, -475.5f), 17.5f, 24f));
            b.Oid(0x4253u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: 38540u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Yok Huy Altar (0x448D) self-centered circle (CT=2 ER=8, cast=3.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 39221u, HazardShape.Circle, 8f, 0f, 0f,
                originSource: AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            // Targeted boulder drop circle (CT=2 ER=6, cast=3.0s, targetArea=true).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 38539u, HazardShape.Circle, 6f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            // Own tether 37u (0x4254->0x4253) and emit pillar-clipped statue laser rects.
            ActivatePersistentComponent(new StatueLaserComponent(this));
        }
    }

    /// <summary>
    /// Tracks Blackened Statue (0x4254) tether 37u and emits pillar-clipped statue laser rects
    /// (39823u 12y, 39824u 22y, 39825u 35y; XA=8 -> halfWidth=4.0y).
    /// Pillars are fixed at (-125.5, -471.5) and (-135.0, -486.5); lasers keep firing ~0.07s after
    /// Untethered, so slots are only cleared on EventCast or timeout.
    /// </summary>
    private sealed class StatueLaserComponent : EncounterComponent
    {
        public const uint OidBlackenedStatue = 0x4254u;
        public const uint TetherStatueLaser = 37u;
        public const uint AidRageWaveShell = 38538u;
        public const uint AidRageWaveShort = 39823u;
        public const uint AidRageWaveMid = 39824u;
        public const uint AidRageWaveLong = 39825u;

        private const int MaxLasers = 8;
        private const float ArenaCenterX = -130f;
        private const float NorthPillarZ = -471.5f;
        private const float SouthPillarZ = -486.5f;
        private const float LaneZTolerance = 2.5f;
        private const float HalfWidthYalms = 4.0f;
        private const float ShortLengthYalms = 12f;
        private const float MidLengthYalms = 22f;
        private const float LongLengthYalms = 35f;
        private const float TetherToResolveSec = 8.15f;
        private const float ShellCastMinLeadSec = 5.7f;
        private const float ShellFinishToResolveSec = 2.15f;
        private const float HazardWarnWindowSec = 0.35f;
        private const float CleanupGraceSec = 0.6f;

        private struct LaserSlot
        {
            public bool Active;
            public ulong EntityId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public float EndSec;
        }

        private readonly LaserSlot[] _slots = new LaserSlot[MaxLasers];
        private float _lastShellEndSec;

        public StatueLaserComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_slots);
            _lastShellEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedTetherId(TetherStatueLaser);
            sink.RegisterOwnedActionId(AidRageWaveShell);
            sink.RegisterOwnedActionId(AidRageWaveShort);
            sink.RegisterOwnedActionId(AidRageWaveMid);
            sink.RegisterOwnedActionId(AidRageWaveLong);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherStatueLaser)
                return;
            if (source.DataId != OidBlackenedStatue && MathF.Abs(source.PosXZ.X - ArenaCenterX) <= 10f)
                return;

            var isEast = source.PosXZ.X > ArenaCenterX;
            var facingRad = isEast ? -MathF.PI * 0.5f : MathF.PI * 0.5f;
            var length = LongLengthYalms;
            var actionId = AidRageWaveLong;

            if (MathF.Abs(source.PosXZ.Y - NorthPillarZ) <= LaneZTolerance)
            {
                length = isEast ? ShortLengthYalms : MidLengthYalms;
                actionId = isEast ? AidRageWaveShort : AidRageWaveMid;
            }
            else if (MathF.Abs(source.PosXZ.Y - SouthPillarZ) <= LaneZTolerance)
            {
                length = isEast ? MidLengthYalms : ShortLengthYalms;
                actionId = isEast ? AidRageWaveMid : AidRageWaveShort;
            }

            var endSec = _lastShellEndSec > nowSec ? _lastShellEndSec : nowSec + TetherToResolveSec;
            var slotIdx = -1;
            for (var i = 0; i < MaxLasers; i++)
            {
                if (_slots[i].Active && _slots[i].EntityId == source.EntityId)
                {
                    slotIdx = i;
                    break;
                }
                if (slotIdx < 0 && !_slots[i].Active)
                    slotIdx = i;
            }

            if (slotIdx < 0)
                return;

            _slots[slotIdx] = new LaserSlot
            {
                Active = true,
                EntityId = source.EntityId,
                ActionId = actionId,
                OriginXZ = source.PosXZ,
                FacingRad = facingRad,
                Length = length,
                EndSec = endSec
            };
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidRageWaveShell)
                return;
            _lastShellEndSec = MathF.Max(cast.EndSec, nowSec + ShellCastMinLeadSec) + ShellFinishToResolveSec;
            SyncActiveEndSec(_lastShellEndSec);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidRageWaveShell)
                return;
            _lastShellEndSec = nowSec + ShellFinishToResolveSec;
            SyncActiveEndSec(_lastShellEndSec);
        }

        // Deliberately do not clear lasers on OnUntethered: TetherBroken fires ~0.07s before ActionEffect.

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidRageWaveShort or AidRageWaveMid or AidRageWaveLong))
                return;
            for (var i = 0; i < MaxLasers; i++)
            {
                if (_slots[i].Active && _slots[i].EntityId == caster.EntityId)
                {
                    _slots[i] = default;
                    break;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxLasers; i++)
            {
                if (_slots[i].Active && world.NowSec >= _slots[i].EndSec + CleanupGraceSec)
                    _slots[i] = default;
            }
            if (_lastShellEndSec > 0f && world.NowSec >= _lastShellEndSec + CleanupGraceSec)
                _lastShellEndSec = 0f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < MaxLasers; i++)
            {
                if (!_slots[i].Active)
                    continue;

                var startSec = MathF.Max(world.NowSec, _slots[i].EndSec - HazardWarnWindowSec);
                var endSec = MathF.Max(_slots[i].EndSec, world.NowSec + 0.1f);
                var id = (uint)(_slots[i].EntityId & 0xFFFF_FFFFUL) ^ (_slots[i].ActionId * 16777619u);
                sink.SubmitHazard(HazardSpec.Rect(
                    _slots[i].OriginXZ,
                    _slots[i].FacingRad,
                    _slots[i].Length,
                    HalfWidthYalms,
                    startSec,
                    endSec,
                    id: id,
                    dangerWeight: 6.0f,
                    actionId: _slots[i].ActionId) with
                {
                    BlinkBarrier = new BlinkBarrier(startSec, endSec)
                });
            }
        }

        private void SyncActiveEndSec(float endSec)
        {
            for (var i = 0; i < MaxLasers; i++)
            {
                if (_slots[i].Active)
                    _slots[i].EndSec = endSec;
            }
        }
    }

    private sealed class D072AnthraciteModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D072AnthraciteModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-130f, -51f), 18f, 18f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: bg.lgb x6d4_a2_flo51.mdl center=(-130,-51) hw=20.25 hl=20.3 and pipe origins at X=-148.
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-130f, -51f), 18f, 18f));
            b.Oid(0x41BEu, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 36557u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 38468u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Pipe laser rects (CT=12 ER=40 XA=6 -> hw=3.0, cast=11.5s / 8.5s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36545u, HazardShape.Rect, 40f, 3f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 11.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36551u, HazardShape.Rect, 40f, 3f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.5f));
            // Grey bomb explosions (CT=2 ER=10, targetArea=true, cast=11.5s / 8.5s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36401u, HazardShape.Circle, 10f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 11.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 36402u, HazardShape.Circle, 10f, 0f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.5f));

            ActivatePersistentComponent(new StackWithCastComponent(
                this, 36555u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 6.0f));
            // Verified in FFLogs XnVtPjfZFvdmpYqc#8: icon 311u fires simultaneously with 36553u (5.7s cast).
            ActivatePersistentComponent(new SpreadFromCastComponent(
                this, 36553u, 6f, suppressHeadmarkerId: 311u, defaultDurationSec: 6.0f));
        }
    }

    private sealed class D071BarreltenderModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D071BarreltenderModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-65f, 470f), 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Verified: bg.lgb x6d4_a1_flo50.mdl center=(-65,470) and LVD_gimmick_00 door at (-65.25,494.5).
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-65f, 470f), 24.5f, 24.5f));
            b.Oid(0x4234u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 37392u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 39242u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Prickly Left/Right cones (CT=13 ER=36, Omen 578 330deg -> halfAngle=2.88 rad, cast=7.0s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 39154u, HazardShape.Cone, 36f, 2.88f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 39155u, HazardShape.Cone, 36f, 2.88f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 7.0f));
            // Heavyweight Needles cones (CT=13 ER=36, Omen 561 50deg -> halfAngle=0.436 rad, cast=6.5s).
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 37386u, HazardShape.Cone, 36f, 0.436f, 0f,
                originSource: AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.5f));

            // Verified in FFLogs across all 3 clears: icon 161u fires simultaneously with 37391u (4.7s cast).
            ActivatePersistentComponent(new StackWithCastComponent(
                this, 37391u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f,
                suppressHeadmarkerId: 161u, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new KnockbackComponent(
                this, 37390u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        }
    }
}
