using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D04vanguard;

/// <summary>
/// Encounter script for Vanguard (Territory 1198, CFC 831).
/// Verified against BossModReborn Dawntrail/Dungeon/D04Vanguard/*.cs.
/// </summary>
public sealed class D04vanguardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d04vanguard";
    public const uint MapTerritoryId = 1198u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D04vanguardEncounterScript()
    {
        RegisterBoss(new D040VanguardLeptocyonModule(), [0x447Au]);
        RegisterBoss(new D040VanguardSentryR7Module(), [0x4479u]);
        RegisterBoss(new D041CommanderR8Module(), [0x411Du]);
        RegisterBoss(new D040VanguardAerostat1Module(), [0x41DAu]);
        RegisterBoss(new D042ProtectorModule(), [0x4237u]);
        RegisterBoss(new D040VanguardAerostat2Module(), [0x43D4u]);
        RegisterBoss(new D043ZanderModule(), [0x411Eu]);
    }

    private sealed class D040VanguardLeptocyonModule : EncounterModule
    {
        public D040VanguardLeptocyonModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-4.985f, 409.665f), 12.965f, 51.665f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D04Vanguard/D040VanguardLeptocyon.cs
            // BMR CalculateModuleAIHints sets all trash target priorities to 0 (default normal targeting).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39017u, HazardShape.Cone, 12f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
        }
    }

    private sealed class D040VanguardSentryR7Module : EncounterModule
    {
        public D040VanguardSentryR7Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(-84.095f, 301.275f), 34.795f, 38.405f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D04Vanguard/D040VanguardSentryR7.cs
            // BMR CalculateModuleAIHints sets all trash target priorities to 0 (default normal targeting).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39018u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 38451u, HazardShape.Donut, 10f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 38051u, HazardShape.Rect, 20f, 2.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 4f));
        }
    }

    private sealed class D041CommanderR8Module : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(-100f, 207f);

        public D041CommanderR8Module()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D04Vanguard/D041CommanderR8.cs
            ActivatePersistentComponent(new ElectrowaveArenaChangeComponent(this, ArenaCenterXZ));
            ActivatePersistentComponent(new EnhancedMobilityComponent(this));
            ActivatePersistentComponent(new RapidRotaryComponent(this, ArenaCenterXZ));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 36573u, 5f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36570u, HazardShape.Circle, 14f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 9f));
            // The cast location is the destination. The charge starts at the sentry.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36569u, HazardShape.Rect, 20f, 2.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true, defaultDurationSec: 6f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36571u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ElectrowaveArenaChangeComponent : EncounterComponent
        {
            private const uint AidElectrowave = 36571u;
            private readonly Vector2 _center;
            private bool _warningActive;
            private float _warningStartSec;
            private float _warningEndSec;

            public ElectrowaveArenaChangeComponent(EncounterModule module, Vector2 center) : base(module)
            {
                _center = center;
            }

            public override void Reset()
            {
                _warningActive = false;
                Module.ClearArenaModifier(10);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidElectrowave);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidElectrowave && Module.CurrentBounds.HalfWidthOrRadius > 19f)
                {
                    _warningActive = true;
                    _warningStartSec = nowSec;
                    _warningEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.4f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x0A && mapEffect.State == 0x00020001u)
                {
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(_center, 17f, 17f));
                    _warningActive = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_warningActive)
                    return;

                EmitRectBorderFrame(sink, _center, 20f, 20f, 17f, 17f, _warningStartSec, _warningEndSec, 0xD0410100u, AidElectrowave);
            }
        }

        private sealed class EnhancedMobilityComponent : EncounterComponent
        {
            private const uint AidMobility1 = 39140u;
            private const uint AidMobility2 = 39141u;
            private const uint AidMobility3 = 36559u;
            private const uint AidMobility4 = 36560u;
            private const uint AidMobility5 = 36563u;
            private const uint AidMobility6 = 36564u;
            private const uint AidMobility7 = 37184u;
            private const uint AidMobility8 = 37191u;

            private struct Entry
            {
                public uint HazardId;
                public uint ActionId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Length;
                public float HalfWidth;
                public float StartSec;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[8];
            private int _count;
            private uint _seq = 1u;

            public EnhancedMobilityComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidMobility1);
                sink.RegisterOwnedActionId(AidMobility2);
                sink.RegisterOwnedActionId(AidMobility3);
                sink.RegisterOwnedActionId(AidMobility4);
                sink.RegisterOwnedActionId(AidMobility5);
                sink.RegisterOwnedActionId(AidMobility6);
                sink.RegisterOwnedActionId(AidMobility7);
                sink.RegisterOwnedActionId(AidMobility8);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                float length;
                float halfWidth;
                switch (cast.ActionId)
                {
                    case AidMobility1:
                    case AidMobility2:
                    case AidMobility3:
                    case AidMobility4:
                        length = 14f;
                        halfWidth = 3f;
                        break;
                    case AidMobility5:
                    case AidMobility6:
                        length = 10f;
                        halfWidth = 7f;
                        break;
                    case AidMobility7:
                    case AidMobility8:
                        length = 20f;
                        halfWidth = 7f;
                        break;
                    default:
                        return;
                }

                if (_count >= _entries.Length)
                    return;

                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f;
                _entries[_count++] = new Entry
                {
                    HazardId = cast.ActionId ^ (_seq++ * 2654435761u),
                    ActionId = cast.ActionId,
                    OriginXZ = origin,
                    FacingRad = cast.RotationRad,
                    Length = length,
                    HalfWidth = halfWidth,
                    StartSec = nowSec,
                    EndSec = endSec
                };

                if (_count >= 2 && _entries[0].EndSec > _entries[1].EndSec)
                {
                    var tmp = _entries[0];
                    _entries[0] = _entries[1];
                    _entries[1] = tmp;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0)
                    return;

                switch (cast.ActionId)
                {
                    case AidMobility1:
                    case AidMobility2:
                    case AidMobility3:
                    case AidMobility4:
                    case AidMobility5:
                    case AidMobility6:
                    case AidMobility7:
                    case AidMobility8:
                        RemoveAt(0);
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var limit = _count > 2 ? 2 : _count;
                for (var i = 0; i < limit; i++)
                {
                    ref readonly var e = ref _entries[i];
                    sink.SubmitHazard(HazardSpec.Rect(
                        e.OriginXZ, e.FacingRad, e.Length, e.HalfWidth, e.StartSec, e.EndSec,
                        id: e.HazardId, dangerWeight: i == 0 ? 2f : 1f, actionId: e.ActionId));
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }

        private sealed class RapidRotaryComponent : EncounterComponent
        {
            private const uint AidMobility1 = 39140u;
            private const uint AidMobility2 = 39141u;
            private const uint AidMobility3 = 36559u;
            private const uint AidMobility4 = 36560u;
            private const uint AidRapidRotaryCone = 36566u;
            private const uint AidRapidRotaryDonutBig = 36567u;
            private const uint AidRapidRotaryDonutSmall = 36565u;
            private const float A60 = MathF.PI / 3f;
            private const float A120 = (MathF.PI * 2f) / 3f;

            private struct Entry
            {
                public uint HazardId;
                public uint ActionId;
                public HazardShape Shape;
                public float OuterRadius;
                public float InnerRadius;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly Vector2 _center;
            private readonly Entry[] _entries = new Entry[12];
            private int _count;
            private uint _seq = 1u;

            public RapidRotaryComponent(EncounterModule module, Vector2 center) : base(module)
            {
                _center = center;
            }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidRapidRotaryCone);
                sink.RegisterOwnedActionId(AidRapidRotaryDonutBig);
                sink.RegisterOwnedActionId(AidRapidRotaryDonutSmall);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                bool isBig;
                float initialAngle;
                switch (cast.ActionId)
                {
                    case AidMobility1:
                        isBig = true;
                        initialAngle = -A60;
                        break;
                    case AidMobility2:
                        isBig = false;
                        initialAngle = A60;
                        break;
                    case AidMobility3:
                        isBig = false;
                        initialAngle = -A60;
                        break;
                    case AidMobility4:
                        isBig = true;
                        initialAngle = A60;
                        break;
                    default:
                        return;
                }

                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f;
                for (var i = 0; i < 3; i++)
                {
                    var activation = castEnd + 1.8f + (i * 0.3f);
                    var angle = MechanicsMath.NormalizeSignedAngle(initialAngle - (i * A120));
                    Enqueue(AidRapidRotaryDonutSmall, HazardShape.DonutSector, 17f, 11f, angle, nowSec, activation);
                    if (isBig)
                        Enqueue(AidRapidRotaryDonutBig, HazardShape.DonutSector, 28f, 17f, angle, nowSec, activation);
                    else
                        Enqueue(AidRapidRotaryCone, HazardShape.Cone, 14f, A60, angle, nowSec, activation);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0)
                    return;

                if (cast.ActionId == AidRapidRotaryCone
                    || cast.ActionId == AidRapidRotaryDonutBig
                    || cast.ActionId == AidRapidRotaryDonutSmall)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_entries[i].ActionId == cast.ActionId)
                        {
                            RemoveAt(i);
                            return;
                        }
                    }
                    RemoveAt(0);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 1.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var weight = (_count > 2 && i < 2) ? 2.5f : 1f;
                    if (e.Shape == HazardShape.DonutSector)
                    {
                        sink.SubmitHazard(new HazardSpec
                        {
                            Id = e.HazardId,
                            ActionId = e.ActionId,
                            Shape = HazardShape.DonutSector,
                            Certainty = HazardCertainty.DeterministicStatic,
                            OriginXZ = _center,
                            FacingRad = e.FacingRad,
                            Param1 = e.OuterRadius,
                            Param2 = e.InnerRadius,
                            Param3 = A60,
                            TargetPartyMask = PartyBitMask.All8,
                            StartSec = e.StartSec,
                            EndSec = e.EndSec,
                            DangerWeight = weight
                        });
                    }
                    else
                    {
                        sink.SubmitHazard(HazardSpec.Cone(
                            _center, e.FacingRad, e.OuterRadius, e.InnerRadius, e.StartSec, e.EndSec,
                            id: e.HazardId, dangerWeight: weight, actionId: e.ActionId));
                    }
                }
            }

            private void Enqueue(uint actionId, HazardShape shape, float outerOrRadius, float innerOrHalfAngle, float facing, float startSec, float endSec)
            {
                if (_count >= _entries.Length)
                    return;
                _entries[_count++] = new Entry
                {
                    HazardId = 0xD0410200u ^ (_seq++ * 2654435761u),
                    ActionId = actionId,
                    Shape = shape,
                    OuterRadius = outerOrRadius,
                    InnerRadius = innerOrHalfAngle,
                    FacingRad = facing,
                    StartSec = startSec,
                    EndSec = endSec
                };
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }
    }

    private sealed class D040VanguardAerostat1Module : EncounterModule
    {
        public D040VanguardAerostat1Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(-50f, -15f), 7.7f, 25f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D04Vanguard/D040VanguardAerostat1.cs
            // BMR CalculateModuleAIHints sets all trash target priorities to 0 (default normal targeting).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 38452u, HazardShape.Donut, 12f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
        }
    }

    private sealed class D042ProtectorModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(0f, -100f);

        public D042ProtectorModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, 14.5f, 22.5f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D04Vanguard/D042Protector.cs
            ActivatePersistentComponent(new ProtectorArenaChangesComponent(this, ArenaCenterXZ));
            ActivatePersistentComponent(new BatteryCircuitComponent(this));
            ActivatePersistentComponent(new AccelerationBombComponent(this));
            ActivatePersistentComponent(new HeavyBlastCannonComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 37349u, 8f, defaultDurationSec: 8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37160u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37350u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39016u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37155u, HazardShape.Rect, 50f, 1f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37156u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37151u, HazardShape.Rect, 26f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 37161u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 37162u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class ProtectorArenaChangesComponent : EncounterComponent
        {
            private const uint AidElectrowave = 37161u;
            private const uint AidElectroshock = 37158u;
            private const float FenceRadius = 0.51f;
            private const float BlinkGuardLeadSec = 1f;

            private static readonly Vector2[] CirclePositions =
            [
                new(12f, -88f), new(8f, -92f), new(4f, -88f), new(0f, -88f), new(-4f, -88f),
                new(-12f, -88f), new(-8f, -92f), new(0f, -92f), new(-4f, -96f), new(0f, -96f),
                new(4f, -96f), new(-4f, -104f), new(0f, -104f), new(4f, -104f), new(-8f, -108f),
                new(-12f, -112f), new(-4f, -112f), new(0f, -108f), new(0f, -112f), new(4f, -112f),
                new(8f, -108f), new(12f, -112f), new(12f, -104f), new(12f, -96f), new(-12f, -96f),
                new(-12f, -104f)
            ];

            private static readonly int[] PairStart =
            [
                0, 7, 5, 13, 17, 11, 21, 14,
                12, 1, 3, 6, 25, 25, 2, 4,
                16, 21, 23, 13, 15, 15, 16,
                24, 0, 0, 2, 22
            ];

            private static readonly int[] PairEnd =
            [
                1, 9, 6, 20, 18, 14, 20, 15,
                17, 10, 7, 8, 5, 11, 5, 8,
                21, 23, 10, 19, 24, 19, 11,
                8, 22, 4, 10, 13
            ];

            private static readonly int[] Pattern1Rects = [6, 7, 8, 9, 10, 11];
            private static readonly int[] Pattern1Circles = [21, 20, 14, 15, 12, 17, 1, 10, 3, 7, 6, 8];

            private static readonly int[] Pattern2Rects = [0, 1, 2, 3, 4, 5];
            private static readonly int[] Pattern2Circles = [0, 1, 7, 9, 5, 6, 13, 20, 17, 18, 11, 14];

            private static readonly int[] Pattern3Rects = [12, 13, 14, 15, 16, 17, 18, 19];
            private static readonly int[] Pattern3Circles = [2, 8, 11, 10, 13, 16];

            private static readonly int[] Pattern4Rects = [20, 21, 22, 23, 24, 25, 26, 27];
            private static readonly int[] Pattern4Circles = [4, 8, 11, 19, 13, 10];

            private readonly Vector2 _center;
            private bool _warningActive;
            private float _warningStartSec;
            private float _warningEndSec;
            private byte _activePattern; // 0 = none, 1..4 = fence patterns
            private bool _fencesPending;
            private bool _fencesSolid;
            private float _fencesActivationSec;

            public ProtectorArenaChangesComponent(EncounterModule module, Vector2 center) : base(module)
            {
                _center = center;
            }

            public override void Reset()
            {
                _warningActive = false;
                _activePattern = 0;
                _fencesPending = false;
                _fencesSolid = false;
                _fencesActivationSec = 0f;
                Module.ClearArenaModifier(11);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidElectrowave);
                sink.RegisterOwnedActionId(AidElectroshock);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidElectrowave && Module.CurrentBounds.HalfLength > 21f)
                {
                    _warningActive = true;
                    _warningStartSec = nowSec;
                    _warningEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.4f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x0C && mapEffect.State == 0x00020001u)
                {
                    ResetToInnerArena();
                    _warningActive = false;
                    return;
                }

                if (mapEffect.Index != 0x0D)
                    return;

                switch (mapEffect.State)
                {
                    case 0x08000400u:
                        PreparePattern(1, mapEffect.ObservedAtSec);
                        break;
                    case 0x01000080u:
                        PreparePattern(2, mapEffect.ObservedAtSec);
                        break;
                    case 0x00020001u:
                        PreparePattern(3, mapEffect.ObservedAtSec);
                        break;
                    case 0x00200010u:
                        PreparePattern(4, mapEffect.ObservedAtSec);
                        break;
                    case 0x02000004u:
                    case 0x10000004u:
                    case 0x00080004u:
                    case 0x00400004u:
                        ResetToInnerArena();
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_fencesPending && world.NowSec >= _fencesActivationSec)
                {
                    _fencesPending = false;
                    _fencesSolid = true;
                    _warningActive = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_warningActive)
                {
                    EmitRectBorderFrame(sink, _center, 14.5f, 22.5f, 12f, 20f, _warningStartSec, _warningEndSec, 0xD0420100u, AidElectrowave);
                }

                if (_activePattern == 0 || (!_fencesPending && !_fencesSolid))
                    return;

                var rects = _activePattern switch
                {
                    1 => Pattern1Rects,
                    2 => Pattern2Rects,
                    3 => Pattern3Rects,
                    _ => Pattern4Rects
                };
                var circles = _activePattern switch
                {
                    1 => Pattern1Circles,
                    2 => Pattern2Circles,
                    3 => Pattern3Circles,
                    _ => Pattern4Circles
                };

                var startSec = world.NowSec;
                var endSec = _fencesPending ? _fencesActivationSec : world.NowSec + 10f;
                var weight = _fencesSolid ? 5f : 2.5f;
                // A delayed return planned during the warning may cross after activation.
                var barrier = new BlinkBarrier(_fencesActivationSec - BlinkGuardLeadSec, world.NowSec + 10f);

                for (var i = 0; i < rects.Length; i++)
                {
                    var idx = rects[i];
                    var a = CirclePositions[PairStart[idx]];
                    var b = CirclePositions[PairEnd[idx]];
                    var mid = (a + b) * 0.5f;
                    var delta = b - a;
                    var halfLen = delta.Length() * 0.5f;
                    var facing = MechanicsMath.FacingFromDirection(delta);
                    sink.SubmitHazard(HazardSpec.Rect(
                        mid, facing, halfLen, FenceRadius, startSec, endSec, backLengthYalms: halfLen,
                        id: 0xD0420200u + (uint)i, dangerWeight: weight, actionId: AidElectroshock)
                        with { BlinkBarrier = barrier });
                }

                for (var i = 0; i < circles.Length; i++)
                {
                    var pos = CirclePositions[circles[i]];
                    sink.SubmitHazard(HazardSpec.Circle(
                        pos, FenceRadius, startSec, endSec,
                        id: 0xD0420300u + (uint)i, dangerWeight: weight, actionId: AidElectroshock)
                        with { BlinkBarrier = barrier });
                }
            }

            private void PreparePattern(byte pattern, float nowSec)
            {
                _activePattern = pattern;
                _fencesPending = true;
                _fencesSolid = false;
                _fencesActivationSec = nowSec + 3f;
                _warningActive = false;
            }

            private void ResetToInnerArena()
            {
                Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(_center, 12f, 20f));
                _activePattern = 0;
                _fencesPending = false;
                _fencesSolid = false;
            }
        }

        private sealed class BatteryCircuitComponent : EncounterComponent
        {
            private const uint AidVisual = 37159u;
            private const uint AidFirst = 37351u;
            private const uint AidRest = 37344u;
            private const float ConeRange = 30f;
            private const float ConeHalfAngle = MathF.PI / 12f; // 15 deg
            private const float StepRad = -11f * (MathF.PI / 180f);
            private const float StepIntervalSec = 0.5f;
            private const int TotalHits = 34;

            // Two opposite casters fire 34 shots each. Advance only the matching cannon.
            private struct Cannon
            {
                public ulong CasterId;
                public Vector2 Origin;
                public float FacingRad;
                public float NextHitSec;
                public int Remaining;
            }

            private readonly Cannon[] _cannons = new Cannon[2];

            public BatteryCircuitComponent(EncounterModule module) : base(module) { }

            public override void Reset() => Array.Clear(_cannons);

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual);
                sink.RegisterOwnedActionId(AidFirst);
                sink.RegisterOwnedActionId(AidRest);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidFirst)
                    return;
                var slot = -1;
                for (var i = 0; i < _cannons.Length; i++)
                {
                    if (_cannons[i].CasterId == caster.EntityId)
                    {
                        slot = i;
                        break;
                    }
                    if (_cannons[i].Remaining == 0)
                        slot = i;
                }
                if (slot < 0)
                    return;

                _cannons[slot] = new Cannon
                {
                    CasterId = caster.EntityId,
                    Origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f,
                    Remaining = TotalHits
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidFirst or AidRest))
                    return;
                for (var i = 0; i < _cannons.Length; i++)
                {
                    ref var cannon = ref _cannons[i];
                    if (cannon.Remaining == 0 || cannon.CasterId != caster.EntityId)
                        continue;
                    if (cannon.Remaining < TotalHits && (cast.ActionId == AidFirst || nowSec < cannon.NextHitSec - 0.25f))
                        return;
                    cannon.Remaining--;
                    cannon.FacingRad = MechanicsMath.NormalizeSignedAngle(cannon.FacingRad + StepRad);
                    cannon.NextHitSec = nowSec + StepIntervalSec;
                    return;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = 0; i < _cannons.Length; i++)
                    if (_cannons[i].Remaining > 0 && world.NowSec > _cannons[i].NextHitSec + 2f)
                        _cannons[i] = default;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                // Keep the two-second lookahead in wave order so both cannons get equal priority.
                for (var step = 0; step < 5; step++)
                {
                    for (var i = 0; i < _cannons.Length; i++)
                    {
                        ref readonly var cannon = ref _cannons[i];
                        if (step >= cannon.Remaining)
                            continue;

                        var shot = TotalHits - cannon.Remaining + step;
                        var facing = MechanicsMath.NormalizeSignedAngle(cannon.FacingRad + step * StepRad);
                        var endSec = MathF.Max(world.NowSec + 0.05f, cannon.NextHitSec) + step * StepIntervalSec;
                        var cone = HazardSpec.Cone(
                            cannon.Origin, facing, ConeRange, ConeHalfAngle,
                            MathF.Max(world.NowSec, endSec - 0.35f), endSec,
                            id: 0xD0420600u + (uint)(i * TotalHits + shot),
                            dangerWeight: step < 2 ? 2.5f : 1f,
                            actionId: shot == 0 ? AidFirst : AidRest);
                        // The radar and stay check need the entire timed sweep. Reuse each
                        // later shot's ID so the host merges its explicit and derived forecasts.
                        sink.SubmitHazard(in cone);
                        if (step > 0)
                            sink.SubmitFutureHazard(in cone);
                    }
                }
            }
        }

        private sealed class AccelerationBombComponent : EncounterComponent
        {
            private const uint SidAccelerationBomb = 3802u;
            private const uint SidAccelerationBombNpc = 4144u;
            private const float StopLeadSec = 0.8f;

            public AccelerationBombComponent(EncounterModule module) : base(module) { }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                // Timers differ per player. The host enforces stillness upon submission.
                if (!world.TryGetStatus(world.Player.EntityId, SidAccelerationBomb, out var bomb)
                    && !world.TryGetStatus(world.Player.EntityId, SidAccelerationBombNpc, out bomb))
                    return;
                if (bomb.RemainingSec > StopLeadSec)
                    return;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Acceleration,
                    OriginXZ = world.Player.PosXZ,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + MathF.Max(0.05f, bomb.RemainingSec),
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }
        }

        private sealed class HeavyBlastCannonComponent : EncounterComponent
        {
            private const uint AidMarker = 37347u;
            private const uint AidResolve = 37345u;
            private const float LengthYalms = 36f;
            private const float HalfWidthYalms = 4f;
            private bool _active;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public HeavyBlastCannonComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidMarker);
                sink.RegisterOwnedActionId(AidResolve);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidMarker && cast.TargetEntityId != 0UL)
                {
                    _active = true;
                    _targetId = cast.TargetEntityId;
                    _startSec = nowSec;
                    _endSec = nowSec + 8f;
                }
                else if (cast.ActionId == AidResolve && _active)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidResolve && cast.TargetEntityId != 0UL)
                {
                    _active = true;
                    _targetId = cast.TargetEntityId;
                    _startSec = nowSec;
                    _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.25f)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetId == 0UL || _targetId == world.Player.EntityId)
                    return;
                if (!world.HasPrimaryBoss || !world.TryFindActor(_targetId, out var target) || target.IsDead)
                    return;

                var sourcePos = world.PrimaryBoss.PosXZ;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.LineStack,
                    OriginXZ = sourcePos,
                    TargetXZ = target.PosXZ,
                    RadiusYalms = HalfWidthYalms,
                    LengthYalms = LengthYalms,
                    MinAlongYalms = 1.5f,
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

    private sealed class D040VanguardAerostat2Module : EncounterModule
    {
        public D040VanguardAerostat2Module()
            : base(ArenaBoundsSpec.CustomMultiDiff(
                new Vector2(39.515f, -298.88f),
                61.315f,
                32.78f,
                [ArenaCutout.Rect(new Vector2(53.415f, -288.05f), 47.415f, 21.95f)]))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D04Vanguard/D040VanguardAerostat2.cs
            // BMR CalculateModuleAIHints sets all trash target priorities to 0 (default normal targeting).
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39017u, HazardShape.Cone, 12f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 38060u, HazardShape.Rect, 50f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 38452u, HazardShape.Donut, 12f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
        }
    }

    private sealed class D043ZanderModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenterXZ = new(90f, -430f);

        public D043ZanderModule()
            : base(ArenaBoundsSpec.CustomDiff(ArenaCenterXZ, 19.5f, 0f, new Vector2(90f, -410f), 20f, 0.85f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Dungeon/D04Vanguard/D043Zander.cs
            ActivatePersistentComponent(new ElectrothermiaArenaChangeComponent(this, ArenaCenterXZ));
            ActivatePersistentComponent(new SlitherbaneBurstComboComponent(this));
            ActivatePersistentComponent(new SaberRushComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37198u, HazardShape.Cone, 19f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36580u, HazardShape.Cone, 19f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36581u, HazardShape.Cone, 19f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36582u, HazardShape.Cone, 19f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36583u, HazardShape.Cone, 19f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.8f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36585u, HazardShape.Cone, 19f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36586u, HazardShape.Cone, 19f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36587u, HazardShape.Cone, 19f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36588u, HazardShape.Cone, 19f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.8f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 37922u, 5f, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36589u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36590u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36574u, HazardShape.Rect, 20f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 36575u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 10f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 39240u, HazardShape.Rect, 20f, 20f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 10.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 36597u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36596u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 36594u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        private sealed class ElectrothermiaArenaChangeComponent : EncounterComponent
        {
            private const uint AidElectrothermia = 36594u;
            private readonly Vector2 _center;
            private bool _warningActive;
            private float _warningStartSec;
            private float _warningEndSec;

            public ElectrothermiaArenaChangeComponent(EncounterModule module, Vector2 center) : base(module)
            {
                _center = center;
            }

            public override void Reset()
            {
                _warningActive = false;
                Module.ClearArenaModifier(12);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidElectrothermia);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidElectrothermia && Module.CurrentBounds.HalfWidthOrRadius > 17f)
                {
                    _warningActive = true;
                    _warningStartSec = nowSec;
                    _warningEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.5f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x00 && mapEffect.State == 0x00020001u)
                {
                    Module.SetArenaModifier(12, 22, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(_center, 17f));
                    _warningActive = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_warningActive)
                    return;
                sink.SubmitHazard(HazardSpec.Donut(_center, 17f, 20f, _warningStartSec, _warningEndSec, id: 0xD0430100u, actionId: AidElectrothermia));
            }
        }

        private sealed class SlitherbaneBurstComboComponent : EncounterComponent
        {
            private const uint AidForeguardCone = 36592u;
            private const uint AidRearguardCone = 36593u;
            private const uint AidBurst2 = 36591u;
            private const uint AidBurst2Repeat = 39241u;
            private const float DegToRad = MathF.PI / 180f;

            private struct Entry
            {
                public uint HazardId;
                public uint ActionId;
                public bool IsCone;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[12];
            private int _count;
            private uint _seq = 1u;

            public SlitherbaneBurstComboComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_entries, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidForeguardCone);
                sink.RegisterOwnedActionId(AidRearguardCone);
                sink.RegisterOwnedActionId(AidBurst2);
                sink.RegisterOwnedActionId(AidBurst2Repeat);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                bool isCone;
                if (cast.ActionId == AidForeguardCone || cast.ActionId == AidRearguardCone)
                    isCone = true;
                else if (cast.ActionId == AidBurst2 || cast.ActionId == AidBurst2Repeat)
                    isCone = false;
                else
                    return;

                if (_count >= _entries.Length)
                    return;

                var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + (isCone ? 4.5f : 11f);
                _entries[_count++] = new Entry
                {
                    HazardId = cast.ActionId ^ (_seq++ * 2654435761u),
                    ActionId = cast.ActionId,
                    IsCone = isCone,
                    OriginXZ = origin,
                    FacingRad = cast.RotationRad,
                    StartSec = nowSec,
                    EndSec = endSec
                };

                // Insertion sort by EndSec ascending (zero-alloc)
                for (var i = 1; i < _count; i++)
                {
                    var key = _entries[i];
                    var j = i - 1;
                    while (j >= 0 && _entries[j].EndSec > key.EndSec)
                    {
                        _entries[j + 1] = _entries[j];
                        j--;
                    }
                    _entries[j + 1] = key;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0)
                    return;
                if (cast.ActionId == AidForeguardCone || cast.ActionId == AidRearguardCone || cast.ActionId == AidBurst2 || cast.ActionId == AidBurst2Repeat)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_entries[i].ActionId == cast.ActionId)
                        {
                            RemoveAt(i);
                            return;
                        }
                    }
                    RemoveAt(0);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                EmitEntry(sink, in _entries[0], _count > 1 ? 2.5f : 1f);
                if (_count > 1)
                {
                    var delta = MathF.Abs(MechanicsMath.NormalizeSignedAngle(_entries[0].FacingRad - (_entries[1].FacingRad + MathF.PI)));
                    if (delta > DegToRad)
                        EmitEntry(sink, in _entries[1], 1f);
                }
            }

            private static void EmitEntry(IMechanicSink sink, in Entry e, float weight)
            {
                if (e.IsCone)
                {
                    sink.SubmitHazard(HazardSpec.Cone(
                        e.OriginXZ, e.FacingRad, 20f, MathF.PI * 0.5f, e.StartSec, e.EndSec,
                        id: e.HazardId, dangerWeight: weight, actionId: e.ActionId));
                }
                else
                {
                    // Arena diameter is 39y (r=19.5y); halfWidth 20f matches 36575 (full 40y width) instead of overly wide 40f halfWidth.
                    sink.SubmitHazard(HazardSpec.Rect(
                        e.OriginXZ, e.FacingRad, 20f, 20f, e.StartSec, e.EndSec,
                        id: e.HazardId, dangerWeight: weight, actionId: e.ActionId));
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_entries, index + 1, _entries, index, remaining);
                _entries[--_count] = default;
            }
        }

        private sealed class SaberRushComponent : EncounterComponent
        {
            private const uint AidSaberRush = 36595u;
            private const uint AidPhaseChangeVisual1 = 36576u;
            private bool _active;
            private ulong _sourceId;
            private ulong _targetId;
            private float _endSec;

            public SaberRushComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _active = false;
                _sourceId = 0UL;
                _targetId = 0UL;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSaberRush);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSaberRush)
                    return;
                _active = true;
                _sourceId = caster.EntityId;
                _targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSaberRush)
                    _active = false;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidPhaseChangeVisual1)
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
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = _sourceId,
                    TargetEntityId = _targetId,
                    ActionOrStatusId = AidSaberRush,
                    TriggerAtSec = _endSec,
                    Severity = 4,
                    HintCode = "tankbuster"
                });
            }
        }
    }

    private static void EmitRectBorderFrame(
        IMechanicSink sink,
        Vector2 center,
        float outerHalfW,
        float outerHalfL,
        float innerHalfW,
        float innerHalfL,
        float startSec,
        float endSec,
        uint baseId,
        uint actionId)
    {
        var stripW = (outerHalfW - innerHalfW) * 0.5f;
        var stripL = (outerHalfL - innerHalfL) * 0.5f;
        if (stripL > 0.05f)
        {
            // North & South border strips
            sink.SubmitHazard(HazardSpec.Rect(new Vector2(center.X, center.Y - innerHalfL - stripL), 0f, stripL, outerHalfW, startSec, endSec, backLengthYalms: stripL, id: baseId, actionId: actionId));
            sink.SubmitHazard(HazardSpec.Rect(new Vector2(center.X, center.Y + innerHalfL + stripL), 0f, stripL, outerHalfW, startSec, endSec, backLengthYalms: stripL, id: baseId + 1u, actionId: actionId));
        }
        if (stripW > 0.05f)
        {
            // West & East border strips
            sink.SubmitHazard(HazardSpec.Rect(new Vector2(center.X - innerHalfW - stripW, center.Y), 0f, innerHalfL, stripW, startSec, endSec, backLengthYalms: innerHalfL, id: baseId + 2u, actionId: actionId));
            sink.SubmitHazard(HazardSpec.Rect(new Vector2(center.X + innerHalfW + stripW, center.Y), 0f, innerHalfL, stripW, startSec, endSec, backLengthYalms: innerHalfL, id: baseId + 3u, actionId: actionId));
        }
    }
}
