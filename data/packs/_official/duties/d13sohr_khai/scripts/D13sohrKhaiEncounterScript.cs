using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D13sohrKhai;

/// <summary>
/// Encounter script for Sohr Khai (CFC 171, Territory 1112).
/// Verified against BossModReborn Heavensward/Dungeon/D13SohrKhai/*.cs.
/// </summary>
public sealed class D13sohrKhaiEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d13sohr_khai";
    public const uint MapTerritoryId = 1112u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D13sohrKhaiEncounterScript()
    {
        RegisterBoss(new D130CloudGardenerModule(), [0x1604u]);
        RegisterBoss(new D131ChieftainMoglinModule(), [0x15FBu]);
        RegisterBoss(new D130KargasModule(), [0x160Eu]);
        RegisterBoss(new D132PoqhirajModule(), [0x155Cu]);
        RegisterBoss(new D130BlizzardDragonModule(), [0x1612u, 0x1611u]);
        RegisterBoss(new D133HraesvelgrModule(), [0x3D17u]);
    }

    private sealed class D130CloudGardenerModule : EncounterModule
    {
        // Verified against planmap.lgb LVD_maprange_01 (6235786, 6387109, 6387110) and flow.json section 1;
        // south edge clamped to Z=-138.0 (strictly north of Boss 1 D131ChieftainMoglin arena max Z=-138.51).
        private static readonly ArenaBoundsSpec Section1Bounds =
            ArenaBoundsSpec.Rect(new Vector2(-407.95f, 19.83f), 29.89f, 157.83f, 0f);

        public D130CloudGardenerModule()
            : base(Section1Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D13SohrKhai/D0130CloudGardener.cs
            // BMR CalculateModuleAIHints assigns equal priority (0) to all trash targets.
            ActivatePersistentComponent(new SanctuarySkipperVenomComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6236u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6237u, HazardShape.Rect, 18f, 2f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4700u, HazardShape.Cone, 9f, 2.3561945f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
        }

        /// <summary>Instant 120-degree cone cleave from Sanctuary Skipper (OID 0x1609) on its target.</summary>
        private sealed class SanctuarySkipperVenomComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint SkipperDataId = 0x1609u;
            private const uint VenomActionId = 1911u;
            private const float RangeYalms = 10.9f;
            private const float HalfAngleRad = 1.0471976f;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(VenomActionId);

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var actor = ref actors[i];
                    if (actor.DataId != SkipperDataId || actor.IsDead || !actor.IsHostile || !actor.IsTargetable)
                        continue;

                    var targetId = actor.TargetId;
                    if (targetId == 0UL || targetId == selfId)
                        continue;
                    if (!world.TryFindActor(targetId, out var target) || target.IsDead)
                        continue;

                    var facing = MechanicsMath.FacingBetween(actor.PosXZ, target.PosXZ);
                    var id = VenomActionId ^ unchecked((uint)actor.EntityId);
                    sink.SubmitHazard(HazardSpec.Cone(
                        actor.PosXZ, facing, RangeYalms, HalfAngleRad,
                        world.NowSec, world.NowSec + 1.5f,
                        ownerEntityId: actor.EntityId, id: id, actionId: VenomActionId));
                }
            }
        }
    }

    private sealed class D131ChieftainMoglinModule : EncounterModule
    {
        private const uint InvincibilityStatusId = 325u;
        private const uint OffBalanceStatusId = 1064u;
        private const uint DemoniacalMogcaneOid = 0x1603u;
        private const uint CaptainMogsunOid = 0x15FCu;
        private const uint PomguardPomchopperOid = 0x15FDu;
        private const uint PomguardPomflufferOid = 0x15FEu;
        private const uint PomguardPompiercerOid = 0x15FFu;
        private const uint PomguardPomfryerOid = 0x1600u;
        private const uint PomguardPomcrierOid = 0x1601u;
        private const uint PomguardPompincherOid = 0x1602u;

        public D131ChieftainMoglinModule()
            : base(BuildArenaBounds())
        {
            RegisterComponents();
        }

        private static ArenaBoundsSpec BuildArenaBounds()
        {
            Span<ArenaCutout> cutouts = stackalloc ArenaCutout[2];
            cutouts[0] = ArenaCutout.Rect(new Vector2(-400f, -138f), 20f, 1.05f);
            cutouts[1] = ArenaCutout.Rect(new Vector2(-400f, -178f), 20f, 0.8f);
            return ArenaBoundsSpec.CustomMultiDiff(new Vector2(-400f, -158.04f), 19.5f * 1.0013723f, 0f, cutouts);
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D13SohrKhai/D131ChieftainMoglin.cs
            var pomPraise = ActivatePersistentComponent(new PomPraiseComponent(this));
            ActivatePersistentComponent(new MoglinTargetPriorityComponent(this, pomPraise));
            ActivatePersistentComponent(new PomBomComponent(this));
            ActivatePersistentComponent(new ThousandKuponzeChargeComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4425u, HazardShape.Circle, 6.9f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4428u, HazardShape.Circle, 20.9f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4429u, HazardShape.Cone, 20.9f, 0.7853982f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 6020u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private static bool IsSmallMoogle(uint dataId) =>
            dataId is CaptainMogsunOid or PomguardPomflufferOid or PomguardPomfryerOid or
                PomguardPompincherOid or PomguardPomchopperOid or PomguardPompiercerOid or PomguardPomcrierOid;

        /// <summary>Cross AoE spawned by Demoniacal Mogcane and cleared on Pom Bom (6212) event cast.</summary>
        private sealed class PomBomComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint PomBomActionId = 6212u;
            private bool _active;
            private ulong _sourceId;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _sourceId = 0UL;
                _originXZ = Vector2.Zero;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(PomBomActionId);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != DemoniacalMogcaneOid)
                    return;
                _active = true;
                _sourceId = actor.EntityId;
                _originXZ = actor.PosXZ;
                _endSec = nowSec + 6.3f;
                _startSec = MathF.Max(nowSec, _endSec - 0.35f);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == PomBomActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitHazard(HazardSpec.Cross(
                    _originXZ, 0f, 40.5f, 2f,
                    _startSec, _endSec, ownerEntityId: _sourceId, id: PomBomActionId, actionId: PomBomActionId));
            }
        }

        /// <summary>Conditional boss cleave active at pull and after Demoniacal Mogcane (6017) until 6019 fires.</summary>
        private sealed class ThousandKuponzeChargeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint DemoniacalMogcaneCastId = 6017u;
            private const uint CleaveActionId = 6019u;
            private const float RangeYalms = 9.8f;
            private const float HalfAngleRad = 1.0471976f;

            private bool _active = true;

            public override void Reset() => _active = true;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(CleaveActionId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == DemoniacalMogcaneCastId)
                    _active = true;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == CleaveActionId)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || !world.HasPrimaryBoss || world.PrimaryBoss.IsDead)
                    return;

                var boss = world.PrimaryBoss;
                var targetId = boss.TargetId;
                var endSec = world.NowSec + 1.5f;
                if (targetId != world.Player.EntityId)
                {
                    var facing = targetId != 0UL && world.TryFindActor(targetId, out var target)
                        ? MechanicsMath.FacingBetween(boss.PosXZ, target.PosXZ)
                        : boss.FacingRad;
                    sink.SubmitHazard(HazardSpec.Cone(
                        boss.PosXZ, facing, RangeYalms, HalfAngleRad,
                        world.NowSec, endSec, ownerEntityId: boss.EntityId, id: CleaveActionId, actionId: CleaveActionId));
                }
                else
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.TankBuster,
                        SourceEntityId = boss.EntityId,
                        TargetEntityId = targetId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty,
                        ActionOrStatusId = CleaveActionId,
                        TriggerAtSec = endSec,
                        Severity = 4,
                        HintCode = "thousand_kuponze_charge"
                    });
                }
            }
        }

        /// <summary>Tracks Pom Praise (6016) circles and flags off-balance moogles inside them for priority knockback.</summary>
        private sealed class PomPraiseComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint PomPraiseVisualId = 6015u;
            private const uint PomPraiseId = 6016u;
            private const float CircleRadiusYalms = 4.9f;
            private const float CircleRadiusSq = CircleRadiusYalms * CircleRadiusYalms;

            private readonly Vector2[] _positions = new Vector2[12];
            private int _posCount;
            private readonly ulong[] _relevantIds = new ulong[16];
            private readonly uint[] _relevantDataIds = new uint[16];
            private int _relevantCount;

            public bool HasRelevantMoogles => _relevantCount > 0;

            public override void Reset()
            {
                Array.Clear(_positions, 0, _posCount);
                Array.Clear(_relevantIds, 0, _relevantCount);
                Array.Clear(_relevantDataIds, 0, _relevantCount);
                _posCount = 0;
                _relevantCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(PomPraiseId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != PomPraiseId || _posCount >= _positions.Length)
                    return;
                _positions[_posCount++] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != PomPraiseVisualId)
                    return;
                _posCount = 0;
                _relevantCount = 0;
            }

            public override void Update(in EncounterWorldView world)
            {
                _relevantCount = 0;
                if (_posCount == 0)
                    return;

                var actors = world.Actors;
                for (var i = 0; i < actors.Length && _relevantCount < _relevantIds.Length; i++)
                {
                    ref readonly var actor = ref actors[i];
                    if (actor.IsDead || !IsSmallMoogle(actor.DataId))
                        continue;
                    if (!world.HasStatus(actor.EntityId, OffBalanceStatusId))
                        continue;

                    for (var j = 0; j < _posCount; j++)
                    {
                        if (Vector2.DistanceSquared(actor.PosXZ, _positions[j]) <= CircleRadiusSq)
                        {
                            _relevantIds[_relevantCount] = actor.EntityId;
                            _relevantDataIds[_relevantCount] = actor.DataId;
                            _relevantCount++;
                            break;
                        }
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_relevantCount == 0)
                    return;

                for (var i = 0; i < _relevantCount; i++)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = _relevantIds[i],
                        DataId = _relevantDataIds[i],
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 3,
                        ReasonCode = "pom_praise_push"
                    });
                }

                for (var j = 0; j < _posCount; j++)
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = PomPraiseId ^ (uint)(j + 1),
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = _positions[j],
                        RadiusYalms = CircleRadiusYalms,
                        Label = "POM"
                    });
                }
            }
        }

        /// <summary>Matches BMR CalculateModuleAIHints: prioritize Captain Mogsun (2) then other Pomguard adds (1).</summary>
        private sealed class MoglinTargetPriorityComponent(EncounterModule module, PomPraiseComponent pomPraise) : EncounterComponent(module)
        {
            private readonly PomPraiseComponent _pomPraise = pomPraise;

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_pomPraise.HasRelevantMoogles)
                    return;

                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var actor = ref actors[i];
                    if (actor.IsDead || !actor.IsTargetable || !actor.IsHostile)
                        continue;
                    if (world.HasStatus(actor.EntityId, InvincibilityStatusId))
                        continue;

                    var priority = actor.DataId switch
                    {
                        CaptainMogsunOid => 2,
                        PomguardPomflufferOid or PomguardPomfryerOid or PomguardPomcrierOid or
                            PomguardPompincherOid or PomguardPompiercerOid or PomguardPomchopperOid => 1,
                        _ => 0
                    };

                    if (priority <= 0)
                        continue;

                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = actor.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = priority,
                        ReasonCode = priority == 2 ? "mogsun" : "pomguard"
                    });
                }
            }
        }
    }

    private sealed class D130KargasModule : EncounterModule
    {
        // Verified against planmap.lgb LVD_maprange_01 (6235788, 6387113, 6387114) and flow.json section 2;
        // south edge Z=152.83 (28.9y strictly north of Boss 2 D132Poqhiraj arena max Z=123.92).
        private static readonly ArenaBoundsSpec Section2Bounds =
            ArenaBoundsSpec.Rect(new Vector2(394.82f, 325.64f), 26.30f, 172.81f, 0f);

        public D130KargasModule()
            : base(Section2Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D13SohrKhai/D0130Kargas.cs
            // BMR CalculateModuleAIHints assigns equal priority (0) to all trash targets.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 2478u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 6107u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class D132PoqhirajModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(400f, 104.166f);
        private const uint PrayerWallOid = 0x155Eu;
        private const uint DarkCloudOid = 0x155Du;
        private const uint GallopKbActionId = 5823u;
        private const float WallZStart = 89.161f;
        private const float WallZStep = 10f;
        private const float WestSafeWallX = 395.5f;
        private const float EastSafeWallX = 404.5f;

        public D132PoqhirajModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 4.5f, 19.75f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D13SohrKhai/D132Poqhiraj.cs
            var walls = ActivatePersistentComponent(new ArenaChangesComponent(this));
            ActivatePersistentComponent(new GallopKbComponent(this, walls));
            ActivatePersistentComponent(new BurningBrightComponent(this));
            ActivatePersistentComponent(new CloudCallComponent(this));
            ActivatePersistentComponent(new LightningBoltComponent(this));
            ActivatePersistentComponent(new RearHoofComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6240u, HazardShape.Circle, 25f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 5778u, HazardShape.Rect, 40.5f, 1f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.9f));
        }

        /// <summary>Tracks which of the 8 arena walls remain intact after EAnim 0x00100020 collapses.</summary>
        private sealed class ArenaChangesComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint WallBreakAnimState = 0x00100020u;
            private readonly bool[] _intact = new bool[8];

            public int IntactCount
            {
                get
                {
                    var count = 0;
                    for (var i = 0; i < 8; i++)
                    {
                        if (_intact[i])
                            count++;
                    }
                    return count;
                }
            }

            public bool IsIntact(int index) => (uint)index < 8u && _intact[index];

            public static float GetWallCenterZ(int index) => WallZStart + ((index & 3) * WallZStep);

            public override void OnActivated() => Reset();

            public override void Reset()
            {
                for (var i = 0; i < 8; i++)
                    _intact[i] = true;
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (state != WallBreakAnimState)
                    return;

                var idx = actor.DataId switch
                {
                    0x1EA07Au => 0, // WallHelperNW1
                    0x1EA07Bu => 1, // WallHelperNW2
                    0x1EA07Cu => 2, // WallHelperSW1
                    0x1EA07Du => 3, // WallHelperSW2
                    0x1EA076u => 4, // WallHelperNE1
                    0x1EA077u => 5, // WallHelperNE2
                    0x1EA078u => 6, // WallHelperSE1
                    0x1EA079u => 7, // WallHelperSE2
                    _ => -1
                };
                if (idx >= 0)
                    _intact[idx] = false;
            }
        }

        /// <summary>Combines BMR GallopKB (directional KB 30) and GallopKBHint (safe-wall lanes vs broken gaps).</summary>
        private sealed class GallopKbComponent(EncounterModule module, ArenaChangesComponent walls) : EncounterComponent(module)
        {
            private readonly ArenaChangesComponent _walls = walls;
            private bool _active;
            private ulong _casterId;
            private Vector2 _originXZ;
            private float _dirRad;
            private float _startSec;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(GallopKbActionId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != GallopKbActionId)
                    return;
                _active = true;
                _casterId = caster.EntityId;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _dirRad = cast.RotationRad;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.9f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == GallopKbActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.15f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var intactCount = _walls.IntactCount;
                var safeWalls = default(SafeWallSegmentBuffer8);
                byte safeWallCount = 0;
                for (var i = 0; i < 8; i++)
                {
                    if (!_walls.IsIntact(i))
                        continue;
                    var wx = i < 4 ? WestSafeWallX : EastSafeWallX;
                    var wz = ArenaChangesComponent.GetWallCenterZ(i);
                    safeWalls[safeWallCount++] = new SafeWallSegment(new Vector2(wx, wz - 4.5f), new Vector2(wx, wz + 4.5f));
                }

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DirectionRad = _dirRad,
                    DistanceYalms = 30f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = false,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8,
                    SafeWalls = safeWalls,
                    SafeWallCount = safeWallCount
                });

                if (intactCount is 0 or 8)
                    return;

                var pushDir = MechanicsMath.DirectionFromFacing(_dirRad);
                if (MathF.Abs(pushDir.X) <= 0.25f)
                    return;

                var isWest = pushDir.X < 0f;
                var startIdx = isWest ? 0 : 4;
                var endIdx = startIdx + 4;
                var safeSpotX = isWest ? WestSafeWallX + 1.75f : EastSafeWallX - 1.75f;
                var playerPos = world.Player.PosXZ;
                var bestDistSq = float.MaxValue;
                var bestWallZ = 0f;
                var foundSafeWall = false;

                for (var i = startIdx; i < endIdx; i++)
                {
                    var wallZ = ArenaChangesComponent.GetWallCenterZ(i);
                    if (_walls.IsIntact(i))
                    {
                        var wallSpot = new Vector2(safeSpotX, wallZ);
                        var dSq = Vector2.DistanceSquared(playerPos, wallSpot);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestWallZ = wallZ;
                            foundSafeWall = true;
                        }

                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = GallopKbActionId ^ (uint)(0x100 + i),
                            Kind = RadarMarkerKind.CircleRing,
                            PosXZ = wallSpot,
                            RadiusYalms = 2.5f,
                            Label = "KB"
                        });
                    }
                    else
                    {
                        // Mark the entire lane aligned with a collapsed wall as hazardous during knockback.
                        sink.SubmitHazard(HazardSpec.Rect(
                            new Vector2(ArenaCenterXZ.X, wallZ), 0f, 5f, 4.5f,
                            _startSec, _endSec, backLengthYalms: 5f,
                            ownerEntityId: _casterId, id: GallopKbActionId ^ (uint)(i + 1), dangerWeight: 3f, actionId: GallopKbActionId) with { KnockbackDependent = true });
                    }
                }

                if (foundSafeWall)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = new Vector2(safeSpotX, bestWallZ),
                        RadiusYalms = 2.5f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 6f,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        IsMandatory = true,
                        KnockbackDependent = true
                    });
                }
            }
        }

        /// <summary>Bait-away line (6011) that adds wall-avoidance cones when targeted player has <= 4 walls left.</summary>
        private sealed class BurningBrightComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint ActionId = 6011u;
            private bool _active;
            private ulong _sourceId;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _sourceId = 0UL;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(ActionId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != ActionId)
                    return;
                _active = true;
                _sourceId = caster.EntityId;
                _targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == ActionId)
                    _active = false;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == ActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.15f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || !world.TryFindActor(_sourceId, out var src))
                    return;

                if (_targetId != world.Player.EntityId)
                {
                    if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                        return;
                    var facing = MechanicsMath.FacingBetween(src.PosXZ, target.PosXZ);
                    sink.SubmitHazard(HazardSpec.Rect(
                        src.PosXZ, facing, 28.5f, 3f, _startSec, _endSec,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: _sourceId, id: ActionId, actionId: ActionId));
                    return;
                }

                var actors = world.Actors;
                var wallCount = 0;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var a = ref actors[i];
                    if (a.DataId == PrayerWallOid && !a.IsDead)
                    {
                        wallCount++;
                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = ActionId ^ unchecked((uint)a.EntityId),
                            Kind = RadarMarkerKind.CircleRing,
                            PosXZ = a.PosXZ,
                            RadiusYalms = a.HitboxRadius > 0f ? a.HitboxRadius : 5f,
                            Label = "WALL"
                        });
                    }
                }

                if (wallCount is < 1 or > 4)
                    return;

                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var a = ref actors[i];
                    if (a.DataId != PrayerWallOid || a.IsDead)
                        continue;

                    var delta = a.PosXZ - src.PosXZ;
                    var dist = delta.Length();
                    var halfAngle = dist > 8f ? MathF.Asin(8f / dist) : MathF.PI * 0.5f;
                    sink.SubmitHazard(HazardSpec.Cone(
                        src.PosXZ, MechanicsMath.FacingFromDirection(delta), 40f, halfAngle,
                        _startSec, _endSec,
                        certainty: HazardCertainty.DeterministicStatic, ownerEntityId: a.EntityId,
                        id: ActionId ^ unchecked((uint)a.EntityId), dangerWeight: 2f, actionId: ActionId));
                }
            }
        }

        /// <summary>Headmarker 24 cloud bait (8y circle, 4.9s) cleared when Dark Cloud (0x155D) spawns.</summary>
        private sealed class CloudCallComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint IconId = 24u;
            private bool _active;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedHeadmarkerId(IconId);

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconId || targetEntityId == 0UL)
                    return;
                _active = true;
                _targetId = targetEntityId;
                _startSec = nowSec;
                _endSec = nowSec + 4.9f;
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == DarkCloudOid)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                if (_targetId != world.Player.EntityId)
                {
                    if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                        return;
                    sink.SubmitHazard(HazardSpec.Circle(
                        target.PosXZ, 8f, _startSec, _endSec,
                        HazardCertainty.AllyOwnedDynamic, _targetId,
                        IconId ^ unchecked((uint)_targetId), dangerWeight: 2f));
                    return;
                }

                // Encourage baiting the cloud away from the center/wall cluster.
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StayOutside,
                    TargetXZ = ArenaCenterXZ,
                    RadiusYalms = 14f,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 2f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = false
                });

                var actors = world.Actors;
                for (var i = 0; i < actors.Length; i++)
                {
                    ref readonly var a = ref actors[i];
                    if (a.DataId != PrayerWallOid || a.IsDead)
                        continue;
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = IconId ^ unchecked((uint)a.EntityId),
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = a.PosXZ,
                        RadiusYalms = a.HitboxRadius > 0f ? a.HitboxRadius : 5f,
                        Label = "WALL"
                    });
                }
            }
        }

        /// <summary>Tracks spawned Dark Clouds (0x155D) as 8y Lightning Bolt (6010) AoEs until cast finishes.</summary>
        private sealed class LightningBoltComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint ActionId = 6010u;

            private struct CloudEntry
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly CloudEntry[] _clouds = new CloudEntry[8];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_clouds, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(ActionId);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != DarkCloudOid || _count >= _clouds.Length)
                    return;
                var endSec = nowSec + 7.8f;
                _clouds[_count++] = new CloudEntry
                {
                    EntityId = actor.EntityId,
                    PosXZ = actor.PosXZ,
                    StartSec = MathF.Max(nowSec, endSec - 0.35f),
                    EndSec = endSec
                };
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != ActionId)
                    return;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
                for (var i = 0; i < _count; i++)
                {
                    if (_clouds[i].EntityId == caster.EntityId)
                    {
                        _clouds[i].PosXZ = caster.PosXZ;
                        _clouds[i].StartSec = MathF.Max(nowSec, endSec - 0.35f);
                        _clouds[i].EndSec = endSec;
                        return;
                    }
                }
                if (_count < _clouds.Length)
                {
                    _clouds[_count++] = new CloudEntry
                    {
                        EntityId = caster.EntityId,
                        PosXZ = caster.PosXZ,
                        StartSec = MathF.Max(nowSec, endSec - 0.35f),
                        EndSec = endSec
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != ActionId)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_clouds[i].EntityId == caster.EntityId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _clouds[i].EndSec + 0.25f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _clouds[i];
                    sink.SubmitHazard(HazardSpec.Circle(
                        c.PosXZ, 8f, c.StartSec, c.EndSec,
                        ownerEntityId: c.EntityId, id: ActionId ^ unchecked((uint)c.EntityId), actionId: ActionId));
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_clouds, index + 1, _clouds, index, remaining);
                _clouds[--_count] = default;
            }
        }

        /// <summary>Instant tankbuster Rear Hoof (6013) predicted from pull, first GallopKB, and DarkCloud spawns.</summary>
        private sealed class RearHoofComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint ActionId = 6013u;
            private bool _started;
            private bool _firstKbDone;
            private bool _active;
            private float _triggerAtSec;

            public override void Reset()
            {
                _started = false;
                _firstKbDone = false;
                _active = false;
                _triggerAtSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(ActionId);

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_firstKbDone && cast.ActionId == GallopKbActionId)
                {
                    _firstKbDone = true;
                    _active = true;
                    _triggerAtSec = nowSec + 7.0f;
                }
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == DarkCloudOid)
                {
                    _active = true;
                    _triggerAtSec = nowSec + 4.0f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == ActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_started && world.HasPrimaryBoss && world.PrimaryBoss.InCombat)
                {
                    _started = true;
                    _active = true;
                    _triggerAtSec = world.NowSec + 6.1f;
                }
                if (_active && world.NowSec > _triggerAtSec + 1.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || !world.HasPrimaryBoss)
                    return;

                var boss = world.PrimaryBoss;
                var targetId = boss.TargetId;
                var mask = world.TryFindPartySlot(targetId, out var slot) ? PartyBitMask.FromSlot(slot) : PartyBitMask.All8;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = boss.EntityId,
                    TargetEntityId = targetId,
                    TargetPartyMask = mask,
                    ActionOrStatusId = ActionId,
                    TriggerAtSec = _triggerAtSec,
                    Severity = 4,
                    HintCode = "rear_hoof"
                });
            }
        }
    }

    private sealed class D130BlizzardDragonModule : EncounterModule
    {
        // Verified rotated envelope of planmap.lgb LVD_maprange_01 (6235789, 6387177, 6387178, 6387179, 6387182)
        // and flow.json section 3 (south edge Z=-359.01, 21.5y north of Boss 3 Hraesvelgr arena max Z=-380.50).
        private static readonly ArenaBoundsSpec Section3Bounds =
            ArenaBoundsSpec.Rect(new Vector2(397.75f, -211.56f), 61.71f, 147.45f, 0f);

        public D130BlizzardDragonModule()
            : base(Section3Bounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D13SohrKhai/D0130BlizzardDragon.cs
            // BMR CalculateModuleAIHints assigns equal priority (0) to all trash targets.
            // BMR Raw.Update ends the trash phase when all BlizzardDragon1 die and PrimaryActor is destroyed;
            // MultiBossEncounterScript handles transition automatically when Hraesvelgr spawns or player enters its arena.
            ActivatePersistentComponent(new BridgeCreationComponent(this));
            ActivatePersistentComponent(new TouchdownComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4794u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4724u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 6241u, HazardShape.Rect, 53f, 10f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6.0f));
        }

        /// <summary>Tracks bridge spawn EAnim (0x00040008 on OID 0x1EA032) linking the two dragon islands.</summary>
        private sealed class BridgeCreationComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint BridgeOid = 0x1EA032u;
            private const uint BridgeOpenAnimState = 0x00040008u;

            public bool BridgeCreated { get; private set; }

            public override void Reset() => BridgeCreated = false;

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (state == BridgeOpenAnimState && actor.DataId == BridgeOid)
                    BridgeCreated = true;
            }
        }

        /// <summary>Delayed 10y landing circle at (364.523, -225.727) triggered by Cauterize (6241), cleared on Touchdown (564).</summary>
        private sealed class TouchdownComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint CauterizeActionId = 6241u;
            private const uint TouchdownActionId = 564u;
            private static readonly Vector2 LandingPosXZ = new(364.523f, -225.727f);

            private bool _active;
            private float _startSec;
            private float _endSec;

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(TouchdownActionId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != CauterizeActionId)
                    return;
                _active = true;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f) + 6.7f;
                _startSec = MathF.Max(nowSec, _endSec - 0.35f);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == TouchdownActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitHazard(HazardSpec.Circle(
                    LandingPosXZ, 10f, _startSec, _endSec, id: TouchdownActionId, actionId: TouchdownActionId));
            }
        }
    }

    private sealed class D133HraesvelgrModule : EncounterModule
    {
        public D133HraesvelgrModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(400f, -400f), 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D13SohrKhai/D133Hraesvelgr.cs
            ActivatePersistentComponent(new ThinIceComponent(this, statusId: 911u, slideDistanceYalms: 11f, stopAtWall: true));
            ActivatePersistentComponent(new ExaflareComponent(this, firstActionId: 32129u, restActionId: 32130u, radiusYalms: 6f, stepDistanceYalms: 6.8f, intervalSec: 1.0f, totalExplosions: 5));
            ActivatePersistentComponent(new AkhMornComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 32136u, HazardShape.Rect, 50f, 11f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 32137u, HazardShape.Rect, 50f, 11f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 32131u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 32134u, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 311u, 6f, durationSec: 6f, clearActionId: 32139u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 32135u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 32128u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 32127u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 32141u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>Multi-hit stack Akh Morn: 5 hits on the first cast and 6 hits on every subsequent cast.</summary>
        private sealed class AkhMornComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint FirstActionId = 32132u;
            private const uint RestActionId = 32133u;
            private const float StackRadiusYalms = 6f;

            private bool _active;
            private bool _isFirstCast = true;
            private int _numCasts;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
                _isFirstCast = true;
                _numCasts = 0;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(FirstActionId);
                sink.RegisterOwnedActionId(RestActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != FirstActionId)
                    return;
                _active = true;
                _numCasts = 0;
                _targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active)
                    return;
                if (cast.ActionId is not (FirstActionId or RestActionId))
                    return;

                _numCasts++;
                if ((_isFirstCast && _numCasts >= 5) || _numCasts >= 6)
                {
                    _active = false;
                    _numCasts = 0;
                    _isFirstCast = false;
                    _targetId = 0UL;
                }
                else
                {
                    _endSec = nowSec + 1.5f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetId == 0UL || _targetId == world.Player.EntityId)
                    return;
                if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                    return;

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = target.PosXZ,
                    RadiusYalms = StackRadiusYalms * 0.8f,
                    TargetEntityId = _targetId,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
        }
    }
}
