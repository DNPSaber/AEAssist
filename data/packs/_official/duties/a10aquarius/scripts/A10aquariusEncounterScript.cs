using System.Collections.Generic;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.A10aquarius;

/// <summary>
/// ECS encounter script for duty 'a10aquarius' (The Jeweled Crozier - Jeuno: The First Walk, CFC 1015, Territory 1248).
/// Implements custom mechanics for all four bosses (Prishe, Fafnir, Ark Angels, Shadow Lord)
/// and keeps the generated trash modules intact.
/// </summary>
public sealed class A10aquariusEncounterScript : MultiBossEncounterScript
{
    public const string Key = "a10aquarius";
    public const uint MapTerritoryId = 1248u;

    private const float DegToRad = MathF.PI / 180f;
    private const float SnapshotWindowSec = 0.35f;

    // Matches SimpleAoeComponent convention: StartSec is snapshot time (end - 0.35s), not cast start.
    private static float SnapStart(float nowSec, float endSec) => MathF.Max(nowSec, endSec - SnapshotWindowSec);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public A10aquariusEncounterScript()
    {
        RegisterBoss(new A10VanguardPathfinderModule(), [0x4689u]);
        RegisterBoss(new A11PrisheModule(), [0x4673u]);
        RegisterBoss(new A10AquariusModule(), [0x468Fu]);
        RegisterBoss(new A12FafnirModule(), [0x41E5u]);
        RegisterBoss(new A10GroundskeeperModule(), [0x4691u]);
        RegisterBoss(new A10DespotModule(), [0x4692u]);
        RegisterBoss(new A13ArkAngelsModule(), [0x4681u, 0x4682u, 0x4683u, 0x4684u, 0x4685u]);
        RegisterBoss(new A14ShadowLordModule(), [0x4657u]);
    }

