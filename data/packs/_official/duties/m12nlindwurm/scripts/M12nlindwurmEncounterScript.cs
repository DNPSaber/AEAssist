using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M12nlindwurm;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 1074 for duty 'm12nlindwurm' (Territory 1326).
/// </summary>
public sealed class M12nlindwurmEncounterScript : EcsEncounterModule
{
    public const string Key = "m12nlindwurm";
    public const uint MapTerritoryId = 1326u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M12nlindwurmEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 15f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Dawntrail/Raid/M12NLindwurm/M12NLindwurm.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 15f, 0f));
        b.Oid(0x4AF7u, 10, isBoss: true);
        b.Status(2056u, 200);
        b.Status(2518u, 201);
        b.Status(4751u, 202);
        // BloodshedLeft/Right telegraphs; real AoE hazards are registered as explicit SimpleAoeComponents below.
        b.Action(46181u, 100, HazardShape.Rect, 30f, 10f, 0f, AoeOriginSource.CastLocation);
        b.Action(46182u, 101, HazardShape.Rect, 30f, 10f, 0f, AoeOriginSource.CastLocation);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 48096u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 48097u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 46228u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit SimpleAoeComponents aligned with CN Lumina cast durations and targetArea origins (ta=false -> SourceActor).
        ActivatePersistentComponent(new SimpleAoeComponent(this, 47547u, HazardShape.Rect, 30f, 10f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 2.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 46191u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 2.5f));
        // DirectedGrotesquerie HemorrhagicProjection instant cone (cast=0s, range 60, 30 deg).
        ActivatePersistentComponent(new SimpleAoeComponent(this, 46213u, HazardShape.Cone, 60f, 0.262f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 0.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 48095u, HazardShape.Rect, 30f, 17.5f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 16.1f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 48090u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 48091u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 5.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 48092u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 7.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 48093u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 8.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 48094u, HazardShape.Rect, 30f, 4f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 10.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 46202u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 46203u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 3.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 46207u, HazardShape.Rect, 30f, 5f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 46205u, HazardShape.Rect, 15f, 5f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 4.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 46189u, HazardShape.Cone, 35f, 1.047f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 10.6f));

        ActivatePersistentComponent(new BrokenFloor(this));
        ActivatePersistentComponent(new CruelCoil(this));
        ActivatePersistentComponent(new StackWithIconComponent(this, 93u, 46212u, 6f, durationSec: 5f));
        ActivatePersistentComponent(new CellExplosionSpreadComponent(this));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 376u, 5f, durationSec: 5f, clearActionId: 46208u));
        ActivatePersistentComponent(new ForcedMarchComponent(this, 4747u, backwardStatusId: 4748u, leftStatusId: 0u, rightStatusId: 0u, marchDistanceYalms: 15f));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 46227u, iconId: 344u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new CombatHintsComponent(this, [
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47552u, ResolveActionId = 47557u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 47549u, ResolveActionId = 47557u, Severity = 3, HintCode = "raidwide" },
            new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 46226u, ResolveActionId = 46227u, Severity = 4, HintCode = "tankbuster" },
        ]));
        ActivatePersistentComponent(new OwnedHeadmarkersComponent(this));
    }

    private static readonly Vector2 Center = new(100f, 100f);

    private sealed class BrokenFloor(EncounterModule module) : EncounterComponent(module)
    {
        private const ushort Floor = 1;
        private readonly ArenaCutout[] _holes = new ArenaCutout[ArenaBoundsSpec.MaxCutouts];
        private int _count;
        private bool _split;
        private bool _firstNorth;
        private int _currentTile = -1;

        public override void Reset()
        {
            _count = 0;
            _split = false;
            _currentTile = -1;
            Module.ClearArenaModifier(Floor);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(46202u);
            sink.RegisterOwnedActionId(46203u);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (46202u or 46203u) || _split || _count >= _holes.Length)
                return;
            var pos = cast.ActionId == 46203u && cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            if (MathF.Abs(pos.X - 100f) > 22f || MathF.Abs(pos.Y - 100f) > 17f)
                return;
            for (var i = 0; i < _count; i++)
                if (Vector2.DistanceSquared(pos, _holes[i].CenterXZ) < 0.01f)
                    return;
            _holes[_count++] = ArenaCutout.Circle(pos, 2f);
            ApplyCutouts();
        }

        private void ApplyCutouts()
        {
            var arena = ArenaBoundsSpec.CustomMultiDiff(Center, 20f, 15f, _holes.AsSpan(0, _count));
            Module.SetArenaModifier(Floor, 10, ArenaModifierOp.ReplaceOuter, in arena);
        }

        private Vector2 TileCenter(int i) => new(85f + i * 10f, _firstNorth == ((i & 1) == 0) ? 92.5f : 107.5f);

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0)
                return;
            switch (mapEffect.State)
            {
                case 0x00020001u:
                case 0x02000100u:
                    Reset();
                    _split = true;
                    _firstNorth = mapEffect.State == 0x02000100u;
                    break;
                case 0x00200010u:
                case 0x08000400u:
                    if (!_split && _currentTile < 0)
                        _firstNorth = mapEffect.State == 0x08000400u;
                    _split = false;
                    _count = 4;
                    for (var i = 0; i < _count; i++)
                    {
                        var tile = TileCenter(i);
                        _holes[i] = ArenaCutout.Rect(new Vector2(tile.X, tile.Y < 100f ? 110f : 90f), 5f, 5f);
                    }
                    ApplyCutouts();
                    break;
                case 0x10000004u:
                case 0x00080004u:
                case 0x00800004u:
                case 0x80000004u:
                    Reset();
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_split || world.Player.EntityId == 0)
                return;
            // Tile corners touch, but do not form a walkable bridge.
            var column = Math.Clamp((int)((world.Player.PosXZ.X - 80f) / 10f), 0, 3);
            if (_currentTile == column)
                return;
            _currentTile = column;
            Module.SetArenaModifier(Floor, 10, ArenaModifierOp.ReplaceWithIsland, ArenaBoundsSpec.Rect(TileCenter(column), 5f, 7.5f));
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_split)
                return;
            for (byte i = 0; i < 4; i++)
                sink.SubmitPlatformIsland(new PlatformIslandSpec
                {
                    IslandId = i,
                    Bounds = ArenaBoundsSpec.Rect(TileCenter(i), 5f, 7.5f),
                    ElevationY = world.Player.PositionYalms.Y,
                    IsWalkableNow = true
                });
        }
    }

    private sealed class CruelCoil(EncounterModule module) : EncounterComponent(module)
    {
        private const ushort Wall = 2;
        private const uint Spin = 46195u;
        private const uint RingHit = 46396u;
        private const uint Visual = 46198u;
        private const uint Finish = 46199u;
        private float _circleAt;
        private float _ringAt;
        private float _expires;
        private int _hits;
        private bool _closed;
        private bool _inside;

        public override void Reset()
        {
            _circleAt = _ringAt = _expires = 0f;
            _hits = 0;
            _closed = false;
            Module.ClearArenaModifier(Wall);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(Spin);
            sink.RegisterOwnedActionId(RingHit);
            sink.RegisterOwnedActionId(Visual);
            sink.RegisterOwnedActionId(Finish);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == Visual)
                _expires = cast.EndSec > nowSec ? cast.EndSec + 1f : nowSec + 41f;
            if (cast.ActionId == Finish)
            {
                _circleAt = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1f;
                _expires = _circleAt + 1f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != 2518u || _closed)
                return;
            _closed = true;
            if (_expires <= nowSec)
                _expires = nowSec + 41f;
            SetClosed(true);
        }

        private void SetClosed(bool inside)
        {
            _inside = inside;
            var reachable = inside
                ? ArenaBoundsSpec.Circle(Center, 9.5f)
                : ArenaBoundsSpec.CustomDiff(Center, 20f, 15f, Center, 13.5f);
            Module.SetArenaModifier(Wall, 20, ArenaModifierOp.ReplaceOuter, in reachable);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == Spin)
            {
                _closed = false;
                _hits = 0;
                _ringAt = nowSec + 0.5f;
                _circleAt = nowSec + 5f;
                _expires = MathF.Max(_expires, _circleAt + 1f);
                OpenGap(caster.FacingRad + MathF.PI * 0.5f);
            }
            else if (cast.ActionId == RingHit && _ringAt > 0f)
                _ringAt = ++_hits < 2 ? nowSec + 0.6f : 0f;
            else if (cast.ActionId == Finish)
                Reset();
        }

        private void OpenGap(float direction)
        {
            // Cover each 20-degree arc from its inner chord to its outer tangent.
            const float half = MathF.PI / 18f;
            var inner = 9.5f * MathF.Cos(half);
            var width = 13.5f * MathF.Sin(half);
            Span<ArenaCutout> segments = stackalloc ArenaCutout[16];
            for (var i = 0; i < segments.Length; i++)
            {
                var angle = direction + (3 + 2 * i) * half;
                var radial = new Vector2(MathF.Sin(angle), MathF.Cos(angle));
                var center = Center + radial * ((inner + 13.5f) * 0.5f);
                segments[i] = ArenaCutout.Rect(center, width, (13.5f - inner) * 0.5f, angle);
            }
            var arena = ArenaBoundsSpec.CustomMultiDiff(Center, 20f, 15f, segments);
            Module.SetArenaModifier(Wall, 20, ArenaModifierOp.ReplaceOuter, in arena);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_expires > 0f && world.NowSec > _expires)
                Reset();
            if (_closed && world.Player.EntityId != 0)
            {
                var inside = Vector2.DistanceSquared(world.Player.PosXZ, Center) < 11.5f * 11.5f;
                if (inside != _inside)
                    SetClosed(inside);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_ringAt > 0f && now < _ringAt + 0.7f)
                sink.SubmitHazard(HazardSpec.Donut(Center, 9f, 13.5f, MathF.Max(now, _ringAt - 0.35f),
                    MathF.Max(now + 0.05f, _ringAt), id: RingHit, actionId: RingHit));
            if (_circleAt > 0f && now < _circleAt + 0.5f)
                sink.SubmitHazard(HazardSpec.Circle(Center, 13f, MathF.Max(now, _circleAt - 0.35f),
                    MathF.Max(now + 0.05f, _circleAt), id: Finish, actionId: Finish));
        }
    }

    /// <summary>Tracks headmarker 139 once and clears cleanly on either 46211 (instant) or 48371 (cast) resolve.</summary>
    private sealed class CellExplosionSpreadComponent : EncounterComponent
    {
        private const uint IconSpread = 139u;
        private const uint AidResolveInstant = 46211u;
        private const uint AidResolveCast = 48371u;
        private readonly SpreadFromIconComponent _inner;

        public CellExplosionSpreadComponent(EncounterModule module) : base(module)
        {
            _inner = new SpreadFromIconComponent(module, IconSpread, 6f, durationSec: 5.1f, clearActionId: AidResolveInstant);
        }

        public override void Reset() => _inner.Reset();

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            _inner.RegisterOwnedIds(sink);
            sink.RegisterOwnedActionId(AidResolveCast);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec) =>
            _inner.OnEventIcon(in actor, iconId, targetEntityId, nowSec);

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidResolveInstant || cast.ActionId == AidResolveCast)
                _inner.Reset();
        }

        public override void Update(in EncounterWorldView world) => _inner.Update(in world);

        public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _inner.Emit(in world, sink);
    }

    /// <summary>Claims ForcedMarch wave marker (654) and DirectedGrotesquerie facing marker (354) so AutoHazardSensor does not emit fake 5y circles.</summary>
    private sealed class OwnedHeadmarkersComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(654u);
            sink.RegisterOwnedHeadmarkerId(354u);
        }
    }
}
