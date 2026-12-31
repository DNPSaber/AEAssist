using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DR2d11366;

/// <summary>
/// Encounter script for The Dusk Vigil (CFC 36, Territory 1366).
/// Matched against BossModReborn Heavensward/Dungeon/D01DuskVigil/*.cs.
/// </summary>
public sealed class DR2d11366EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_r2d1_1366";
    public const uint MapTerritoryId = 1366u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DR2d11366EncounterScript()
    {
        RegisterBoss(new D011ToweringOliphantModule(), [0xE89u]);
        RegisterBoss(new D012SerYuhelmericModule(), [0xE8Au]);
        RegisterBoss(new D013OpinicusModule(), [0xE8Du]);
    }

    private sealed class D011ToweringOliphantModule : EncounterModule
    {
        public D011ToweringOliphantModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20.5f, 20.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D01DuskVigil/D011ToweringOliphant.cs
            // Verified ActionIds (CrossCheckedCommunity BMR + CN Lumina, T1366/C36 The Dusk Vigil).
            ActivatePersistentComponent(new TuskButtComponent(this));
            // 3672 (Wooly Inspiration): Lumina cast=2.5s, ct=3, r=0, er=60, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3672u, HazardShape.Cone, 68f, 0.524f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            // 3675 (Rear): Lumina cast=4.0s, ct=5, r=0, er=6, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3675u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            // 3674 (Prehistoric Charge): Lumina cast=5.0s -> explicit defaultDurationSec: 5f.
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 20f, 5f, actionId: 3674u, iconId: 0u, tetherId: 0u, isTankBuster: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, 1u, 5f, durationSec: 3.4f, clearActionId: 3671u));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 3676u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 3670u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>TuskButt (3673): instant follow-up 14y 120-degree cone after WoolyInspiration (3672).</summary>
        private sealed class TuskButtComponent : EncounterComponent
        {
            private const uint AidWoolyInspiration = 3672u;
            private const uint AidTuskButt = 3673u;
            private const float HalfAngleRad = 60f * (MathF.PI / 180f);

            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _startSec;
            private float _endSec;

            public TuskButtComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _active = false;

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidTuskButt);

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidWoolyInspiration)
                {
                    _active = true;
                    _originXZ = caster.PosXZ;
                    _facingRad = cast.RotationRad;
                    _startSec = nowSec;
                    _endSec = nowSec + 2.7f;
                }
                else if (cast.ActionId == AidTuskButt)
                {
                    _active = false;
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
                var spec = HazardSpec.Cone(_originXZ, _facingRad, 14f, HalfAngleRad, _startSec, _endSec, id: AidTuskButt, actionId: AidTuskButt, dangerWeight: 2f);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class D012SerYuhelmericModule : EncounterModule
    {
        public D012SerYuhelmericModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(192f, -120f), 20.5f, 20.95f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D01DuskVigil/D012SerYuhelmeric.cs
            // Verified ActionIds (CrossCheckedCommunity BMR + CN Lumina, T1366/C36 The Dusk Vigil).
            ActivatePersistentComponent(new BuffCirclesComponent(this));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0xE8Bu, 0xE8Cu], priority: 10));
            // 4833 (3.0s, r=32, ta=true) / 3688 (3.0s, r=60, ta=true) -> CastLocation.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 4833u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3688u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            // 3685 (5.0s) / 3682 (5.0s) / 3681 (3.0s) / 3680 (3.0s) / 3679 (5.0s) / 3678 (3.0s): all ta=false, r=0 -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3685u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3682u, HazardShape.Cone, 20.9f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3681u, HazardShape.Cone, 6.7f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3680u, HazardShape.Donut, 30f, 10f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3679u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3678u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 3691u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 3677u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>Tracks FrozenKnight Rictus (3684) and FrozenChirurgeon LifelessWind (3689) 10y buff circles.</summary>
        private sealed class BuffCirclesComponent : EncounterComponent
        {
            private const uint AidRictus = 3684u;
            private const uint AidLifelessWind = 3689u;
            private const int MaxCircles = 8;

            private struct CircleEntry
            {
                public ulong CasterId;
                public uint ActionId;
                public Vector2 OriginXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly CircleEntry[] _circles = new CircleEntry[MaxCircles];
            private int _count;

            public BuffCirclesComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_circles, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidRictus);
                sink.RegisterOwnedActionId(AidLifelessWind);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if ((cast.ActionId != AidRictus && cast.ActionId != AidLifelessWind) || _count >= MaxCircles)
                    return;
                _circles[_count++] = new CircleEntry
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidRictus && cast.ActionId != AidLifelessWind)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_circles[i].CasterId == caster.EntityId && _circles[i].ActionId == cast.ActionId)
                        RemoveAt(i);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _circles[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _circles[i];
                    var spec = HazardSpec.Circle(c.OriginXZ, 10f, c.StartSec, c.EndSec, id: c.ActionId ^ unchecked((uint)c.CasterId), actionId: c.ActionId, dangerWeight: 1f);
                    sink.SubmitHazard(in spec);
                }
            }

            private void RemoveAt(int index)
            {
                var rem = _count - index - 1;
                if (rem > 0)
                    Array.Copy(_circles, index + 1, _circles, index, rem);
                _circles[--_count] = default;
            }
        }
    }

    private sealed class D013OpinicusModule : EncounterModule
    {
        private static readonly uint[] RubbleDataIds = [0xE8Eu, 0x12EEu, 0x13A7u, 0x13A8u, 0x13A9u, 0x12EFu];

        private static ArenaBoundsSpec BuildArena() =>
            ArenaBoundsSpec.CustomMultiDiff(
                new Vector2(-69.55f, -388f),
                19.5f,
                0f,
                [ArenaCutout.Rect(new Vector2(-69.55f, -368.54f), 10f, 1f)]);

        public D013OpinicusModule()
            : base(BuildArena())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Heavensward/Dungeon/D01DuskVigil/D013Opinicus.cs
            // Verified ActionIds (CrossCheckedCommunity BMR + CN Lumina, T1366/C36 The Dusk Vigil).
            ActivatePersistentComponent(new LineOfSightAoeComponent(this, 3696u, 60f, RubbleDataIds, mode: LineOfSightMode.Radial, defaultDurationSec: 6f));
            ActivatePersistentComponent(new WhirlingGaolAndImprisonComponent(this));
            // 3700 (Falling Rubble, cast=2.5s, ct=5, r=0, ta=false) / 3694 (Alpine Draft, cast=2.5s, ct=4, r=0, xa=5, ta=false) -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3700u, HazardShape.Circle, 4.5f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 3694u, HazardShape.Rect, 64.6f, 2.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            // Freefall spread (3693, cast=5.0s, icon 499) keeps rubble safe (radius 8 + rubble hitbox 2.5 = 10.5y).
            ActivatePersistentComponent(new SpreadFromCastComponent(
                this,
                actionId: 3693u,
                radiusYalms: 8f,
                suppressHeadmarkerId: 499u,
                protectObstacleDataIds: RubbleDataIds,
                defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 3692u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>Tracks WhirlingGaol (0x10A3) 8y circle and Imprison (3698) LoS behind surviving rubble.</summary>
        private sealed class WhirlingGaolAndImprisonComponent : EncounterComponent
        {
            private const uint WhirlingGaolDataId = 0x10A3u;
            private const uint AidWhirlingGaol = 3697u;
            private const uint AidImprison = 3698u;
            private const uint AidWhirligig = 3699u;

            private bool _active;
            private ulong _gaolEntityId;
            private Vector2 _gaolPosXZ;
            private float _gaolEndSec;
            private float _imprisonEndSec;

            public WhirlingGaolAndImprisonComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _gaolEntityId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWhirlingGaol);
                sink.RegisterOwnedActionId(AidImprison);
                sink.RegisterOwnedActionId(AidWhirligig);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != WhirlingGaolDataId)
                    return;
                _active = true;
                _gaolEntityId = actor.EntityId;
                _gaolPosXZ = actor.PosXZ;
                _gaolEndSec = nowSec + 6.0f;
                _imprisonEndSec = nowSec + 8.9f;
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == WhirlingGaolDataId)
                    Reset();
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!_active)
                    return;
                if (cast.ActionId == AidWhirlingGaol)
                    _gaolEndSec = nowSec + 13.7f;
                else if (cast.ActionId == AidImprison)
                    _imprisonEndSec = nowSec + 2.1f;
                else if (cast.ActionId == AidWhirligig)
                    Reset();
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > MathF.Max(_gaolEndSec, _imprisonEndSec) + 1.0f)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                if (_gaolEndSec > world.NowSec)
                {
                    var gaolCircle = HazardSpec.Circle(_gaolPosXZ, 8f, world.NowSec, _gaolEndSec, id: AidWhirlingGaol, actionId: AidWhirlingGaol, dangerWeight: 2f);
                    sink.SubmitHazard(in gaolCircle);
                }

                var imprisonEndSec = _imprisonEndSec;
                if (imprisonEndSec <= world.NowSec)
                    return;

                var blockers = default(LineOfSightBlockerBuffer16);
                byte blockerCount = 0;
                for (var i = 0; i < world.Actors.Length && blockerCount < LineOfSightShelterSpec.MaxBlockers; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (!ObstacleProtectionHelper.MatchesProtectedActor(in actor, RubbleDataIds))
                        continue;
                    blockers[blockerCount++] = new LineOfSightBlocker(actor.PosXZ, actor.HitboxRadius > 0.1f ? actor.HitboxRadius : 2.5f);
                }

                if (blockerCount == 0)
                    return;

                var shelter = new LineOfSightShelterSpec
                {
                    Id = AidImprison,
                    Mode = LineOfSightMode.Radial,
                    OriginXZ = _gaolPosXZ,
                    MaxRangeYalms = 60f,
                    StartSec = MathF.Max(world.NowSec, imprisonEndSec - 0.5f),
                    EndSec = imprisonEndSec,
                    SafeInsideHitbox = false,
                    BlockersImpassable = true,
                    DangerWeight = 6f,
                    OwnerEntityId = _gaolEntityId,
                    TargetPartyMask = PartyBitMask.All8,
                    Blockers = blockers,
                    BlockerCount = blockerCount
                };
                sink.SubmitLineOfSightShelter(in shelter);
            }
        }
    }
}