    private sealed class A10VanguardPathfinderModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10VanguardPathfinderModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(802.28f, 621.41f), new Vector2(807.98f, 621.43f), new Vector2(808.32f, 621.98f), new Vector2(808.56f, 622.62f), new Vector2(808.64f, 623.2f), new Vector2(809.14f, 623.53f), new Vector2(810.36f, 624.09f), new Vector2(810.09f, 646.5f), new Vector2(810f, 647.29f), new Vector2(808.77f, 647.07f), new Vector2(808.08f, 647.17f), new Vector2(807.4f, 647.06f), new Vector2(806.74f, 647.02f), new Vector2(806.27f, 647.33f), new Vector2(806.01f, 647.89f), new Vector2(806.11f, 648.49f), new Vector2(806.03f, 649.7f), new Vector2(806.09f, 650.38f), new Vector2(806.01f, 651.1f), new Vector2(806.2f, 651.76f), new Vector2(806.13f, 652.28f), new Vector2(806.1f, 654.22f), new Vector2(806.01f, 654.95f), new Vector2(806.17f, 655.57f), new Vector2(806.07f, 656.1f), new Vector2(806.04f, 656.77f), new Vector2(806.14f, 657.43f), new Vector2(806f, 658.08f), new Vector2(806.21f, 658.65f), new Vector2(806.74f, 658.99f), new Vector2(807.37f, 659.25f), new Vector2(810.04f, 663.57f), new Vector2(810.94f, 665.41f), new Vector2(810.98f, 666.15f), new Vector2(810.72f, 666.58f), new Vector2(810.24f, 667.14f), new Vector2(809.71f, 667.65f), new Vector2(809.29f, 667.93f), new Vector2(808.83f, 668.14f), new Vector2(808.33f, 668.23f), new Vector2(792.56f, 668.1f), new Vector2(791.87f, 668.18f), new Vector2(791.4f, 667.68f), new Vector2(791.2f, 666.38f), new Vector2(791.52f, 658.97f), new Vector2(791.58f, 655.73f), new Vector2(791.53f, 655.03f), new Vector2(791.53f, 650.9f), new Vector2(791.59f, 647.85f), new Vector2(791.5f, 647.25f), new Vector2(791.14f, 646.8f), new Vector2(790.64f, 646.9f), new Vector2(790.1f, 644.4f), new Vector2(790.06f, 643.72f), new Vector2(790.36f, 638.9f), new Vector2(790.51f, 638.16f), new Vector2(791f, 638.04f), new Vector2(793.05f, 637.93f), new Vector2(793.69f, 637.85f), new Vector2(793.91f, 636.67f), new Vector2(793.78f, 636.05f), new Vector2(793.89f, 635.54f), new Vector2(793.99f, 634.85f), new Vector2(793.86f, 634.16f), new Vector2(794f, 633.46f), new Vector2(793.88f, 632.76f), new Vector2(793.99f, 632.05f), new Vector2(793.84f, 631.42f), new Vector2(793.32f, 631.02f), new Vector2(792.9f, 630.47f), new Vector2(792.26f, 630.45f), new Vector2(791.17f, 631.07f), new Vector2(790.72f, 630.82f), new Vector2(790.39f, 630.15f), new Vector2(790.12f, 629.47f), new Vector2(789.76f, 628.14f), new Vector2(789.53f, 627.49f), new Vector2(788.77f, 626.62f), new Vector2(788.84f, 625.36f), new Vector2(789.15f, 624.94f), new Vector2(790.4f, 624.3f), new Vector2(790.66f, 623.66f), new Vector2(790.86f, 623f), new Vector2(790.61f, 622.49f), new Vector2(791.1f, 622.42f), new Vector2(791.62f, 622.18f), new Vector2(791.71f, 621.53f), new Vector2(802.28f, 621.41f) }])))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A10Trash/A10VanguardPathfinder.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(802.28f, 621.41f), new Vector2(807.98f, 621.43f), new Vector2(808.32f, 621.98f), new Vector2(808.56f, 622.62f), new Vector2(808.64f, 623.2f), new Vector2(809.14f, 623.53f), new Vector2(810.36f, 624.09f), new Vector2(810.09f, 646.5f), new Vector2(810f, 647.29f), new Vector2(808.77f, 647.07f), new Vector2(808.08f, 647.17f), new Vector2(807.4f, 647.06f), new Vector2(806.74f, 647.02f), new Vector2(806.27f, 647.33f), new Vector2(806.01f, 647.89f), new Vector2(806.11f, 648.49f), new Vector2(806.03f, 649.7f), new Vector2(806.09f, 650.38f), new Vector2(806.01f, 651.1f), new Vector2(806.2f, 651.76f), new Vector2(806.13f, 652.28f), new Vector2(806.1f, 654.22f), new Vector2(806.01f, 654.95f), new Vector2(806.17f, 655.57f), new Vector2(806.07f, 656.1f), new Vector2(806.04f, 656.77f), new Vector2(806.14f, 657.43f), new Vector2(806f, 658.08f), new Vector2(806.21f, 658.65f), new Vector2(806.74f, 658.99f), new Vector2(807.37f, 659.25f), new Vector2(810.04f, 663.57f), new Vector2(810.94f, 665.41f), new Vector2(810.98f, 666.15f), new Vector2(810.72f, 666.58f), new Vector2(810.24f, 667.14f), new Vector2(809.71f, 667.65f), new Vector2(809.29f, 667.93f), new Vector2(808.83f, 668.14f), new Vector2(808.33f, 668.23f), new Vector2(792.56f, 668.1f), new Vector2(791.87f, 668.18f), new Vector2(791.4f, 667.68f), new Vector2(791.2f, 666.38f), new Vector2(791.52f, 658.97f), new Vector2(791.58f, 655.73f), new Vector2(791.53f, 655.03f), new Vector2(791.53f, 650.9f), new Vector2(791.59f, 647.85f), new Vector2(791.5f, 647.25f), new Vector2(791.14f, 646.8f), new Vector2(790.64f, 646.9f), new Vector2(790.1f, 644.4f), new Vector2(790.06f, 643.72f), new Vector2(790.36f, 638.9f), new Vector2(790.51f, 638.16f), new Vector2(791f, 638.04f), new Vector2(793.05f, 637.93f), new Vector2(793.69f, 637.85f), new Vector2(793.91f, 636.67f), new Vector2(793.78f, 636.05f), new Vector2(793.89f, 635.54f), new Vector2(793.99f, 634.85f), new Vector2(793.86f, 634.16f), new Vector2(794f, 633.46f), new Vector2(793.88f, 632.76f), new Vector2(793.99f, 632.05f), new Vector2(793.84f, 631.42f), new Vector2(793.32f, 631.02f), new Vector2(792.9f, 630.47f), new Vector2(792.26f, 630.45f), new Vector2(791.17f, 631.07f), new Vector2(790.72f, 630.82f), new Vector2(790.39f, 630.15f), new Vector2(790.12f, 629.47f), new Vector2(789.76f, 628.14f), new Vector2(789.53f, 627.49f), new Vector2(788.77f, 626.62f), new Vector2(788.84f, 625.36f), new Vector2(789.15f, 624.94f), new Vector2(790.4f, 624.3f), new Vector2(790.66f, 623.66f), new Vector2(790.86f, 623f), new Vector2(790.61f, 622.49f), new Vector2(791.1f, 622.42f), new Vector2(791.62f, 622.18f), new Vector2(791.71f, 621.53f), new Vector2(802.28f, 621.41f) }])));
            b.Oid(0x4689u, 10, isBoss: true);
            b.SimpleAoe(41655u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41652u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }
    }

    // =========================================================================
    // Boss 1: Prishe (OID 0x4673, Center (800, 400), Base Rect 35x35)
    // =========================================================================
    private sealed class A11PrisheModule : EcsEncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(800f, 400f);
        private const ushort ModIdArena = 0x1101;
        private const short ModPrioArena = 10;

        // Disjoint union polygons (no shared internal seams) for the two Crystalline Thorns layouts.
        private static readonly ComplexPolygonArena ThornArenaStateA = ComplexPolygonArena.Create(
        [
            [
                new(785f, 395f), new(795f, 395f), new(795f, 385f), new(815f, 385f),
                new(815f, 405f), new(805f, 405f), new(805f, 415f), new(785f, 415f)
            ],
            [
                new(795f, 425f), new(825f, 425f), new(825f, 405f),
                new(835f, 405f), new(835f, 435f), new(795f, 435f)
            ],
            [
                new(765f, 365f), new(805f, 365f), new(805f, 375f),
                new(775f, 375f), new(775f, 395f), new(765f, 395f)
            ]
        ]);

        private static readonly ComplexPolygonArena ThornArenaStateB = ComplexPolygonArena.Create(
        [
            [
                new(785f, 385f), new(805f, 385f), new(805f, 395f), new(815f, 395f),
                new(815f, 415f), new(795f, 415f), new(795f, 405f), new(785f, 405f)
            ],
            [
                new(805f, 365f), new(835f, 365f), new(835f, 405f),
                new(825f, 405f), new(825f, 375f), new(805f, 375f)
            ],
            [
                new(765f, 395f), new(775f, 395f), new(775f, 425f),
                new(795f, 425f), new(795f, 435f), new(765f, 435f)
            ]
        ]);

        private PrisheArenaChangesComponent? _arenaChanges;

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A11PrisheModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 35f, 35f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenter, 35f, 35f));
            b.Oid(0x4673u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40954u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40935u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            _arenaChanges = new PrisheArenaChangesComponent(this);
            ActivatePersistentComponent(_arenaChanges);
            ActivatePersistentComponent(new KnuckleSandwichComponent(this));
            ActivatePersistentComponent(new AuroralUppercutComponent(this, _arenaChanges));
            ActivatePersistentComponent(new BanishStormComponent(this));
            ActivatePersistentComponent(new PrisheExplosionComponent(this));
            ActivatePersistentComponent(new AsuranFistsComponent(this));
            ActivatePersistentComponent(new PrisheMiscOwnedComponent(this));
            ActivatePersistentComponent(new SharedTankbusterComponent(this, 6f, actionId: 40957u, iconId: 570u));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 40963u, 6f, suppressHeadmarkerId: 215u));
        }

        private sealed class PrisheArenaChangesComponent(A11PrisheModule module) : EncounterComponent(module)
        {
            public const uint AidCrystallineThorns = 40948u;
            public const uint AidThornbite = 40949u;

            public uint ActiveThornState;
            private uint _previewState;
            private float _previewEndSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                ActiveThornState = 0u;
                _previewState = 0u;
                _previewEndSec = 0f;
                Module.ClearArenaModifier(ModIdArena);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCrystallineThorns);
                sink.RegisterOwnedActionId(AidThornbite);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index != 0x01)
                    return;

                switch (mapEffect.State)
                {
                    case 0x00020001u:
                    case 0x02000100u:
                        _previewState = mapEffect.State;
                        _previewEndSec = mapEffect.ObservedAtSec + 5.5f;
                        break;
                    case 0x00200010u:
                    {
                        _previewState = 0u;
                        ActiveThornState = mapEffect.State;
                        var spec = ArenaBoundsSpec.FromComplexPolygon(ThornArenaStateA);
                        Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in spec);
                        break;
                    }
                    case 0x08000400u:
                    {
                        _previewState = 0u;
                        ActiveThornState = mapEffect.State;
                        var spec = ArenaBoundsSpec.FromComplexPolygon(ThornArenaStateB);
                        Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in spec);
                        break;
                    }
                    case 0x00080004u:
                    case 0x00800004u:
                        _previewState = 0u;
                        ActiveThornState = 0u;
                        Module.ClearArenaModifier(ModIdArena);
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_previewState != 0u && world.NowSec > _previewEndSec)
                    _previewState = 0u;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_previewState == 0u)
                    return;

                // Guide player into the nearer safe middle square while thorns preview is up.
                Vector2 sqA, sqB;
                if (_previewState == 0x00020001u)
                {
                    sqA = new Vector2(795f, 405f);
                    sqB = new Vector2(805f, 395f);
                }
                else
                {
                    sqA = new Vector2(795f, 395f);
                    sqB = new Vector2(805f, 405f);
                }

                var dA = Vector2.DistanceSquared(world.Player.PosXZ, sqA);
                var dB = Vector2.DistanceSquared(world.Player.PosXZ, sqB);
                var target = dA <= dB ? sqA : sqB;

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = target,
                    RadiusYalms = 6f,
                    DeadbandYalms = 1.5f,
                    Weight = 4f,
                    StartSec = world.NowSec,
                    EndSec = _previewEndSec,
                    IsMandatory = false
                });
            }
        }

        private sealed class KnuckleSandwichComponent(A11PrisheModule module) : EncounterComponent(module)
        {
            private struct Entry
            {
                public uint ActionId;
                public Vector2 Origin;
                public bool IsDonut;
                public float OuterRadius;
                public float InnerRadius;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[4];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _entries.Length);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                for (var aid = 40936u; aid <= 40944u; aid++)
                    sink.RegisterOwnedActionId(aid);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var isDonut = false;
                float outer;
                float inner = 0f;
                switch (cast.ActionId)
                {
                    case 40939u: outer = 9f; break;
                    case 40940u: outer = 18f; break;
                    case 40941u: outer = 27f; break;
                    case 40942u: isDonut = true; inner = 9f; outer = 60f; break;
                    case 40943u: isDonut = true; inner = 18f; outer = 60f; break;
                    case 40944u: isDonut = true; inner = 27f; outer = 60f; break;
                    default: return;
                }

                if (_count >= _entries.Length)
                    return;

                _entries[_count++] = new Entry
                {
                    ActionId = cast.ActionId,
                    Origin = cast.LocationXZ != Vector2.Zero ? cast.LocationXZ : caster.PosXZ,
                    IsDonut = isDonut,
                    OuterRadius = outer,
                    InnerRadius = inner,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + (isDonut ? 14.5f : 13.0f)
                };
                SortByEndSec();
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is < 40939u or > 40944u)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].ActionId == cast.ActionId)
                    {
                        RemoveAt(i);
                        return;
                    }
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

                ref readonly var first = ref _entries[0];
                var firstHazard = first.IsDonut
                    ? HazardSpec.Donut(first.Origin, first.InnerRadius, first.OuterRadius, SnapStart(world.NowSec, first.EndSec), first.EndSec, actionId: first.ActionId)
                    : HazardSpec.Circle(first.Origin, first.OuterRadius, SnapStart(world.NowSec, first.EndSec), first.EndSec, actionId: first.ActionId);
                sink.SubmitHazard(in firstHazard);

                if (_count > 1)
                {
                    ref readonly var second = ref _entries[1];
                    var secondStart = MathF.Max(first.EndSec, second.EndSec - SnapshotWindowSec);
                    var secondHazard = second.IsDonut
                        ? HazardSpec.Donut(second.Origin, second.InnerRadius, second.OuterRadius, secondStart, second.EndSec, actionId: second.ActionId)
                        : HazardSpec.Circle(second.Origin, second.OuterRadius, secondStart, second.EndSec, actionId: second.ActionId);
                    sink.SubmitFutureHazard(in secondHazard);

                    // Stay just outside the first circle edge so stepping inside the follow-up donut is immediate.
                    if (!first.IsDonut && second.IsDonut)
                    {
                        var delta = world.Player.PosXZ - first.Origin;
                        var len = delta.Length();
                        var dir = len > 0.1f ? delta / len : new Vector2(0f, 1f);
                        var waitDist = second.InnerRadius + 1.5f;
                        var waitPos = first.Origin + (dir * waitDist);
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = waitPos,
                            RadiusYalms = 1.5f,
                            DeadbandYalms = 0.75f,
                            Weight = 3.5f,
                            StartSec = world.NowSec,
                            EndSec = first.EndSec,
                            IsMandatory = false
                        });
                    }
                }
            }

            private void SortByEndSec()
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

            private void RemoveAt(int idx)
            {
                for (var i = idx + 1; i < _count; i++)
                    _entries[i - 1] = _entries[i];
                _count--;
            }
        }

        private sealed class AuroralUppercutComponent(A11PrisheModule module, PrisheArenaChangesComponent arenaChanges) : EncounterComponent(module)
        {
            private const uint SidKnockback = 3517u;
            private bool _active;
            private float _distance;
            private float _endSec;
            private uint _actionId;
            private Vector2 _safeLaunchPos;
            private bool _hasSafeLaunch;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _active = false;
                _distance = 0f;
                _endSec = 0f;
                _actionId = 0u;
                _hasSafeLaunch = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(40950u);
                sink.RegisterOwnedActionId(40951u);
                sink.RegisterOwnedActionId(40952u);
                sink.RegisterOwnedActionId(40953u);
                sink.RegisterOwnedTetherId(297u);
                sink.RegisterOwnedTetherId(215u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var dist = cast.ActionId switch
                {
                    40950u => 12f,
                    40951u => 25f,
                    40952u => 38f,
                    _ => 0f
                };
                if (dist <= 0f)
                    return;

                _active = true;
                _distance = dist;
                _actionId = cast.ActionId;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 11.4f) + 1.6f;
                _hasSafeLaunch = false;
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (_active && status.StatusId == SidKnockback)
                {
                    _active = false;
                    _hasSafeLaunch = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_active)
                    return;
                if (world.NowSec > _endSec + 1.0f || (world.HasPrimaryBoss && !world.PrimaryBoss.IsTargetable && world.PrimaryBoss.CurrentHp <= 1))
                {
                    _active = false;
                    _hasSafeLaunch = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    ActionId = _actionId,
                    OriginXZ = ArenaCenter,
                    DistanceYalms = _distance,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = false,
                    TargetPartyMask = PartyBitMask.All8
                });

                var poly = arenaChanges.ActiveThornState switch
                {
                    0x00200010u => ThornArenaStateA,
                    0x08000400u => ThornArenaStateB,
                    _ => null
                };

                if (poly is not null)
                {
                    _safeLaunchPos = FindBestSafeLaunchPoint(poly, world.Player.PosXZ, _distance);
                    _hasSafeLaunch = true;
                }

                if (_hasSafeLaunch)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = _safeLaunchPos,
                        RadiusYalms = 1.25f,
                        DeadbandYalms = 0.5f,
                        Weight = 8f,
                        StartSec = world.NowSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                }
            }

            private static Vector2 FindBestSafeLaunchPoint(ComplexPolygonArena poly, Vector2 playerPos, float kbDistance)
            {
                var bestPos = ArenaCenter;
                var bestScore = float.NegativeInfinity;
                const float inset = 0.8f;

                // Sample launch points inside the middle region across 32 angles and 8 radii.
                for (var ri = 0; ri < 8; ri++)
                {
                    var r = 1.5f + (ri * 1.4f);
                    for (var ai = 0; ai < 32; ai++)
                    {
                        var ang = ai * (MathF.PI * 2f / 32f);
                        var dir = new Vector2(MathF.Sin(ang), MathF.Cos(ang));
                        var launch = ArenaCenter + (dir * r);
                        if (poly.SignedDistance(launch, inset) < 0f)
                            continue;
                        var landing = launch + (dir * kbDistance);
                        var landClearance = poly.SignedDistance(landing, inset);
                        if (landClearance < 0f)
                            continue;

                        // Prefer generous landing clearance first, then closer distance to current player position.
                        var score = (MathF.Min(landClearance, 4f) * 3f) - (Vector2.Distance(playerPos, launch) * 0.25f);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestPos = launch;
                        }
                    }
                }

                return bestPos;
            }
        }

        private sealed class BanishStormComponent(A11PrisheModule module) : EncounterComponent(module)
        {
            private const uint AidBanishStorm = 40946u;
            private const uint AidBanish = 40947u;
            private const int MaxLines = 24;
            private const float OrbRadius = 6f;

            private struct Line
            {
                public Vector2 Next;
                public Vector2 Advance;
                public float NextExplosionSec;
                public float TimeToMoveSec;
                public int ExplosionsLeft;
            }

            private static readonly Vector2[] RodPositions =
            [
                new(815f, 415f), new(800f, 385f), new(785f, 400f),
                new(785f, 385f), new(815f, 400f), new(800f, 415f)
            ];

            private static readonly Vector2[] RodDirections =
            [
                Dir(-0.003f), Dir(119.997f), Dir(-120.003f), Dir(180f),
                Dir(-60.005f), Dir(60f), Dir(89.999f), Dir(-150.001f),
                Dir(-30.001f), Dir(-90.004f), Dir(29.996f), Dir(149.996f)
            ];

            private readonly Line[] _lines = new Line[MaxLines];
            private int _count;

            private static Vector2 Dir(float deg)
            {
                var rad = deg * DegToRad;
                return new Vector2(MathF.Sin(rad), MathF.Cos(rad)) * 4f;
            }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_lines, 0, _lines.Length);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBanishStorm);
                sink.RegisterOwnedActionId(AidBanish);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State == 0x00080004u && TryGetLineConfig(mapEffect.Index, out _, out _, out _, out _, out _, out _, out _))
                    return;

                if (mapEffect.State != 0x00020001u)
                    return;

                if (!TryGetLineConfig(mapEffect.Index, out var posIdx, out var d0, out var d1, out var d2, out var n0, out var n1, out var n2))
                    return;

                var origin = RodPositions[posIdx];
                var act1 = mapEffect.ObservedAtSec + 9.1f;
                var act2 = mapEffect.ObservedAtSec + 9.8f;

                AddLine(origin, RodDirections[d0], act1, n0);
                AddLine(origin + RodDirections[d1], RodDirections[d1], act2, n1);
                AddLine(origin + RodDirections[d2], RodDirections[d2], act2, n2);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidBanish)
                    return;

                var pos = caster.PosXZ;
                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_lines[i].Next, pos) <= 1.2f * 1.2f)
                    {
                        _lines[i].Next = pos + _lines[i].Advance;
                        _lines[i].NextExplosionSec = nowSec + _lines[i].TimeToMoveSec;
                        _lines[i].ExplosionsLeft--;
                        if (_lines[i].ExplosionsLeft <= 0)
                            RemoveAt(i);
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _lines[i].NextExplosionSec + 1.5f)
                    {
                        _lines[i].Next += _lines[i].Advance;
                        _lines[i].NextExplosionSec += _lines[i].TimeToMoveSec;
                        _lines[i].ExplosionsLeft--;
                        if (_lines[i].ExplosionsLeft <= 0 || world.NowSec > _lines[i].NextExplosionSec + 2.0f)
                            RemoveAt(i);
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var l = ref _lines[i];
                    if (l.NextExplosionSec - world.NowSec > 5.0f)
                        continue;

                    var cur = HazardSpec.Circle(l.Next, OrbRadius, SnapStart(world.NowSec, l.NextExplosionSec), l.NextExplosionSec, isTrailingWave: true, actionId: AidBanish);
                    sink.SubmitHazard(in cur);

                    if (l.ExplosionsLeft > 1)
                    {
                        var nextPos = l.Next + l.Advance;
                        var nextEnd = l.NextExplosionSec + l.TimeToMoveSec;
                        var next = HazardSpec.Circle(nextPos, OrbRadius, SnapStart(l.NextExplosionSec, nextEnd), nextEnd, isTrailingWave: true, actionId: AidBanish);
                        sink.SubmitFutureHazard(in next);
                    }
                }
            }

            private void AddLine(Vector2 next, Vector2 advance, float activationSec, int count)
            {
                if (_count >= MaxLines)
                    return;
                _lines[_count++] = new Line
                {
                    Next = next,
                    Advance = advance,
                    NextExplosionSec = activationSec,
                    TimeToMoveSec = 0.7f,
                    ExplosionsLeft = count
                };
            }

            private void RemoveAt(int idx)
            {
                for (var i = idx + 1; i < _count; i++)
                    _lines[i - 1] = _lines[i];
                _count--;
            }

            private static bool TryGetLineConfig(byte index, out int pos, out int d0, out int d1, out int d2, out int n0, out int n1, out int n2)
            {
                switch (index)
                {
                    case 0x0A: case 0x34: pos = 0; d0 = 0; d1 = 1; d2 = 2; n0 = 5; n1 = 5; n2 = 14; return true;
                    case 0x0D: pos = 0; d0 = 3; d1 = 5; d2 = 4; n0 = 13; n1 = 5; n2 = 9; return true;
                    case 0x05: pos = 3; d0 = 0; d1 = 1; d2 = 2; n0 = 13; n1 = 9; n2 = 5; return true;
                    case 0x02: case 0x32: pos = 3; d0 = 3; d1 = 5; d2 = 4; n0 = 5; n1 = 14; n2 = 5; return true;
                    case 0x0B: case 0x35: pos = 1; d0 = 3; d1 = 4; d2 = 5; n0 = 5; n1 = 10; n2 = 10; return true;
                    case 0x08: pos = 1; d0 = 0; d1 = 2; d2 = 1; n0 = 13; n1 = 9; n2 = 9; return true;
                    case 0x09: pos = 2; d0 = 9; d1 = 11; d2 = 10; n0 = 5; n1 = 10; n2 = 10; return true;
                    case 0x0C: pos = 2; d0 = 6; d1 = 7; d2 = 8; n0 = 13; n1 = 9; n2 = 9; return true;
                    case 0x03: pos = 4; d0 = 6; d1 = 7; d2 = 8; n0 = 5; n1 = 10; n2 = 10; return true;
                    case 0x06: pos = 4; d0 = 9; d1 = 11; d2 = 10; n0 = 13; n1 = 9; n2 = 9; return true;
                    case 0x07: case 0x33: pos = 5; d0 = 0; d1 = 1; d2 = 2; n0 = 5; n1 = 10; n2 = 10; return true;
                    case 0x04: pos = 5; d0 = 3; d1 = 5; d2 = 4; n0 = 13; n1 = 9; n2 = 9; return true;
                    default: pos = d0 = d1 = d2 = n0 = n1 = n2 = 0; return false;
                }
            }
        }

        private sealed class PrisheExplosionComponent(A11PrisheModule module) : EncounterComponent(module)
        {
            private const uint AidExplosion = 40955u;
            private struct Entry { public ulong CasterId; public Vector2 Origin; public float EndSec; }
            private readonly Entry[] _entries = new Entry[16];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset() { Array.Clear(_entries, 0, _entries.Length); _count = 0; }
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidExplosion);

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidExplosion || _count >= _entries.Length)
                    return;
                _entries[_count++] = new Entry
                {
                    CasterId = caster.EntityId,
                    Origin = cast.LocationXZ != Vector2.Zero ? cast.LocationXZ : caster.PosXZ,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f
                };
                Sort();
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidExplosion)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].CasterId == caster.EntityId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.4f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var cutoff = _entries[0].EndSec + 1.0f;
                for (var i = 0; i < _count; i++)
                {
                    var h = HazardSpec.Circle(_entries[i].Origin, 8f, SnapStart(world.NowSec, _entries[i].EndSec), _entries[i].EndSec, actionId: AidExplosion);
                    if (_entries[i].EndSec <= cutoff)
                        sink.SubmitHazard(in h);
                    else
                        sink.SubmitFutureHazard(in h);
                }
            }

            private void Sort()
            {
                for (var i = 1; i < _count; i++)
                {
                    var k = _entries[i];
                    var j = i - 1;
                    while (j >= 0 && _entries[j].EndSec > k.EndSec) { _entries[j + 1] = _entries[j]; j--; }
                    _entries[j + 1] = k;
                }
            }

            private void RemoveAt(int idx)
            {
                for (var i = idx + 1; i < _count; i++) _entries[i - 1] = _entries[i];
                _count--;
            }
        }

        private sealed class AsuranFistsComponent(A11PrisheModule module) : EncounterComponent(module)
        {
            private const uint OidTower = 0x1EBCC9u;
            private bool _active;
            private Vector2 _pos;
            private float _endSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset() { _active = false; _endSec = 0f; }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(40956u);
                sink.RegisterOwnedActionId(40958u);
                sink.RegisterOwnedActionId(40959u);
                sink.RegisterOwnedActionId(40960u);
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (actor.DataId == OidTower && state == 0x00100020u)
                {
                    _active = true;
                    _pos = actor.PosXZ;
                    _endSec = nowSec + 7.5f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_active && cast.ActionId == 40960u)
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
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _pos,
                    RadiusYalms = 5.5f,
                    DeadbandYalms = 1.0f,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsMandatory = false
                });
            }
        }

        private sealed class PrisheMiscOwnedComponent(A11PrisheModule module) : EncounterComponent(module)
        {
            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(40933u); // Teleport
                sink.RegisterOwnedActionId(40934u); // AutoAttack
                sink.RegisterOwnedActionId(40935u); // Banishga
                sink.RegisterOwnedActionId(40945u); // NullifyingDropkickVisual
                sink.RegisterOwnedActionId(40954u); // BanishgaIV
                sink.RegisterOwnedActionId(40962u); // HolyVisual
            }
        }
    }

    private sealed class A10AquariusModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10AquariusModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-500.62f, 686.9f), new Vector2(-488.18f, 686.93f), new Vector2(-487.84f, 687.31f), new Vector2(-486.66f, 692.24f), new Vector2(-486.41f, 692.91f), new Vector2(-486.06f, 693.39f), new Vector2(-485.44f, 693.68f), new Vector2(-484.78f, 693.9f), new Vector2(-484.23f, 693.88f), new Vector2(-483.59f, 693.9f), new Vector2(-480.66f, 695.16f), new Vector2(-480.22f, 695.71f), new Vector2(-479.84f, 696.3f), new Vector2(-479.5f, 696.92f), new Vector2(-479.12f, 697.34f), new Vector2(-478.2f, 697.35f), new Vector2(-477.91f, 697.76f), new Vector2(-477.59f, 698.37f), new Vector2(-476.07f, 700.72f), new Vector2(-475.56f, 700.98f), new Vector2(-464.2f, 704.92f), new Vector2(-463.56f, 705.24f), new Vector2(-458.68f, 709.03f), new Vector2(-458.32f, 709.38f), new Vector2(-457.22f, 713.11f), new Vector2(-457.24f, 713.61f), new Vector2(-457.07f, 714.32f), new Vector2(-456.68f, 714.95f), new Vector2(-456.19f, 715.26f), new Vector2(-454.18f, 714.85f), new Vector2(-453.68f, 714.95f), new Vector2(-448.72f, 717.64f), new Vector2(-448.27f, 717.94f), new Vector2(-444.88f, 722.85f), new Vector2(-444.73f, 723.49f), new Vector2(-443.43f, 730.36f), new Vector2(-444.69f, 733.44f), new Vector2(-444.82f, 734.02f), new Vector2(-444.15f, 735.16f), new Vector2(-443.76f, 735.55f), new Vector2(-443.1f, 735.49f), new Vector2(-442.39f, 735.61f), new Vector2(-442.13f, 736.93f), new Vector2(-442.16f, 737.62f), new Vector2(-442.11f, 738.17f), new Vector2(-441.69f, 738.71f), new Vector2(-441.24f, 739.2f), new Vector2(-440.67f, 739.3f), new Vector2(-439.24f, 739.22f), new Vector2(-438.54f, 739.33f), new Vector2(-437.9f, 739.51f), new Vector2(-437.42f, 739.71f), new Vector2(-433.91f, 742.8f), new Vector2(-434.46f, 743.21f), new Vector2(-435.71f, 745.24f), new Vector2(-435.96f, 745.8f), new Vector2(-436.01f, 746.41f), new Vector2(-435.86f, 746.91f), new Vector2(-435.83f, 747.6f), new Vector2(-435.72f, 748.18f), new Vector2(-435.13f, 748.4f), new Vector2(-434.46f, 748.58f), new Vector2(-433.86f, 748.5f), new Vector2(-433.33f, 748.05f), new Vector2(-433.42f, 748.68f), new Vector2(-432.75f, 750.65f), new Vector2(-432.29f, 751.12f), new Vector2(-430.76f, 752.48f), new Vector2(-430.36f, 753.07f), new Vector2(-430.21f, 753.73f), new Vector2(-430.14f, 754.4f), new Vector2(-430.09f, 755.74f), new Vector2(-429.92f, 756.36f), new Vector2(-429.66f, 756.92f), new Vector2(-429.09f, 757.09f), new Vector2(-425.81f, 757.17f), new Vector2(-425.3f, 757.29f), new Vector2(-424.32f, 758.13f), new Vector2(-423.78f, 758.47f), new Vector2(-423.17f, 758.54f), new Vector2(-421.4f, 757.99f), new Vector2(-420.84f, 757.7f), new Vector2(-420.62f, 757.01f), new Vector2(-419.25f, 756.78f), new Vector2(-418.77f, 757.05f), new Vector2(-416.59f, 758.49f), new Vector2(-415.96f, 758.7f), new Vector2(-415.33f, 758.8f), new Vector2(-414.81f, 758.35f), new Vector2(-414.45f, 757.76f), new Vector2(-414.6f, 757.12f), new Vector2(-414.96f, 756.62f), new Vector2(-415.24f, 756.1f), new Vector2(-411.42f, 755.46f), new Vector2(-410.77f, 755.64f), new Vector2(-410.14f, 755.88f), new Vector2(-409.01f, 756.23f), new Vector2(-409.3f, 759.38f), new Vector2(-409.32f, 760.07f), new Vector2(-407.32f, 764.18f), new Vector2(-407.06f, 764.83f), new Vector2(-405.69f, 770.83f), new Vector2(-402.62f, 778.61f), new Vector2(-402.54f, 779.34f), new Vector2(-404.95f, 792.13f), new Vector2(-404.88f, 792.77f), new Vector2(-403.92f, 794.71f), new Vector2(-404.14f, 810.99f), new Vector2(-403.93f, 815.01f), new Vector2(-412.73f, 817.93f), new Vector2(-413.45f, 818f), new Vector2(-427.66f, 817.49f), new Vector2(-428.17f, 817.69f), new Vector2(-429.68f, 822.64f), new Vector2(-429.97f, 823.22f), new Vector2(-431.56f, 825.26f), new Vector2(-432.02f, 825.68f), new Vector2(-432.24f, 825.13f), new Vector2(-439.69f, 821.71f), new Vector2(-440.34f, 821.33f), new Vector2(-440.26f, 820.77f), new Vector2(-440.05f, 820.31f), new Vector2(-439.57f, 819.75f), new Vector2(-438.55f, 818.8f), new Vector2(-436.36f, 816.11f), new Vector2(-436.1f, 815.58f), new Vector2(-437.12f, 802.89f), new Vector2(-443.22f, 794.68f), new Vector2(-443.57f, 786.54f), new Vector2(-441.28f, 772.63f), new Vector2(-441.09f, 772f), new Vector2(-439.51f, 770.54f), new Vector2(-439.04f, 770.02f), new Vector2(-438.72f, 769.42f), new Vector2(-438.92f, 768.84f), new Vector2(-439.31f, 768.31f), new Vector2(-439.91f, 768.12f), new Vector2(-440.55f, 767.85f), new Vector2(-441.14f, 764.48f), new Vector2(-441.09f, 763.75f), new Vector2(-440.8f, 761.66f), new Vector2(-441.05f, 761.09f), new Vector2(-440.93f, 759.67f), new Vector2(-440.93f, 758.95f), new Vector2(-441.22f, 758.38f), new Vector2(-446.26f, 750.17f), new Vector2(-446.79f, 749.85f), new Vector2(-447.17f, 749.25f), new Vector2(-447.33f, 748.6f), new Vector2(-448.51f, 748.28f), new Vector2(-449.12f, 747.96f), new Vector2(-449.59f, 747.54f), new Vector2(-450.1f, 747.35f), new Vector2(-451.23f, 748.07f), new Vector2(-451.84f, 748.27f), new Vector2(-452.81f, 748.98f), new Vector2(-456.82f, 751.19f), new Vector2(-468.09f, 752.08f), new Vector2(-468.62f, 752.04f), new Vector2(-468.02f, 743.77f), new Vector2(-468.1f, 743.06f), new Vector2(-469.6f, 735.88f), new Vector2(-469.96f, 735.35f), new Vector2(-486.77f, 718.37f), new Vector2(-491.67f, 715.35f), new Vector2(-497.16f, 715.52f), new Vector2(-497.7f, 715.1f), new Vector2(-500.81f, 712.09f), new Vector2(-501.05f, 711.64f), new Vector2(-502.98f, 705.53f), new Vector2(-503.24f, 704.97f), new Vector2(-503.82f, 704.9f), new Vector2(-505.33f, 704.92f), new Vector2(-505.74f, 704.59f), new Vector2(-506.99f, 702.21f), new Vector2(-506.76f, 701.71f), new Vector2(-503.9f, 698.73f), new Vector2(-503.63f, 698.19f), new Vector2(-503.54f, 697.49f), new Vector2(-503.31f, 696.83f), new Vector2(-503.55f, 696.32f), new Vector2(-504.41f, 695.37f), new Vector2(-504.92f, 695.35f), new Vector2(-506.16f, 695.72f), new Vector2(-506.72f, 695.68f), new Vector2(-505.95f, 688.81f), new Vector2(-505.83f, 688.18f), new Vector2(-505.76f, 687.58f), new Vector2(-505.52f, 686.9f), new Vector2(-500.62f, 686.9f) }])))
        {
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A10Trash/A10Aquarius.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-500.62f, 686.9f), new Vector2(-488.18f, 686.93f), new Vector2(-487.84f, 687.31f), new Vector2(-486.66f, 692.24f), new Vector2(-486.41f, 692.91f), new Vector2(-486.06f, 693.39f), new Vector2(-485.44f, 693.68f), new Vector2(-484.78f, 693.9f), new Vector2(-484.23f, 693.88f), new Vector2(-483.59f, 693.9f), new Vector2(-480.66f, 695.16f), new Vector2(-480.22f, 695.71f), new Vector2(-479.84f, 696.3f), new Vector2(-479.5f, 696.92f), new Vector2(-479.12f, 697.34f), new Vector2(-478.2f, 697.35f), new Vector2(-477.91f, 697.76f), new Vector2(-477.59f, 698.37f), new Vector2(-476.07f, 700.72f), new Vector2(-475.56f, 700.98f), new Vector2(-464.2f, 704.92f), new Vector2(-463.56f, 705.24f), new Vector2(-458.68f, 709.03f), new Vector2(-458.32f, 709.38f), new Vector2(-457.22f, 713.11f), new Vector2(-457.24f, 713.61f), new Vector2(-457.07f, 714.32f), new Vector2(-456.68f, 714.95f), new Vector2(-456.19f, 715.26f), new Vector2(-454.18f, 714.85f), new Vector2(-453.68f, 714.95f), new Vector2(-448.72f, 717.64f), new Vector2(-448.27f, 717.94f), new Vector2(-444.88f, 722.85f), new Vector2(-444.73f, 723.49f), new Vector2(-443.43f, 730.36f), new Vector2(-444.69f, 733.44f), new Vector2(-444.82f, 734.02f), new Vector2(-444.15f, 735.16f), new Vector2(-443.76f, 735.55f), new Vector2(-443.1f, 735.49f), new Vector2(-442.39f, 735.61f), new Vector2(-442.13f, 736.93f), new Vector2(-442.16f, 737.62f), new Vector2(-442.11f, 738.17f), new Vector2(-441.69f, 738.71f), new Vector2(-441.24f, 739.2f), new Vector2(-440.67f, 739.3f), new Vector2(-439.24f, 739.22f), new Vector2(-438.54f, 739.33f), new Vector2(-437.9f, 739.51f), new Vector2(-437.42f, 739.71f), new Vector2(-433.91f, 742.8f), new Vector2(-434.46f, 743.21f), new Vector2(-435.71f, 745.24f), new Vector2(-435.96f, 745.8f), new Vector2(-436.01f, 746.41f), new Vector2(-435.86f, 746.91f), new Vector2(-435.83f, 747.6f), new Vector2(-435.72f, 748.18f), new Vector2(-435.13f, 748.4f), new Vector2(-434.46f, 748.58f), new Vector2(-433.86f, 748.5f), new Vector2(-433.33f, 748.05f), new Vector2(-433.42f, 748.68f), new Vector2(-432.75f, 750.65f), new Vector2(-432.29f, 751.12f), new Vector2(-430.76f, 752.48f), new Vector2(-430.36f, 753.07f), new Vector2(-430.21f, 753.73f), new Vector2(-430.14f, 754.4f), new Vector2(-430.09f, 755.74f), new Vector2(-429.92f, 756.36f), new Vector2(-429.66f, 756.92f), new Vector2(-429.09f, 757.09f), new Vector2(-425.81f, 757.17f), new Vector2(-425.3f, 757.29f), new Vector2(-424.32f, 758.13f), new Vector2(-423.78f, 758.47f), new Vector2(-423.17f, 758.54f), new Vector2(-421.4f, 757.99f), new Vector2(-420.84f, 757.7f), new Vector2(-420.62f, 757.01f), new Vector2(-419.25f, 756.78f), new Vector2(-418.77f, 757.05f), new Vector2(-416.59f, 758.49f), new Vector2(-415.96f, 758.7f), new Vector2(-415.33f, 758.8f), new Vector2(-414.81f, 758.35f), new Vector2(-414.45f, 757.76f), new Vector2(-414.6f, 757.12f), new Vector2(-414.96f, 756.62f), new Vector2(-415.24f, 756.1f), new Vector2(-411.42f, 755.46f), new Vector2(-410.77f, 755.64f), new Vector2(-410.14f, 755.88f), new Vector2(-409.01f, 756.23f), new Vector2(-409.3f, 759.38f), new Vector2(-409.32f, 760.07f), new Vector2(-407.32f, 764.18f), new Vector2(-407.06f, 764.83f), new Vector2(-405.69f, 770.83f), new Vector2(-402.62f, 778.61f), new Vector2(-402.54f, 779.34f), new Vector2(-404.95f, 792.13f), new Vector2(-404.88f, 792.77f), new Vector2(-403.92f, 794.71f), new Vector2(-404.14f, 810.99f), new Vector2(-403.93f, 815.01f), new Vector2(-412.73f, 817.93f), new Vector2(-413.45f, 818f), new Vector2(-427.66f, 817.49f), new Vector2(-428.17f, 817.69f), new Vector2(-429.68f, 822.64f), new Vector2(-429.97f, 823.22f), new Vector2(-431.56f, 825.26f), new Vector2(-432.02f, 825.68f), new Vector2(-432.24f, 825.13f), new Vector2(-439.69f, 821.71f), new Vector2(-440.34f, 821.33f), new Vector2(-440.26f, 820.77f), new Vector2(-440.05f, 820.31f), new Vector2(-439.57f, 819.75f), new Vector2(-438.55f, 818.8f), new Vector2(-436.36f, 816.11f), new Vector2(-436.1f, 815.58f), new Vector2(-437.12f, 802.89f), new Vector2(-443.22f, 794.68f), new Vector2(-443.57f, 786.54f), new Vector2(-441.28f, 772.63f), new Vector2(-441.09f, 772f), new Vector2(-439.51f, 770.54f), new Vector2(-439.04f, 770.02f), new Vector2(-438.72f, 769.42f), new Vector2(-438.92f, 768.84f), new Vector2(-439.31f, 768.31f), new Vector2(-439.91f, 768.12f), new Vector2(-440.55f, 767.85f), new Vector2(-441.14f, 764.48f), new Vector2(-441.09f, 763.75f), new Vector2(-440.8f, 761.66f), new Vector2(-441.05f, 761.09f), new Vector2(-440.93f, 759.67f), new Vector2(-440.93f, 758.95f), new Vector2(-441.22f, 758.38f), new Vector2(-446.26f, 750.17f), new Vector2(-446.79f, 749.85f), new Vector2(-447.17f, 749.25f), new Vector2(-447.33f, 748.6f), new Vector2(-448.51f, 748.28f), new Vector2(-449.12f, 747.96f), new Vector2(-449.59f, 747.54f), new Vector2(-450.1f, 747.35f), new Vector2(-451.23f, 748.07f), new Vector2(-451.84f, 748.27f), new Vector2(-452.81f, 748.98f), new Vector2(-456.82f, 751.19f), new Vector2(-468.09f, 752.08f), new Vector2(-468.62f, 752.04f), new Vector2(-468.02f, 743.77f), new Vector2(-468.1f, 743.06f), new Vector2(-469.6f, 735.88f), new Vector2(-469.96f, 735.35f), new Vector2(-486.77f, 718.37f), new Vector2(-491.67f, 715.35f), new Vector2(-497.16f, 715.52f), new Vector2(-497.7f, 715.1f), new Vector2(-500.81f, 712.09f), new Vector2(-501.05f, 711.64f), new Vector2(-502.98f, 705.53f), new Vector2(-503.24f, 704.97f), new Vector2(-503.82f, 704.9f), new Vector2(-505.33f, 704.92f), new Vector2(-505.74f, 704.59f), new Vector2(-506.99f, 702.21f), new Vector2(-506.76f, 701.71f), new Vector2(-503.9f, 698.73f), new Vector2(-503.63f, 698.19f), new Vector2(-503.54f, 697.49f), new Vector2(-503.31f, 696.83f), new Vector2(-503.55f, 696.32f), new Vector2(-504.41f, 695.37f), new Vector2(-504.92f, 695.35f), new Vector2(-506.16f, 695.72f), new Vector2(-506.72f, 695.68f), new Vector2(-505.95f, 688.81f), new Vector2(-505.83f, 688.18f), new Vector2(-505.76f, 687.58f), new Vector2(-505.52f, 686.9f), new Vector2(-500.62f, 686.9f) }])));
            b.Oid(0x468Fu, 10, isBoss: true);
            b.SimpleAoe(41661u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41659u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41662u, HazardShape.Rect, 9f, 1.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41663u, HazardShape.Cone, 15f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41664u, HazardShape.Cone, 6f, 0.524f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41656u, HazardShape.Circle, 3f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41666u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 40648u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }
    }

    // =========================================================================
    // Boss 2: Fafnir (OID 0x41E5, Center (-500, 600), Base Circle 34.5f -> 30f -> 16f)
    // =========================================================================
    private sealed class A12FafnirModule : EcsEncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-500f, 600f);
        private const ushort ModIdArena = 0x1201;
        private const short ModPrioArena = 10;

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A12FafnirModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 34.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenter, 34.5f));
            b.Oid(0x41E5u, 10, isBoss: true);
            b.SimpleAoe(40848u, HazardShape.Rect, 70f, 12.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(40846u, HazardShape.Rect, 70f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(40850u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(40858u, HazardShape.Cone, 30f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41114u, HazardShape.Cone, 80f, 2.356f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40817u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40854u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 40859u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new FafnirArenaAndBreathComponent(this));
            ActivatePersistentComponent(new HurricaneWingComponent(this));
            ActivatePersistentComponent(new FafnirWhirlwindsComponent(this));
            ActivatePersistentComponent(new FafnirOwnedComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 40851u, 8f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, 0f, actionId: 40856u, iconId: 342u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x41E9u], priority: 10));
            ActivatePersistentComponent(new LineStackComponent(this, 568u, 40853u, lengthYalms: 70f, halfWidthYalms: 3f, durationSec: 8.2f, castActionId: 0u, maxCasts: 3));
        }

        private sealed class FafnirArenaAndBreathComponent(A12FafnirModule module) : EncounterComponent(module)
        {
            private const uint AidDarkMatterBlast = 40854u;
            private const uint AidOffensivePostureBreath = 40814u;
            private const uint AidDragonBreath = 40815u;
            private const uint AidTouchdown = 41116u;
            private const uint OidFireVoidzone = 0x1EBCCBu;

            private bool _shrunkTo30;
            private bool _warnDonutActive;
            private float _warnDonutEndSec;

            private bool _breathActive;
            private float _breathEndSec;
            private bool _fireArenaActive;

            private bool _recovering;
            private float _recoverStartSec;
            private float _recoverInitialRot;
            private int _recoverLastStep = -1;

            private bool _touchdownActive;
            private ulong _touchdownCasterId;
            private Vector2 _touchdownPos;
            private float _touchdownEndSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _shrunkTo30 = false;
                _warnDonutActive = false;
                _warnDonutEndSec = 0f;
                _breathActive = false;
                _breathEndSec = 0f;
                _fireArenaActive = false;
                _recovering = false;
                _recoverStartSec = 0f;
                _recoverInitialRot = 0f;
                _recoverLastStep = -1;
                _touchdownActive = false;
                _touchdownCasterId = 0UL;
                _touchdownEndSec = 0f;
                Module.ClearArenaModifier(ModIdArena);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidDarkMatterBlast);
                sink.RegisterOwnedActionId(AidOffensivePostureBreath);
                sink.RegisterOwnedActionId(AidDragonBreath);
                sink.RegisterOwnedActionId(AidTouchdown);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x22 && mapEffect.State == 0x00020001u)
                {
                    _shrunkTo30 = true;
                    _warnDonutActive = false;
                    var spec = ArenaBoundsSpec.Circle(ArenaCenter, 30f);
                    Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in spec);
                }
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidDarkMatterBlast when !_shrunkTo30:
                        _warnDonutActive = true;
                        _warnDonutEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f) + 1.1f;
                        break;
                    case AidOffensivePostureBreath:
                        _breathActive = true;
                        _breathEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 9.1f) + 1.2f;
                        break;
                    case AidTouchdown:
                        _touchdownActive = true;
                        _touchdownCasterId = caster.EntityId;
                        _touchdownPos = cast.LocationXZ != Vector2.Zero ? cast.LocationXZ : caster.PosXZ;
                        _touchdownEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 9.2f;
                        break;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTouchdown && caster.EntityId == _touchdownCasterId)
                    _touchdownActive = false;
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                if (actor.DataId != OidFireVoidzone)
                    return;

                var state = ((uint)param1 << 16) | param2;
                if (state == 0x00010002u)
                {
                    _fireArenaActive = true;
                    _recovering = false;
                    var spec = ArenaBoundsSpec.Circle(ArenaCenter, 16f);
                    Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in spec);
                }
                else if (state == 0x00040008u)
                {
                    _breathActive = false;
                    _fireArenaActive = false;
                    _recovering = true;
                    _recoverStartSec = nowSec;
                    _recoverInitialRot = actor.FacingRad;
                    _recoverLastStep = -1;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_warnDonutActive && world.NowSec > _warnDonutEndSec + 0.5f)
                    _warnDonutActive = false;

                if (_touchdownActive && world.NowSec > _touchdownEndSec + 0.5f)
                    _touchdownActive = false;

                if (_recovering)
                {
                    var elapsed = world.NowSec - _recoverStartSec;
                    if (elapsed >= 12.0f)
                    {
                        _recovering = false;
                        _recoverLastStep = -1;
                        var spec = ArenaBoundsSpec.Circle(ArenaCenter, 30f);
                        Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in spec);
                    }
                    else
                    {
                        var step = (int)(elapsed * 4.0f);
                        if (step != _recoverLastStep)
                        {
                            _recoverLastStep = step;
                            var sweepRad = Math.Clamp(step * 7.5f, 0f, 360f) * DegToRad;
                            var poly = BuildCircleWithWedge(ArenaCenter, 16f, 30f, _recoverInitialRot - sweepRad, _recoverInitialRot);
                            var spec = ArenaBoundsSpec.FromComplexPolygon(poly);
                            Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in spec);
                        }
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_warnDonutActive)
                {
                    var warn = HazardSpec.Donut(ArenaCenter, 30f, 35f, SnapStart(world.NowSec, _warnDonutEndSec), _warnDonutEndSec, actionId: AidDarkMatterBlast);
                    sink.SubmitHazard(in warn);
                }

                if (_breathActive)
                {
                    var end = MathF.Max(_breathEndSec, world.NowSec + 0.5f);
                    var breath = HazardSpec.Donut(ArenaCenter, 16f, 30f, SnapStart(world.NowSec, end), end, actionId: AidDragonBreath);
                    sink.SubmitHazard(in breath);
                }

                if (_touchdownActive && (!_breathActive || !_fireArenaActive))
                {
                    var td = HazardSpec.Circle(_touchdownPos, 24f, SnapStart(world.NowSec, _touchdownEndSec), _touchdownEndSec, actionId: AidTouchdown);
                    sink.SubmitHazard(in td);
                }
            }

            private static ComplexPolygonArena BuildCircleWithWedge(Vector2 center, float innerR, float outerR, float startRad, float endRad)
            {
                var sweep = endRad - startRad;
                if (sweep <= 0.01f)
                {
                    var full = new Vector2[32];
                    for (var i = 0; i < 32; i++)
                    {
                        var a = i * (MathF.PI * 2f / 32f);
                        full[i] = center + new Vector2(MathF.Sin(a), MathF.Cos(a)) * innerR;
                    }
                    return ComplexPolygonArena.Create([full]);
                }

                if (sweep >= (MathF.PI * 2f) - 0.01f)
                {
                    var full = new Vector2[36];
                    for (var i = 0; i < 36; i++)
                    {
                        var a = i * (MathF.PI * 2f / 36f);
                        full[i] = center + new Vector2(MathF.Sin(a), MathF.Cos(a)) * outerR;
                    }
                    return ComplexPolygonArena.Create([full]);
                }

                var outerSegs = Math.Max(4, (int)MathF.Ceiling(sweep / (15f * DegToRad)));
                var remSweep = (MathF.PI * 2f) - sweep;
                var innerSegs = Math.Max(4, (int)MathF.Ceiling(remSweep / (15f * DegToRad)));
                var verts = new Vector2[(outerSegs + 1) + (innerSegs + 1)];
                var idx = 0;

                for (var i = 0; i <= outerSegs; i++)
                {
                    var a = startRad + (sweep * i / outerSegs);
                    verts[idx++] = center + new Vector2(MathF.Sin(a), MathF.Cos(a)) * outerR;
                }

                for (var i = 0; i <= innerSegs; i++)
                {
                    var a = endRad + (remSweep * i / innerSegs);
                    verts[idx++] = center + new Vector2(MathF.Sin(a), MathF.Cos(a)) * innerR;
                }

                return ComplexPolygonArena.Create([verts]);
            }
        }

        private sealed class HurricaneWingComponent(A12FafnirModule module) : EncounterComponent(module)
        {
            private struct Ring
            {
                public uint ActionId;
                public ulong CasterId;
                public Vector2 Origin;
                public float Inner;
                public float Outer;
                public float EndSec;
            }

            private readonly Ring[] _rings = new Ring[8];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_rings, 0, _rings.Length);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                // Raidwide + 9 unavoidable hits.
                sink.RegisterOwnedActionId(40817u);
                for (var aid = 40818u; aid <= 40822u; aid++)
                    sink.RegisterOwnedActionId(aid);
                for (var aid = 41302u; aid <= 41305u; aid++)
                    sink.RegisterOwnedActionId(aid);

                // All 16 Hurricane Wing ring variants.
                for (var aid = 40824u; aid <= 40827u; aid++)
                    sink.RegisterOwnedActionId(aid);
                for (var aid = 40829u; aid <= 40832u; aid++)
                    sink.RegisterOwnedActionId(aid);
                for (var aid = 40834u; aid <= 40837u; aid++)
                    sink.RegisterOwnedActionId(aid);
                for (var aid = 40839u; aid <= 40842u; aid++)
                    sink.RegisterOwnedActionId(aid);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!TryGetRingRadii(cast.ActionId, out var inner, out var outer))
                    return;
                if (_count >= _rings.Length)
                    return;

                _rings[_count++] = new Ring
                {
                    ActionId = cast.ActionId,
                    CasterId = caster.EntityId,
                    Origin = cast.LocationXZ != Vector2.Zero ? cast.LocationXZ : ArenaCenter,
                    Inner = inner,
                    Outer = outer,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f
                };
                Sort();
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (!TryGetRingRadii(cast.ActionId, out _, out _))
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_rings[i].CasterId == caster.EntityId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _rings[i].EndSec + 0.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                ref readonly var r0 = ref _rings[0];
                var h0 = r0.Inner <= 0.01f
                    ? HazardSpec.Circle(r0.Origin, r0.Outer, SnapStart(world.NowSec, r0.EndSec), r0.EndSec, actionId: r0.ActionId)
                    : HazardSpec.Donut(r0.Origin, r0.Inner, r0.Outer, SnapStart(world.NowSec, r0.EndSec), r0.EndSec, actionId: r0.ActionId);
                sink.SubmitHazard(in h0);

                for (var i = 1; i < _count; i++)
                {
                    ref readonly var ri = ref _rings[i];
                    var riStart = SnapStart(_rings[i - 1].EndSec, ri.EndSec);
                    var hi = ri.Inner <= 0.01f
                        ? HazardSpec.Circle(ri.Origin, ri.Outer, riStart, ri.EndSec, actionId: ri.ActionId)
                        : HazardSpec.Donut(ri.Origin, ri.Inner, ri.Outer, riStart, ri.EndSec, actionId: ri.ActionId);
                    sink.SubmitFutureHazard(in hi);
                }
            }

            private static bool TryGetRingRadii(uint aid, out float inner, out float outer)
            {
                switch (aid)
                {
                    case 40829u: case 40839u: case 40827u: case 40837u:
                        inner = 0f; outer = 9f; return true;
                    case 40830u: case 40840u: case 40826u: case 40836u:
                        inner = 9f; outer = 16f; return true;
                    case 40831u: case 40841u: case 40825u: case 40835u:
                        inner = 16f; outer = 23f; return true;
                    case 40832u: case 40842u: case 40824u: case 40834u:
                        inner = 23f; outer = 30f; return true;
                    default:
                        inner = outer = 0f; return false;
                }
            }

            private void Sort()
            {
                for (var i = 1; i < _count; i++)
                {
                    var k = _rings[i];
                    var j = i - 1;
                    while (j >= 0 && _rings[j].EndSec > k.EndSec) { _rings[j + 1] = _rings[j]; j--; }
                    _rings[j + 1] = k;
                }
            }

            private void RemoveAt(int idx)
            {
                for (var i = idx + 1; i < _count; i++) _rings[i - 1] = _rings[i];
                _count--;
            }
        }

        private sealed class FafnirWhirlwindsComponent(A12FafnirModule module) : EncounterComponent(module)
        {
            private const uint AidLarge = 39873u;
            private const uint AidSmall = 39874u;
            private const uint AidLargeHit = 40843u;
            private const uint AidSmallHit = 40844u;
            private const uint OidLarge = 0x41E7u;
            private const uint OidSmall = 0x41E8u;

            private struct Tornado
            {
                public ulong EntityId;
                public bool IsLarge;
                public Vector2 LastPos;
                public float SpawnSec;
            }

            private readonly Tornado[] _tornados = new Tornado[8];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_tornados, 0, _tornados.Length);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidLarge);
                sink.RegisterOwnedActionId(AidSmall);
                sink.RegisterOwnedActionId(AidLargeHit);
                sink.RegisterOwnedActionId(AidSmallHit);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidLarge or AidSmall))
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_tornados[i].EntityId == caster.EntityId)
                        return;
                }
                if (_count >= _tornados.Length)
                    return;
                _tornados[_count++] = new Tornado
                {
                    EntityId = caster.EntityId,
                    IsLarge = cast.ActionId == AidLarge,
                    LastPos = caster.PosXZ,
                    SpawnSec = nowSec
                };
            }

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                var remove = (actor.DataId == OidSmall && timelineId == 0x1E3C)
                    || (actor.DataId == OidLarge && timelineId == 0x1E39);
                if (!remove)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_tornados[i].EntityId == actor.EntityId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.TryFindActor(_tornados[i].EntityId, out var a))
                        _tornados[i].LastPos = a.PosXZ;
                    else if (world.NowSec > _tornados[i].SpawnSec + 20f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var t = ref _tornados[i];
                    var radius = t.IsLarge ? 9.5f : 3.5f;
                    var h = HazardSpec.Circle(t.LastPos, radius, world.NowSec + 0.15f, world.NowSec + 1.5f, actionId: t.IsLarge ? AidLarge : AidSmall);
                    sink.SubmitHazard(in h);
                }
            }

            private void RemoveAt(int idx)
            {
                for (var i = idx + 1; i < _count; i++) _tornados[i - 1] = _tornados[i];
                _count--;
            }
        }

        private sealed class FafnirOwnedComponent(A12FafnirModule module) : EncounterComponent(module)
        {
            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(39798u); // BalefulBreathEnd
                sink.RegisterOwnedActionId(39922u); // BalefulBreath visual
                sink.RegisterOwnedActionId(40852u); // BalefulBreathAOEFirst
                sink.RegisterOwnedActionId(40853u); // BalefulBreathAOERest
                sink.RegisterOwnedActionId(40855u); // SharpSpike visual
                sink.RegisterOwnedActionId(40857u); // ShudderingEarth
                sink.RegisterOwnedActionId(40860u); // AutoAttackBoss
                sink.RegisterOwnedActionId(40845u); // AbsoluteTerror visual
                sink.RegisterOwnedActionId(40847u); // WingedTerror visual
                sink.RegisterOwnedActionId(40849u); // HorridRoar visual
                sink.RegisterOwnedActionId(40811u); // OffensivePostureSpikeFlail
                sink.RegisterOwnedActionId(40816u); // OffensivePostureTouchdown
                sink.RegisterOwnedActionId(40812u); // BalefulNail1
                sink.RegisterOwnedActionId(40813u); // BalefulNail2
            }
        }
    }

    private sealed class A10GroundskeeperModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10GroundskeeperModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-544.28f, -642.15f), new Vector2(-532f, -635.01f), new Vector2(-531.47f, -634.52f), new Vector2(-531.58f, -634f), new Vector2(-547.79f, -595.87f), new Vector2(-547.82f, -595.32f), new Vector2(-547.35f, -594.98f), new Vector2(-540.15f, -590.75f), new Vector2(-539.65f, -590.89f), new Vector2(-539.18f, -591.4f), new Vector2(-538.53f, -591.64f), new Vector2(-537.86f, -591.57f), new Vector2(-537.24f, -591.23f), new Vector2(-536.73f, -590.77f), new Vector2(-536.21f, -590.77f), new Vector2(-535.82f, -591.17f), new Vector2(-534.22f, -593.87f), new Vector2(-533.85f, -594.25f), new Vector2(-527.45f, -590.48f), new Vector2(-527.2f, -590.03f), new Vector2(-536.88f, -573.6f), new Vector2(-537.56f, -573.69f), new Vector2(-542.02f, -576.35f), new Vector2(-542.42f, -576.67f), new Vector2(-542.22f, -577.99f), new Vector2(-542.21f, -579.29f), new Vector2(-542.15f, -579.95f), new Vector2(-541.99f, -580.59f), new Vector2(-541.93f, -581.16f), new Vector2(-542.37f, -581.51f), new Vector2(-542.93f, -581.83f), new Vector2(-543.46f, -582.21f), new Vector2(-543.83f, -582.79f), new Vector2(-543.9f, -583.51f), new Vector2(-543.68f, -584.12f), new Vector2(-544.01f, -584.68f), new Vector2(-551.02f, -588.81f), new Vector2(-551.57f, -589.06f), new Vector2(-552f, -588.72f), new Vector2(-565.78f, -571.07f), new Vector2(-566.46f, -571.14f), new Vector2(-578.6f, -578.84f), new Vector2(-578.47f, -579.48f), new Vector2(-575.19f, -583.67f), new Vector2(-574.69f, -584.13f), new Vector2(-574.19f, -584.46f), new Vector2(-573.85f, -584.98f), new Vector2(-573.74f, -585.58f), new Vector2(-573.98f, -586.06f), new Vector2(-577.9f, -589.12f), new Vector2(-578.21f, -589.54f), new Vector2(-575.7f, -592.76f), new Vector2(-575.24f, -593.01f), new Vector2(-572.97f, -591.23f), new Vector2(-571.98f, -590.14f), new Vector2(-571.43f, -589.78f), new Vector2(-570.76f, -589.62f), new Vector2(-570.3f, -589.94f), new Vector2(-564.43f, -597.37f), new Vector2(-564.35f, -597.92f), new Vector2(-564.71f, -598.33f), new Vector2(-568.95f, -600.82f), new Vector2(-569.28f, -601.23f), new Vector2(-567.14f, -604.83f), new Vector2(-566.46f, -604.8f), new Vector2(-565.21f, -604.06f), new Vector2(-564.32f, -603.14f), new Vector2(-563.89f, -602.73f), new Vector2(-563.4f, -602.37f), new Vector2(-562.83f, -602.15f), new Vector2(-562.26f, -602.15f), new Vector2(-561.68f, -602.32f), new Vector2(-561.05f, -603.42f), new Vector2(-557.61f, -611.37f), new Vector2(-557.63f, -611.93f), new Vector2(-558.2f, -612.25f), new Vector2(-562.33f, -614f), new Vector2(-562.88f, -614.49f), new Vector2(-561.34f, -618.12f), new Vector2(-561.07f, -618.57f), new Vector2(-557.2f, -616.93f), new Vector2(-556.69f, -616.59f), new Vector2(-556.17f, -616.37f), new Vector2(-555.61f, -616.44f), new Vector2(-555.32f, -616.94f), new Vector2(-544.54f, -642.34f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A10Trash/A10Groundskeeper.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-544.28f, -642.15f), new Vector2(-532f, -635.01f), new Vector2(-531.47f, -634.52f), new Vector2(-531.58f, -634f), new Vector2(-547.79f, -595.87f), new Vector2(-547.82f, -595.32f), new Vector2(-547.35f, -594.98f), new Vector2(-540.15f, -590.75f), new Vector2(-539.65f, -590.89f), new Vector2(-539.18f, -591.4f), new Vector2(-538.53f, -591.64f), new Vector2(-537.86f, -591.57f), new Vector2(-537.24f, -591.23f), new Vector2(-536.73f, -590.77f), new Vector2(-536.21f, -590.77f), new Vector2(-535.82f, -591.17f), new Vector2(-534.22f, -593.87f), new Vector2(-533.85f, -594.25f), new Vector2(-527.45f, -590.48f), new Vector2(-527.2f, -590.03f), new Vector2(-536.88f, -573.6f), new Vector2(-537.56f, -573.69f), new Vector2(-542.02f, -576.35f), new Vector2(-542.42f, -576.67f), new Vector2(-542.22f, -577.99f), new Vector2(-542.21f, -579.29f), new Vector2(-542.15f, -579.95f), new Vector2(-541.99f, -580.59f), new Vector2(-541.93f, -581.16f), new Vector2(-542.37f, -581.51f), new Vector2(-542.93f, -581.83f), new Vector2(-543.46f, -582.21f), new Vector2(-543.83f, -582.79f), new Vector2(-543.9f, -583.51f), new Vector2(-543.68f, -584.12f), new Vector2(-544.01f, -584.68f), new Vector2(-551.02f, -588.81f), new Vector2(-551.57f, -589.06f), new Vector2(-552f, -588.72f), new Vector2(-565.78f, -571.07f), new Vector2(-566.46f, -571.14f), new Vector2(-578.6f, -578.84f), new Vector2(-578.47f, -579.48f), new Vector2(-575.19f, -583.67f), new Vector2(-574.69f, -584.13f), new Vector2(-574.19f, -584.46f), new Vector2(-573.85f, -584.98f), new Vector2(-573.74f, -585.58f), new Vector2(-573.98f, -586.06f), new Vector2(-577.9f, -589.12f), new Vector2(-578.21f, -589.54f), new Vector2(-575.7f, -592.76f), new Vector2(-575.24f, -593.01f), new Vector2(-572.97f, -591.23f), new Vector2(-571.98f, -590.14f), new Vector2(-571.43f, -589.78f), new Vector2(-570.76f, -589.62f), new Vector2(-570.3f, -589.94f), new Vector2(-564.43f, -597.37f), new Vector2(-564.35f, -597.92f), new Vector2(-564.71f, -598.33f), new Vector2(-568.95f, -600.82f), new Vector2(-569.28f, -601.23f), new Vector2(-567.14f, -604.83f), new Vector2(-566.46f, -604.8f), new Vector2(-565.21f, -604.06f), new Vector2(-564.32f, -603.14f), new Vector2(-563.89f, -602.73f), new Vector2(-563.4f, -602.37f), new Vector2(-562.83f, -602.15f), new Vector2(-562.26f, -602.15f), new Vector2(-561.68f, -602.32f), new Vector2(-561.05f, -603.42f), new Vector2(-557.61f, -611.37f), new Vector2(-557.63f, -611.93f), new Vector2(-558.2f, -612.25f), new Vector2(-562.33f, -614f), new Vector2(-562.88f, -614.49f), new Vector2(-561.34f, -618.12f), new Vector2(-561.07f, -618.57f), new Vector2(-557.2f, -616.93f), new Vector2(-556.69f, -616.59f), new Vector2(-556.17f, -616.37f), new Vector2(-555.61f, -616.44f), new Vector2(-555.32f, -616.94f), new Vector2(-544.54f, -642.34f) }])));
            b.Oid(0x4691u, 10, isBoss: true);
            b.SimpleAoe(41670u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Gaze(this, 41667u, invertLookAt: false));
        }
    }

    private sealed class A10DespotModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A10DespotModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-585.1f, -640.25f), new Vector2(-584.42f, -640.14f), new Vector2(-556.15f, -628.13f), new Vector2(-556.17f, -627.43f), new Vector2(-556.81f, -626.37f), new Vector2(-556.72f, -625.74f), new Vector2(-556.38f, -624.57f), new Vector2(-555.35f, -623.79f), new Vector2(-554.92f, -623.21f), new Vector2(-556.88f, -618.59f), new Vector2(-556.76f, -618.1f), new Vector2(-532.93f, -607.98f), new Vector2(-532.34f, -607.67f), new Vector2(-531.78f, -607.29f), new Vector2(-531.16f, -607.05f), new Vector2(-530.49f, -606.98f), new Vector2(-530.01f, -607.45f), new Vector2(-526.74f, -615.15f), new Vector2(-526.43f, -615.55f), new Vector2(-504f, -606.01f), new Vector2(-503.69f, -605.41f), new Vector2(-503.74f, -604.11f), new Vector2(-503.65f, -603.47f), new Vector2(-503.43f, -602.86f), new Vector2(-503.01f, -602.43f), new Vector2(-502.58f, -601.89f), new Vector2(-502.1f, -601.59f), new Vector2(-501.41f, -601.61f), new Vector2(-500.72f, -601.68f), new Vector2(-500.05f, -601.82f), new Vector2(-499.4f, -602.04f), new Vector2(-497.02f, -603.35f), new Vector2(-495.18f, -607.55f), new Vector2(-494.72f, -608.11f), new Vector2(-493.47f, -608.77f), new Vector2(-493.13f, -608.34f), new Vector2(-492.9f, -607.7f), new Vector2(-492.78f, -607.07f), new Vector2(-492.47f, -606.51f), new Vector2(-491.09f, -605.03f), new Vector2(-490.59f, -604.6f), new Vector2(-490f, -604.29f), new Vector2(-489.34f, -604.14f), new Vector2(-488.75f, -604.33f), new Vector2(-484f, -607.26f), new Vector2(-483.55f, -607.67f), new Vector2(-482.54f, -610.05f), new Vector2(-481.96f, -610.45f), new Vector2(-480.12f, -611.24f), new Vector2(-475.91f, -614.53f), new Vector2(-475.99f, -613.97f), new Vector2(-481.73f, -600.44f), new Vector2(-482.11f, -599.84f), new Vector2(-482.62f, -599.44f), new Vector2(-483.05f, -598.99f), new Vector2(-483.28f, -598.38f), new Vector2(-483.22f, -597.79f), new Vector2(-482.95f, -597.2f), new Vector2(-482.4f, -596.83f), new Vector2(-482.56f, -596.32f), new Vector2(-492.75f, -573.42f), new Vector2(-492.65f, -572.93f), new Vector2(-487.62f, -569.97f), new Vector2(-487.26f, -569.61f), new Vector2(-487.45f, -566.88f), new Vector2(-487.39f, -566.19f), new Vector2(-487.2f, -565.48f), new Vector2(-486.95f, -564.82f), new Vector2(-486.64f, -564.13f), new Vector2(-486.01f, -561.99f), new Vector2(-485.78f, -561.53f), new Vector2(-485.22f, -560.66f), new Vector2(-485f, -560f), new Vector2(-498.54f, -538.05f), new Vector2(-499.21f, -537.84f), new Vector2(-507.26f, -536.82f), new Vector2(-507.98f, -536.85f), new Vector2(-509.25f, -538.49f), new Vector2(-509.72f, -538.95f), new Vector2(-510.24f, -539.05f), new Vector2(-511.53f, -538.97f), new Vector2(-512.14f, -538.89f), new Vector2(-512.7f, -538.69f), new Vector2(-513.01f, -538.17f), new Vector2(-513.51f, -537.7f), new Vector2(-517.45f, -535.31f), new Vector2(-519.94f, -532.16f), new Vector2(-520.52f, -531.83f), new Vector2(-521.18f, -531.89f), new Vector2(-521.83f, -532.08f), new Vector2(-522.41f, -532.45f), new Vector2(-525.15f, -535.26f), new Vector2(-525.61f, -535.68f), new Vector2(-526.13f, -535.99f), new Vector2(-526.7f, -536.2f), new Vector2(-527.37f, -536.27f), new Vector2(-527.91f, -536.18f), new Vector2(-530.31f, -533.18f), new Vector2(-530.6f, -532.66f), new Vector2(-530.63f, -532.02f), new Vector2(-543.41f, -515.55f), new Vector2(-544.1f, -515.68f), new Vector2(-555.29f, -524.27f), new Vector2(-555.32f, -524.91f), new Vector2(-543.33f, -540.26f), new Vector2(-542.97f, -540.82f), new Vector2(-541.82f, -541.41f), new Vector2(-540.94f, -542.3f), new Vector2(-539.96f, -543.1f), new Vector2(-539.51f, -543.54f), new Vector2(-539.23f, -544.06f), new Vector2(-539.07f, -544.64f), new Vector2(-539.1f, -545.25f), new Vector2(-539.21f, -545.86f), new Vector2(-539.63f, -546.23f), new Vector2(-542.42f, -547.97f), new Vector2(-543.03f, -548.24f), new Vector2(-545.06f, -548.75f), new Vector2(-546.33f, -548.68f), new Vector2(-546.94f, -548.49f), new Vector2(-547.44f, -548.05f), new Vector2(-550.57f, -546.55f), new Vector2(-551.17f, -546.91f), new Vector2(-552.21f, -547.72f), new Vector2(-554.33f, -565.17f), new Vector2(-554.29f, -565.67f), new Vector2(-553.44f, -567.42f), new Vector2(-553.24f, -568f), new Vector2(-553.48f, -568.46f), new Vector2(-575f, -585.35f), new Vector2(-575.48f, -585.85f), new Vector2(-576.07f, -585.86f), new Vector2(-576.48f, -585.42f), new Vector2(-579.7f, -581.35f), new Vector2(-580.39f, -581.19f), new Vector2(-581.01f, -581.22f), new Vector2(-581.59f, -580.82f), new Vector2(-582.12f, -580.35f), new Vector2(-582.41f, -579.83f), new Vector2(-582.31f, -579.14f), new Vector2(-581.86f, -578.57f), new Vector2(-585.24f, -574.25f), new Vector2(-585.66f, -573.94f), new Vector2(-592.4f, -579.21f), new Vector2(-592.88f, -579.69f), new Vector2(-593.98f, -580.42f), new Vector2(-594.46f, -580.26f), new Vector2(-596.61f, -577.68f), new Vector2(-608.31f, -586.89f), new Vector2(-608.07f, -587.53f), new Vector2(-591f, -609.36f), new Vector2(-590.71f, -609.86f), new Vector2(-593.18f, -623.19f), new Vector2(-589.12f, -632.73f), new Vector2(-588.73f, -633.32f), new Vector2(-588.21f, -633.36f), new Vector2(-587.48f, -633.3f), new Vector2(-586.78f, -633.16f), new Vector2(-584.14f, -632.28f), new Vector2(-583.52f, -632.53f), new Vector2(-583.31f, -633.17f), new Vector2(-583.26f, -633.79f), new Vector2(-583.79f, -634.2f), new Vector2(-585.11f, -634.48f), new Vector2(-585.79f, -634.7f), new Vector2(-586.45f, -635.02f), new Vector2(-587.01f, -635.5f), new Vector2(-587.48f, -636.06f), new Vector2(-587.43f, -636.72f), new Vector2(-586.1f, -639.84f), new Vector2(-585.55f, -640.25f) }])))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Alliance/A10Trash/A10Despot.cs
            b.BaseArena(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([new Vector2[] { new Vector2(-585.1f, -640.25f), new Vector2(-584.42f, -640.14f), new Vector2(-556.15f, -628.13f), new Vector2(-556.17f, -627.43f), new Vector2(-556.81f, -626.37f), new Vector2(-556.72f, -625.74f), new Vector2(-556.38f, -624.57f), new Vector2(-555.35f, -623.79f), new Vector2(-554.92f, -623.21f), new Vector2(-556.88f, -618.59f), new Vector2(-556.76f, -618.1f), new Vector2(-532.93f, -607.98f), new Vector2(-532.34f, -607.67f), new Vector2(-531.78f, -607.29f), new Vector2(-531.16f, -607.05f), new Vector2(-530.49f, -606.98f), new Vector2(-530.01f, -607.45f), new Vector2(-526.74f, -615.15f), new Vector2(-526.43f, -615.55f), new Vector2(-504f, -606.01f), new Vector2(-503.69f, -605.41f), new Vector2(-503.74f, -604.11f), new Vector2(-503.65f, -603.47f), new Vector2(-503.43f, -602.86f), new Vector2(-503.01f, -602.43f), new Vector2(-502.58f, -601.89f), new Vector2(-502.1f, -601.59f), new Vector2(-501.41f, -601.61f), new Vector2(-500.72f, -601.68f), new Vector2(-500.05f, -601.82f), new Vector2(-499.4f, -602.04f), new Vector2(-497.02f, -603.35f), new Vector2(-495.18f, -607.55f), new Vector2(-494.72f, -608.11f), new Vector2(-493.47f, -608.77f), new Vector2(-493.13f, -608.34f), new Vector2(-492.9f, -607.7f), new Vector2(-492.78f, -607.07f), new Vector2(-492.47f, -606.51f), new Vector2(-491.09f, -605.03f), new Vector2(-490.59f, -604.6f), new Vector2(-490f, -604.29f), new Vector2(-489.34f, -604.14f), new Vector2(-488.75f, -604.33f), new Vector2(-484f, -607.26f), new Vector2(-483.55f, -607.67f), new Vector2(-482.54f, -610.05f), new Vector2(-481.96f, -610.45f), new Vector2(-480.12f, -611.24f), new Vector2(-475.91f, -614.53f), new Vector2(-475.99f, -613.97f), new Vector2(-481.73f, -600.44f), new Vector2(-482.11f, -599.84f), new Vector2(-482.62f, -599.44f), new Vector2(-483.05f, -598.99f), new Vector2(-483.28f, -598.38f), new Vector2(-483.22f, -597.79f), new Vector2(-482.95f, -597.2f), new Vector2(-482.4f, -596.83f), new Vector2(-482.56f, -596.32f), new Vector2(-492.75f, -573.42f), new Vector2(-492.65f, -572.93f), new Vector2(-487.62f, -569.97f), new Vector2(-487.26f, -569.61f), new Vector2(-487.45f, -566.88f), new Vector2(-487.39f, -566.19f), new Vector2(-487.2f, -565.48f), new Vector2(-486.95f, -564.82f), new Vector2(-486.64f, -564.13f), new Vector2(-486.01f, -561.99f), new Vector2(-485.78f, -561.53f), new Vector2(-485.22f, -560.66f), new Vector2(-485f, -560f), new Vector2(-498.54f, -538.05f), new Vector2(-499.21f, -537.84f), new Vector2(-507.26f, -536.82f), new Vector2(-507.98f, -536.85f), new Vector2(-509.25f, -538.49f), new Vector2(-509.72f, -538.95f), new Vector2(-510.24f, -539.05f), new Vector2(-511.53f, -538.97f), new Vector2(-512.14f, -538.89f), new Vector2(-512.7f, -538.69f), new Vector2(-513.01f, -538.17f), new Vector2(-513.51f, -537.7f), new Vector2(-517.45f, -535.31f), new Vector2(-519.94f, -532.16f), new Vector2(-520.52f, -531.83f), new Vector2(-521.18f, -531.89f), new Vector2(-521.83f, -532.08f), new Vector2(-522.41f, -532.45f), new Vector2(-525.15f, -535.26f), new Vector2(-525.61f, -535.68f), new Vector2(-526.13f, -535.99f), new Vector2(-526.7f, -536.2f), new Vector2(-527.37f, -536.27f), new Vector2(-527.91f, -536.18f), new Vector2(-530.31f, -533.18f), new Vector2(-530.6f, -532.66f), new Vector2(-530.63f, -532.02f), new Vector2(-543.41f, -515.55f), new Vector2(-544.1f, -515.68f), new Vector2(-555.29f, -524.27f), new Vector2(-555.32f, -524.91f), new Vector2(-543.33f, -540.26f), new Vector2(-542.97f, -540.82f), new Vector2(-541.82f, -541.41f), new Vector2(-540.94f, -542.3f), new Vector2(-539.96f, -543.1f), new Vector2(-539.51f, -543.54f), new Vector2(-539.23f, -544.06f), new Vector2(-539.07f, -544.64f), new Vector2(-539.1f, -545.25f), new Vector2(-539.21f, -545.86f), new Vector2(-539.63f, -546.23f), new Vector2(-542.42f, -547.97f), new Vector2(-543.03f, -548.24f), new Vector2(-545.06f, -548.75f), new Vector2(-546.33f, -548.68f), new Vector2(-546.94f, -548.49f), new Vector2(-547.44f, -548.05f), new Vector2(-550.57f, -546.55f), new Vector2(-551.17f, -546.91f), new Vector2(-552.21f, -547.72f), new Vector2(-554.33f, -565.17f), new Vector2(-554.29f, -565.67f), new Vector2(-553.44f, -567.42f), new Vector2(-553.24f, -568f), new Vector2(-553.48f, -568.46f), new Vector2(-575f, -585.35f), new Vector2(-575.48f, -585.85f), new Vector2(-576.07f, -585.86f), new Vector2(-576.48f, -585.42f), new Vector2(-579.7f, -581.35f), new Vector2(-580.39f, -581.19f), new Vector2(-581.01f, -581.22f), new Vector2(-581.59f, -580.82f), new Vector2(-582.12f, -580.35f), new Vector2(-582.41f, -579.83f), new Vector2(-582.31f, -579.14f), new Vector2(-581.86f, -578.57f), new Vector2(-585.24f, -574.25f), new Vector2(-585.66f, -573.94f), new Vector2(-592.4f, -579.21f), new Vector2(-592.88f, -579.69f), new Vector2(-593.98f, -580.42f), new Vector2(-594.46f, -580.26f), new Vector2(-596.61f, -577.68f), new Vector2(-608.31f, -586.89f), new Vector2(-608.07f, -587.53f), new Vector2(-591f, -609.36f), new Vector2(-590.71f, -609.86f), new Vector2(-593.18f, -623.19f), new Vector2(-589.12f, -632.73f), new Vector2(-588.73f, -633.32f), new Vector2(-588.21f, -633.36f), new Vector2(-587.48f, -633.3f), new Vector2(-586.78f, -633.16f), new Vector2(-584.14f, -632.28f), new Vector2(-583.52f, -632.53f), new Vector2(-583.31f, -633.17f), new Vector2(-583.26f, -633.79f), new Vector2(-583.79f, -634.2f), new Vector2(-585.11f, -634.48f), new Vector2(-585.79f, -634.7f), new Vector2(-586.45f, -635.02f), new Vector2(-587.01f, -635.5f), new Vector2(-587.48f, -636.06f), new Vector2(-587.43f, -636.72f), new Vector2(-586.1f, -639.84f), new Vector2(-585.55f, -640.25f) }])));
            b.Oid(0x4692u, 10, isBoss: true);
            b.SimpleAoe(41672u, HazardShape.Cone, 6f, 1.047f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41699u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Interrupt, actionId: 41698u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.TankBuster, actionId: 41698u, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new KnockbackComponent(this, 40650u, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: true));
        }
    }

    // =========================================================================
    // Boss 2.5: Ark Angels (OIDs 0x4681..0x4685, Center (865, -820), Circle 34.5f -> 24.5f)
    // =========================================================================
    private sealed class A13ArkAngelsModule : EcsEncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(865f, -820f);
        private const ushort ModIdArena = 0x1301;
        private const short ModPrioArena = 10;
        // Electric fence deals 3073 electrocution at r>=24.16; 24.5f - 0.5f inset clamps solver to r<=24.0f.
        private const float ShrunkSafeArenaRadius = 24.5f;

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A13ArkAngelsModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 34.5f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenter, 34.5f));
            b.Oid(0x4681u, 10, isBoss: true);
            b.Oid(0x4682u, 10, isBoss: true);
            b.Oid(0x4683u, 10, isBoss: true);
            b.Oid(0x4684u, 10, isBoss: true);
            b.Oid(0x4685u, 10, isBoss: true);
            b.SimpleAoe(41083u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41081u, HazardShape.Rect, 50f, 2.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41097u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41093u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41109u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Mitigation, actionId: 0u, statusId: 4410u, severity: 2, hintCode: "invincible");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 41098u, statusId: 0u, severity: 4, hintCode: "interrupt");
            b.CombatHint(CombatHintKind.Interrupt, actionId: 41275u, statusId: 0u, severity: 4, hintCode: "interrupt");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ArkAngelsArenaChangeComponent(this));
            ActivatePersistentComponent(new RampageComponent(this));
            ActivatePersistentComponent(new GuillotineComponent(this));
            ActivatePersistentComponent(new HavocSpiralComponent(this));
            ActivatePersistentComponent(new SpiralFinishComponent(this));
            ActivatePersistentComponent(new MeikyoShisuiSequenceComponent(this));
            ActivatePersistentComponent(new DominionSlashComponent(this));
            ActivatePersistentComponent(new DragonfallComponent(this));
            ActivatePersistentComponent(new ArkAngelsOwnedComponent(this));
            ActivatePersistentComponent(new StackWithIconComponent(this, 305u, 41096u, 6f, durationSec: 5.8f, repeatCount: 5));
            ActivatePersistentComponent(new TetherComponent(this, 293u, TetherMechanicKind.StretchTether, distanceYalms: 10f));
            ActivatePersistentComponent(new Gaze(this, 41082u, invertLookAt: false));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 41079u, iconId: 464u, tetherId: 0u, isTankBuster: true));
        }

        private sealed class ArkAngelsArenaChangeComponent(A13ArkAngelsModule module) : EncounterComponent(module)
        {
            private const uint AidCloudsplitter = 41078u;
            private bool _shrunk;
            private bool _warnActive;
            private float _warnEndSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _shrunk = false;
                _warnActive = false;
                _warnEndSec = 0f;
                Module.ClearArenaModifier(ModIdArena);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCloudsplitter);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidCloudsplitter && !_shrunk)
                {
                    _warnActive = true;
                    _warnEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f) + 1.5f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x00 && mapEffect.State == 0x00020001u)
                {
                    _shrunk = true;
                    _warnActive = false;
                    var spec = ArenaBoundsSpec.Circle(ArenaCenter, ShrunkSafeArenaRadius);
                    Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in spec);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_warnActive && world.NowSec > _warnEndSec + 0.5f)
                    _warnActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_warnActive)
                    return;
                var warn = HazardSpec.Donut(ArenaCenter, ShrunkSafeArenaRadius, 35f, SnapStart(world.NowSec, _warnEndSec), _warnEndSec, actionId: AidCloudsplitter);
                sink.SubmitHazard(in warn);
            }
        }

        private sealed class RampageComponent(A13ArkAngelsModule module) : EncounterComponent(module)
        {
            private const uint AidVisual = 41072u;
            private const uint AidPreviewCharge = 41073u;
            private const uint AidPreviewLast = 41074u;
            private const uint AidAoeCharge = 41075u;
            private const uint AidJumpLast = 41076u;
            private const uint AidAoeLast = 41077u;

            private struct Entry
            {
                public bool IsCircle;
                public uint ActionId;
                public Vector2 Origin;
                public float FacingRad;
                public float Param1;
                public float Param2;
                public float EndSec;
            }

            private readonly Entry[] _entries = new Entry[8];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _entries.Length);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual);
                sink.RegisterOwnedActionId(AidPreviewCharge);
                sink.RegisterOwnedActionId(AidPreviewLast);
                sink.RegisterOwnedActionId(AidAoeCharge);
                sink.RegisterOwnedActionId(AidJumpLast);
                sink.RegisterOwnedActionId(AidAoeLast);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count >= _entries.Length)
                    return;

                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.7f;
                if (cast.ActionId == AidPreviewCharge)
                {
                    var from = caster.PosXZ;
                    var toDest = cast.LocationXZ - from;
                    var len = toDest.Length();
                    if (len < 0.1f)
                        return;
                    _entries[_count++] = new Entry
                    {
                        IsCircle = false,
                        ActionId = AidAoeCharge,
                        Origin = from,
                        FacingRad = MathF.Atan2(toDest.X, toDest.Y),
                        Param1 = len,
                        Param2 = 5f,
                        EndSec = castEnd + 5.1f + (0.2f * _count)
                    };
                }
                else if (cast.ActionId == AidPreviewLast)
                {
                    _entries[_count++] = new Entry
                    {
                        IsCircle = true,
                        ActionId = AidAoeLast,
                        Origin = cast.LocationXZ,
                        Param1 = 20f,
                        EndSec = castEnd + 6.3f
                    };
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidAoeCharge or AidAoeLast && _count > 0)
                    RemoveAt(0);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 4.0f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var end = MathF.Max(e.EndSec, world.NowSec + 0.5f);
                    var start = SnapStart(world.NowSec, end);
                    var h = e.IsCircle
                        ? HazardSpec.Circle(e.Origin, e.Param1, start, end, actionId: e.ActionId)
                        : HazardSpec.Rect(e.Origin, e.FacingRad, e.Param1, e.Param2, start, end, actionId: e.ActionId);
                    sink.SubmitHazard(in h);
                }
            }

            private void RemoveAt(int idx)
            {
                for (var i = idx + 1; i < _count; i++) _entries[i - 1] = _entries[i];
                _count--;
            }
        }

        private sealed class GuillotineComponent(A13ArkAngelsModule module) : EncounterComponent(module)
        {
            private const uint AidGuillotine = 41063u;
            private const uint AidGuillotineAoe = 41064u;
            private const uint AidGuillotineLast = 41065u;
            // 270-degree cone (135 deg half-angle) matches game data and safely pushes player straight behind boss.
            private const float HalfAngleRad = 135f * DegToRad;

            private bool _active;
            private Vector2 _origin;
            private float _facingRad;
            private float _endSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _active = false;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidGuillotine);
                sink.RegisterOwnedActionId(AidGuillotineAoe);
                sink.RegisterOwnedActionId(AidGuillotineLast);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidGuillotine)
                    return;
                _active = true;
                _origin = cast.LocationXZ != Vector2.Zero ? cast.LocationXZ : caster.PosXZ;
                _facingRad = cast.RotationRad;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 10.5f) + 0.6f;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_active && cast.ActionId == AidGuillotineLast)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 6.0f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;
                var end = MathF.Max(_endSec, world.NowSec + 0.5f);
                var h = HazardSpec.Cone(_origin, _facingRad, 40f, HalfAngleRad, SnapStart(world.NowSec, end), end, actionId: AidGuillotine);
                sink.SubmitHazard(in h);
            }
        }

        private sealed class HavocSpiralComponent(A13ArkAngelsModule module) : EncounterComponent(module)
        {
            private const uint AidVisual = 41067u;
            private const uint AidFirst = 41070u;
            private const uint AidRest = 41071u;
            private const uint IconCw = 167u;
            private const uint IconCcw = 168u;
            private const float ConeHalfAngle = 15f * DegToRad;
            private const float StepIntervalSec = 1.2f;

            private struct Seq
            {
                public float NextRot;
                public float Increment;
                public float NextActSec;
                public int Remaining;
            }

            private float _pendingInc;
            private float _pendingActSec;
            private readonly float[] _pendingRots = new float[3];
            private int _pendingRotCount;
            private readonly Seq[] _seqs = new Seq[3];
            private int _seqCount;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _pendingInc = 0f;
                _pendingActSec = 0f;
                _pendingRotCount = 0;
                _seqCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual);
                sink.RegisterOwnedActionId(AidFirst);
                sink.RegisterOwnedActionId(AidRest);
                sink.RegisterOwnedHeadmarkerId(IconCw);
                sink.RegisterOwnedHeadmarkerId(IconCcw);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId is not (IconCw or IconCcw))
                    return;
                _pendingInc = (iconId == IconCw ? -30f : 30f) * DegToRad;
                _pendingActSec = nowSec + 5.5f;
                InitIfReady();
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidFirst || _pendingRotCount >= 3)
                    return;
                _pendingRots[_pendingRotCount++] = cast.RotationRad;
                if (_pendingActSec <= 0f)
                    _pendingActSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.5f;
                InitIfReady();
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidFirst or AidRest))
                    return;
                for (var i = 0; i < _seqCount; i++)
                {
                    if (_seqs[i].Remaining <= 0)
                        continue;
                    var diff = MathF.Abs(WrapAngle(_seqs[i].NextRot - cast.RotationRad));
                    if (diff < 0.25f)
                    {
                        _seqs[i].NextRot = WrapAngle(_seqs[i].NextRot + _seqs[i].Increment);
                        _seqs[i].NextActSec = nowSec + StepIntervalSec;
                        _seqs[i].Remaining--;
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _seqCount - 1; i >= 0; i--)
                {
                    if (_seqs[i].Remaining <= 0 || world.NowSec > _seqs[i].NextActSec + 2.0f)
                    {
                        for (var j = i + 1; j < _seqCount; j++) _seqs[j - 1] = _seqs[j];
                        _seqCount--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_seqCount == 0 && _pendingRotCount > 0)
                {
                    for (var i = 0; i < _pendingRotCount; i++)
                    {
                        var end = MathF.Max(_pendingActSec, world.NowSec + 0.5f);
                        var h = HazardSpec.Cone(ArenaCenter, _pendingRots[i], 30f, ConeHalfAngle, SnapStart(world.NowSec, end), end, actionId: AidFirst);
                        sink.SubmitHazard(in h);
                    }
                    return;
                }

                for (var i = 0; i < _seqCount; i++)
                {
                    ref readonly var s = ref _seqs[i];
                    var end = MathF.Max(s.NextActSec, world.NowSec + 0.45f);
                    var cur = HazardSpec.Cone(ArenaCenter, s.NextRot, 30f, ConeHalfAngle, SnapStart(world.NowSec, end), end, actionId: AidRest);
                    sink.SubmitHazard(in cur);

                    if (s.Remaining > 1)
                    {
                        var nextEnd = end + StepIntervalSec;
                        var next = HazardSpec.Cone(ArenaCenter, WrapAngle(s.NextRot + s.Increment), 30f, ConeHalfAngle, SnapStart(end, nextEnd), nextEnd, actionId: AidRest);
                        sink.SubmitFutureHazard(in next);
                    }
                }
            }

            private void InitIfReady()
            {
                if (_pendingRotCount < 3 || MathF.Abs(_pendingInc) < 0.01f)
                    return;
                _seqCount = 0;
                for (var i = 0; i < 3; i++)
                {
                    _seqs[_seqCount++] = new Seq
                    {
                        NextRot = _pendingRots[i],
                        Increment = _pendingInc,
                        NextActSec = _pendingActSec,
                        Remaining = 8
                    };
                }
                _pendingRotCount = 0;
                _pendingInc = 0f;
            }

            private static float WrapAngle(float rad)
            {
                while (rad > MathF.PI) rad -= MathF.PI * 2f;
                while (rad < -MathF.PI) rad += MathF.PI * 2f;
                return rad;
            }
        }

        private sealed class SpiralFinishComponent(A13ArkAngelsModule module) : EncounterComponent(module)
        {
            private const uint AidVisual = 41068u;
            private const uint AidAoe = 41069u;
            private bool _active;
            private Vector2 _origin;
            private float _endSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset() { _active = false; _endSec = 0f; }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual);
                sink.RegisterOwnedActionId(AidAoe);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidAoe)
                    return;
                _active = true;
                _origin = cast.LocationXZ != Vector2.Zero ? cast.LocationXZ : ArenaCenter;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 11.5f;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidAoe)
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

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    ActionId = AidAoe,
                    OriginXZ = _origin,
                    DistanceYalms = 16f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = _origin,
                    RadiusYalms = 8f,
                    DeadbandYalms = 2f,
                    Weight = 3f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsMandatory = false
                });
            }
        }

        private sealed class MeikyoShisuiSequenceComponent(A13ArkAngelsModule module) : EncounterComponent(module)
        {
            private const uint AidCone = 41084u;
            private const uint AidDonut = 41085u;
            private const uint AidCross = 41092u;

            private struct CastEntry
            {
                public ulong CasterId;
                public uint ActionId;
                public Vector2 Origin;
                public float FacingRad;
                public float EndSec;
            }

            private readonly CastEntry[] _cones = new CastEntry[8];
            private int _coneCount;
            private bool _donutActive;
            private CastEntry _donut;
            private bool _crossActive;
            private CastEntry _cross;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _coneCount = 0;
                _donutActive = false;
                _crossActive = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCone);
                sink.RegisterOwnedActionId(AidDonut);
                sink.RegisterOwnedActionId(AidCross);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var pos = cast.LocationXZ != Vector2.Zero ? cast.LocationXZ : caster.PosXZ;
                var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.0f;
                switch (cast.ActionId)
                {
                    case AidCone when _coneCount < _cones.Length:
                        _cones[_coneCount++] = new CastEntry { CasterId = caster.EntityId, ActionId = AidCone, Origin = pos, FacingRad = cast.RotationRad, EndSec = end };
                        break;
                    case AidDonut:
                        _donutActive = true;
                        _donut = new CastEntry { CasterId = caster.EntityId, ActionId = AidDonut, Origin = pos, FacingRad = cast.RotationRad, EndSec = end };
                        break;
                    case AidCross:
                        _crossActive = true;
                        _cross = new CastEntry { CasterId = caster.EntityId, ActionId = AidCross, Origin = pos, FacingRad = cast.RotationRad, EndSec = end };
                        break;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidCone:
                        for (var i = 0; i < _coneCount; i++)
                        {
                            if (_cones[i].CasterId == caster.EntityId)
                            {
                                for (var j = i + 1; j < _coneCount; j++) _cones[j - 1] = _cones[j];
                                _coneCount--;
                                return;
                            }
                        }
                        break;
                    case AidDonut:
                        _donutActive = false;
                        break;
                    case AidCross:
                        _crossActive = false;
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _coneCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _cones[i].EndSec + 0.5f)
                    {
                        for (var j = i + 1; j < _coneCount; j++) _cones[j - 1] = _cones[j];
                        _coneCount--;
                    }
                }
                if (_donutActive && world.NowSec > _donut.EndSec + 0.5f) _donutActive = false;
                if (_crossActive && world.NowSec > _cross.EndSec + 0.5f) _crossActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _coneCount; i++)
                {
                    var h = HazardSpec.Cone(_cones[i].Origin, _cones[i].FacingRad, 40f, 20f * DegToRad, SnapStart(world.NowSec, _cones[i].EndSec), _cones[i].EndSec, actionId: AidCone);
                    sink.SubmitHazard(in h);
                }

                if (_donutActive)
                {
                    var h = HazardSpec.Donut(_donut.Origin, 4f, 40f, SnapStart(world.NowSec, _donut.EndSec), _donut.EndSec, actionId: AidDonut);
                    if (_coneCount == 0)
                        sink.SubmitHazard(in h);
                    else
                        sink.SubmitFutureHazard(in h);
                }

                if (_crossActive)
                {
                    var h = HazardSpec.Cross(_cross.Origin, _cross.FacingRad, 50f, 6f, SnapStart(world.NowSec, _cross.EndSec), _cross.EndSec, actionId: AidCross);
                    if (!_donutActive)
                        sink.SubmitHazard(in h);
                    else
                        sink.SubmitFutureHazard(in h);
                }
            }
        }

        private sealed class DominionSlashComponent(A13ArkAngelsModule module) : EncounterComponent(module)
        {
            private const uint OidHelper = 0x1EBCC7u;
            private const uint AidOrb = 41094u;
            private const uint AidOrbFail = 40628u;
            private struct Orb { public Vector2 Pos; public float EndSec; }
            private readonly Orb[] _orbs = new Orb[16];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;
            public override void Reset() { Array.Clear(_orbs, 0, _orbs.Length); _count = 0; }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidOrb);
                sink.RegisterOwnedActionId(AidOrbFail);
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (actor.DataId == OidHelper && state == 0x00010002u && _count < _orbs.Length)
                    _orbs[_count++] = new Orb { Pos = actor.PosXZ, EndSec = nowSec + 6.5f };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidOrb or AidOrbFail))
                    return;
                var pos = caster.PosXZ;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (Vector2.DistanceSquared(_orbs[i].Pos, pos) <= 1.5f * 1.5f)
                    {
                        for (var j = i + 1; j < _count; j++) _orbs[j - 1] = _orbs[j];
                        _count--;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _orbs[i].EndSec + 1.0f)
                    {
                        for (var j = i + 1; j < _count; j++) _orbs[j - 1] = _orbs[j];
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    var h = HazardSpec.Circle(_orbs[i].Pos, 6f, SnapStart(world.NowSec, _orbs[i].EndSec), _orbs[i].EndSec, actionId: AidOrb);
                    sink.SubmitHazard(in h);
                }
            }
        }

        private sealed class DragonfallComponent(A13ArkAngelsModule module) : EncounterComponent(module)
        {
            private const uint TetherId = 249u;
            private const uint AidVisual = 41086u;
            private const uint AidAoe = 41087u;
            private struct StackTarget { public ulong TargetId; public float EndSec; }
            private readonly StackTarget[] _stacks = new StackTarget[4];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;
            public override void Reset() { Array.Clear(_stacks, 0, _stacks.Length); _count = 0; }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual);
                sink.RegisterOwnedActionId(AidAoe);
                sink.RegisterOwnedTetherId(TetherId);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherId || _count >= _stacks.Length)
                    return;
                _stacks[_count++] = new StackTarget { TargetId = source.EntityId, EndSec = nowSec + 9.5f };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidAoe)
                    return;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_stacks[i].TargetId == cast.TargetEntityId || _count == 1)
                    {
                        for (var j = i + 1; j < _count; j++) _stacks[j - 1] = _stacks[j];
                        _count--;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _stacks[i].EndSec + 1.0f)
                    {
                        for (var j = i + 1; j < _count; j++) _stacks[j - 1] = _stacks[j];
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var bestIdx = -1;
                var bestDist = float.PositiveInfinity;
                var bestPos = Vector2.Zero;
                for (var i = 0; i < _count; i++)
                {
                    if (!world.TryFindActor(_stacks[i].TargetId, out var a) || a.IsDead)
                        continue;
                    var d = Vector2.DistanceSquared(world.Player.PosXZ, a.PosXZ);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestIdx = i;
                        bestPos = a.PosXZ;
                    }
                }

                if (bestIdx >= 0)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = bestPos,
                        TargetEntityId = _stacks[bestIdx].TargetId,
                        RadiusYalms = 5.0f,
                        DeadbandYalms = 1.5f,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = _stacks[bestIdx].EndSec,
                        IsMandatory = false
                    });
                }
            }
        }

        private sealed class ArkAngelsOwnedComponent(A13ArkAngelsModule module) : EncounterComponent(module)
        {
            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(41057u); // DecisiveBattleMR
                sink.RegisterOwnedActionId(41058u); // DecisiveBattleTT
                sink.RegisterOwnedActionId(41059u); // DecisiveBattleGK
                sink.RegisterOwnedActionId(41060u); // TeleportTT
                sink.RegisterOwnedActionId(41066u); // TeleportMR
                sink.RegisterOwnedActionId(41814u); // TeleportEV
                sink.RegisterOwnedActionId(40617u); // TeleportHM
                sink.RegisterOwnedActionId(41080u); // MeikyoShisui visual
                sink.RegisterOwnedActionId(41366u); // TachiGekkoVisual
                sink.RegisterOwnedActionId(41088u); // Utsusemi
                sink.RegisterOwnedActionId(41089u); // MightyStrikesClones
                sink.RegisterOwnedActionId(41090u); // CriticalStrikes
                sink.RegisterOwnedActionId(41091u); // CrossReaver visual
                sink.RegisterOwnedActionId(41093u); // DominionSlash
                sink.RegisterOwnedActionId(41095u); // ArroganceIncarnate visual
                sink.RegisterOwnedActionId(41097u); // Holy
                sink.RegisterOwnedActionId(41098u); // Meteor
                sink.RegisterOwnedActionId(41099u); // MeteorAOE
                sink.RegisterOwnedActionId(41100u); // MijinGakure
                sink.RegisterOwnedActionId(41103u); // AethersplitTT
                sink.RegisterOwnedActionId(41104u); // AethersplitMR
                sink.RegisterOwnedActionId(41105u); // AethersplitGK
                sink.RegisterOwnedActionId(41106u); // AethersplitHM
                sink.RegisterOwnedActionId(41107u); // AethersplitEV
                sink.RegisterOwnedActionId(41109u); // Raiton
                sink.RegisterOwnedActionId(41275u); // CriticalReaverEnrage
                sink.RegisterOwnedActionId(41364u); // MightyStrikesBoss
                sink.RegisterOwnedActionId(41365u); // CriticalReaverRaidwide
                sink.RegisterOwnedActionId(42056u); // ProudPalisade
                sink.RegisterOwnedTetherId(299u);  // DecisiveBattle
            }
        }
    }

    // =========================================================================
    // Boss 3: Shadow Lord (OID 0x4657, Center (150, 800), Circle 30f / 4-island Cthonic Fury)
    // =========================================================================
    private sealed class A14ShadowLordModule : EcsEncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(150f, 800f);
        private static readonly Vector2[] IslandCenters =
        [
            new(166.251f, 800f), // East
            new(133.788f, 800f), // West
            new(150f, 816.227f), // South
            new(150f, 783.812f)  // North
        ];
        private const ushort ModIdArena = 0x1401;
        private const short ModPrioArena = 10;

        private static readonly ComplexPolygonArena CthonicFuryArena = BuildCthonicFuryArena();

        private DarkNebulaComponent? _darkNebula;
        private GigaSlashComponent? _gigaSlash;

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public A14ShadowLordModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 30f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenter, 30f));
            b.Oid(0x4657u, 10, isBoss: true);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41144u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41145u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40778u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40779u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40809u, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 40806u, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            _darkNebula = new DarkNebulaComponent(this);
            _gigaSlash = new GigaSlashComponent(this, _darkNebula);
            ActivatePersistentComponent(_darkNebula);
            ActivatePersistentComponent(_gigaSlash);
            ActivatePersistentComponent(new ImplosionComponent(this, _gigaSlash));
            ActivatePersistentComponent(new UmbraSmashWaveComponent(this));
            ActivatePersistentComponent(new CthonicFuryComponent(this));
            ActivatePersistentComponent(new BindingSigilComponent(this));
            ActivatePersistentComponent(new DamningStrikesComponent(this));
            ActivatePersistentComponent(new ShadowLordOwnedComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 41335u, 6f, suppressHeadmarkerId: 311u));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 100f, 4f, actionId: 40808u, iconId: 471u, tetherId: 0u, isTankBuster: false));
            ActivatePersistentComponent(new StackWithIconComponent(this, 545u, 41900u, 5f, durationSec: 9.2f, repeatCount: 5));
        }

        private static ComplexPolygonArena BuildCthonicFuryArena()
        {
            // Order around arena CCW in (X, Z) from East -> South -> West -> North:
            Vector2[] ring = [IslandCenters[0], IslandCenters[2], IslandCenters[1], IslandCenters[3]];
            const float r = 8f;
            const float halfW = 2f;
            var tAlong = MathF.Sqrt((r * r) - (halfW * halfW));
            const int arcSegs = 10;

            var outer = new List<Vector2>(64);
            var inner = new List<Vector2>(64);

            for (var i = 0; i < 4; i++)
            {
                var c = ring[i];
                var prev = ring[(i + 3) % 4];
                var next = ring[(i + 1) % 4];

                var uIn = Vector2.Normalize(c - prev);
                var nInOut = new Vector2(uIn.Y, -uIn.X);
                var uOut = Vector2.Normalize(next - c);
                var nOutOut = new Vector2(uOut.Y, -uOut.X);

                // Ensure normals point away from ArenaCenter.
                if (Vector2.Dot(nInOut, ((prev + c) * 0.5f) - ArenaCenter) < 0f) nInOut = -nInOut;
                if (Vector2.Dot(nOutOut, ((c + next) * 0.5f) - ArenaCenter) < 0f) nOutOut = -nOutOut;

                var pOutStart = (c - (uIn * tAlong)) + (nInOut * halfW);
                var pOutEnd = (c + (uOut * tAlong)) + (nOutOut * halfW);
                AppendArc(outer, c, r, pOutStart, pOutEnd, arcSegs, takeOuterArc: true);

                var pInStart = (c - (uIn * tAlong)) - (nInOut * halfW);
                var pInEnd = (c + (uOut * tAlong)) - (nOutOut * halfW);
                AppendArc(inner, c, r, pInStart, pInEnd, arcSegs, takeOuterArc: false);
            }

            return ComplexPolygonArena.Create([outer.ToArray()], [inner.ToArray()]);

            static void AppendArc(List<Vector2> dst, Vector2 center, float radius, Vector2 start, Vector2 end, int segs, bool takeOuterArc)
            {
                var a0 = MathF.Atan2(start.Y - center.Y, start.X - center.X);
                var a1 = MathF.Atan2(end.Y - center.Y, end.X - center.X);
                var diff = a1 - a0;
                while (diff > MathF.PI) diff -= MathF.PI * 2f;
                while (diff < -MathF.PI) diff += MathF.PI * 2f;

                var midAngle = a0 + (diff * 0.5f);
                var midPt = center + (new Vector2(MathF.Cos(midAngle), MathF.Sin(midAngle)) * radius);
                var distMid = Vector2.DistanceSquared(midPt, ArenaCenter);
                var distCenter = Vector2.DistanceSquared(center, ArenaCenter);

                var isOuter = distMid > distCenter;
                if (isOuter != takeOuterArc)
                    diff = diff >= 0f ? diff - (MathF.PI * 2f) : diff + (MathF.PI * 2f);

                for (var s = 0; s <= segs; s++)
                {
                    var a = a0 + (diff * s / segs);
                    dst.Add(center + (new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius));
                }
            }
        }

        private sealed class DarkNebulaComponent(A14ShadowLordModule module) : EncounterComponent(module)
        {
            private const uint AidVisual = 40784u;
            private const uint AidShort = 41532u;
            private const uint AidLong = 40785u;

            private struct KbEntry
            {
                public ulong CasterId;
                public Vector2 Origin;
                public float FacingRad;
                public float EndSec;
            }

            private readonly KbEntry[] _entries = new KbEntry[4];
            private int _count;

            public bool HasPending => _count > 0;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_entries, 0, _entries.Length);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual);
                sink.RegisterOwnedActionId(AidShort);
                sink.RegisterOwnedActionId(AidLong);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidShort or AidLong) || _count >= _entries.Length)
                    return;
                _entries[_count++] = new KbEntry
                {
                    CasterId = caster.EntityId,
                    Origin = cast.LocationXZ != Vector2.Zero ? cast.LocationXZ : ArenaCenter,
                    FacingRad = cast.RotationRad,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + (cast.ActionId == AidShort ? 5.0f : 13.0f)
                };
                Sort();
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidShort or AidLong))
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].CasterId == caster.EntityId)
                    {
                        RemoveAt(i);
                        return;
                    }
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
                ref readonly var kb = ref _entries[0];
                var scope = HazardSpec.Rect(kb.Origin, kb.FacingRad, 60f, 50f, world.NowSec, kb.EndSec, backLengthYalms: 60f, actionId: AidLong);
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    ActionId = AidLong,
                    OriginXZ = kb.Origin,
                    DirectionRad = kb.FacingRad,
                    DistanceYalms = 20f,
                    StartSec = world.NowSec,
                    EndSec = kb.EndSec,
                    IsRadial = false,
                    IsSplitLeftRight = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8,
                    ScopeShape = scope
                });
            }

            private void Sort()
            {
                for (var i = 1; i < _count; i++)
                {
                    var k = _entries[i];
                    var j = i - 1;
                    while (j >= 0 && _entries[j].EndSec > k.EndSec) { _entries[j + 1] = _entries[j]; j--; }
                    _entries[j + 1] = k;
                }
            }

            private void RemoveAt(int idx)
            {
                for (var i = idx + 1; i < _count; i++) _entries[i - 1] = _entries[i];
                _count--;
            }
        }

        private sealed class GigaSlashComponent(A14ShadowLordModule module, DarkNebulaComponent darkNebula) : EncounterComponent(module)
        {
            private struct Slash
            {
                public uint ActionId;
                public Vector2 Origin;
                public float FacingRad;
                public float HalfAngleRad;
                public float EndSec;
            }

            private readonly Slash[] _slashes = new Slash[8];
            private int _count;

            public bool HasPending => _count > 0;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_slashes, 0, _slashes.Length);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                for (var aid = 40766u; aid <= 40771u; aid++) sink.RegisterOwnedActionId(aid);
                for (var aid = 42020u; aid <= 42025u; aid++) sink.RegisterOwnedActionId(aid);
                for (var aid = 42027u; aid <= 42030u; aid++) sink.RegisterOwnedActionId(aid);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var origin = cast.LocationXZ != Vector2.Zero ? cast.LocationXZ : caster.PosXZ;
                var rot = cast.RotationRad;
                var baseEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 11.7f;

                switch (cast.ActionId)
                {
                    // Logged GigaSlash follow-ups finish at baseEnd +0.3s / +2.4s / +4.5s (700ms cast starts at +1.4s / +3.5s).
                    case 40766u: // LR
                        Enqueue(40768u, origin, rot + (67.5f * DegToRad), 112.5f * DegToRad, baseEnd + 0.3f);
                        Enqueue(40769u, origin, rot - (90f * DegToRad), 135f * DegToRad, baseEnd + 2.4f);
                        break;
                    case 40767u: // RL
                        Enqueue(40770u, origin, rot - (67.5f * DegToRad), 112.5f * DegToRad, baseEnd + 0.3f);
                        Enqueue(40771u, origin, rot + (90f * DegToRad), 135f * DegToRad, baseEnd + 2.4f);
                        break;
                    case 42020u: // LRF
                        Enqueue(42027u, origin, rot + (67.5f * DegToRad), 112.5f * DegToRad, baseEnd + 0.3f);
                        Enqueue(42028u, origin, rot - (90f * DegToRad), 135f * DegToRad, baseEnd + 2.4f);
                        Enqueue(42024u, origin, rot, 105f * DegToRad, baseEnd + 4.5f);
                        break;
                    case 42021u: // LRB
                        Enqueue(42027u, origin, rot + (67.5f * DegToRad), 112.5f * DegToRad, baseEnd + 0.3f);
                        Enqueue(42028u, origin, rot - (90f * DegToRad), 135f * DegToRad, baseEnd + 2.4f);
                        Enqueue(42025u, origin, rot + MathF.PI, 105f * DegToRad, baseEnd + 4.5f);
                        break;
                    case 42022u: // RLF
                        Enqueue(42029u, origin, rot - (67.5f * DegToRad), 112.5f * DegToRad, baseEnd + 0.3f);
                        Enqueue(42030u, origin, rot + (90f * DegToRad), 135f * DegToRad, baseEnd + 2.4f);
                        Enqueue(42024u, origin, rot, 105f * DegToRad, baseEnd + 4.5f);
                        break;
                    case 42023u: // RLB
                        Enqueue(42029u, origin, rot - (67.5f * DegToRad), 112.5f * DegToRad, baseEnd + 0.3f);
                        Enqueue(42030u, origin, rot + (90f * DegToRad), 135f * DegToRad, baseEnd + 2.4f);
                        Enqueue(42025u, origin, rot + MathF.PI, 105f * DegToRad, baseEnd + 4.5f);
                        break;
                    case 40768u:
                    case 40769u:
                    case 40770u:
                    case 40771u:
                    case 42024u:
                    case 42025u:
                    case 42027u:
                    case 42028u:
                    case 42029u:
                    case 42030u:
                        for (var i = 0; i < _count; i++)
                        {
                            if (_slashes[i].ActionId == cast.ActionId)
                            {
                                _slashes[i].Origin = origin;
                                _slashes[i].FacingRad = rot;
                                if (cast.EndSec > nowSec)
                                    _slashes[i].EndSec = cast.EndSec;
                                break;
                            }
                        }
                        break;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is 40768u or 40769u or 40770u or 40771u or 42024u or 42025u or 42027u or 42028u or 42029u or 42030u)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_slashes[i].ActionId == cast.ActionId)
                        {
                            RemoveAt(i);
                            return;
                        }
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _slashes[i].EndSec + 1.5f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                ref readonly var s0 = ref _slashes[0];
                if (!darkNebula.HasPending)
                {
                    var end0 = MathF.Max(s0.EndSec, world.NowSec + 0.5f);
                    var h0 = HazardSpec.Cone(s0.Origin, s0.FacingRad, 60f, s0.HalfAngleRad, SnapStart(world.NowSec, end0), end0, actionId: s0.ActionId);
                    sink.SubmitHazard(in h0);
                }

                for (var i = 1; i < _count; i++)
                {
                    ref readonly var si = ref _slashes[i];
                    var prevEnd = MathF.Max(world.NowSec, _slashes[i - 1].EndSec);
                    var endi = MathF.Max(si.EndSec, prevEnd + 0.5f);
                    var hi = HazardSpec.Cone(si.Origin, si.FacingRad, 60f, si.HalfAngleRad, SnapStart(prevEnd, endi), endi, actionId: si.ActionId);
                    sink.SubmitFutureHazard(in hi);
                }

                // Pre-position inside slash 0's safe arc on the edge closest to slash 1's safe arc
                // so the follow-up cleave requires a short ~2.2-2.4y crossing instead of ~4.2y from opposite s0.
                if (!darkNebula.HasPending && _count > 1 && Vector2.DistanceSquared(s0.Origin, _slashes[1].Origin) < 1f)
                {
                    var standAngle = ComputeBestPrePositionAngle(s0.FacingRad, s0.HalfAngleRad, _slashes[1].FacingRad);
                    var safeDir = MechanicsMath.DirectionFromFacing(standAngle);
                    var standPos = s0.Origin + (safeDir * 2.5f);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = standPos,
                        RadiusYalms = 1.0f,
                        DeadbandYalms = 0.5f,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = s0.EndSec,
                        IsMandatory = false
                    });
                }
            }

            private static float ComputeBestPrePositionAngle(float s0Facing, float s0HalfAngle, float s1Facing)
            {
                const float safeEdgeMarginRad = 12f * DegToRad;
                var candA = WrapAngle(s0Facing + s0HalfAngle + safeEdgeMarginRad);
                var candB = WrapAngle(s0Facing - s0HalfAngle - safeEdgeMarginRad);
                var distFromS1A = MathF.Abs(WrapAngle(candA - s1Facing));
                var distFromS1B = MathF.Abs(WrapAngle(candB - s1Facing));
                return distFromS1A >= distFromS1B ? candA : candB;
            }

            private static float WrapAngle(float rad)
            {
                while (rad > MathF.PI) rad -= MathF.PI * 2f;
                while (rad < -MathF.PI) rad += MathF.PI * 2f;
                return rad;
            }

            private void Enqueue(uint actionId, Vector2 origin, float facingRad, float halfAngleRad, float endSec)
            {
                if (_count >= _slashes.Length)
                    return;
                _slashes[_count++] = new Slash
                {
                    ActionId = actionId,
                    Origin = origin,
                    FacingRad = facingRad,
                    HalfAngleRad = halfAngleRad,
                    EndSec = endSec
                };
            }

            private void RemoveAt(int idx)
            {
                for (var i = idx + 1; i < _count; i++) _slashes[i - 1] = _slashes[i];
                _count--;
            }
        }

        private sealed class ImplosionComponent(A14ShadowLordModule module, GigaSlashComponent gigaSlash) : EncounterComponent(module)
        {
            private const float HalfAngle = 90f * DegToRad;
            private struct Entry { public ulong CasterId; public uint ActionId; public Vector2 Origin; public float FacingRad; public float Radius; public float EndSec; }
            private readonly Entry[] _entries = new Entry[4];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;
            public override void Reset() { Array.Clear(_entries, 0, _entries.Length); _count = 0; }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                for (var aid = 40772u; aid <= 40777u; aid++) sink.RegisterOwnedActionId(aid);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var radius = cast.ActionId switch
                {
                    40774u or 40776u => 90f, // Large half-arena cleave
                    40775u or 40777u => 12f, // Small close cleave
                    _ => 0f
                };
                if (radius <= 0f || _count >= _entries.Length)
                    return;
                _entries[_count++] = new Entry
                {
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    Origin = cast.LocationXZ != Vector2.Zero ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    Radius = radius,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 9.0f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is < 40774u or > 40777u)
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].CasterId == caster.EntityId)
                    {
                        for (var j = i + 1; j < _count; j++) _entries[j - 1] = _entries[j];
                        _count--;
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _entries[i].EndSec + 0.5f)
                    {
                        for (var j = i + 1; j < _count; j++) _entries[j - 1] = _entries[j];
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    var end = MathF.Max(e.EndSec, world.NowSec + 0.5f);
                    var h = HazardSpec.Cone(e.Origin, e.FacingRad, e.Radius, HalfAngle, SnapStart(world.NowSec, end), end, actionId: e.ActionId);
                    if (!gigaSlash.HasPending)
                        sink.SubmitHazard(in h);
                    else
                        sink.SubmitFutureHazard(in h);
                }
            }
        }

        private sealed class UmbraSmashWaveComponent(A14ShadowLordModule module) : EncounterComponent(module)
        {
            private const uint AidWave = 40801u;
            private struct SmashEntry { public ulong CasterId; public Vector2 Origin; public float FacingRad; public float EndSec; }
            private struct WaveLine { public Vector2 Next; public Vector2 Advance; public float FacingRad; public float NextActSec; public float StepSec; public int Remaining; }

            private readonly SmashEntry[] _smashes = new SmashEntry[8];
            private int _smashCount;
            private readonly WaveLine[] _lines = new WaveLine[16];
            private int _lineCount;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _smashCount = 0;
                _lineCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(40787u);
                sink.RegisterOwnedActionId(40788u);
                for (var aid = 40795u; aid <= 40801u; aid++) sink.RegisterOwnedActionId(aid);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (40797u or 40798u or 40799u or 40800u or 40788u))
                    return;

                var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.5f;
                var origin = caster.PosXZ;
                var rot = cast.RotationRad;

                if (_smashCount < _smashes.Length)
                    _smashes[_smashCount++] = new SmashEntry { CasterId = caster.EntityId, Origin = origin, FacingRad = rot, EndSec = end };

                var dir = MechanicsMath.DirectionFromFacing(rot);
                var waveOrigin = origin + (dir * 30f);
                var leftRot = rot + (MathF.PI * 0.5f);
                var rightRot = rot - (MathF.PI * 0.5f);
                AddLine(waveOrigin, MechanicsMath.DirectionFromFacing(leftRot) * 5f, leftRot, end + 2.3f);
                AddLine(waveOrigin, MechanicsMath.DirectionFromFacing(rightRot) * 5f, rightRot, end + 2.3f);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is 40797u or 40798u or 40799u or 40800u or 40788u)
                {
                    for (var i = 0; i < _smashCount; i++)
                    {
                        if (_smashes[i].CasterId == caster.EntityId)
                        {
                            for (var j = i + 1; j < _smashCount; j++) _smashes[j - 1] = _smashes[j];
                            _smashCount--;
                            break;
                        }
                    }

                    var waveOrigin = caster.PosXZ + (MechanicsMath.DirectionFromFacing(cast.RotationRad) * 30f);
                    for (var i = 0; i < _lineCount; i++)
                    {
                        if (Vector2.DistanceSquared(_lines[i].Next, waveOrigin) <= 1.5f * 1.5f)
                        {
                            _lines[i].Next = waveOrigin + _lines[i].Advance;
                            _lines[i].StepSec = 1.0f;
                            _lines[i].NextActSec = nowSec + 1.0f;
                            _lines[i].Remaining--;
                        }
                    }
                    return;
                }

                if (cast.ActionId == AidWave)
                {
                    var pos = caster.PosXZ;
                    for (var i = 0; i < _lineCount; i++)
                    {
                        if (Vector2.DistanceSquared(_lines[i].Next, pos) <= 1.5f * 1.5f)
                        {
                            _lines[i].Next = pos + _lines[i].Advance;
                            _lines[i].NextActSec = nowSec + _lines[i].StepSec;
                            _lines[i].Remaining--;
                            if (_lines[i].Remaining <= 0)
                                RemoveLineAt(i);
                            return;
                        }
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _smashCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _smashes[i].EndSec + 0.5f)
                    {
                        for (var j = i + 1; j < _smashCount; j++) _smashes[j - 1] = _smashes[j];
                        _smashCount--;
                    }
                }
                for (var i = _lineCount - 1; i >= 0; i--)
                {
                    if (_lines[i].Remaining <= 0 || world.NowSec > _lines[i].NextActSec + 2.0f)
                        RemoveLineAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _smashCount; i++)
                {
                    ref readonly var s = ref _smashes[i];
                    var h = HazardSpec.Rect(s.Origin, s.FacingRad, 60f, 5f, SnapStart(world.NowSec, s.EndSec), s.EndSec, actionId: 40797u);
                    if (s.EndSec - world.NowSec <= 4.5f)
                        sink.SubmitHazard(in h);
                    else
                        sink.SubmitFutureHazard(in h);
                }

                for (var i = 0; i < _lineCount; i++)
                {
                    ref readonly var l = ref _lines[i];
                    if (l.NextActSec - world.NowSec > 4.0f)
                        continue;
                    var curEnd = MathF.Max(l.NextActSec, world.NowSec + 0.45f);
                    var cur = HazardSpec.Rect(l.Next, l.FacingRad, 5f, 30f, SnapStart(world.NowSec, curEnd), curEnd, actionId: AidWave) with { IsTrailingWave = true };
                    sink.SubmitHazard(in cur);

                    if (l.Remaining > 1)
                    {
                        var nextPos = l.Next + l.Advance;
                        var nextEnd = curEnd + l.StepSec;
                        var next = HazardSpec.Rect(nextPos, l.FacingRad, 5f, 30f, SnapStart(curEnd, nextEnd), nextEnd, actionId: AidWave) with { IsTrailingWave = true };
                        sink.SubmitFutureHazard(in next);
                    }
                }
            }

            private void AddLine(Vector2 origin, Vector2 advance, float facingRad, float nextActSec)
            {
                if (_lineCount >= _lines.Length)
                    return;
                _lines[_lineCount++] = new WaveLine
                {
                    Next = origin,
                    Advance = advance,
                    FacingRad = facingRad,
                    NextActSec = nextActSec,
                    StepSec = 2.3f,
                    Remaining = 6
                };
            }

            private void RemoveLineAt(int idx)
            {
                for (var i = idx + 1; i < _lineCount; i++) _lines[i - 1] = _lines[i];
                _lineCount--;
            }
        }

        private sealed class CthonicFuryComponent(A14ShadowLordModule module) : EncounterComponent(module)
        {
            private const uint AidStart = 40778u;
            private const uint AidEnd = 40779u;
            private const uint AidCourt = 40780u;
            private const uint AidMoat = 40781u;
            private const uint AidKeep = 40782u;
            private const uint AidBattlements = 40783u;

            private struct AoeEntry { public ulong CasterId; public uint ActionId; public Vector2 Origin; public float FacingRad; public float EndSec; }
            private readonly AoeEntry[] _aoes = new AoeEntry[8];
            private int _count;
            private bool _warning;
            private bool _arenaActive;
            private float _warnEndSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _count = 0;
                _warning = false;
                _arenaActive = false;
                _warnEndSec = 0f;
                Module.ClearArenaModifier(ModIdArena);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                for (var aid = AidStart; aid <= AidBattlements; aid++) sink.RegisterOwnedActionId(aid);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidStart:
                        _warning = true;
                        _warnEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.0f;
                        break;
                    case AidCourt:
                    case AidMoat:
                    case AidKeep:
                    case AidBattlements:
                        if (_count < _aoes.Length)
                        {
                            _aoes[_count++] = new AoeEntry
                            {
                                CasterId = caster.EntityId,
                                ActionId = cast.ActionId,
                                Origin = cast.LocationXZ != Vector2.Zero ? cast.LocationXZ : caster.PosXZ,
                                FacingRad = cast.RotationRad,
                                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.0f
                            };
                        }
                        break;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidStart:
                    {
                        _warning = false;
                        _arenaActive = true;
                        var spec = ArenaBoundsSpec.FromComplexPolygon(CthonicFuryArena);
                        Module.SetArenaModifier(ModIdArena, ModPrioArena, ArenaModifierOp.ReplaceOuter, in spec);
                        break;
                    }
                    case AidEnd:
                        _arenaActive = false;
                        Module.ClearArenaModifier(ModIdArena);
                        break;
                    case AidCourt:
                    case AidMoat:
                    case AidKeep:
                    case AidBattlements:
                        for (var i = 0; i < _count; i++)
                        {
                            if (_aoes[i].CasterId == caster.EntityId)
                            {
                                for (var j = i + 1; j < _count; j++) _aoes[j - 1] = _aoes[j];
                                _count--;
                                return;
                            }
                        }
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_arenaActive && (!world.HasPrimaryBoss || world.PrimaryBoss.IsDead || !world.Player.InCombat))
                {
                    _arenaActive = false;
                    Module.ClearArenaModifier(ModIdArena);
                }
                if (_warning && world.NowSec > _warnEndSec + 0.5f)
                    _warning = false;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _aoes[i].EndSec + 0.5f)
                    {
                        for (var j = i + 1; j < _count; j++) _aoes[j - 1] = _aoes[j];
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_warning)
                {
                    // Guide player onto nearest platform island before the arena splits.
                    var best = IslandCenters[0];
                    var bestDist = float.PositiveInfinity;
                    for (var i = 0; i < IslandCenters.Length; i++)
                    {
                        var d = Vector2.DistanceSquared(world.Player.PosXZ, IslandCenters[i]);
                        if (d < bestDist) { bestDist = d; best = IslandCenters[i]; }
                    }
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = best,
                        RadiusYalms = 6f,
                        DeadbandYalms = 1.5f,
                        Weight = 6f,
                        StartSec = world.NowSec,
                        EndSec = _warnEndSec,
                        IsMandatory = true
                    });
                }

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    switch (a.ActionId)
                    {
                        case AidCourt:
                        {
                            var h = HazardSpec.Circle(a.Origin, 8f, SnapStart(world.NowSec, a.EndSec), a.EndSec, actionId: AidCourt);
                            sink.SubmitHazard(in h);
                            break;
                        }
                        case AidMoat:
                        {
                            var h = HazardSpec.Donut(a.Origin, 5f, 15f, SnapStart(world.NowSec, a.EndSec), a.EndSec, actionId: AidMoat);
                            sink.SubmitHazard(in h);
                            break;
                        }
                        case AidKeep:
                        {
                            var h = HazardSpec.Rect(a.Origin, a.FacingRad, 23f, 11.5f, SnapStart(world.NowSec, a.EndSec), a.EndSec, actionId: AidKeep);
                            sink.SubmitHazard(in h);
                            break;
                        }
                        case AidBattlements:
                        {
                            // Safe interior is a rotated square of half-size 11.5f at ArenaCenter (angle 45 deg).
                            // Emit the 4 exterior half-plane rectangles as the danger union.
                            const float safeHalf = 11.5f;
                            const float planeLen = 40f;
                            const float planeHalfW = 40f;
                            var bStart = SnapStart(world.NowSec, a.EndSec);
                            for (var side = 0; side < 4; side++)
                            {
                                var outwardRad = (45f + (side * 90f)) * DegToRad;
                                var outwardDir = MechanicsMath.DirectionFromFacing(outwardRad);
                                var edgeOrigin = ArenaCenter + (outwardDir * safeHalf);
                                var h = HazardSpec.Rect(edgeOrigin, outwardRad, planeLen, planeHalfW, bStart, a.EndSec, actionId: AidBattlements);
                                sink.SubmitHazard(in h);
                            }
                            break;
                        }
                    }
                }
            }
        }

        private sealed class BindingSigilComponent(A14ShadowLordModule module) : EncounterComponent(module)
        {
            private const uint AidVisual = 40789u;
            private const uint AidPreview = 41513u;
            private const uint AidResolve = 41514u;
            private const uint AidBurst = 41531u;
            private struct Puddle { public Vector2 Pos; public float EndSec; }
            private readonly Puddle[] _puddles = new Puddle[16];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;
            public override void Reset() { Array.Clear(_puddles, 0, _puddles.Length); _count = 0; }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidVisual);
                sink.RegisterOwnedActionId(AidPreview);
                sink.RegisterOwnedActionId(AidResolve);
                sink.RegisterOwnedActionId(AidBurst);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidPreview || _count >= _puddles.Length)
                    return;
                _puddles[_count++] = new Puddle
                {
                    Pos = cast.LocationXZ != Vector2.Zero ? cast.LocationXZ : caster.PosXZ,
                    EndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.5f) + 9.6f
                };
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidResolve && _count > 0)
                {
                    for (var j = 1; j < _count; j++) _puddles[j - 1] = _puddles[j];
                    _count--;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _puddles[i].EndSec + 1.0f)
                    {
                        for (var j = i + 1; j < _count; j++) _puddles[j - 1] = _puddles[j];
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                var cutoff = _puddles[0].EndSec + 1.0f;
                for (var i = 0; i < _count; i++)
                {
                    if (_puddles[i].EndSec >= cutoff)
                        break;
                    var h = HazardSpec.Circle(_puddles[i].Pos, 9f, SnapStart(world.NowSec, _puddles[i].EndSec), _puddles[i].EndSec, actionId: AidResolve);
                    sink.SubmitHazard(in h);
                }
            }
        }

        private sealed class DamningStrikesComponent(A14ShadowLordModule module) : EncounterComponent(module)
        {
            private struct Tower { public ulong CasterId; public Vector2 Pos; public float EndSec; }
            private readonly Tower[] _towers = new Tower[4];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;
            public override void Reset() { Array.Clear(_towers, 0, _towers.Length); _count = 0; }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(40791u);
                sink.RegisterOwnedActionId(41054u);
                sink.RegisterOwnedActionId(40792u);
                sink.RegisterOwnedActionId(41110u);
                sink.RegisterOwnedActionId(41111u);
                sink.RegisterOwnedActionId(41112u);
                sink.RegisterOwnedActionId(41530u);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (40792u or 41110u or 41111u) || _count >= _towers.Length)
                    return;
                _towers[_count++] = new Tower
                {
                    CasterId = caster.EntityId,
                    Pos = cast.LocationXZ != Vector2.Zero ? cast.LocationXZ : caster.PosXZ,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10.5f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (40792u or 41110u or 41111u))
                    return;
                for (var i = 0; i < _count; i++)
                {
                    if (_towers[i].CasterId == caster.EntityId)
                    {
                        for (var j = i + 1; j < _count; j++) _towers[j - 1] = _towers[j];
                        _count--;
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _towers[i].EndSec + 1.0f)
                    {
                        for (var j = i + 1; j < _count; j++) _towers[j - 1] = _towers[j];
                        _count--;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _towers[0].Pos,
                    RadiusYalms = 2.8f,
                    DeadbandYalms = 0.75f,
                    Weight = 4f,
                    StartSec = world.NowSec,
                    EndSec = _towers[0].EndSec,
                    IsMandatory = false
                });
            }
        }

        private sealed class ShadowLordOwnedComponent(A14ShadowLordModule module) : EncounterComponent(module)
        {
            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(41747u); // AutoAttack
                sink.RegisterOwnedActionId(40810u); // Teleport
                sink.RegisterOwnedActionId(40809u); // FlamesOfHatred
                sink.RegisterOwnedActionId(40806u); // DoomArc
                sink.RegisterOwnedActionId(40807u); // UnbridledRage visual
                sink.RegisterOwnedActionId(41899u); // EchoesOfAgony visual
                sink.RegisterOwnedActionId(41144u); // Nightfall visual
                sink.RegisterOwnedActionId(41145u); // TeraSlash
                sink.RegisterOwnedActionId(40786u); // ShadowSpawn
            }
        }
    }
}
