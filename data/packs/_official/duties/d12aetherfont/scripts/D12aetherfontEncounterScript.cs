using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D12aetherfont;

/// <summary>
/// Generated from BossModReborn CFC 822 for duty 'd12aetherfont' (Territory 1126).
/// </summary>
public sealed class D12aetherfontEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d12aetherfont";
    public const uint MapTerritoryId = 1126u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D12aetherfontEncounterScript()
    {
        RegisterBoss(new D120HaamOtodusModule(), [0x3EC7u]);
        RegisterBoss(new D120HaamHalonidModule(), [0x3EC9u]);
        RegisterBoss(new D121LyngbakrModule(), [0x3EEBu]);
        RegisterBoss(new D120HaamTrollModule(), [0x3ECBu]);
        RegisterBoss(new D120HaamCrystalModule(), [0x3ECDu]);
        RegisterBoss(new D122ArkasModule(), [0x3EEAu]);
        RegisterBoss(new D120HaamForlornModule(), [0x3ED1u]);
        RegisterBoss(new D123OctomammothModule(), [0x3EAAu]);
    }

    private sealed class D120HaamOtodusModule : EncounterModule
    {
        public D120HaamOtodusModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-409.805f, 398.01f), 33.435f, 42.82f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D12Aetherfont/D120HaamOtodus.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33991u, HazardShape.Cone, 16f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33992u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
        }
    }

    private sealed class D120HaamHalonidModule : EncounterModule
    {
        public D120HaamHalonidModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-360.86f, 265.405f), 53.29f, 37.215f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D12Aetherfont/D120HaamHalonid.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33991u, HazardShape.Cone, 16f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
        }
    }

    private sealed class D121LyngbakrModule : EncounterModule
    {
        public D121LyngbakrModule()
            : base(ArenaBoundsSpec.CustomMultiDiff(
                new Vector2(-322f, 120f),
                19.5f,
                0f,
                [
                    ArenaCutout.Rect(new Vector2(-322f, 99f), 20f, 2.25f),
                    ArenaCutout.Rect(new Vector2(-322f, 140f), 20f, 1.25f)
                ]))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D12Aetherfont/D121Lyngbakr.cs
            ActivatePersistentComponent(new ExplosiveResonantFrequencyComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 33342u, 5f, suppressHeadmarkerId: 96u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 33343u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 161u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33344u, HazardShape.Cone, 40f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 33338u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 33335u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 33345u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class ExplosiveResonantFrequencyComponent : EncounterComponent
        {
            private const uint AidResonant = 33339u;
            private const uint AidExplosive = 33340u;
            private const int MaxEntries = 32;

            private struct FreqEntry
            {
                public ulong CasterId;
                public Vector2 PosXZ;
                public float Radius;
                public float EndSec;
            }

            private readonly FreqEntry[] _entries = new FreqEntry[MaxEntries];
            private int _count;

            public ExplosiveResonantFrequencyComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidResonant);
                sink.RegisterOwnedActionId(AidExplosive);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                float radius;
                if (cast.ActionId == AidResonant)
                    radius = 8f;
                else if (cast.ActionId == AidExplosive)
                    radius = 15f;
                else
                    return;

                if (_count >= MaxEntries)
                    return;

                _entries[_count++] = new FreqEntry
                {
                    CasterId = caster.EntityId,
                    PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    Radius = radius,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + (radius > 10f ? 10f : 5f)
                };
                SortEntries();
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidResonant or AidExplosive))
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].CasterId != caster.EntityId)
                        continue;
                    for (var j = i + 1; j < _count; j++)
                        _entries[j - 1] = _entries[j];
                    _entries[--_count] = default;
                    return;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.25f)
                    {
                        for (var j = i + 1; j < _count; j++)
                            _entries[j - 1] = _entries[j];
                        _entries[--_count] = default;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var deadline = _entries[0].EndSec + 1.0f;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    if (e.EndSec >= deadline)
                        break;

                    sink.SubmitHazard(HazardSpec.Circle(e.PosXZ, e.Radius, world.NowSec, e.EndSec, id: AidResonant + (uint)i, actionId: e.Radius > 10f ? AidExplosive : AidResonant));
                }
            }

            private void SortEntries()
            {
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
        }
    }

    private sealed class D120HaamTrollModule : EncounterModule
    {
        public D120HaamTrollModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(223.685f, 5.97f), 56.715f, 34.15f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D12Aetherfont/D120HaamTroll.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33994u, HazardShape.Cone, 11f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
        }
    }

    private sealed class D120HaamCrystalModule : EncounterModule
    {
        public D120HaamCrystalModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(382.715f, -112.505f), 32.095f, 46.815f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D12Aetherfont/D120HaamCrystal.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33993u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33995u, HazardShape.Cone, 12f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
        }
    }

    private sealed class D122ArkasModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(425f, -440f);
        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            ArenaCenter,
            14.5f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(425f, -424f), 20f, 2.4f),
                ArenaCutout.Rect(new Vector2(425f, -455f), 10f, 1.25f)
            ]);
        private static readonly ArenaBoundsSpec SmallerArena = ArenaBoundsSpec.Circle(ArenaCenter, 10f);

        public D122ArkasModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D12Aetherfont/D122Arkas.cs
            ActivatePersistentComponent(new ArenaChangeComponent(this));
            ActivatePersistentComponent(new ForkedFissuresComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33365u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33367u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33360u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34713u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34321u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34714u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33362u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33363u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new StackWithIconComponent(this, 161u, 34712u, 6f, durationSec: 5.2f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 34605u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 33364u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 33615u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 33368u, StatusId = 0u, HeadmarkerId = 218u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        private sealed class ArenaChangeComponent : EncounterComponent
        {
            private const uint AidBattleCry2 = 33364u;
            private bool _warningActive;
            private float _warningEndSec;
            private bool _shrunk;

            public ArenaChangeComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _warningActive = false;
                _shrunk = false;
                Module.ClearArenaModifier(10);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBattleCry2)
                {
                    _warningActive = true;
                    _warningEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.8f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x00)
                    return;

                if (mapEffect.State == 0x00020001u)
                {
                    _shrunk = true;
                    _warningActive = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, SmallerArena);
                }
                else if (mapEffect.State == 0x00080004u)
                {
                    _shrunk = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, DefaultArena);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_warningActive && world.NowSec > _warningEndSec + 0.2f)
                    _warningActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                sink.SetArenaBounds(_shrunk ? SmallerArena : DefaultArena);
                if (_warningActive)
                {
                    sink.SubmitHazard(HazardSpec.Donut(ArenaCenter, 10f, 15f, world.NowSec, _warningEndSec, id: AidBattleCry2 + 1u, actionId: AidBattleCry2));
                }
            }
        }

        private sealed class ForkedFissuresComponent : EncounterComponent
        {
            private const uint AidForkedFissures = 33361u;
            private const int MaxEntries = 32;

            private static readonly Vector2[] Start01 =
            [
                new(430.357f, -445.557f), new(434.507f, -440.159f), new(430.357f, -445.557f), new(424.561f, -449.554f),
                new(425.887f, -446.107f), new(423.516f, -434.294f), new(430.346f, -445.616f), new(419.902f, -439.485f),
                new(430.357f, -445.557f), new(430.404f, -445.540f), new(429.973f, -432.501f), new(427.648f, -437.101f),
                new(430.357f, -445.557f), new(427.648f, -438.040f), new(424.713f, -449.483f), new(418.756f, -446.251f)
            ];
            private static readonly Vector2[] End01 =
            [
                new(439.200f, -444.602f), new(435.416f, -429.313f), new(429.618f, -454.246f), new(423.240f, -454.887f),
                new(419.303f, -439.078f), new(417.441f, -427.054f), new(424.704f, -444.846f), new(410.757f, -435.294f),
                new(424.643f, -449.577f), new(427.451f, -437.247f), new(424.796f, -425.132f), new(423.148f, -433.951f),
                new(434.867f, -439.109f), new(431.693f, -426.627f), new(418.051f, -446.036f), new(411.063f, -445.579f)
            ];

            private static readonly Vector2[] Start02 =
            [
                new(430.635f, -434.592f), new(430.708f, -434.484f), new(434.518f, -440.005f), new(424.457f, -445.105f),
                new(430.834f, -434.374f), new(431.156f, -439.050f), new(430.599f, -434.383f), new(434.571f, -440.454f),
                new(423.033f, -437.371f), new(422.069f, -437.329f), new(419.287f, -441.464f), new(430.513f, -434.548f),
                new(417.501f, -435.027f), new(431.252f, -446.301f), new(430.458f, -434.360f), new(425.280f, -430.490f)
            ];
            private static readonly Vector2[] End02 =
            [
                new(439.139f, -435.325f), new(422.232f, -437.583f), new(431.083f, -446.983f), new(420.279f, -454.215f),
                new(429.831f, -440.299f), new(424.063f, -445.762f), new(434.379f, -440.269f), new(439.811f, -441.733f),
                new(411.612f, -433.280f), new(418.936f, -441.794f), new(412.070f, -447.532f), new(424.308f, -430.228f),
                new(410.025f, -440.269f), new(430.594f, -453.880f), new(429.587f, -425.834f), new(414.298f, -429.557f)
            ];

            private static readonly Vector2[] Start03 =
            [
                new(419.343f, -434.343f), new(416.325f, -437.829f), new(419.304f, -434.353f), new(427.970f, -434.253f),
                new(430.244f, -447.772f), new(422.523f, -438.223f), new(427.408f, -441.363f), new(419.274f, -434.245f),
                new(422.582f, -432.152f), new(416.350f, -442.222f), new(423.090f, -445.755f), new(419.412f, -434.285f),
                new(419.294f, -434.309f), new(416.470f, -442.448f), new(430.633f, -433.690f), new(431.389f, -439.114f)
            ];
            private static readonly Vector2[] End03 =
            [
                new(410.880f, -435.019f), new(416.312f, -442.557f), new(417.441f, -427.085f), new(437.949f, -432.547f),
                new(436.942f, -448.875f), new(428.031f, -442.039f), new(431.571f, -448.630f), new(430.900f, -426.261f),
                new(428.916f, -434.379f), new(411.032f, -445.457f), new(426.413f, -454.917f), new(422.934f, -438.590f),
                new(416.037f, -438.926f), new(423.941f, -446.738f), new(432.364f, -440.177f), new(439.475f, -443.809f)
            ];

            private static readonly Vector2[] Start04 =
            [
                new(419.293f, -445.661f), new(422.919f, -448.675f), new(419.359f, -445.715f), new(419.333f, -437.250f),
                new(432.791f, -434.820f), new(423.239f, -442.489f), new(426.377f, -437.596f), new(419.335f, -445.663f),
                new(417.162f, -442.421f), new(427.274f, -448.618f), new(430.839f, -441.877f), new(419.292f, -445.596f),
                new(427.482f, -448.548f), new(419.101f, -434.242f), new(424.274f, -433.427f), new(419.326f, -445.681f)
            ];
            private static readonly Vector2[] End04 =
            [
                new(420.035f, -454.124f), new(427.420f, -448.692f), new(412.039f, -447.562f), new(417.533f, -427.085f),
                new(433.860f, -427.970f), new(426.993f, -437.034f), new(433.646f, -433.433f), new(411.276f, -434.165f),
                new(419.394f, -436.118f), new(430.442f, -453.971f), new(439.872f, -438.590f), new(423.667f, -442.039f),
                new(431.815f, -441.032f), new(425.437f, -432.547f), new(428.824f, -425.528f), new(424.002f, -448.966f)
            ];

            private struct FissureEntry
            {
                public Vector2 StartXZ;
                public float FacingRad;
                public float LengthYalms;
                public float EndSec;
            }

            private readonly FissureEntry[] _entries = new FissureEntry[MaxEntries];
            private int _count;

            public ForkedFissuresComponent(EncounterModule module) : base(module) { }

            public override void Reset() => _count = 0;

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidForkedFissures);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State is not (0x00200010u or 0x00020001u))
                    return;

                Vector2[]? starts;
                Vector2[]? ends;
                switch (mapEffect.Index)
                {
                    case 0x01: starts = Start01; ends = End01; break;
                    case 0x02: starts = Start02; ends = End02; break;
                    case 0x03: starts = Start03; ends = End03; break;
                    case 0x04: starts = Start04; ends = End04; break;
                    default: return;
                }

                var endSec = mapEffect.ObservedAtSec + 6f;
                for (var i = 15; i >= 0; i--)
                {
                    if (_count >= MaxEntries)
                        break;
                    var s = starts[i];
                    var e = ends[i];
                    var dir = e - s;
                    _entries[_count++] = new FissureEntry
                    {
                        StartXZ = s,
                        FacingRad = MechanicsMath.FacingFromDirection(dir),
                        LengthYalms = dir.Length(),
                        EndSec = endSec
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count > 0 && cast.ActionId == AidForkedFissures)
                {
                    for (var i = 1; i < _count; i++)
                        _entries[i - 1] = _entries[i];
                    _entries[--_count] = default;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                while (_count > 0 && world.NowSec > _entries[0].EndSec + 1.5f)
                {
                    for (var i = 1; i < _count; i++)
                        _entries[i - 1] = _entries[i];
                    _entries[--_count] = default;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var emitCount = _count > 16 ? 16 : _count;
                for (var i = 0; i < emitCount; i++)
                {
                    ref readonly var e = ref _entries[i];
                    sink.SubmitHazard(HazardSpec.Rect(
                        e.StartXZ, e.FacingRad, e.LengthYalms, 2f, world.NowSec, e.EndSec,
                        id: AidForkedFissures + (uint)i, actionId: AidForkedFissures));
                }
            }
        }
    }

    private sealed class D120HaamForlornModule : EncounterModule
    {
        public D120HaamForlornModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-345.55f, -105.955f), 29.3f, 38.475f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D12Aetherfont/D120HaamForlorn.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33996u, HazardShape.Rect, 12f, 2f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
        }
    }

    private sealed class D123OctomammothModule : EncounterModule
    {
        public D123OctomammothModule()
            : base(ArenaBoundsSpec.CustomMultiDiff(
                new Vector2(-370f, -368f),
                33f,
                0f,
                [
                    ArenaCutout.Circle(new Vector2(-370f, -368f), 17f),
                    ArenaCutout.Rect(new Vector2(-370f, -409f), 40f, 33f)
                ]))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Endwalker/Dungeon/D12Aetherfont/D123Octomammoth.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x3EAAu], priority: 1, kind: PriorityTargetKind.FocusAdd, reasonCode: "boss_priority"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33353u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33351u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 10f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33354u, HazardShape.Cone, 35f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 10f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 34551u, HazardShape.Cone, 35f, 1.571f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 16.5f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 34436u, 6f, suppressHeadmarkerId: 139u, defaultDurationSec: 5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33355u, HazardShape.Donut, 26f, 20f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33348u, HazardShape.Cone, 16f, 1.047f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 9f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 33346u, HazardShape.Rect, 22f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 33356u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }
}
