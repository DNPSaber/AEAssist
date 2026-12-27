using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M06nsugarriot;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1021 for duty 'm06nsugarriot' (Territory 1258).
/// </summary>
public sealed class M06nsugarriotEncounterScript : EcsEncounterModule
{
    public const string Key = "m06nsugarriot";
    public const uint MapTerritoryId = 1258u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M06nsugarriotEncounterScript()
        : base(ArenaBoundsSpec.Unbounded())
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M06NSugarRiot/M06NSugarRiot.cs
        b.BaseArena(ArenaBoundsSpec.Unbounded());
        b.Oid(0x4799u, 10, isBoss: true);
        b.SimpleAoe(42597u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 42607u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new PaintedFloor(this));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 42590u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 42588u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 42613u, 6f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, 0f, actionId: 42610u, iconId: 0u, tetherId: 0u, isTankBuster: false));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, 0f, actionId: 42609u, iconId: 0u, tetherId: 0u, isTankBuster: true));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 42603u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, maxCasts: 10));
    }

    private sealed class PaintedFloor(EncounterModule module) : EncounterComponent(module)
    {
        private const uint Fire = 42588u;
        private const uint Thunder = 42590u;
        private const ushort River = 1;
        private const float SandTimeout = 45f;

        // Shared bank vertices keep the four channels and three dry bridges disjoint.
        private static readonly Vector2[] North = [new(100.63f, 79.85f), new(98.46f, 88.08f), new(104.57f, 88.89f), new(107.37f, 79.92f)];
        private static readonly Vector2[] West = [new(88.09f, 101.60f), new(79.83f, 106.50f), new(79.87f, 115.07f), new(84.78f, 110.48f), new(90.45f, 107.29f)];
        private static readonly Vector2[] East = [new(107.34f, 109.52f), new(113.43f, 113.24f), new(120.18f, 115.59f), new(120.06f, 109.18f), new(111.09f, 104.63f)];
        private static readonly Vector2[] Hub = [new(97.80f, 93.04f), new(96.15f, 97.04f), new(92.71f, 99.68f),
            new(95.07f, 105.38f), new(99.37f, 104.82f), new(103.37f, 106.48f), new(107.13f, 101.58f), new(104.49f, 98.14f), new(103.92f, 93.84f)];
        private static readonly Vector2[][] Water =
        [
            North, West, East,
            [Hub[0], Hub[1], Hub[2], Hub[3], Hub[4]],
            [Hub[4], Hub[5], Hub[6], Hub[7], Hub[8], Hub[0]]
        ];
        private static readonly Vector2[][] Land =
        [
            [new(80f, 80f), North[0], North[1], Hub[0], Hub[1], Hub[2], West[0], West[1]],
            [North[3], new(120f, 80f), East[3], East[4], Hub[6], Hub[7], Hub[8], North[2]],
            [West[2], West[3], West[4], Hub[3], Hub[4], new(Hub[4].X, 120f), new(80f, 120f)],
            [Hub[4], Hub[5], East[0], East[1], East[2], new(120f, 120f), new(Hub[4].X, 120f)],
            [North[1], North[2], Hub[8], Hub[0]],
            [West[0], Hub[2], Hub[3], West[4]],
            [Hub[5], Hub[6], East[4], East[0]]
        ];

        private bool _hasWater;
        private uint _element;
        private float _elementAt;
        private float _riverAt;
        private byte _sandIndex;
        private float _sandAt;

        public override void Reset()
        {
            _hasWater = false;
            _element = 0;
            _elementAt = _riverAt = _sandAt = 0f;
            _sandIndex = 0;
            Module.ClearArenaModifier(River);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(Fire);
            sink.RegisterOwnedActionId(Thunder);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index is >= 0x1F and <= 0x23)
            {
                if (mapEffect.State == 0x00020001u)
                {
                    _sandIndex = mapEffect.Index;
                    _sandAt = mapEffect.ObservedAtSec + 6f;
                }
                else if (mapEffect.State == 0x00080004u && _sandIndex == mapEffect.Index)
                    _sandIndex = 0;
                return;
            }

            if (mapEffect.Index != 4)
                return;
            switch (mapEffect.State)
            {
                case 0x00020001u:
                case 0x08000004u:
                    _hasWater = mapEffect.State == 0x00020001u;
                    _riverAt = 0f;
                    _element = 0;
                    Module.ClearArenaModifier(River);
                    break;
                case 0x00800040u:
                    _hasWater = false;
                    _element = 0;
                    _riverAt = mapEffect.ObservedAtSec + 7f;
                    break;
                case 0x00200010u:
                    _hasWater = false;
                    _riverAt = 0f;
                    _element = 0;
                    // Use oriented cutouts for the impassable channels, leaving all bridges open.
                    var blocked = ArenaBoundsSpec.CustomMultiDiff(new Vector2(100f, 100f), 20f, 20f,
                    [
                        Channel(North[0], North[3], North[1], North[2]),
                        Channel(West[1], West[2], West[0], West[4]),
                        Channel(East[0], East[4], East[2], East[3]),
                        Channel(Hub[0], Hub[8], Hub[1], Hub[7]),
                        Channel(Hub[2], Hub[3], Hub[1], Hub[4]),
                        Channel(Hub[4], Hub[7], Hub[5], Hub[6]),
                        ArenaCutout.Circle(new Vector2(100f, 100f), 4.4f)
                    ]);
                    Module.SetArenaModifier(River, 10, ArenaModifierOp.ReplaceOuter, in blocked);
                    break;
            }
        }

        private static ArenaCutout Channel(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            var entry = (a + b) * 0.5f;
            var exit = (c + d) * 0.5f;
            var axis = exit - entry;
            return ArenaCutout.Rect((entry + exit) * 0.5f, 3.1f, axis.Length() * 0.5f, MathF.Atan2(axis.X, axis.Y));
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_hasWater && cast.ActionId is (Fire or Thunder))
            {
                _element = cast.ActionId;
                _elementAt = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == _element)
                _element = 0;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            OnEventCast(in caster, in cast, nowSec);

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            OnEventCast(in caster, in cast, nowSec);

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_sandIndex != 0 && now <= _sandAt + SandTimeout)
            {
                var origin = _sandIndex switch
                {
                    0x20 => new Vector2(100f, 80f),
                    0x21 => new Vector2(100f, 120f),
                    0x22 => new Vector2(120f, 100f),
                    0x23 => new Vector2(80f, 100f),
                    _ => new Vector2(100f, 100f)
                };
                sink.SubmitHazard(HazardSpec.Circle(origin, 23f, MathF.Max(now, _sandAt - 0.35f),
                    MathF.Max(_sandAt, now + 1f), id: 0x60010u, actionId: 0u));
            }
            if (_riverAt > now)
                EmitZones(sink, Water, now, _riverAt, 0u);
            if (_hasWater && _element != 0 && now <= _elementAt)
                EmitZones(sink, _element == Fire ? Land : Water, now, _elementAt, _element);
        }

        private static void EmitZones(IMechanicSink sink, Vector2[][] zones, float now, float end, uint action)
        {
            var start = MathF.Max(now, end - 0.35f);
            for (var i = 0; i < zones.Length; i++)
                sink.SubmitHazard(HazardSpec.Polygon(zones[i], start, end, id: ((action + 1u) << 8) + (uint)i, actionId: action));
        }
    }
}
