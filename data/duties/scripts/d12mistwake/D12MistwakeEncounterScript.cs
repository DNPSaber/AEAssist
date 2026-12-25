using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D12Mistwake;

/// <summary>
/// Hand-perfected encounter script for Mistwake (Territory 1314, CFC 1064).
/// Verified 100% against BossModReborn Dawntrail/Dungeon/D12Mistwake/*.cs.
/// </summary>
public sealed class D12MistwakeEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d12mistwake";
    public const uint MapTerritoryId = 1314u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D12MistwakeEncounterScript()
    {
        RegisterBoss(new D121TrenoCatoblepasModule(), [0x4841u]);
        RegisterBoss(new D122AmdusiasModule(), [0x4A77u]);
        RegisterBoss(new D123ThundergustGriffinModule(), [0x4A65u]);
    }

    /// <summary>Boss 1: Treno Catoblepas (square arena with 13 destructible rocks and LoS protection).</summary>
    private sealed class D121TrenoCatoblepasModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(84f, 370f);
        private static readonly ArenaBoundsSpec BaseOuterBounds = ArenaBoundsSpec.Rect(ArenaCenterXZ, 19.5f, 19.5f);
        private static readonly uint[] RockDataIds = [0x4851u, 0x4843u, 0x4842u];

        private static readonly ArenaObstacleCutoutDef[] RockCutouts =
        [
            ArenaObstacleCutoutDef.Rock(0x07, new Vector2(72.000f, 357.500f), 2.5f),
            ArenaObstacleCutoutDef.Rock(0x08, new Vector2(84.000f, 359.000f), 2.0f),
            ArenaObstacleCutoutDef.Rock(0x09, new Vector2(86.000f, 359.000f), 1.5f),
            ArenaObstacleCutoutDef.Rock(0x0A, new Vector2(94.000f, 355.000f), 2.0f),
            ArenaObstacleCutoutDef.Rock(0x0B, new Vector2(97.000f, 363.000f), 1.5f),
            ArenaObstacleCutoutDef.Rock(0x0C, new Vector2(71.500f, 370.000f), 2.0f),
            ArenaObstacleCutoutDef.Rock(0x0D, new Vector2(74.500f, 368.000f), 2.5f),
            ArenaObstacleCutoutDef.Rock(0x0E, new Vector2(90.500f, 370.000f), 1.5f),
            ArenaObstacleCutoutDef.Rock(0x0F, new Vector2(93.000f, 372.000f), 2.0f),
            ArenaObstacleCutoutDef.Rock(0x10, new Vector2(75.000f, 378.000f), 2.5f),
            ArenaObstacleCutoutDef.Rock(0x11, new Vector2(89.500f, 380.000f), 2.0f),
            ArenaObstacleCutoutDef.Rock(0x12, new Vector2(71.500f, 383.000f), 2.0f),
            ArenaObstacleCutoutDef.Rock(0x13, new Vector2(97.000f, 383.000f), 2.5f),
        ];

        public D121TrenoCatoblepasModule()
            : base(BaseOuterBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Dynamic 13-rock cutouts (MapEffect 0x07..0x13 + rock actor destruction tracking)
            ActivatePersistentComponent(new ArenaObstacleTracker(this, BaseOuterBounds, RockDataIds, RockCutouts));

            // BedevilingLight (43330): range 30 radial LoS behind surviving rocks
            ActivatePersistentComponent(new LineOfSightAoeComponent(
                this,
                actionId: 43330u,
                maxRangeYalms: 30f,
                blockerDataIds: RockDataIds,
                mode: LineOfSightMode.Radial,
                safeInsideHitbox: false,
                blockersImpassable: true,
                defaultDurationSec: 7f));

            // ThunderIIAOE (43332): range 5 ground circles
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                actionId: 43332u,
                shape: HazardShape.Circle,
                param1: 5f,
                originSource: AoeOriginSource.CastLocation,
                defaultDurationSec: 5f));

            // ThunderIISpread (43333): range 5 spread, suppress duplicate headmarker 641, protect uncovered rocks
            ActivatePersistentComponent(new SpreadFromCastComponent(
                this,
                actionId: 43333u,
                radiusYalms: 5f,
                suppressHeadmarkerId: 641u,
                protectObstacleDataIds: RockDataIds,
                skipCoveredByActionIds: [43332u],
                skipCoveringRadiusYalms: 5f,
                defaultDurationSec: 5f));

            // ThunderIII (43329): range 4 circle tankbuster, suppress headmarker 342, avoid hitting rocks
            ActivatePersistentComponent(new BaitAwayComponent(
                this,
                shape: HazardShape.Circle,
                param1: 4f,
                actionId: 43329u,
                iconId: 342u,
                isTankBuster: true,
                protectObstacleDataIds: RockDataIds,
                defaultDurationSec: 5f));

            // RayOfLightning (Icon 524 / AID 43334): 50x5 line stack with cone rock-protection shadows
            ActivatePersistentComponent(new LineStackComponent(
                this,
                iconId: 524u,
                resolveActionId: 43334u,
                lengthYalms: 50f,
                halfWidthYalms: 2.5f,
                durationSec: 6.2f,
                protectObstacleDataIds: RockDataIds,
                castActionId: 44825u));

            // Petribreath (43335): range 30 120-degree cone (half-angle 60 deg)
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                actionId: 43335u,
                shape: HazardShape.Cone,
                param1: 30f,
                param2: 60f * (MathF.PI / 180f),
                originSource: AoeOriginSource.CastLocation,
                defaultDurationSec: 5f));

            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 43327u, Severity = 3, HintCode = "d121_earthquake" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 43329u, Severity = 4, HintCode = "d121_thunder_iii" },
            ]));
        }
    }

    /// <summary>Boss 2: Amdusias (circle arena with N/S doorway cutouts, multi-hit stack, FIFO charge queue, poison cloud burst).</summary>
    private sealed class D122AmdusiasModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(281f, -285f);
        private static readonly ArenaCutout[] DoorwayCutouts =
        [
            ArenaCutout.Rect(new Vector2(281f, -305f), 8f, 1.25f),
            ArenaCutout.Rect(new Vector2(281f, -265f), 8f, 1.25f),
        ];

        private static ArenaBoundsSpec BuildBounds() =>
            ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 19.5f, 0f, DoorwayCutouts);

        public D122AmdusiasModule()
            : base(BuildBounds())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // ThunderclapConcerto1/2 (45337 / 45342): range 40 300-degree cone (half-angle 150 deg), Helper cast location
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 45337u, HazardShape.Cone, 40f, 150f * (MathF.PI / 180f), originSource: AoeOriginSource.CastLocation, defaultDurationSec: 5.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 45342u, HazardShape.Cone, 40f, 150f * (MathF.PI / 180f), originSource: AoeOriginSource.CastLocation, defaultDurationSec: 5.5f));

            // Thunder (45343): range 5 spread, suppress headmarker 376
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 45343u, 5f, suppressHeadmarkerId: 376u, defaultDurationSec: 5f));

            // ThunderIII (45353 first + 2x 45354 repeat): 3-hit stack, suppress headmarker 305 so AutoHazardSensor does not forbid the stack target
            ActivatePersistentComponent(new StackWithCastComponent(
                this, 45353u, 6f, repeatActionId: 45354u, repeatCount: 3, suppressHeadmarkerId: 305u, defaultDurationSec: 5f));

            // GallopingThunder (45348 telegraph -> FIFO pop on 45347 EventCast)
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                actionId: 45348u,
                shape: HazardShape.Rect,
                param1: 20f,
                param2: 2.5f,
                originSource: AoeOriginSource.SourceActor,
                isChargeRect: true,
                defaultDurationSec: 1.5f,
                delayAfterCastSec: 8.7f,
                staggerStepSec: 0.5f,
                clearOnEventCastActionId: 45347u));

            // PoisonCloud (0x4A78, SID 2536) early telegraph -> Burst (45349) R9 circle
            ActivatePersistentComponent(new PoisonCloudBurstComponent(this));

            // Suppress boss visual casts and single-target tankbuster headmarker 218 from generic auto-hazard sensing
            ActivatePersistentComponent(new OwnedIdsSuppressionComponent(
                this,
                actionIds: [45336u, 45341u, 45344u, 45346u, 45350u, 45352u, 45355u],
                headmarkerIds: [218u]));

            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 45351u, Severity = 3, HintCode = "d122_thunder_iv" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 45345u, Severity = 3, HintCode = "d122_bio_ii" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 45356u, Severity = 4, HintCode = "d122_shockbolt" },
            ]));
        }

        private sealed class PoisonCloudBurstComponent : EncounterComponent
        {
            private const uint SidBurst = 2536u;
            private const uint AidBurst = 45349u;
            private const int MaxClouds = 12;

            private struct CloudEntry
            {
                public ulong EntityId;
                public uint HazardId;
                public Vector2 PosXZ;
                public float StartSec;
                public float EndSec;
            }

            private readonly CloudEntry[] _clouds = new CloudEntry[MaxClouds];
            private int _count;
            private uint _seq = 1u;

            public PoisonCloudBurstComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_clouds, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidBurst);

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidBurst || _count >= MaxClouds)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_clouds[i].EntityId == actor.EntityId)
                        return;
                }

                var endSec = nowSec + 4.5f;
                _clouds[_count++] = new CloudEntry
                {
                    EntityId = actor.EntityId,
                    HazardId = 0x122000u + _seq++,
                    PosXZ = actor.PosXZ,
                    StartSec = MathF.Max(nowSec, endSec - 0.35f),
                    EndSec = endSec
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidBurst)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_clouds[i].EntityId == caster.EntityId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
                if (_count > 0)
                    RemoveAt(0);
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
                        c.PosXZ, 9f, c.StartSec, c.EndSec,
                        HazardCertainty.DeterministicStatic, c.EntityId, c.HazardId, dangerWeight: 2f));
                }
            }

            private void RemoveAt(int idx)
            {
                var rem = _count - idx - 1;
                if (rem > 0)
                    Array.Copy(_clouds, idx + 1, _clouds, idx, rem);
                _clouds[--_count] = default;
            }
        }
    }

    /// <summary>Boss 3: Thundergust Griffin (shrinking circle, split left/right KB, Rush-gated ElectrogeneticForce, ShockStorm early preview).</summary>
    private sealed class D123ThundergustGriffinModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(281f, -620f);
        private static readonly ArenaCutout[] SouthCutout = [ArenaCutout.Rect(new Vector2(281f, -590f), 8f, 1.25f)];

        private static ArenaBoundsSpec BuildInitialBounds() =>
            ArenaBoundsSpec.CustomMultiDiff(ArenaCenterXZ, 29.5f, 0f, SouthCutout);

        public D123ThundergustGriffinModule()
            : base(BuildInitialBounds())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // ArenaChange: Thunderspark (45291) donut warning (20..30) -> MapEffect 0x17=0x00020001 shrink to R20
            ActivatePersistentComponent(new ThundergustArenaChangeComponent(this));

            // LightningBoltAOE (45293) & LightningBoltSpread (46856, suppress headmarker 558)
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45293u, HazardShape.Circle, 5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 46856u, 5f, suppressHeadmarkerId: 558u, defaultDurationSec: 5f));

            // Thunderbolt1/2/3 (45296/45297/45298): 92x6 rect from Helper cast location
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45296u, HazardShape.Rect, 92f, 3f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 5.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45297u, HazardShape.Rect, 92f, 3f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 5.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45298u, HazardShape.Rect, 92f, 3f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 5.5f));

            // Rush (45302): 40x10 rect; ElectrogeneticForce (45304): 40x18 rect gated while Rush is active (both from Helper cast location)
            ActivatePersistentComponent(new SimpleAoeComponent(this, 45302u, HazardShape.Rect, 40f, 5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this, 45304u, HazardShape.Rect, 40f, 9f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 9.6f, gateWhileCastingActionIds: [45302u]));

            // ElectrifyingFlight (47022): split left/right 12y knockback anchored at arena center (rot+90 / rot-90)
            ActivatePersistentComponent(new KnockbackComponent(this, 47022u, 12f, isRadial: false, isSplitLeftRight: true, fixedOriginXZ: ArenaCenterXZ));

            // ShockStorm (0x4A67) early preview -> StormSurge (45299) 50x10 rect
            ActivatePersistentComponent(new ShockStormSurgeComponent(this));

            // Suppress visual-only casts (ThunderboltVisual1/2/3 = 46944/46943/46945, HighVolts, ThunderingRoar, FulgurousFall, Teleport) and TB headmarker 218
            ActivatePersistentComponent(new OwnedIdsSuppressionComponent(
                this,
                actionIds: [45292u, 45295u, 46943u, 46944u, 46945u, 45300u, 45301u],
                headmarkerIds: [218u]));

            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 45291u, Severity = 3, HintCode = "d123_thunderspark" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 45305u, Severity = 4, HintCode = "d123_golden_talons" },
            ]));
        }

        private sealed class ThundergustArenaChangeComponent : EncounterComponent
        {
            private const uint AidThunderspark = 45291u;
            private bool _shrunk;
            private bool _warningActive;
            private float _warnStartSec;
            private float _warnEndSec;

            public ThundergustArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _shrunk = false;
                _warningActive = false;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidThunderspark || _shrunk)
                    return;
                _warningActive = true;
                _warnEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.7f;
                _warnStartSec = MathF.Max(nowSec, _warnEndSec - 0.35f);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x17 && mapEffect.State == 0x00020001u)
                {
                    _shrunk = true;
                    _warningActive = false;
                    Module.SetCurrentBounds(ArenaBoundsSpec.Circle(ArenaCenterXZ, 20f));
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
                    sink.SetArenaBounds(ArenaBoundsSpec.Circle(ArenaCenterXZ, 20f));
                if (_warningActive)
                {
                    sink.SubmitHazard(HazardSpec.Donut(
                        ArenaCenterXZ, 20f, 30f, _warnStartSec, _warnEndSec,
                        HazardCertainty.DeterministicStatic, 0UL, 0x123001u, dangerWeight: 2f));
                }
            }
        }

        private sealed class ShockStormSurgeComponent : EncounterComponent
        {
            private const uint OidShockStorm = 0x4A67u;
            private const uint AidStormSurge = 45299u;
            private bool _active;
            private ulong _actorId;
            private Vector2 _posXZ;
            private float _facingRad;
            private float _startSec;
            private float _endSec;

            public ShockStormSurgeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _actorId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidStormSurge);

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidShockStorm)
                    return;
                _active = true;
                _actorId = actor.EntityId;
                _posXZ = actor.PosXZ;
                _facingRad = actor.FacingRad;
                _endSec = nowSec + 6.0f;
                _startSec = MathF.Max(nowSec, _endSec - 0.35f);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidStormSurge)
                    _active = false;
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
                sink.SubmitHazard(HazardSpec.Rect(
                    _posXZ, _facingRad, 50f, 5f, 0f, _startSec, _endSec,
                    HazardCertainty.DeterministicStatic, _actorId, 0x123100u, dangerWeight: 2f));
            }
        }
    }

    /// <summary>Registers visual-only action IDs and handled headmarker IDs so AutoHazardSensor does not emit spurious hazards.</summary>
    private sealed class OwnedIdsSuppressionComponent : EncounterComponent
    {
        private readonly uint[] _actionIds;
        private readonly uint[] _headmarkerIds;

        public OwnedIdsSuppressionComponent(EncounterModule module, uint[]? actionIds = null, uint[]? headmarkerIds = null)
            : base(module)
        {
            _actionIds = actionIds ?? [];
            _headmarkerIds = headmarkerIds ?? [];
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
                sink.RegisterOwnedActionId(_actionIds[i]);
            for (var i = 0; i < _headmarkerIds.Length; i++)
                sink.RegisterOwnedHeadmarkerId(_headmarkerIds[i]);
        }
    }
}
