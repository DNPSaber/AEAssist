using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D03skydeepCenote;

/// <summary>
/// Encounter script for Skydeep Cenote (Territory 1194, CFC 829).
/// Verified against BossModReborn Dawntrail/Dungeon/D03SkydeepCenote/*.cs.
/// </summary>
public sealed class D03skydeepCenoteEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d03skydeep_cenote";
    public const uint MapTerritoryId = 1194u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D03skydeepCenoteEncounterScript()
    {
        RegisterBoss(new D033MaulskullModule(), [0x41C7u]);
        RegisterBoss(new D031FeatherRayModule(), [0x41D3u]);
        RegisterBoss(new D032FirearmsModule(), [0x4184u]);
    }

    private sealed class D033MaulskullModule : EncounterModule
    {
        private const float DegToRad = MathF.PI / 180f;
        private static readonly Vector2 ArenaCenterXZ = new(100f, -430f);

        public D033MaulskullModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D03SkydeepCenote/D033Maulskull.cs
            var kb1 = ActivatePersistentComponent(new KnockbackTrackerComponent(this, 36677u, 18f));
            var kb2 = ActivatePersistentComponent(new KnockbackTrackerComponent(this, 36667u, 18f));
            var kb3 = ActivatePersistentComponent(new KnockbackTrackerComponent(this, 36707u, 20f));
            ActivatePersistentComponent(new StonecarverComponent(this, kb2));
            ActivatePersistentComponent(new ShatterComponent(this));
            ActivatePersistentComponent(new DestructiveHeatAnchorComponent(this, kb1, kb2, kb3));
            ActivatePersistentComponent(new TowerComponent(this, 36688u, defaultRadiusYalms: 6f, defaultMinSoakers: 4, defaultMaxSoakers: 4));
            ActivatePersistentComponent(new TowerComponent(this, 36689u, defaultRadiusYalms: 6f, defaultMinSoakers: 4, defaultMaxSoakers: 4));
            ActivatePersistentComponent(new StackWithCastComponent(this, 36710u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, defaultDurationSec: 7f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 39122u, iconId: 0u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36683u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 36709u, 6f, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36706u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36676u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36666u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 9f));
            ActivatePersistentComponent(new DelayedCastHintComponent(this, 36711u, 36712u, 2.2f, CombatHintKind.Raidwide, 3, "raidwide"));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36690u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Matches BMR RaidwideCastDelay by holding hint until the delayed hit EventCast.</summary>
        private sealed class DelayedCastHintComponent(
            EncounterModule module,
            uint visualActionId,
            uint resolveActionId,
            float delaySec,
            CombatHintKind kind,
            byte severity,
            string hintCode) : EncounterComponent(module)
        {
            private bool _active;
            private ulong _sourceId;
            private ulong _targetId;
            private float _triggerAtSec;

            public override void Reset()
            {
                _active = false;
                _sourceId = 0UL;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(visualActionId);
                sink.RegisterOwnedActionId(resolveActionId);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != visualActionId)
                    return;
                _active = true;
                _sourceId = caster.EntityId;
                _targetId = cast.TargetEntityId;
                _triggerAtSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + delaySec;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == resolveActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _triggerAtSec + 1.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = kind,
                    SourceEntityId = _sourceId,
                    TargetEntityId = _targetId,
                    ActionOrStatusId = resolveActionId,
                    TriggerAtSec = _triggerAtSec,
                    Severity = severity,
                    HintCode = hintCode
                });
            }
        }

        private sealed class KnockbackTrackerComponent : EncounterComponent
        {
            private readonly uint _actionId;
            private readonly float _distance;
            private bool _active;
            private ulong _casterId;
            private Vector2 _originXZ;
            private float _startSec;
            private float _endSec;

            public KnockbackTrackerComponent(EncounterModule module, uint actionId, float distance) : base(module)
            {
                _actionId = actionId;
                _distance = distance;
            }

            public bool IsKbActive => _active;
            public Vector2 OriginXZ => _originXZ;
            public float EndSec => _endSec;

            public override void Reset()
            {
                _active = false;
                _casterId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(_actionId);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != _actionId)
                    return;
                _active = true;
                _casterId = caster.EntityId;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == _actionId)
                    _active = false;
            }

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == _actionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_active)
                    return;

                EncounterActor caster = default;
                var hasLiveCaster = _casterId != 0UL && world.TryFindActor(_casterId, out caster);
                var stillCastingSame = hasLiveCaster && caster.IsCasting && caster.CastActionId == _actionId;
                if (stillCastingSame)
                {
                    if (caster.CastRemainingSec > 0.05f)
                    {
                        var liveEnd = world.NowSec + caster.CastRemainingSec;
                        if (liveEnd > _endSec)
                            _endSec = liveEnd;
                    }
                    else if (world.NowSec >= _endSec)
                    {
                        _endSec = world.NowSec + 0.25f;
                    }
                }

                if (world.NowSec > _endSec + 0.15f && !stillCastingSame)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _originXZ,
                    DistanceYalms = _distance,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        private sealed class StonecarverComponent : EncounterComponent
        {
            private const uint Aid1 = 36670u;
            private const uint Aid2 = 36671u;
            private const uint Aid3 = 36696u;
            private const uint Aid4 = 36697u;
            private readonly KnockbackTrackerComponent _kb2;

            private struct Entry
            {
                public uint HazardId;
                public uint ActionId;
                public ulong CasterId;
                public Vector2 PosXZ;
                public float RotRad;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[4];
            private int _count;
            private uint _seq = 1u;

            public StonecarverComponent(EncounterModule module, KnockbackTrackerComponent kb2) : base(module)
            {
                _kb2 = kb2;
            }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(Aid1);
                sink.RegisterOwnedActionId(Aid2);
                sink.RegisterOwnedActionId(Aid3);
                sink.RegisterOwnedActionId(Aid4);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (Aid1 or Aid2 or Aid3 or Aid4) || _count >= _entries.Length)
                    return;

                var entry = new Entry
                {
                    HazardId = 0x033000u + _seq++,
                    ActionId = cast.ActionId,
                    CasterId = caster.EntityId,
                    PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    RotRad = cast.RotationRad,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 9f
                };

                var insertAt = _count;
                while (insertAt > 0 && _entries[insertAt - 1].EndSec > entry.EndSec)
                {
                    _entries[insertAt] = _entries[insertAt - 1];
                    insertAt--;
                }
                _entries[insertAt] = entry;
                _count++;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is Aid1 or Aid2 or Aid3 or Aid4)
                    RemoveMatching(caster.EntityId, cast.ActionId);
            }

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is Aid1 or Aid2 or Aid3 or Aid4)
                    RemoveMatching(caster.EntityId, cast.ActionId);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    ref var e = ref _entries[i];
                    EncounterActor caster = default;
                    var hasLiveCaster = e.CasterId != 0UL && world.TryFindActor(e.CasterId, out caster);
                    var stillCastingSame = hasLiveCaster && caster.IsCasting && caster.CastActionId == e.ActionId;
                    if (stillCastingSame)
                    {
                        if (caster.CastRemainingSec > 0.05f)
                        {
                            var liveEnd = world.NowSec + caster.CastRemainingSec;
                            if (liveEnd > e.EndSec)
                                e.EndSec = liveEnd;
                        }
                        else if (world.NowSec >= e.EndSec)
                        {
                            e.EndSec = world.NowSec + 0.25f;
                        }
                    }

                    if (world.NowSec > e.EndSec + 0.5f && !stillCastingSame)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var startSec = MathF.Max(world.NowSec, e.EndSec - 0.35f);
                    var spec = HazardSpec.Rect(
                        e.PosXZ, e.RotRad, 40f, 10f, startSec, e.EndSec,
                        id: e.HazardId, dangerWeight: i == 0 ? 3f : 0.8f, actionId: e.ActionId);
                    sink.SubmitHazard(in spec);
                    if (i >= 1)
                        sink.SubmitFutureHazard(in spec);
                }

                var safeSign = _entries[0].PosXZ.X > ArenaCenterXZ.X ? -1f : 1f;
                var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

                // During Impact2 knockback, pin the player to the safe side of the X=100 midline just south of the 10m circle
                // so radial knockback lands well inside the platform and close enough to cross for cleave 2.
                if (_kb2.IsKbActive)
                {
                    var launchX = Math.Clamp(_kb2.OriginXZ.X + (safeSign * 2.0f), ArenaCenterXZ.X - 18f, ArenaCenterXZ.X + 18f);
                    var launchZ = Math.Clamp(_kb2.OriginXZ.Y + 10.55f, ArenaCenterXZ.Y - 18f, ArenaCenterXZ.Y + 18f);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = new Vector2(launchX, launchZ),
                        RadiusYalms = 0.65f,
                        TargetPartyMask = selfMask,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = _kb2.EndSec,
                        IsMandatory = true,
                        KnockbackDependent = true
                    });
                    return;
                }

                // While cleave 1 is still resolving with cleave 2 queued, pre-position near the safe side of the X=100 midline.
                if (_count >= 2)
                {
                    var prePosX = ArenaCenterXZ.X + (safeSign * 2.0f);
                    var prePosZ = Math.Clamp(world.Player.PosXZ.Y, ArenaCenterXZ.Y - 17.5f, ArenaCenterXZ.Y + 17.5f);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = new Vector2(prePosX, prePosZ),
                        RadiusYalms = 1.5f,
                        TargetPartyMask = selfMask,
                        Weight = 4f,
                        StartSec = world.NowSec,
                        EndSec = _entries[0].EndSec,
                        IsMandatory = true,
                        KnockbackDependent = false
                    });
                }
            }

            private void RemoveMatching(ulong casterId, uint actionId)
            {
                if (_count == 0)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].CasterId == casterId && _entries[i].ActionId == actionId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }

                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].ActionId == actionId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }

            private void RemoveAt(int idx)
            {
                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_entries, idx + 1, _entries, idx, rem);
                _entries[--_count] = default;
            }
        }

        private sealed class ShatterComponent : EncounterComponent
        {
            private const uint AidMaulworkFirstCenter = 36679u;
            private const uint AidMaulworkSecondCenter = 36680u;
            private const uint AidMaulworkFirstSides = 36681u;
            private const uint AidMaulworkSecondSides = 36682u;
            private const uint AidShatterCenter = 36684u;
            private const uint AidShatterLR1 = 36685u;
            private const uint AidShatterLR2 = 36686u;

            private struct Entry
            {
                public uint HazardId;
                public uint ActionId;
                public Vector2 PosXZ;
                public float RotRad;
                public float Len;
                public float HalfW;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[4];
            private int _count;
            private uint _seq = 1u;

            public ShatterComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidShatterCenter);
                sink.RegisterOwnedActionId(AidShatterLR1);
                sink.RegisterOwnedActionId(AidShatterLR2);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec) + 15.1f;
                switch (cast.ActionId)
                {
                    case AidMaulworkFirstCenter:
                    case AidMaulworkSecondCenter:
                        Add(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, 40f, 10f, endSec, AidShatterCenter);
                        break;
                    case AidMaulworkFirstSides:
                    case AidMaulworkSecondSides:
                        const float z = -453.025f;
                        Add(new Vector2(91.539f, z), -17.004f * DegToRad, 45f, 11f, endSec, AidShatterLR1);
                        Add(new Vector2(108.415f, z), 16.999f * DegToRad, 45f, 11f, endSec, AidShatterLR2);
                        break;
                    case AidShatterCenter:
                    case AidShatterLR1:
                    case AidShatterLR2:
                        Array.Clear(_entries, 0, _count);
                        _count = 0;
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0)
                            Array.Copy(_entries, i + 1, _entries, i, rem);
                        _entries[--_count] = default;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0 || _entries[0].EndSec - 6f > world.NowSec)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var startSec = MathF.Max(world.NowSec, e.EndSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Rect(
                        e.PosXZ, e.RotRad, e.Len, e.HalfW, startSec, e.EndSec,
                        id: e.HazardId, dangerWeight: 2f, actionId: e.ActionId));
                }
            }

            private void Add(Vector2 pos, float rotRad, float len, float halfW, float endSec, uint actionId)
            {
                if (_count >= _entries.Length)
                    return;
                _entries[_count++] = new Entry
                {
                    HazardId = 0x033100u + _seq++,
                    ActionId = actionId,
                    PosXZ = pos,
                    RotRad = rotRad,
                    Len = len,
                    HalfW = halfW,
                    EndSec = endSec
                };
            }
        }

        private sealed class DestructiveHeatAnchorComponent : EncounterComponent
        {
            private const uint AidDestructiveHeat = 36709u;
            private readonly KnockbackTrackerComponent _kb1;
            private readonly KnockbackTrackerComponent _kb2;
            private readonly KnockbackTrackerComponent _kb3;
            private bool _active;
            private float _endSec;
            private Vector2 _lastOrigin;

            public DestructiveHeatAnchorComponent(
                EncounterModule module,
                KnockbackTrackerComponent kb1,
                KnockbackTrackerComponent kb2,
                KnockbackTrackerComponent kb3) : base(module)
            {
                _kb1 = kb1;
                _kb2 = kb2;
                _kb3 = kb3;
            }

            public override void Reset()
            {
                _active = false;
                _lastOrigin = Vector2.Zero;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidDestructiveHeat)
                    return;
                _active = true;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidDestructiveHeat)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.25f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                if (_kb1.IsKbActive)
                    _lastOrigin = new Vector2(100f, -400f);
                else if (_kb2.IsKbActive)
                    _lastOrigin = _kb2.OriginXZ;
                else if (_kb3.IsKbActive)
                    _lastOrigin = _kb3.OriginXZ;

                if (_lastOrigin != Vector2.Zero)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = _lastOrigin,
                        RadiusYalms = 15f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 4f,
                        StartSec = world.NowSec,
                        EndSec = _endSec,
                        IsMandatory = false
                    });
                }
            }
        }
    }

    private sealed class D031FeatherRayModule : EncounterModule
    {
        private const float DegToRad = MathF.PI / 180f;
        private static readonly Vector2 ArenaCenterXZ = new(-105f, -160f);

        public D031FeatherRayModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 15.5f, 15.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D03SkydeepCenote/D031FeatherRay.cs
            ActivatePersistentComponent(new HydroRingComponent(this));
            ActivatePersistentComponent(new AiryBubbleComponent(this));
            ActivatePersistentComponent(new BurstComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36728u, HazardShape.Cone, 24f, 15f * DegToRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new WorrisomeWavePlayerComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36727u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36739u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 38185u, StatusId = 0u, Severity = 2, HintCode = "trouble_bubbles_visual" },
            ]));
        }

        private sealed class HydroRingComponent : EncounterComponent
        {
            private const uint AidHydroRing = 36733u;
            private bool _circleMode;
            private bool _warningActive;
            private float _warnStartSec;
            private float _warnEndSec;

            public HydroRingComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _circleMode = false;
                _warningActive = false;
                Module.ClearArenaModifier(10);
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidHydroRing);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidHydroRing)
                    return;
                _warningActive = true;
                _warnEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _warnStartSec = MathF.Max(nowSec, _warnEndSec - 0.35f);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x13)
                    return;
                if (mapEffect.State == 0x00020001u)
                {
                    _circleMode = true;
                    _warningActive = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(ArenaCenterXZ, 12f));
                }
                else if (mapEffect.State == 0x00080004u)
                {
                    _circleMode = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(ArenaCenterXZ, 15.5f, 15.5f));
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_warningActive && world.NowSec > _warnEndSec + 0.5f)
                    _warningActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                sink.SetArenaBounds(_circleMode
                    ? ArenaBoundsSpec.Circle(ArenaCenterXZ, 12f)
                    : ArenaBoundsSpec.Rect(ArenaCenterXZ, 15.5f, 15.5f));

                if (_warningActive)
                {
                    sink.SubmitHazard(HazardSpec.Donut(
                        ArenaCenterXZ, 12f, 24f, _warnStartSec, _warnEndSec,
                        id: 0x031001u, dangerWeight: 2f, actionId: AidHydroRing));
                }
            }
        }

        private sealed class AiryBubbleComponent : EncounterComponent
        {
            private const uint AidBlowingBubbles = 36732u;
            private const uint AidTroubleBubbles = 38787u;
            private const float BubbleRadius = 1.1f;
            private const float BubbleLen = 3f;
            private const int MaxBubbles = 36;

            private readonly ulong[] _bubbleIds = new ulong[MaxBubbles];
            private int _count;
            private bool _spawning;
            private uint _spawningActionId;

            public AiryBubbleComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_bubbleIds, 0, _count);
                _count = 0;
                _spawning = false;
                _spawningActionId = 0u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBlowingBubbles);
                sink.RegisterOwnedActionId(AidTroubleBubbles);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidTroubleBubbles or AidBlowingBubbles)
                {
                    _spawning = true;
                    _spawningActionId = cast.ActionId;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidTroubleBubbles or AidBlowingBubbles)
                {
                    _spawning = false;
                    _spawningActionId = 0u;
                }
            }

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (MathF.Abs(actor.HitboxRadius - BubbleRadius) > 0.05f)
                    return;

                if (timelineId == 0x1E46)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_bubbleIds[i] == actor.EntityId)
                            return;
                    }
                    if (_count < MaxBubbles)
                        _bubbleIds[_count++] = actor.EntityId;
                }
                else if (timelineId == 0x1E3C)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_bubbleIds[i] != actor.EntityId)
                            continue;
                        var rem = _count - i - 1;
                        if (rem > 0)
                            Array.Copy(_bubbleIds, i + 1, _bubbleIds, i, rem);
                        _bubbleIds[--_count] = 0UL;
                        return;
                    }
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_bubbleIds[i] != actor.EntityId)
                        continue;
                    var rem = _count - i - 1;
                    if (rem > 0)
                        Array.Copy(_bubbleIds, i + 1, _bubbleIds, i, rem);
                    _bubbleIds[--_count] = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_spawning)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        ArenaCenterXZ, 5f, world.NowSec, world.NowSec + 1.5f,
                        id: 0x031100u, dangerWeight: 2f,
                        actionId: _spawningActionId != 0u ? _spawningActionId : AidBlowingBubbles));
                }

                var endSec = world.NowSec + 1.5f;
                for (var i = 0; i < _count; i++)
                {
                    if (!world.TryFindActor(_bubbleIds[i], out var b))
                        continue;

                    var dir = MechanicsMath.DirectionFromFacing(b.FacingRad);
                    var start = b.PosXZ;
                    var end = start + dir * BubbleLen;
                    var spec = new HazardSpec
                    {
                        Id = 0x031200u ^ unchecked((uint)b.EntityId),
                        Shape = HazardShape.Capsule,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = start,
                        SecondaryXZ = end,
                        Param1 = BubbleRadius,
                        OwnerEntityId = b.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = world.NowSec,
                        EndSec = endSec,
                        DangerWeight = 2f
                    };
                    sink.SubmitHazard(in spec);
                }
            }
        }

        private sealed class BurstComponent : EncounterComponent
        {
            private const uint OidAiryBubble = 0x41D4u;
            private const uint AidRollingCurrentWest = 36736u;
            private const uint AidRollingCurrentEast = 36737u;
            private const uint AidBurst = 36738u;
            private const int MaxLargeBubbles = 24;

            private struct LargeBubble
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public bool CastSeen;
            }

            private struct BurstAoe
            {
                public uint HazardId;
                public ulong SourceEntityId;
                public Vector2 PosXZ;
                public float EndSec;
                public bool FromCast;
            }

            private readonly LargeBubble[] _bubbles = new LargeBubble[MaxLargeBubbles];
            private int _bubbleCount;
            private readonly BurstAoe[] _aoes = new BurstAoe[MaxLargeBubbles];
            private int _aoeCount;
            private uint _seq = 1u;
            private bool _wavePending;
            private float _waveOffsetX;
            private float _waveEndSec;

            public BurstComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_bubbles, 0, _bubbleCount);
                _bubbleCount = 0;
                Array.Clear(_aoes, 0, _aoeCount);
                _aoeCount = 0;
                _seq = 1u;
                _wavePending = false;
                _waveOffsetX = 0f;
                _waveEndSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidBurst);

            private void UpsertBubble(ulong entityId, Vector2 posXZ)
            {
                for (var i = 0; i < _bubbleCount; i++)
                {
                    if (_bubbles[i].EntityId == entityId)
                    {
                        _bubbles[i].PosXZ = posXZ;
                        return;
                    }
                }
                if (_bubbleCount < MaxLargeBubbles)
                    _bubbles[_bubbleCount++] = new LargeBubble { EntityId = entityId, PosXZ = posXZ };
            }

            private void RemoveBubbleAt(int index)
            {
                var rem = _bubbleCount - index - 1;
                if (rem > 0)
                    Array.Copy(_bubbles, index + 1, _bubbles, index, rem);
                _bubbles[--_bubbleCount] = default;
            }

            private void RemoveAoeAt(int index)
            {
                var rem = _aoeCount - index - 1;
                if (rem > 0)
                    Array.Copy(_aoes, index + 1, _aoes, index, rem);
                _aoes[--_aoeCount] = default;
            }

            private bool HasAoeForSource(ulong entityId)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (_aoes[i].SourceEntityId == entityId)
                        return true;
                }
                return false;
            }

            private bool HasFromCastAoeForSource(ulong entityId)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (_aoes[i].SourceEntityId == entityId && _aoes[i].FromCast)
                        return true;
                }
                return false;
            }

            private bool AllActiveLargeBubblesFromCast()
            {
                var foundAny = false;
                for (var i = 0; i < _bubbleCount; i++)
                {
                    if (Vector2.DistanceSquared(_bubbles[i].PosXZ, ArenaCenterXZ) < 0.25f)
                        continue;
                    foundAny = true;
                    if (!_bubbles[i].CastSeen && !HasFromCastAoeForSource(_bubbles[i].EntityId))
                        return false;
                }
                return foundAny;
            }

            private void MarkBubbleCastSeen(ulong entityId)
            {
                for (var i = 0; i < _bubbleCount; i++)
                {
                    if (_bubbles[i].EntityId == entityId)
                    {
                        _bubbles[i].CastSeen = true;
                        return;
                    }
                }
            }

            private void SyncLargeBubbles(in EncounterWorldView world)
            {
                for (var i = _bubbleCount - 1; i >= 0; i--)
                {
                    if (!world.TryFindActor(_bubbles[i].EntityId, out var b))
                        continue;
                    if (b.IsDead || b.HitboxRadius <= 1.5f)
                    {
                        RemoveBubbleAt(i);
                        continue;
                    }
                    _bubbles[i].PosXZ = b.PosXZ;
                }

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId == OidAiryBubble && !actor.IsDead && actor.HitboxRadius > 1.5f)
                        UpsertBubble(actor.EntityId, actor.PosXZ);
                }
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidAiryBubble || actor.IsDead || actor.HitboxRadius <= 1.5f)
                    return;
                UpsertBubble(actor.EntityId, actor.PosXZ);
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                for (var i = _bubbleCount - 1; i >= 0; i--)
                {
                    if (_bubbles[i].EntityId == actor.EntityId)
                        RemoveBubbleAt(i);
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidRollingCurrentWest or AidRollingCurrentEast)
                {
                    var offsetX = cast.ActionId == AidRollingCurrentWest ? 8f : -8f;
                    var endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 3.4f;
                    _wavePending = true;
                    _waveOffsetX = offsetX;
                    _waveEndSec = endSec;

                    for (var i = _aoeCount - 1; i >= 0; i--)
                    {
                        if (!_aoes[i].FromCast)
                            RemoveAoeAt(i);
                    }

                    for (var i = 0; i < _bubbleCount && _aoeCount < _aoes.Length; i++)
                    {
                        _bubbles[i].CastSeen = false;
                        if (Vector2.DistanceSquared(_bubbles[i].PosXZ, ArenaCenterXZ) < 0.25f)
                            continue;
                        _aoes[_aoeCount++] = new BurstAoe
                        {
                            HazardId = 0x031300u + _seq++,
                            SourceEntityId = _bubbles[i].EntityId,
                            PosXZ = _bubbles[i].PosXZ + new Vector2(offsetX, 0f),
                            EndSec = endSec,
                            FromCast = false
                        };
                    }
                    return;
                }

                if (cast.ActionId != AidBurst)
                    return;

                MarkBubbleCastSeen(caster.EntityId);
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var burstEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.2f;
                var updated = false;
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (_aoes[i].SourceEntityId == caster.EntityId)
                    {
                        _aoes[i].PosXZ = pos;
                        _aoes[i].EndSec = burstEndSec;
                        _aoes[i].FromCast = true;
                        updated = true;
                        break;
                    }
                }
                if (!updated && _aoeCount < _aoes.Length)
                {
                    _aoes[_aoeCount++] = new BurstAoe
                    {
                        HazardId = 0x031300u + _seq++,
                        SourceEntityId = caster.EntityId,
                        PosXZ = pos,
                        EndSec = burstEndSec,
                        FromCast = true
                    };
                }

                if (_wavePending && (nowSec >= _waveEndSec - 1.5f || AllActiveLargeBubblesFromCast()))
                    _wavePending = false;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidBurst)
                    return;

                MarkBubbleCastSeen(caster.EntityId);
                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (_aoes[i].SourceEntityId == caster.EntityId)
                        RemoveAoeAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                SyncLargeBubbles(in world);

                if (_wavePending)
                {
                    if (world.NowSec > _waveEndSec + 0.5f)
                    {
                        _wavePending = false;
                    }
                    else if (world.NowSec < _waveEndSec - 1.5f)
                    {
                        for (var i = 0; i < _bubbleCount && _aoeCount < _aoes.Length; i++)
                        {
                            if (_bubbles[i].CastSeen || Vector2.DistanceSquared(_bubbles[i].PosXZ, ArenaCenterXZ) < 0.25f)
                                continue;
                            if (HasAoeForSource(_bubbles[i].EntityId))
                                continue;
                            _aoes[_aoeCount++] = new BurstAoe
                            {
                                HazardId = 0x031300u + _seq++,
                                SourceEntityId = _bubbles[i].EntityId,
                                PosXZ = _bubbles[i].PosXZ + new Vector2(_waveOffsetX, 0f),
                                EndSec = _waveEndSec,
                                FromCast = false
                            };
                        }
                    }
                }

                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _aoes[i].EndSec + 0.5f)
                        RemoveAoeAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    var startSec = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 6f, startSec, a.EndSec, id: a.HazardId, dangerWeight: 2f, actionId: AidBurst));
                }
            }
        }

        private sealed class WorrisomeWavePlayerComponent : EncounterComponent
        {
            private const uint AidWave1 = 36728u;
            private const uint AidWave2 = 36729u;
            private const float ConeRange = 24f;
            private const float ConeHalfAngleRad = 15f * DegToRad;

            private bool _active;
            private float _endSec;

            public WorrisomeWavePlayerComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidWave2);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWave1)
                    return;
                _active = true;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f) + 6.3f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidWave1)
                    return;
                _active = true;
                _endSec = nowSec + 6.3f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidWave2 && _active)
                    _endSec = MathF.Min(_endSec, nowSec + 0.15f);
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.25f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var selfId = world.Player.EntityId;
                var startSec = MathF.Max(world.NowSec, _endSec - 0.35f);
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var p = ref world.Party[i];
                    if (p.EntityId == selfId || p.IsDead)
                        continue;

                    sink.SubmitHazard(HazardSpec.Cone(
                        p.PosXZ, p.FacingRad, ConeRange, ConeHalfAngleRad,
                        startSec, _endSec, HazardCertainty.AllyOwnedDynamic, p.EntityId,
                        0x031400u ^ unchecked((uint)p.EntityId), dangerWeight: 2f, actionId: AidWave2));

                    var angleToAlly = MathF.Atan2(p.PosXZ.X - world.Player.PosXZ.X, p.PosXZ.Y - world.Player.PosXZ.Y);
                    sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                    {
                        CenterAngleRad = angleToAlly,
                        HalfAngleRad = ConeHalfAngleRad,
                        ActivateAtSec = _endSec,
                        ExpireAtSec = _endSec + 0.25f
                    });
                }
            }
        }
    }

    private sealed class D032FirearmsModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(-85f, -155f);

        public D032FirearmsModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 24.5f, 24.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D03SkydeepCenote/D032Firearms.cs
            ActivatePersistentComponent(new DynamicDominanceArenaChangeComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 38581u, HazardShape.Rect, 42f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 38582u, HazardShape.Rect, 49f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 38583u, HazardShape.Rect, 35f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 38584u, HazardShape.Rect, 36f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.2f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 36450u, 6f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 38660u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 38661u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 38662u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 38663u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36445u, HazardShape.Circle, 35f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 10.9f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 36447u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36448u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class DynamicDominanceArenaChangeComponent : EncounterComponent
        {
            private const uint AidDynamicDominance = 36448u;
            private bool _shrunk;
            private bool _warningActive;
            private float _warnStartSec;
            private float _warnEndSec;

            public DynamicDominanceArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _shrunk = false;
                _warningActive = false;
                Module.ClearArenaModifier(11);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidDynamicDominance || _shrunk)
                    return;
                _warningActive = true;
                _warnEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.6f;
                _warnStartSec = MathF.Max(nowSec, _warnEndSec - 0.35f);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x14 && mapEffect.State == 0x00020001u)
                {
                    _shrunk = true;
                    _warningActive = false;
                    Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 20f));
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_warningActive && world.NowSec > _warnEndSec + 0.5f)
                    _warningActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_shrunk)
                    sink.SetArenaBounds(ArenaBoundsSpec.Rect(ArenaCenterXZ, 20f, 20f));
                if (_warningActive)
                {
                    // Outer ring between 20 and 25 square.
                    sink.SubmitHazard(HazardSpec.Rect(ArenaCenterXZ + new Vector2(0f, -22.5f), 0f, 2.5f, 25f, _warnStartSec, _warnEndSec, backLengthYalms: 2.5f, id: 0x032001u, dangerWeight: 2f, actionId: AidDynamicDominance));
                    sink.SubmitHazard(HazardSpec.Rect(ArenaCenterXZ + new Vector2(0f, 22.5f), 0f, 2.5f, 25f, _warnStartSec, _warnEndSec, backLengthYalms: 2.5f, id: 0x032002u, dangerWeight: 2f, actionId: AidDynamicDominance));
                    sink.SubmitHazard(HazardSpec.Rect(ArenaCenterXZ + new Vector2(-22.5f, 0f), 0f, 20f, 2.5f, _warnStartSec, _warnEndSec, backLengthYalms: 20f, id: 0x032003u, dangerWeight: 2f, actionId: AidDynamicDominance));
                    sink.SubmitHazard(HazardSpec.Rect(ArenaCenterXZ + new Vector2(22.5f, 0f), 0f, 20f, 2.5f, _warnStartSec, _warnEndSec, backLengthYalms: 20f, id: 0x032004u, dangerWeight: 2f, actionId: AidDynamicDominance));
                }
            }
        }
    }
}
