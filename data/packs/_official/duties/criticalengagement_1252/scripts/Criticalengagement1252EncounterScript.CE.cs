using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Criticalengagement1252;

public sealed partial class Criticalengagement1252EncounterScript
{
    private const float CeDegToRad = MathF.PI / 180f;

    private static readonly Vector2 Ce102Center = new(-800f, 245f);
    private static readonly Vector2 Ce103Center = new(-352f, -608f);
    private static readonly Vector2 Ce104Center = new(461f, -363f);
    private static readonly Vector2 Ce105Center = new(681f, 534f);
    private static readonly Vector2 Ce106Center = new(-413.9f, 75f);
    private static readonly Vector2 Ce107Center = new(620f, 800f);
    private static readonly Vector2 Ce108Center = new(-340f, 800f);
    private static readonly Vector2 Ce109Center = new(680f, -280f);
    private static readonly Vector2 Ce110Center = new(-570f, -160f);
    private static readonly Vector2 Ce111Center = new(-117f, -850f);
    private static readonly Vector2 Ce112Center = new(870.1f, 180f);
    private static readonly Vector2 Ce113Center = new(300f, 730f);
    private static readonly Vector2 Ce114Center = new(636f, -54f);
    private static readonly Vector2 Ce115Center = new(72f, -545f);

    private static Vector2 CeOrthoR(Vector2 v) => new(-v.Y, v.X);

    private static Vector2 CeRotate(Vector2 v, float rad)
    {
        var (s, c) = MathF.SinCos(rad);
        return new Vector2(v.X * c - v.Y * s, v.X * s + v.Y * c);
    }

    private static Vector2 CeQuantizeHalf(Vector2 v) =>
        new(MathF.Round(v.X * 2f) * 0.5f, MathF.Round(v.Y * 2f) * 0.5f);

    private static bool CePointInCone(Vector2 point, Vector2 origin, float facingRad, float range, float halfAngleRad)
    {
        var rel = point - origin;
        var distSq = rel.LengthSquared();
        if (distSq > range * range)
            return false;
        if (distSq <= 1e-6f)
            return true;
        var fwd = MechanicsMath.DirectionFromFacing(facingRad);
        return Vector2.Dot(rel, fwd) >= MathF.Sqrt(distSq) * MathF.Cos(halfAngleRad);
    }

    private static bool CeAlmostEqual(Vector2 a, Vector2 b, float eps) =>
        Vector2.DistanceSquared(a, b) <= eps * eps;

    private static float CeAngleBetweenAngles(float a, float b) =>
        MathF.Abs(MechanicsMath.NormalizeSignedAngle(a - b));

    // =========================================================================
    // CE113 Scourge of Mind
    // =========================================================================
    private sealed class CE113ScourgeOfMindModule : EncounterModule
    {
        public CE113ScourgeOfMindModule()
            : base(ArenaBoundsSpec.Circle(Ce113Center, 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE113ScourgeOfMind.cs
            ActivatePersistentComponent(new Ce113FireIceTrapComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41170u, HazardShape.Cone, 65f, 0.7853982f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41254u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41257u, HazardShape.Rect, 60f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41314u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41256u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 41172u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41174u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41166u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class Ce113FireIceTrapComponent : EncounterComponent
    {
        private const uint OidJestingJackanapes = 0x46B6u;
        private const uint AidSurpriseAttack = 41254u;
        private const uint AidFireTrap = 41250u;
        private const uint AidBlizzardTrap = 41251u;
        private const uint SidPlayingWithFire = 4211u;
        private const uint SidPlayingWithIce = 4212u;
        private const uint SidImpElement = 2193u;
        private const ushort ExtraFire = 0x344;
        private const float SmallRadius = 8f;
        private const float BigRadius = 38f;

        private struct JesterEntry
        {
            public Vector2 PosXZ;
            public bool IsFire;
        }

        private struct TrapEntry
        {
            public Vector2 PosXZ;
            public bool IsFire;
            public float StartSec;
            public float EndSec;
        }

        private readonly JesterEntry[] _jesters = new JesterEntry[8];
        private int _jesterCount;
        private readonly TrapEntry[] _traps = new TrapEntry[16];
        private int _trapCount;
        private bool _first = true;
        private bool _playerHasFire;
        private bool _playerHasIce;
        private float _activationSec;
        private int _numCasts;

        public Ce113FireIceTrapComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_jesters, 0, _jesterCount);
            Array.Clear(_traps, 0, _trapCount);
            _jesterCount = 0;
            _trapCount = 0;
            _first = true;
            _playerHasFire = false;
            _playerHasIce = false;
            _activationSec = 0f;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFireTrap);
            sink.RegisterOwnedActionId(AidBlizzardTrap);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidImpElement && actor.DataId == OidJestingJackanapes)
            {
                var isFire = status.ExtraParam == ExtraFire;
                if (_first)
                    AddTrap(actor.PosXZ, isFire, nowSec, nowSec + 10f);
                if (_jesterCount < _jesters.Length)
                {
                    _jesters[_jesterCount++] = new JesterEntry { PosXZ = actor.PosXZ, IsFire = isFire };
                }
            }
            else if (status.StatusId == SidPlayingWithFire && actor.IsLocalPlayer)
            {
                _playerHasFire = true;
                _activationSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
            }
            else if (status.StatusId == SidPlayingWithIce && actor.IsLocalPlayer)
            {
                _playerHasIce = true;
                _activationSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsLocalPlayer)
                return;
            if (status.StatusId == SidPlayingWithFire)
                _playerHasFire = false;
            else if (status.StatusId == SidPlayingWithIce)
                _playerHasIce = false;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidSurpriseAttack)
                return;
            var dest = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = 0; i < _jesterCount; i++)
            {
                if (!CeAlmostEqual(_jesters[i].PosXZ, caster.PosXZ, 1f))
                    continue;
                _jesters[i].PosXZ = dest;
                if (++_numCasts > 4)
                {
                    var endSec = _activationSec > nowSec ? _activationSec : nowSec + 8f;
                    AddTrap(dest, _jesters[i].IsFire, nowSec, endSec);
                }
                break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidFireTrap && cast.ActionId != AidBlizzardTrap)
                return;
            Array.Clear(_traps, 0, _trapCount);
            Array.Clear(_jesters, 0, _jesterCount);
            _trapCount = 0;
            _jesterCount = 0;
            _numCasts = 0;
            _first = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _trapCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _traps[i].EndSec + 1.5f)
                    RemoveTrapAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_trapCount == 0)
                return;
            var hasFire = _playerHasFire || world.HasStatus(world.Player.EntityId, SidPlayingWithFire);
            var hasIce = _playerHasIce || world.HasStatus(world.Player.EntityId, SidPlayingWithIce);
            for (var i = 0; i < _trapCount; i++)
            {
                ref readonly var t = ref _traps[i];
                var radius = ((hasFire && t.IsFire) || (hasIce && !t.IsFire)) ? BigRadius : SmallRadius;
                sink.SubmitHazard(HazardSpec.Circle(t.PosXZ, radius, t.StartSec, t.EndSec, id: 11300u + (uint)i));
            }
        }

        private void AddTrap(Vector2 posXZ, bool isFire, float startSec, float endSec)
        {
            if (_trapCount >= _traps.Length)
                return;
            _traps[_trapCount++] = new TrapEntry { PosXZ = posXZ, IsFire = isFire, StartSec = startSec, EndSec = endSec };
        }

        private void RemoveTrapAt(int index)
        {
            var rem = _trapCount - index - 1;
            if (rem > 0)
                Array.Copy(_traps, index + 1, _traps, index, rem);
            _traps[--_trapCount] = default;
        }
    }

    // =========================================================================
    // CE101 Black Regiment
    // =========================================================================
    private sealed class CE101BlackRegimentModule : EncounterModule
    {
        private const uint OidBlackStar = 0x46A5u;
        private const uint OidBlackChocobo1 = 0x46A8u;
        private bool _seenEnemy;

        public CE101BlackRegimentModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(450f, 357f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            _seenEnemy = false;
            RegisterComponents();
        }

        public override bool IsEncounterComplete(in EncounterWorldView world)
        {
            var hasChocobo1 = false;
            var hasLivingBlackStar = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == OidBlackChocobo1)
                {
                    _seenEnemy = true;
                    hasChocobo1 = true;
                }
                else if (a.DataId == OidBlackStar)
                {
                    _seenEnemy = true;
                    if (!a.IsDead)
                        hasLivingBlackStar = true;
                }
            }
            return _seenEnemy && !hasChocobo1 && !hasLivingBlackStar;
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE101BlackRegiment.cs
            ActivatePersistentComponent(new Ce101ChocoBeakComponent(this));
            ActivatePersistentComponent(new ExaflareComponent(this, 41151u, 41152u, radiusYalms: 5f, stepDistanceYalms: 5f, intervalSec: 1.1f, totalExplosions: 5));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41148u, HazardShape.Donut, 30f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41147u, HazardShape.Circle, 16f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41164u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41155u, HazardShape.Cone, 40f, 0.3926991f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41156u, HazardShape.Cone, 40f, 0.3926991f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41162u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
        }
    }

    private sealed class Ce101ChocoBeakComponent : EncounterComponent
    {
        private const uint OidBlackChocobo1 = 0x46A8u;
        private const uint AidChocoBeak = 41163u;
        private const ushort TimelineBeak = 0x11D1;

        private struct BeakEntry
        {
            public ulong EntityId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly BeakEntry[] _entries = new BeakEntry[16];
        private int _count;

        public Ce101ChocoBeakComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidChocoBeak);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (timelineId != TimelineBeak || actor.DataId != OidBlackChocobo1 || _count >= _entries.Length)
                return;
            _entries[_count++] = new BeakEntry
            {
                EntityId = actor.EntityId,
                OriginXZ = actor.PosXZ,
                FacingRad = actor.FacingRad,
                StartSec = nowSec,
                EndSec = nowSec + 9.1f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidChocoBeak)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].EntityId == caster.EntityId)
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
                if (world.NowSec > _entries[i].EndSec + 1f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                sink.SubmitHazard(HazardSpec.Rect(e.OriginXZ, e.FacingRad, 50f, 2f, e.StartSec, e.EndSec, ownerEntityId: e.EntityId, id: 10100u + (uint)i, actionId: AidChocoBeak));
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_entries, index + 1, _entries, index, rem);
            _entries[--_count] = default;
        }
    }

    // =========================================================================
    // CE107 Unbridled
    // =========================================================================
    private sealed class CE107UnbridledModule : EncounterModule
    {
        public CE107UnbridledModule()
            : base(ArenaBoundsSpec.Circle(Ce107Center, 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE107Unbridled.cs
            ActivatePersistentComponent(new Ce107ArenaChangeComponent(this));
            ActivatePersistentComponent(new Ce107HoppingMadComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42691u, HazardShape.Rect, 60f, 30f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37804u, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37800u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 30789u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 30791u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 37815u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class Ce107ArenaChangeComponent : EncounterComponent
    {
        private const uint OidDeathwall = 0x1EBD5Cu;
        private const uint AidBoilOverVisual = 30788u;

        private bool _showDonut;
        private float _startSec;
        private float _endSec;

        public Ce107ArenaChangeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _showDonut = false;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBoilOverVisual && Module.CurrentBounds.HalfWidthOrRadius > 25f)
            {
                _showDonut = true;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 1f;
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidDeathwall)
            {
                Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Circle(Ce107Center, 25f));
                _showDonut = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_showDonut && world.NowSec > _endSec + 1f)
                _showDonut = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_showDonut)
                sink.SubmitHazard(HazardSpec.Donut(Ce107Center, 25f, 30f, _startSec, _endSec, id: 10700u, actionId: AidBoilOverVisual));
        }
    }

    private sealed class Ce107HoppingMadComponent : EncounterComponent
    {
        private const uint AidHoppingMad1 = 37323u;
        private const uint AidHoppingMad2 = 30872u;
        private const uint AidHoppingMad3 = 30873u;
        private const uint AidHoppingMad4 = 37041u;
        private const uint AidBedrockUplift1 = 37807u;
        private const uint AidBedrockUplift2 = 37805u;
        private const uint AidBedrockUplift3 = 37806u;
        private const uint AidHeatedOutburst = 37804u;

        private struct HopEntry
        {
            public uint ActionId;
            public bool IsDonut;
            public Vector2 OriginXZ;
            public float Radius;
            public float EndSec;
        }

        private readonly HopEntry[] _aoes = new HopEntry[8];
        private int _count;

        public Ce107HoppingMadComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHoppingMad1);
            sink.RegisterOwnedActionId(AidHoppingMad2);
            sink.RegisterOwnedActionId(AidHoppingMad3);
            sink.RegisterOwnedActionId(AidHoppingMad4);
            sink.RegisterOwnedActionId(AidBedrockUplift1);
            sink.RegisterOwnedActionId(AidBedrockUplift2);
            sink.RegisterOwnedActionId(AidBedrockUplift3);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var radius = id switch
            {
                AidHoppingMad1 or AidHoppingMad4 or AidBedrockUplift1 => 8f,
                AidHoppingMad2 or AidBedrockUplift2 => 24f,
                AidHoppingMad3 or AidBedrockUplift3 => 16f,
                _ => 0f
            };
            if (radius == 0f)
                return;

            if (id is AidBedrockUplift1 or AidBedrockUplift2 or AidBedrockUplift3)
            {
                // The real ring cast supersedes the estimate from the jump.
                Upsert(id, loc, radius, true, cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.5f);
            }
            else
            {
                var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
                Upsert(id, loc, radius, false, end);
                var next = id switch
                {
                    AidHoppingMad2 => AidBedrockUplift2,
                    AidHoppingMad3 => AidBedrockUplift3,
                    _ => AidBedrockUplift1
                };
                Upsert(next, loc, radius, true, end + 2.1f);
            }
            SortByEndSec();
        }

        private void Upsert(uint id, Vector2 origin, float radius, bool donut, float end)
        {
            var index = 0;
            while (index < _count && _aoes[index].ActionId != id)
                ++index;
            if (index == _aoes.Length)
                return;
            _aoes[index] = new HopEntry { ActionId = id, OriginXZ = origin, Radius = radius, IsDonut = donut, EndSec = end };
            if (index == _count)
                ++_count;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = 0; i < _count; ++i)
                if (_aoes[i].ActionId == cast.ActionId)
                {
                    RemoveAt(i);
                    break;
                }
        }

        public override void Update(in EncounterWorldView world)
        {
            while (_count > 0 && world.NowSec > _aoes[0].EndSec + 0.5f)
                RemoveAt(0);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;
            var emitCount = Math.Min(3, _count);
            foreach (ref readonly var actor in world.Actors)
                if (actor.IsCasting && actor.CastActionId == AidHeatedOutburst)
                    emitCount = 1;

            for (var i = 0; i < emitCount; ++i)
            {
                ref readonly var wave = ref _aoes[i];
                var start = MathF.Max(world.NowSec, wave.EndSec - 0.35f);
                var end = MathF.Max(world.NowSec + 0.1f, wave.EndSec);
                var spec = wave.IsDonut
                    ? HazardSpec.Donut(wave.OriginXZ, wave.Radius, 60f, start, end, id: wave.ActionId, actionId: wave.ActionId)
                    : HazardSpec.Circle(wave.OriginXZ, wave.Radius, start, end, id: wave.ActionId, actionId: wave.ActionId);
                if (i != 0)
                {
                    sink.SubmitFutureHazard(in spec);
                    continue;
                }
                sink.SubmitHazard(in spec);
                if (_count < 2)
                    continue;

                // Stay within two yalms of the boundary for the next reversal.
                var edgeId = HazardSpec.InstanceId(10730u, wave.ActionId);
            var edge = wave.IsDonut
                    ? HazardSpec.Circle(wave.OriginXZ, wave.Radius - 2f, start, end, id: edgeId, dangerWeight: 0.3f, actionId: wave.ActionId)
                    : HazardSpec.Donut(wave.OriginXZ, wave.Radius + 2f, 60f, start, end, id: edgeId, dangerWeight: 0.3f, actionId: wave.ActionId);
                sink.SubmitHazard(in edge);
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_aoes, index + 1, _aoes, index, rem);
            _aoes[--_count] = default;
        }

        private void SortByEndSec()
        {
            for (var i = 1; i < _count; i++)
            {
                var key = _aoes[i];
                var j = i - 1;
                while (j >= 0 && _aoes[j].EndSec > key.EndSec)
                {
                    _aoes[j + 1] = _aoes[j];
                    j--;
                }
                _aoes[j + 1] = key;
            }
        }
    }

    // =========================================================================
    // CE105 Crawling Death
    // =========================================================================
    private sealed class CE105CrawlingDeathModule : EncounterModule
    {
        public CE105CrawlingDeathModule()
            : base(ArenaBoundsSpec.Rect(Ce105Center, 21f, 21f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE105CrawlingDeath.cs
            var clawmarks = ActivatePersistentComponent(new Ce105ClawmarksComponent(this));
            ActivatePersistentComponent(new Ce105ClawingShadowComponent(this));
            ActivatePersistentComponent(new Ce105CrosshatchComponent(this, clawmarks));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 41332u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41333u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41334u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class Ce105ClawmarksComponent : EncounterComponent
    {
        private const uint OidClawmarks1 = 0x46C6u;
        private const uint OidClawmarks2 = 0x46C7u;
        private const uint OidClawmarks3 = 0x46C8u;
        private const uint AidClawmarks = 41309u;
        private const uint AidThreefoldMarks = 41310u;
        private const uint AidManifoldMarks = 41311u;
        private const uint AidLethalNails1 = 41315u;
        private const uint AidLethalNails2 = 41316u;
        private const uint AidLethalNails3 = 41317u;

        private struct MarkEntry
        {
            public ulong EntityId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly MarkEntry[] _aoes = new MarkEntry[16];
        private int _count;
        private uint _lastOid;
        private int _currentWave;

        public Ce105ClawmarksComponent(EncounterModule module) : base(module) { }

        public bool HasActiveAoes => _count > 0;

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _count);
            _count = 0;
            _lastOid = 0u;
            _currentWave = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLethalNails1);
            sink.RegisterOwnedActionId(AidLethalNails2);
            sink.RegisterOwnedActionId(AidLethalNails3);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            var id = actor.DataId;
            if (id != OidClawmarks1 && id != OidClawmarks2 && id != OidClawmarks3)
                return;

            if (_lastOid != id)
            {
                if (_lastOid != 0u)
                    _currentWave++;
                _lastOid = id;
            }

            var delay = _currentWave switch
            {
                0 => 6.7f,
                1 => 8.7f,
                2 => 10.8f,
                _ => 0f
            };
            if (delay <= 0f || _count >= _aoes.Length)
                return;

            _aoes[_count++] = new MarkEntry
            {
                EntityId = actor.EntityId,
                OriginXZ = actor.PosXZ,
                FacingRad = actor.FacingRad,
                StartSec = nowSec,
                EndSec = nowSec + delay
            };
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidClawmarks or AidThreefoldMarks or AidManifoldMarks)
            {
                _lastOid = 0u;
                _currentWave = 0;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidLethalNails1 or AidLethalNails2 or AidLethalNails3))
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_aoes[i].EntityId == caster.EntityId)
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
                if (world.NowSec > _aoes[i].EndSec + 1f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;
            var minEndSec = float.MaxValue;
            for (var i = 0; i < _count; i++)
            {
                if (_aoes[i].EndSec >= world.NowSec - 0.1f && _aoes[i].EndSec < minEndSec)
                    minEndSec = _aoes[i].EndSec;
            }
            if (minEndSec == float.MaxValue)
                return;
            var deadline = minEndSec + 1f;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var a = ref _aoes[i];
                if (a.EndSec < world.NowSec - 0.1f || a.EndSec >= deadline)
                    continue;
                sink.SubmitHazard(HazardSpec.Rect(a.OriginXZ, a.FacingRad, 60f, 3.5f, a.StartSec, a.EndSec, ownerEntityId: a.EntityId, id: 10500u + (uint)i));
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_aoes, index + 1, _aoes, index, rem);
            _aoes[--_count] = default;
        }
    }

    private sealed class Ce105ClawingShadowComponent : EncounterComponent
    {
        private const uint OidClawsOnFloor = 0x1EBCF0u;
        private const uint AidClawingShadow = 41327u;
        private const uint AidClawingShadowVisual = 41328u;
        private const uint EAnimState = 0x00100020u;

        private struct ShadowEntry
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly ShadowEntry[] _aoes = new ShadowEntry[8];
        private int _count;

        public Ce105ClawingShadowComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidClawingShadow);
            sink.RegisterOwnedActionId(AidClawingShadowVisual);
        }

        public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
        {
            var state = ((uint)param1 << 16) | param2;
            if (state != EAnimState || actor.DataId != OidClawsOnFloor || _count >= _aoes.Length)
                return;
            var delay = _count < 3 ? 8.1f : 10.6f;
            _aoes[_count++] = new ShadowEntry
            {
                OriginXZ = actor.PosXZ,
                FacingRad = actor.FacingRad,
                StartSec = nowSec,
                EndSec = nowSec + delay
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count > 0 && cast.ActionId == AidClawingShadow)
                RemoveAt(0);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _aoes[i].EndSec + 1.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var limit = _count > 2 ? 2 : _count;
            for (var i = 0; i < limit; i++)
            {
                ref readonly var a = ref _aoes[i];
                sink.SubmitHazard(HazardSpec.Cone(a.OriginXZ, a.FacingRad, 50f, MathF.PI * 0.25f, a.StartSec, a.EndSec, id: 10520u + (uint)i, actionId: AidClawingShadow));
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_aoes, index + 1, _aoes, index, rem);
            _aoes[--_count] = default;
        }
    }

    private sealed class Ce105CrosshatchComponent : EncounterComponent
    {
        private const uint AidHorizontal1 = 41324u;
        private const uint AidHorizontal2 = 41331u;
        private const uint AidVertical1 = 41323u;
        private const uint AidVertical2 = 41330u;
        private const uint AidRakingScratch = 41325u;

        private static readonly float[] BaseAngles =
        [
            -90.004f * CeDegToRad,
            89.999f * CeDegToRad,
            -0.003f * CeDegToRad,
            180f * CeDegToRad
        ];

        private struct CrossEntry
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
            public bool Risky;
        }

        private readonly Ce105ClawmarksComponent _clawmarks;
        private readonly CrossEntry[] _aoes = new CrossEntry[8];
        private int _count;

        public Ce105CrosshatchComponent(EncounterModule module, Ce105ClawmarksComponent clawmarks) : base(module)
        {
            _clawmarks = clawmarks;
        }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRakingScratch);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is not (AidHorizontal1 or AidHorizontal2 or AidVertical1 or AidVertical2))
                return;
            var reverse = id is AidVertical1 or AidVertical2;
            var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var baseEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;

            for (var i = 0; i < 4 && _count < _aoes.Length; i++)
            {
                var idx = reverse ? 3 - i : i;
                _aoes[_count++] = new CrossEntry
                {
                    OriginXZ = loc,
                    FacingRad = BaseAngles[idx],
                    StartSec = nowSec,
                    EndSec = i < 2 ? baseEnd : baseEnd + 2f,
                    Risky = i < 2
                };
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count == 0 || cast.ActionId != AidRakingScratch)
                return;
            var prevCount = _count;
            RemoveAt(0);
            if (prevCount == 3)
            {
                for (var i = 0; i < _count && i < 2; i++)
                    _aoes[i].Risky = true;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _aoes[i].EndSec + 1.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0 || _clawmarks.HasActiveAoes)
                return;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var a = ref _aoes[i];
                var weight = a.Risky ? 1f : 0.45f;
                sink.SubmitHazard(HazardSpec.Cone(a.OriginXZ, a.FacingRad, 50f, MathF.PI * 0.25f, a.StartSec, a.EndSec, id: 10540u + (uint)i, dangerWeight: weight, actionId: AidRakingScratch));
            }
            // BMR AddAIHints: stay close to the middle while more than two cones remain.
            if (_count > 2)
                sink.SubmitHazard(HazardSpec.Donut(_aoes[0].OriginXZ, 5f, 60f, _aoes[0].StartSec, _aoes[0].EndSec, id: 10550u, dangerWeight: 0.3f));
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_aoes, index + 1, _aoes, index, rem);
            _aoes[--_count] = default;
        }
    }

    // =========================================================================
    // CE108 Calamity Bound
    // =========================================================================
    private sealed class CE108CalamityBoundModule : EncounterModule
    {
        public CE108CalamityBoundModule()
            : base(ArenaBoundsSpec.Circle(Ce108Center, 29.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE108CalamityBound.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x46CBu], priority: 10, kind: PriorityTargetKind.FocusAdd, reasonCode: "cloister_torch"));
            ActivatePersistentComponent(new Ce108SealsComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41356u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41357u, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41359u, HazardShape.Cone, 60f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41360u, HazardShape.Cone, 40f, 1.5707964f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41358u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41361u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41362u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41336u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41337u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41339u, StatusId = 0u, Severity = 5, HintCode = "enrage_seal_asunder" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41340u, StatusId = 0u, Severity = 5, HintCode = "enrage_seal_asunder" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41341u, StatusId = 0u, Severity = 5, HintCode = "enrage_seal_asunder" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41351u, StatusId = 0u, Severity = 5, HintCode = "enrage_void_death" },
            ]));
        }
    }

    private sealed class Ce108SealsComponent : EncounterComponent
    {
        private const uint OidTower = 0x1EBCFCu;
        private const uint EAnimTowerClose = 0x00040008u;

        private struct SealTower
        {
            public ulong EntityId;
            public Vector2 PosXZ;
        }

        private readonly SealTower[] _towers = new SealTower[16];
        private int _count;

        public Ce108SealsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_towers, 0, _count);
            _count = 0;
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidTower || _count >= _towers.Length)
                return;
            _towers[_count++] = new SealTower { EntityId = actor.EntityId, PosXZ = actor.PosXZ };
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidTower)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_towers[i].EntityId == actor.EntityId)
                {
                    RemoveAt(i);
                    return;
                }
            }
        }

        public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
        {
            var state = ((uint)param1 << 16) | param2;
            if (state != EAnimTowerClose || actor.DataId != OidTower || _count == 0)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_towers[i].EntityId == actor.EntityId || CeAlmostEqual(_towers[i].PosXZ, actor.PosXZ, 0.5f))
                {
                    RemoveAt(i);
                    return;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            if (_count == 1)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _towers[0].PosXZ,
                    RadiusYalms = 3f,
                    Weight = 2f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 10f,
                    IsMandatory = false
                });
                return;
            }

            var slots = default(SlotCandidateBuffer8);
            Span<bool> picked = stackalloc bool[16];
            byte slotCount = 0;
            var playerPos = world.Player.PosXZ;

            while (slotCount < 8 && slotCount < _count)
            {
                var bestIdx = -1;
                var bestDistSq = float.MaxValue;
                for (var i = 0; i < _count; i++)
                {
                    if (picked[i])
                        continue;
                    var distSq = Vector2.DistanceSquared(playerPos, _towers[i].PosXZ);
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0)
                    break;
                picked[bestIdx] = true;
                slots[slotCount] = new SlotCandidateSpec
                {
                    SlotIndex = slotCount,
                    AnchorXZ = _towers[bestIdx].PosXZ,
                    CoreRadiusYalms = 3f,
                    AllowedPositions = PartyPositionMask.All,
                    IsVitalSlot = false
                };
                slotCount++;
            }

            if (slotCount == 0)
                return;

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = OidTower,
                StageIndex = 0,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = slotCount,
                Slots = slots,
                ResolveAtSec = world.NowSec + 10f,
                AllowedPartyMask = PartyBitMask.All8,
                IsSingleSoakerTowerSet = true
            });
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_towers, index + 1, _towers, index, rem);
            _towers[--_count] = default;
        }
    }

    // =========================================================================
    // CE106 Trial by Claw
    // =========================================================================
    private sealed class CE106TrialByClawModule : EncounterModule
    {
        public CE106TrialByClawModule()
            : base(ArenaBoundsSpec.Circle(Ce106Center, 24.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE106TrialByClaw.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42731u, HazardShape.Donut, 25f, 19f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42735u, HazardShape.Donut, 25f, 19f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41761u, HazardShape.Donut, 25f, 19f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42730u, HazardShape.Donut, 19f, 13f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42734u, HazardShape.Donut, 19f, 13f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41760u, HazardShape.Donut, 19f, 13f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42729u, HazardShape.Donut, 13f, 7f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42733u, HazardShape.Donut, 13f, 7f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41759u, HazardShape.Donut, 13f, 7f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42728u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42732u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41758u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42767u, HazardShape.Donut, 31f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42769u, HazardShape.Donut, 31f, 5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42766u, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 42768u, HazardShape.Circle, 22f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41763u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    // =========================================================================
    // CE102 From Times Bygone
    // =========================================================================
    private sealed class CE102FromTimesBygoneModule : EncounterModule
    {
        public CE102FromTimesBygoneModule()
            : base(ArenaBoundsSpec.Circle(Ce102Center, 24.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE102FromTimesBygone.cs
            // BaitAwayComponent and SpreadFromCastComponent already resolve target EntityId live every frame.
            ActivatePersistentComponent(new Ce102MythicMirrorComponent(this));
            ActivatePersistentComponent(new Ce102ArcaneOrbComponent(this));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 6f, 0f, actionId: 41139u, iconId: 0u, tetherId: 0u, isTankBuster: true));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 41140u, 6f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41137u, HazardShape.Cone, 40f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41141u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41142u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41138u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class Ce102MythicMirrorComponent : EncounterComponent
    {
        private const uint AidBigBurst = 41130u;
        private const uint AidSteelstrike1 = 41132u;
        private const uint AidSteelstrike2 = 41131u;
        private const uint AidDeathRay = 41133u;

        private struct MirrorAoe
        {
            public ulong EntityId;
            public HazardShape Shape;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Param1;
            public float Param2;
            public float StartSec;
            public float EndSec;
        }

        private readonly MirrorAoe[] _aoes = new MirrorAoe[8];
        private int _count;

        public Ce102MythicMirrorComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBigBurst);
            sink.RegisterOwnedActionId(AidSteelstrike1);
            sink.RegisterOwnedActionId(AidSteelstrike2);
            sink.RegisterOwnedActionId(AidDeathRay);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            HazardShape shape;
            float p1;
            float p2;
            switch (cast.ActionId)
            {
                case AidBigBurst:
                    shape = HazardShape.Circle;
                    p1 = 26f;
                    p2 = 0f;
                    break;
                case AidSteelstrike1:
                case AidSteelstrike2:
                    shape = HazardShape.Cross;
                    p1 = 100f;
                    p2 = 5f;
                    break;
                case AidDeathRay:
                    shape = HazardShape.Cone;
                    p1 = 60f;
                    p2 = MathF.PI * 0.25f;
                    break;
                default:
                    return;
            }
            if (_count >= _aoes.Length)
                return;
            _aoes[_count++] = new MirrorAoe
            {
                EntityId = caster.EntityId,
                Shape = shape,
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                Param1 = p1,
                Param2 = p2,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f
            };
            SortByEndSec();
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidBigBurst or AidSteelstrike1 or AidSteelstrike2 or AidDeathRay))
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_aoes[i].EntityId == caster.EntityId)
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
                if (world.NowSec > _aoes[i].EndSec + 1f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;
            var deadline = _aoes[0].EndSec + 5f;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var a = ref _aoes[i];
                if (a.EndSec >= deadline)
                    break;
                var spec = a.Shape switch
                {
                    HazardShape.Cross => HazardSpec.Cross(a.OriginXZ, a.FacingRad, a.Param1, a.Param2, a.StartSec, a.EndSec, ownerEntityId: a.EntityId, id: 10200u + (uint)i),
                    HazardShape.Cone => HazardSpec.Cone(a.OriginXZ, a.FacingRad, a.Param1, a.Param2, a.StartSec, a.EndSec, ownerEntityId: a.EntityId, id: 10200u + (uint)i),
                    _ => HazardSpec.Circle(a.OriginXZ, a.Param1, a.StartSec, a.EndSec, ownerEntityId: a.EntityId, id: 10200u + (uint)i)
                };
                sink.SubmitHazard(spec);
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_aoes, index + 1, _aoes, index, rem);
            _aoes[--_count] = default;
        }

        private void SortByEndSec()
        {
            for (var i = 1; i < _count; i++)
            {
                var key = _aoes[i];
                var j = i - 1;
                while (j >= 0 && _aoes[j].EndSec > key.EndSec)
                {
                    _aoes[j + 1] = _aoes[j];
                    j--;
                }
                _aoes[j + 1] = key;
            }
        }
    }

    private sealed class Ce102ArcaneOrbComponent : EncounterComponent
    {
        private const uint AidArcaneOrbTelegraph = 41135u;
        private const uint AidArcaneOrb = 41136u;

        private struct OrbEntry
        {
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly OrbEntry[] _aoes = new OrbEntry[48];
        private int _count;
        private int _numCasts;

        public Ce102ArcaneOrbComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _count);
            _count = 0;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidArcaneOrbTelegraph);
            sink.RegisterOwnedActionId(AidArcaneOrb);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidArcaneOrbTelegraph || _count >= _aoes.Length)
                return;
            _aoes[_count++] = new OrbEntry
            {
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                StartSec = nowSec,
                EndSec = nowSec + 8.2f
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidArcaneOrb)
                return;
            if (++_numCasts >= 48)
            {
                _numCasts = 0;
                Array.Clear(_aoes, 0, _count);
                _count = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_count > 0 && world.NowSec > _aoes[_count - 1].EndSec + 2f)
            {
                _numCasts = 0;
                Array.Clear(_aoes, 0, _count);
                _count = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;
            var rem = _count - _numCasts;
            if (rem > 0)
            {
                var limit = rem > 32 ? 32 : rem;
                for (var i = 0; i < limit; i++)
                {
                    ref readonly var a = ref _aoes[_numCasts + i];
                    sink.SubmitHazard(HazardSpec.Circle(a.OriginXZ, 6f, a.StartSec, a.EndSec, id: 10220u + (uint)i, actionId: AidArcaneOrb));
                }
            }
            // BMR AddAIHints: avoid center overlap zone during Arcane Orb sequence.
            sink.SubmitHazard(HazardSpec.Circle(Ce102Center, 6.6f, world.NowSec, world.NowSec + 8f, id: 10260u, dangerWeight: 0.5f));
        }
    }

    // =========================================================================
    // CE109 Company of Stone
    // =========================================================================
    private sealed class CE109CompanyOfStoneModule : EncounterModule
    {
        private const uint OidBoss = 0x471Eu;
        private const uint OidMegaloknight = 0x4720u;
        private bool _seenEnemy;

        public CE109CompanyOfStoneModule()
            : base(ArenaBoundsSpec.Circle(Ce109Center, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            _seenEnemy = false;
            RegisterComponents();
        }

        public override bool IsEncounterComplete(in EncounterWorldView world)
        {
            var hasBoss = false;
            var hasLivingMega = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == OidBoss)
                {
                    _seenEnemy = true;
                    hasBoss = true;
                }
                else if (a.DataId == OidMegaloknight)
                {
                    _seenEnemy = true;
                    if (!a.IsDead)
                        hasLivingMega = true;
                }
            }
            return _seenEnemy && !hasBoss && !hasLivingMega;
        }

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE109CompanyOfStone.cs
            ActivatePersistentComponent(new Ce109KnuckleCrusherComponent(this));
            ActivatePersistentComponent(new Ce109SpinningSiegeComponent(this));
            ActivatePersistentComponent(new Ce109BlastKnucklesComponent(this));
            ActivatePersistentComponent(new Ce109DualfistFlurryComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41827u, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41817u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41818u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41825u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41834u, HazardShape.Rect, 60f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41820u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41821u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41830u, StatusId = 0u, Severity = 5, HintCode = "enrage_barefisted_death" },
            ]));
        }
    }

    private sealed class Ce109KnuckleCrusherComponent : EncounterComponent
    {
        private const uint AidKnuckleCrusher = 41819u;

        private struct CrusherEntry
        {
            public ulong EntityId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly CrusherEntry[] _aoes = new CrusherEntry[6];
        private int _count;
        private int _numCasts;
        private bool _hasMidpoint;
        private Vector2 _midpoint;

        public Ce109KnuckleCrusherComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _count);
            _count = 0;
            _numCasts = 0;
            _hasMidpoint = false;
            _midpoint = Vector2.Zero;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidKnuckleCrusher);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidKnuckleCrusher || _count >= _aoes.Length)
                return;
            var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _aoes[_count++] = new CrusherEntry
            {
                EntityId = caster.EntityId,
                OriginXZ = loc,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f
            };
            if (_count == 3)
            {
                var dir = _aoes[1].OriginXZ - Ce109Center;
                var isCw = Vector2.Dot(CeOrthoR(dir), _aoes[2].OriginXZ - Ce109Center) > 0f;
                var mp = CeRotate(dir, (isCw ? 1f : -1f) * 55f * CeDegToRad) + Ce109Center;
                var radial = MechanicsMath.NormalizeOrDefault(mp - Ce109Center, Vector2.UnitX);
                _midpoint = mp + 6f * radial;
                _hasMidpoint = true;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidKnuckleCrusher)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_aoes[i].EntityId == caster.EntityId)
                {
                    RemoveAt(i);
                    _numCasts++;
                    if (_count == 0)
                    {
                        _numCasts = 0;
                        _hasMidpoint = false;
                    }
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _aoes[i].EndSec + 1.5f)
                    RemoveAt(i);
            }
            if (_count == 0)
            {
                _numCasts = 0;
                _hasMidpoint = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;
            for (var i = 0; i < _count && i < 3; i++)
            {
                ref readonly var a = ref _aoes[i];
                sink.SubmitHazard(HazardSpec.Circle(a.OriginXZ, 15f, a.StartSec, a.EndSec, ownerEntityId: a.EntityId, id: 10900u + (uint)i, dangerWeight: i == 0 ? 1f : 0.7f, actionId: AidKnuckleCrusher));
            }
            if (_hasMidpoint && _numCasts < 2)
            {
                var lastEnd = _aoes[_count - 1].EndSec;
                sink.SubmitHazard(HazardSpec.Donut(_midpoint, 3f, 60f, world.NowSec, lastEnd, id: 10910u, dangerWeight: 0.3f));
                sink.SubmitGoal(new GoalHintSpec { Kind = GoalHintKind.PointAnchor, TargetXZ = _midpoint, RadiusYalms = 3f, Weight = 2f, StartSec = world.NowSec, EndSec = lastEnd, IsMandatory = false });
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_aoes, index + 1, _aoes, index, rem);
            _aoes[--_count] = default;
        }
    }

    private sealed class Ce109SpinningSiegeComponent : EncounterComponent
    {
        private const uint AidSpinningSiegeCw = 41822u;
        private const uint AidSpinningSiegeCcw = 41823u;
        private const uint AidSpinningSiegeRest = 41824u;

        private struct SiegeSeq
        {
            public Vector2 OriginXZ;
            public float RotationRad;
            public float IncrementRad;
            public float NextHitSec;
            public int ExplosionsLeft;
        }

        private readonly SiegeSeq[] _seqs = new SiegeSeq[4];
        private int _count;
        private int _numCasts;
        private bool _hasMidpoint;
        private Vector2 _midpoint;

        public Ce109SpinningSiegeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_seqs, 0, _count);
            _count = 0;
            _numCasts = 0;
            _hasMidpoint = false;
            _midpoint = Vector2.Zero;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSpinningSiegeCw);
            sink.RegisterOwnedActionId(AidSpinningSiegeCcw);
            sink.RegisterOwnedActionId(AidSpinningSiegeRest);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var inc = cast.ActionId switch
            {
                AidSpinningSiegeCw => -9f * CeDegToRad,
                AidSpinningSiegeCcw => 9f * CeDegToRad,
                _ => 0f
            };
            if (inc == 0f || _count >= _seqs.Length)
                return;

            _seqs[_count++] = new SiegeSeq
            {
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                RotationRad = cast.RotationRad,
                IncrementRad = inc,
                NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f,
                ExplosionsLeft = 6
            };

            if (_count == 4)
            {
                SortByCenterAngle();
                for (var i = 0; i < 4; i++)
                {
                    var next = (i + 1) & 3;
                    if (_seqs[i].IncrementRad < 0f && _seqs[next].IncrementRad > 0f)
                    {
                        _midpoint = (_seqs[i].OriginXZ + _seqs[next].OriginXZ) * 0.5f;
                        _hasMidpoint = true;
                        break;
                    }
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidSpinningSiegeCw or AidSpinningSiegeCcw or AidSpinningSiegeRest))
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                if (_seqs[i].ExplosionsLeft > 0 && CeAlmostEqual(_seqs[i].OriginXZ, pos, 1f) && CeAngleBetweenAngles(_seqs[i].RotationRad, cast.RotationRad) < 0.25f)
                {
                    _seqs[i].RotationRad = MechanicsMath.NormalizeSignedAngle(_seqs[i].RotationRad + _seqs[i].IncrementRad);
                    _seqs[i].NextHitSec = nowSec + 1.7f;
                    _seqs[i].ExplosionsLeft--;
                    _numCasts++;
                    if ((_numCasts & 3) == 0 && _hasMidpoint)
                    {
                        var radial = MechanicsMath.NormalizeOrDefault(_midpoint - Ce109Center, Vector2.UnitX);
                        _midpoint -= 3f * radial;
                    }
                    break;
                }
            }

            var anyLeft = false;
            for (var i = 0; i < _count; i++)
            {
                if (_seqs[i].ExplosionsLeft > 0)
                {
                    anyLeft = true;
                    break;
                }
            }
            if (!anyLeft && _count > 0)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_count == 0)
                return;
            var allExpired = true;
            for (var i = 0; i < _count; i++)
            {
                if (_seqs[i].ExplosionsLeft > 0 && world.NowSec <= _seqs[i].NextHitSec + 4f)
                {
                    allExpired = false;
                    break;
                }
            }
            if (allExpired)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;
            var firstHit = float.MaxValue;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var s = ref _seqs[i];
                if (s.ExplosionsLeft <= 0)
                    continue;
                if (s.NextHitSec < firstHit)
                    firstHit = s.NextHitSec;
                sink.SubmitHazard(HazardSpec.Cross(s.OriginXZ, s.RotationRad, 60f, 3f, world.NowSec, s.NextHitSec, id: 10920u + (uint)i, actionId: AidSpinningSiegeRest));
            }
            if (_count == 4 && _hasMidpoint && _numCasts < 20 && firstHit < float.MaxValue)
            {
                sink.SubmitHazard(HazardSpec.Donut(_midpoint, 5f, 60f, world.NowSec, firstHit, id: 10930u, dangerWeight: 0.35f));
                sink.SubmitGoal(new GoalHintSpec { Kind = GoalHintKind.PointAnchor, TargetXZ = _midpoint, RadiusYalms = 4f, Weight = 2f, StartSec = world.NowSec, EndSec = firstHit, IsMandatory = false });
            }
        }

        private void SortByCenterAngle()
        {
            for (var i = 1; i < _count; i++)
            {
                var key = _seqs[i];
                var keyAngle = MathF.Atan2(key.OriginXZ.Y - Ce109Center.Y, key.OriginXZ.X - Ce109Center.X);
                var j = i - 1;
                while (j >= 0 && MathF.Atan2(_seqs[j].OriginXZ.Y - Ce109Center.Y, _seqs[j].OriginXZ.X - Ce109Center.X) > keyAngle)
                {
                    _seqs[j + 1] = _seqs[j];
                    j--;
                }
                _seqs[j + 1] = key;
            }
        }
    }

    private sealed class Ce109BlastKnucklesComponent : EncounterComponent
    {
        private const uint AidBlastKnucklesVisual = 41826u;
        private const uint AidBlastKnuckles = 41891u;

        private bool _active;
        private Vector2 _originXZ;
        private float _startSec;
        private float _endSec;

        public Ce109BlastKnucklesComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _originXZ = Vector2.Zero;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBlastKnucklesVisual);
            sink.RegisterOwnedActionId(AidBlastKnuckles);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidBlastKnucklesVisual)
                return;
            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 1f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBlastKnuckles)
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
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = _originXZ,
                DistanceYalms = 15f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });
        }
    }

    private sealed class Ce109DualfistFlurryComponent : EncounterComponent
    {
        private const uint AidFirst = 41828u;
        private const uint AidRepeat = 43152u;

        private struct LineEntry
        {
            public uint WaveId;
            public Vector2 NextXZ;
            public Vector2 DirXZ;
            public float NextHitSec;
            public int ExplosionsLeft;
        }

        private readonly LineEntry[] _lines = new LineEntry[12];
        private int _count;
        private uint _seq = 1u;

        public Ce109DualfistFlurryComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_lines, 0, _count);
            _count = 0;
            _seq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFirst);
            sink.RegisterOwnedActionId(AidRepeat);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidFirst || _count >= _lines.Length)
                return;
            var pos = CeQuantizeHalf(cast.HasLocation ? cast.LocationXZ : caster.PosXZ);
            _lines[_count++] = new LineEntry
            {
                WaveId = AidFirst ^ (_seq++ * 2654435761u),
                NextXZ = pos,
                DirXZ = MechanicsMath.DirectionFromFacing(caster.FacingRad),
                NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f,
                ExplosionsLeft = 6
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidFirst && cast.ActionId != AidRepeat)
                return;
            var pos = cast.ActionId == AidFirst ? (cast.HasLocation ? cast.LocationXZ : caster.PosXZ) : caster.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                if (!CeAlmostEqual(_lines[i].NextXZ, pos, 1f))
                    continue;
                _lines[i].ExplosionsLeft--;
                if (_lines[i].ExplosionsLeft <= 0)
                {
                    RemoveAt(i);
                }
                else
                {
                    _lines[i].NextXZ += _lines[i].DirXZ * 7f;
                    _lines[i].NextHitSec = nowSec + 1f;
                }
                return;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _lines[i].NextHitSec + 3f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var l = ref _lines[i];
                sink.SubmitTrailingWave(new TrailingWaveSpec
                {
                    WaveId = l.WaveId,
                    OriginXZ = l.NextXZ,
                    DirectionXZ = l.DirXZ,
                    RadiusYalms = 6f,
                    StepDistanceYalms = 7f,
                    IntervalSec = 1f,
                    FirstHitAtSec = l.NextHitSec,
                    RemainingSteps = l.ExplosionsLeft > 3 ? 3 : l.ExplosionsLeft
                });
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_lines, index + 1, _lines, index, rem);
            _lines[--_count] = default;
        }
    }

    // =========================================================================
    // CE111 Shark Attack
    // =========================================================================
    private sealed class CE111SharkAttackModule : EncounterModule
    {
        public CE111SharkAttackModule()
            : base(ArenaBoundsSpec.CustomDiff(Ce111Center, 19.5f, 0f, new Vector2(-117f, -827.25f), 5f, 4f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE111SharkAttack.cs
            ActivatePersistentComponent(new Ce111OpenWaterComponent(this, maxCasts: 35, timeToMove: 1.2f, incrementRad: 22.5f * CeDegToRad, radiusYalms: 4f, isInner: true));
            ActivatePersistentComponent(new Ce111OpenWaterComponent(this, maxCasts: 59, timeToMove: 0.8f, incrementRad: 12.5f * CeDegToRad, radiusYalms: 5f, isInner: false));
            ActivatePersistentComponent(new Ce111TidalGuillotineComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43149u, HazardShape.Cone, 50f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41970u, HazardShape.Cone, 50f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41689u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41691u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class Ce111OpenWaterComponent : EncounterComponent
    {
        private const uint AidOpenWaterVisualFirst = 41687u;
        private const uint AidOpenWater = 43151u;

        private struct RingEntry
        {
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly int _maxCasts;
        private readonly float _timeToMove;
        private readonly float _incrementRad;
        private readonly float _radiusYalms;
        private readonly bool _isInner;
        private readonly RingEntry[] _aoes;
        private int _count;
        private int _numCasts;

        public Ce111OpenWaterComponent(EncounterModule module, int maxCasts, float timeToMove, float incrementRad, float radiusYalms, bool isInner)
            : base(module)
        {
            _maxCasts = maxCasts;
            _timeToMove = timeToMove;
            _incrementRad = incrementRad;
            _radiusYalms = radiusYalms;
            _isInner = isInner;
            _aoes = new RingEntry[maxCasts];
        }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _count);
            _count = 0;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidOpenWaterVisualFirst);
            sink.RegisterOwnedActionId(AidOpenWater);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidOpenWaterVisualFirst)
                return;
            var dir = caster.PosXZ - Ce111Center;
            var inside = dir.LengthSquared() < 225f;
            if (_isInner != inside)
                return;

            var fwd = MechanicsMath.DirectionFromFacing(caster.FacingRad);
            var inc = (Vector2.Dot(CeOrthoR(dir), fwd) < 0f ? 1f : -1f) * _incrementRad;
            var baseEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            _count = 0;
            _numCasts = 0;
            for (var i = 0; i < _maxCasts; i++)
            {
                _aoes[_count++] = new RingEntry
                {
                    OriginXZ = Ce111Center + CeRotate(dir, inc * i),
                    StartSec = nowSec,
                    EndSec = baseEnd + _timeToMove * i
                };
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidOpenWater)
                return;
            var inside = (caster.PosXZ - Ce111Center).LengthSquared() < 225f;
            if (_isInner != inside)
                return;
            if (++_numCasts >= _maxCasts)
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
                _numCasts = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_count > 0 && world.NowSec > _aoes[_count - 1].EndSec + 2f)
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
                _numCasts = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;
            var rem = _count - _numCasts;
            if (rem <= 0)
                return;
            var limit = rem > 5 ? 5 : rem;
            var idBase = _isInner ? 11100u : 11120u;
            for (var i = 0; i < limit; i++)
            {
                ref readonly var a = ref _aoes[_numCasts + i];
                var weight = i == 0 && _numCasts < _maxCasts - 1 ? 1f : 0.6f;
                sink.SubmitHazard(HazardSpec.Circle(a.OriginXZ, _radiusYalms, a.StartSec, a.EndSec, id: idBase + (uint)i, dangerWeight: weight, actionId: AidOpenWater));
            }
        }
    }

    private sealed class Ce111TidalGuillotineComponent : EncounterComponent
    {
        private const uint AidTidalGuillotine1 = 41723u;
        private const uint AidTidalGuillotine2 = 41722u;
        private const uint AidTeleport3 = 41682u;

        private struct GuiEntry
        {
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly GuiEntry[] _aoes = new GuiEntry[6];
        private int _count;

        public Ce111TidalGuillotineComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTidalGuillotine1);
            sink.RegisterOwnedActionId(AidTidalGuillotine2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidTidalGuillotine1 || _count >= _aoes.Length)
                return;
            _aoes[_count++] = new GuiEntry
            {
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.9f
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidTeleport3 || _count >= _aoes.Length)
                return;
            var delay = _count == 1 ? 8.7f : 9.9f;
            _aoes[_count++] = new GuiEntry
            {
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                StartSec = nowSec,
                EndSec = nowSec + delay
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count > 0 && cast.ActionId is AidTidalGuillotine1 or AidTidalGuillotine2)
                RemoveAt(0);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _aoes[i].EndSec + 1.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var a = ref _aoes[i];
                var weight = i == 0 ? 1f : 0.65f;
                sink.SubmitHazard(HazardSpec.Circle(a.OriginXZ, 20f, a.StartSec, a.EndSec, id: 11140u + (uint)i, dangerWeight: weight, actionId: AidTidalGuillotine1));
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_aoes, index + 1, _aoes, index, rem);
            _aoes[--_count] = default;
        }
    }

    // =========================================================================
    // CE114 On the Hunt
    // =========================================================================
    private sealed class CE114OnTheHuntModule : EncounterModule
    {
        public CE114OnTheHuntModule()
            : base(ArenaBoundsSpec.Circle(Ce114Center, 26f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE114OnTheHunt.cs
            ActivatePersistentComponent(new Ce114BrightPulseComponent(this));
            ActivatePersistentComponent(new Ce114AetherialRayComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41407u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41410u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41411u, HazardShape.Cone, 60f, 0.7853982f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41412u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41414u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class Ce114BrightPulseComponent : EncounterComponent
    {
        private const uint OidRadiantRoundel = 0x46DEu;
        private const uint SidRoundelTimer = 2193u;
        private const uint AidBrightPulse = 41403u;

        private struct PulseEntry
        {
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly PulseEntry[] _aoes = new PulseEntry[8];
        private int _count;

        public Ce114BrightPulseComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBrightPulse);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidRoundelTimer || actor.DataId != OidRadiantRoundel || _count >= _aoes.Length)
                return;
            var dir = actor.PosXZ - Ce114Center;
            var angle = (dir.LengthSquared() < 225f ? 280f : 150f) * CeDegToRad;
            var fwd = MechanicsMath.DirectionFromFacing(actor.FacingRad);
            if (Vector2.Dot(CeOrthoR(dir), fwd) > 0f)
                angle = -angle;
            _aoes[_count++] = new PulseEntry
            {
                OriginXZ = Ce114Center + CeRotate(dir, angle),
                StartSec = nowSec,
                EndSec = nowSec + 5.2f
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBrightPulse)
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _aoes[i].EndSec + 1f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var a = ref _aoes[i];
                sink.SubmitHazard(HazardSpec.Circle(a.OriginXZ, 13f, a.StartSec, a.EndSec, id: 11400u + (uint)i, actionId: AidBrightPulse));
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_aoes, index + 1, _aoes, index, rem);
            _aoes[--_count] = default;
        }
    }

    private sealed class Ce114AetherialRayComponent : EncounterComponent
    {
        private const uint TetherBeaconTimer = 312u;
        private const uint AidAetherialRay = 41402u;

        private struct RayEntry
        {
            public ulong TargetEntityId;
            public bool Resolved;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly RayEntry[] _aoes = new RayEntry[8];
        private int _count;

        public Ce114AetherialRayComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAetherialRay);
            sink.RegisterOwnedTetherId(TetherBeaconTimer);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherBeaconTimer || _count >= _aoes.Length)
                return;
            _aoes[_count++] = new RayEntry
            {
                TargetEntityId = tether.TargetEntityId,
                Resolved = false,
                StartSec = nowSec,
                EndSec = nowSec + 5.2f
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAetherialRay)
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _aoes[i].EndSec + 1f)
                {
                    RemoveAt(i);
                    continue;
                }
                if (!_aoes[i].Resolved && world.TryFindActor(_aoes[i].TargetEntityId, out var t))
                {
                    _aoes[i].FacingRad = MechanicsMath.FacingFromDirection(t.PosXZ - Ce114Center) + 200f * CeDegToRad;
                    _aoes[i].Resolved = true;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var a = ref _aoes[i];
                if (!a.Resolved)
                    continue;
                sink.SubmitHazard(HazardSpec.Rect(Ce114Center, a.FacingRad, 28f, 6f, a.StartSec, a.EndSec, ownerEntityId: a.TargetEntityId, id: 11420u + (uint)i, actionId: AidAetherialRay));
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_aoes, index + 1, _aoes, index, rem);
            _aoes[--_count] = default;
        }
    }

    // =========================================================================
    // CE103 With Extreme Prejudice
    // =========================================================================
    private sealed class CE103WithExtremePrejudiceModule : EncounterModule
    {
        public CE103WithExtremePrejudiceModule()
            : base(ArenaBoundsSpec.Circle(Ce103Center, 19.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE103WithExtremePrejudice.cs
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x46E2u], priority: 10, kind: PriorityTargetKind.FocusAdd, reasonCode: "vassal_vessel"));
            ActivatePersistentComponent(new Ce103RockSlideStoneSwellComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41425u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class Ce103RockSlideStoneSwellComponent : EncounterComponent
    {
        private const uint TetherStoneSwell1 = 303u;
        private const uint TetherRockslide = 304u;
        private const uint TetherStoneSwell2 = 306u;
        private const uint AidStoneSwell1 = 41420u;
        private const uint AidStoneSwell2 = 39470u;
        private const uint AidRockslide1 = 41421u;
        private const uint AidRockslide2 = 39471u;

        private struct VesselAoe
        {
            public ulong EntityId;
            public bool IsCross;
            public bool Resolved;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly VesselAoe[] _aoes = new VesselAoe[12];
        private int _count;

        public Ce103RockSlideStoneSwellComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidStoneSwell1);
            sink.RegisterOwnedActionId(AidStoneSwell2);
            sink.RegisterOwnedActionId(AidRockslide1);
            sink.RegisterOwnedActionId(AidRockslide2);
            sink.RegisterOwnedTetherId(TetherStoneSwell1);
            sink.RegisterOwnedTetherId(TetherRockslide);
            sink.RegisterOwnedTetherId(TetherStoneSwell2);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (_count >= _aoes.Length)
                return;
            if (tether.TetherId == TetherStoneSwell1 || tether.TetherId == TetherRockslide)
            {
                _aoes[_count++] = new VesselAoe
                {
                    EntityId = tether.TargetEntityId,
                    IsCross = tether.TetherId == TetherRockslide,
                    Resolved = false,
                    StartSec = nowSec,
                    EndSec = nowSec + 6.1f
                };
            }
            else if (tether.TetherId == TetherStoneSwell2)
            {
                _aoes[_count++] = new VesselAoe
                {
                    EntityId = source.EntityId,
                    IsCross = false,
                    Resolved = true,
                    OriginXZ = source.PosXZ,
                    FacingRad = 0f,
                    StartSec = nowSec,
                    EndSec = nowSec + 6.1f
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidStoneSwell1 or AidStoneSwell2 or AidRockslide1 or AidRockslide2))
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_aoes[i].EntityId == caster.EntityId)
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
                if (world.NowSec > _aoes[i].EndSec + 1.5f)
                {
                    RemoveAt(i);
                    continue;
                }
                if (!_aoes[i].Resolved && world.TryFindActor(_aoes[i].EntityId, out var t))
                {
                    _aoes[i].OriginXZ = t.PosXZ;
                    _aoes[i].FacingRad = t.FacingRad;
                    _aoes[i].Resolved = true;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;
            var deadline = _aoes[0].EndSec + 4.8f;
            var hasLater = false;
            var emitCount = 0;
            while (emitCount < _count && _aoes[emitCount].EndSec < deadline)
                emitCount++;
            if (emitCount > 1 && _aoes[emitCount - 1].EndSec > _aoes[0].EndSec + 1f)
                hasLater = true;

            for (var i = 0; i < emitCount; i++)
            {
                ref readonly var a = ref _aoes[i];
                if (!a.Resolved)
                    continue;
                var weight = i == 0 && hasLater ? 1f : 0.7f;
                if (a.IsCross)
                    sink.SubmitHazard(HazardSpec.Cross(a.OriginXZ, a.FacingRad, 40f, 5f, a.StartSec, a.EndSec, ownerEntityId: a.EntityId, id: 10300u + (uint)i, dangerWeight: weight, actionId: AidRockslide1));
                else
                    sink.SubmitHazard(HazardSpec.Circle(a.OriginXZ, 16f, a.StartSec, a.EndSec, ownerEntityId: a.EntityId, id: 10300u + (uint)i, dangerWeight: weight, actionId: AidStoneSwell1));
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_aoes, index + 1, _aoes, index, rem);
            _aoes[--_count] = default;
        }
    }

    // =========================================================================
    // CE104 Noise Complaint
    // =========================================================================
    private sealed class CE104NoiseComplaintModule : EncounterModule
    {
        public CE104NoiseComplaintModule()
            : base(ArenaBoundsSpec.Circle(Ce104Center, 23f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE104NoiseComplaint.cs
            ActivatePersistentComponent(new Ce104LightningCrossingComponent(this));
            ActivatePersistentComponent(new Ce104RushingRumbleRampageComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 43262u, HazardShape.Cone, 60f, 1.0471976f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41180u, HazardShape.Cone, 60f, 1.0471976f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41188u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41190u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 41189u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class Ce104LightningCrossingComponent : EncounterComponent
    {
        private const uint AidEpicenterShock = 41186u;
        private const uint AidMammothBolt = 41187u;
        private const uint AidLightningCrossing = 41184u;

        private struct AoeEntry
        {
            public ulong EntityId;
            public HazardShape Shape;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Param1;
            public float Param2;
            public float StartSec;
            public float EndSec;
        }

        private readonly AoeEntry[] _aoes = new AoeEntry[16];
        private int _count;

        public Ce104LightningCrossingComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidEpicenterShock);
            sink.RegisterOwnedActionId(AidMammothBolt);
            sink.RegisterOwnedActionId(AidLightningCrossing);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            HazardShape shape;
            float p1;
            float p2;
            switch (cast.ActionId)
            {
                case AidEpicenterShock:
                    shape = HazardShape.Circle;
                    p1 = 12f;
                    p2 = 0f;
                    break;
                case AidMammothBolt:
                    shape = HazardShape.Circle;
                    p1 = 30f;
                    p2 = 0f;
                    break;
                case AidLightningCrossing:
                    shape = HazardShape.Cone;
                    p1 = 70f;
                    p2 = 22.5f * CeDegToRad;
                    break;
                default:
                    return;
            }
            if (_count >= _aoes.Length)
                return;
            _aoes[_count++] = new AoeEntry
            {
                EntityId = caster.EntityId,
                Shape = shape,
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                Param1 = p1,
                Param2 = p2,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
            };
            if (_count > 4)
                SortByEndSec();
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidEpicenterShock or AidMammothBolt or AidLightningCrossing))
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_aoes[i].EntityId == caster.EntityId)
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
                if (world.NowSec > _aoes[i].EndSec + 1f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;
            var deadline = _aoes[0].EndSec + 3.5f;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var a = ref _aoes[i];
                if (a.EndSec >= deadline)
                    break;
                var spec = a.Shape == HazardShape.Cone
                    ? HazardSpec.Cone(a.OriginXZ, a.FacingRad, a.Param1, a.Param2, a.StartSec, a.EndSec, ownerEntityId: a.EntityId, id: 10400u + (uint)i)
                    : HazardSpec.Circle(a.OriginXZ, a.Param1, a.StartSec, a.EndSec, ownerEntityId: a.EntityId, id: 10400u + (uint)i);
                sink.SubmitHazard(spec);
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_aoes, index + 1, _aoes, index, rem);
            _aoes[--_count] = default;
        }

        private void SortByEndSec()
        {
            for (var i = 1; i < _count; i++)
            {
                var key = _aoes[i];
                var j = i - 1;
                while (j >= 0 && _aoes[j].EndSec > key.EndSec)
                {
                    _aoes[j + 1] = _aoes[j];
                    j--;
                }
                _aoes[j + 1] = key;
            }
        }
    }

    private sealed class Ce104RushingRumbleRampageComponent : EncounterComponent
    {
        private const uint SidLightningCrossing = 2193u;
        private const ushort ExtraCardinal = 0x350;
        private const uint IconChatterbird = 578u;
        private const uint AidRumble = 41179u;
        private const uint AidRush = 41178u;
        private const uint AidLightningCrossingCharge = 42984u;

        private struct ChargeAoe
        {
            public HazardShape Shape;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Param1;
            public float Param2;
            public float StartSec;
            public float EndSec;
        }

        private readonly ChargeAoe[] _aoes = new ChargeAoe[8];
        private int _aoeCount;
        private readonly ulong[] _birdIds = new ulong[4];
        private int _birdCount;
        private bool _hasLightning;
        private bool _lightningIsCardinal;
        private bool _showBait;
        private float _baitEndSec;
        private int _numCasts;
        private bool _pendingInit;

        public Ce104RushingRumbleRampageComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_aoes, 0, _aoeCount);
            Array.Clear(_birdIds, 0, _birdCount);
            _aoeCount = 0;
            _birdCount = 0;
            _hasLightning = false;
            _lightningIsCardinal = false;
            _showBait = false;
            _baitEndSec = 0f;
            _numCasts = 0;
            _pendingInit = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconChatterbird);
            sink.RegisterOwnedActionId(AidRush);
            sink.RegisterOwnedActionId(AidRumble);
            sink.RegisterOwnedActionId(AidLightningCrossingCharge);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidLightningCrossing)
                return;
            _hasLightning = true;
            _lightningIsCardinal = status.ExtraParam == ExtraCardinal;
            _pendingInit = true;
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidLightningCrossing)
                _hasLightning = false;
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconChatterbird)
                return;
            if (_aoeCount == 0)
                _birdCount = 0;
            var birdId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (_birdCount < _birdIds.Length)
                _birdIds[_birdCount++] = birdId;
            if (_numCasts != 1)
            {
                _pendingInit = true;
            }
            else
            {
                _showBait = true;
                _baitEndSec = nowSec + 6.3f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_aoeCount > 0 && cast.ActionId == AidRumble)
                RemoveAoeAt(0);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidRush)
            {
                _showBait = false;
                if (++_numCasts == 5)
                    _numCasts = 1;
                if (_aoeCount > 0)
                    RemoveAoeAt(0);
                if (_birdCount > 0)
                    RemoveBirdAt(0);
            }
            else if (cast.ActionId == AidLightningCrossingCharge && _aoeCount > 0)
            {
                RemoveAoeAt(0);
                _pendingInit = true;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_pendingInit && _aoeCount == 0 && _birdCount > 0 && _hasLightning && !_showBait && world.HasPrimaryBoss)
            {
                if (world.TryFindActor(_birdIds[0], out var bird))
                {
                    var bossPos = world.PrimaryBoss.PosXZ;
                    var birdPos = bird.PosXZ;
                    var radial = MechanicsMath.NormalizeOrDefault(birdPos - Ce104Center, Vector2.UnitX);
                    var dest = birdPos - 6f * radial;
                    var dir = dest - bossPos;
                    var angle = MechanicsMath.FacingFromDirection(dir);
                    AddAoe(HazardShape.Rect, bossPos, angle, dir.Length(), 4f, world.NowSec, world.NowSec + 6.3f);
                    AddAoe(HazardShape.Circle, dest, 0f, 30f, 0f, world.NowSec, world.NowSec + 9.4f);
                    var coneBase = angle + (_lightningIsCardinal ? 0f : 45f * CeDegToRad);
                    var coneEnd = world.NowSec + 10.5f;
                    for (var i = 0; i < 4; i++)
                        AddAoe(HazardShape.Cone, dest, coneBase + i * 90f * CeDegToRad, 70f, 22.5f * CeDegToRad, world.NowSec, coneEnd);
                    _pendingInit = false;
                }
            }

            if (_showBait && world.NowSec > _baitEndSec + 1.5f)
                _showBait = false;
            for (var i = _aoeCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _aoes[i].EndSec + 1.5f)
                    RemoveAoeAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_showBait && _birdCount > 0 && world.TryFindActor(_birdIds[0], out var bird))
            {
                var dir = bird.PosXZ - Ce104Center;
                var len = dir.Length();
                if (len > 0.1f)
                    sink.SubmitHazard(HazardSpec.Rect(Ce104Center, MechanicsMath.FacingFromDirection(dir), len, 4f, world.NowSec, _baitEndSec, id: 10420u));
                sink.SubmitGoal(new GoalHintSpec { Kind = GoalHintKind.PointAnchor, TargetXZ = bird.PosXZ, RadiusYalms = 12f, TargetEntityId = bird.EntityId, Weight = 5f, StartSec = world.NowSec, EndSec = _baitEndSec, IsMandatory = true });
                return;
            }
            for (var i = 0; i < _aoeCount; i++)
            {
                ref readonly var a = ref _aoes[i];
                var spec = a.Shape switch
                {
                    HazardShape.Rect => HazardSpec.Rect(a.OriginXZ, a.FacingRad, a.Param1, a.Param2, a.StartSec, a.EndSec, id: 10420u + (uint)i),
                    HazardShape.Cone => HazardSpec.Cone(a.OriginXZ, a.FacingRad, a.Param1, a.Param2, a.StartSec, a.EndSec, id: 10420u + (uint)i),
                    _ => HazardSpec.Circle(a.OriginXZ, a.Param1, a.StartSec, a.EndSec, id: 10420u + (uint)i)
                };
                sink.SubmitHazard(spec);
            }
        }

        private void AddAoe(HazardShape shape, Vector2 origin, float facing, float p1, float p2, float startSec, float endSec)
        {
            if (_aoeCount >= _aoes.Length)
                return;
            _aoes[_aoeCount++] = new ChargeAoe { Shape = shape, OriginXZ = origin, FacingRad = facing, Param1 = p1, Param2 = p2, StartSec = startSec, EndSec = endSec };
        }

        private void RemoveAoeAt(int index)
        {
            var rem = _aoeCount - index - 1;
            if (rem > 0)
                Array.Copy(_aoes, index + 1, _aoes, index, rem);
            _aoes[--_aoeCount] = default;
        }

        private void RemoveBirdAt(int index)
        {
            var rem = _birdCount - index - 1;
            if (rem > 0)
                Array.Copy(_birdIds, index + 1, _birdIds, index, rem);
            _birdIds[--_birdCount] = 0UL;
        }
    }

    // =========================================================================
    // CE115 Cursed Concern
    // =========================================================================
    private sealed class CE115CursedConcernModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public CE115CursedConcernModule()
            : base(ArenaBoundsSpec.Circle(Ce115Center, 25f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE115CursedConcern.cs
            b.BaseArena(ArenaBoundsSpec.Circle(Ce115Center, 25f));
            b.StayMoveStatus(4342u, StatusFactPolarity.Pyretic);
            b.StayMoveStatus(4343u, StatusFactPolarity.Freezing);
            b.SimpleAoe(43372u, HazardShape.Cone, 40f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(41527u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41528u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 41529u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new Ce115WhatreYouBuyingComponent(this));
            ActivatePersistentComponent(new Ce115BuyersRemorseForcedMarchComponent(this));
            ActivatePersistentComponent(new Ce115CostOfLivingComponent(this));
        }
    }

    private sealed class Ce115CostOfLivingComponent : EncounterComponent
    {
        private const uint AidCostOfLiving = 41522u;

        private bool _active;
        private Vector2 _originXZ;
        private float _startSec;
        private float _endSec;

        public Ce115CostOfLivingComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _originXZ = Vector2.Zero;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCostOfLiving);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidCostOfLiving)
                return;
            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidCostOfLiving)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 1f)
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
                DistanceYalms = 30f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = PartyBitMask.All8
            });
            // BMR uses a 23y safe radius inside the 25y arena for extra safety margin.
            var dir = _originXZ - Ce115Center;
            if (dir.LengthSquared() > 0.25f)
            {
                var safeAnchor = _originXZ - MechanicsMath.NormalizeOrDefault(dir, Vector2.UnitX) * 2f;
                sink.SubmitGoal(new GoalHintSpec { Kind = GoalHintKind.PointAnchor, TargetXZ = safeAnchor, RadiusYalms = 4f, Weight = 1f, StartSec = _startSec, EndSec = _endSec, IsMandatory = false, KnockbackDependent = true });
            }
        }
    }

    private sealed class Ce115BuyersRemorseForcedMarchComponent : EncounterComponent
    {
        private const uint SidForcedMarch = 4344u;

        private bool _active;
        private float _startSec;
        private float _endSec;

        public Ce115BuyersRemorseForcedMarchComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidForcedMarch || !actor.IsLocalPlayer)
                return;
            _active = true;
            _startSec = nowSec;
            _endSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidForcedMarch && actor.IsLocalPlayer)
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
            var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.ForcedMarch,
                OriginXZ = world.Player.PosXZ,
                DirectionRad = world.Player.FacingRad,
                DistanceYalms = 35f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = false,
                ImmuneCanNegate = false,
                TargetPartyMask = mask
            });
            // BMR AddAIHints: avoid center r=15 and forbid outward facing angles that march off the arena.
            sink.SubmitHazard(HazardSpec.Circle(Ce115Center, 15f, world.NowSec, _endSec, id: 11500u, dangerWeight: 0.4f));
            var dir = world.Player.PosXZ - Ce115Center;
            var len = dir.Length();
            if (len > 0.1f)
            {
                var cosVal = Math.Clamp(-((len * len + 600f) / (len * 70f)), -1f, 1f);
                var halfAngle = MathF.Acos(cosVal);
                sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                {
                    CenterAngleRad = MechanicsMath.FacingFromDirection(dir),
                    HalfAngleRad = halfAngle,
                    ActivateAtSec = world.NowSec,
                    ExpireAtSec = _endSec
                });
            }
        }
    }

    private sealed class Ce115WhatreYouBuyingComponent : EncounterComponent
    {
        private const uint OidGemBlue = 0x46E9u;
        private const uint OidGemRed = 0x46E8u;
        private const uint OidShell = 0x46EAu;
        private const uint OidOneCoin = 0x1EBD3Eu;
        private const uint OidTwoCoins = 0x1EBD3Fu;
        private const uint OidFourCoins = 0x1EBD40u;
        private const uint AidVisual1 = 41515u;
        private const uint AidVisual2 = 43452u;
        private const uint AidResolve = 41516u;
        private const uint SidTransporting = 4376u;
        private const uint IconSuccess = 503u;
        private const uint IconFail = 504u;

        private readonly Vector2[] _shops = new Vector2[3];
        private int _shopCount;
        private bool _pendingShopInit;
        private float _endSec;
        private bool _hasOrder;
        private ulong _dropoffEntityId;
        private Vector2 _dropoffPosXZ;
        private bool _dropoffResolved;
        private int _requiredCoins;
        private int _currentCoins;

        public Ce115WhatreYouBuyingComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_shops, 0, _shopCount);
            _shopCount = 0;
            _pendingShopInit = false;
            _endSec = 0f;
            ClearPlayerOrder();
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidResolve);
            sink.RegisterOwnedHeadmarkerId(IconSuccess);
            sink.RegisterOwnedHeadmarkerId(IconFail);
            sink.RegisterOwnedTetherId(328u);
            sink.RegisterOwnedTetherId(329u);
            sink.RegisterOwnedTetherId(330u);
            sink.RegisterOwnedTetherId(331u);
            sink.RegisterOwnedTetherId(332u);
            sink.RegisterOwnedTetherId(333u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidVisual1 or AidVisual2)
            {
                _pendingShopInit = true;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 20f;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (!source.IsPlayer)
                return;
            var price = tether.TetherId switch
            {
                328u => 1,
                329u => 2,
                330u => 3,
                331u => 4,
                332u => 5,
                333u => 6,
                _ => 0
            };
            if (price == 0)
                return;
            _hasOrder = true;
            _dropoffEntityId = tether.TargetEntityId;
            _dropoffResolved = false;
            _requiredCoins = price;
            _currentCoins = 0;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidTransporting || !actor.IsLocalPlayer)
                return;
            _currentCoins = status.ExtraParam switch
            {
                0x29 => 1,
                0x2A => 2,
                0x2B => 4,
                0x2C => 2,
                0x2D => 3,
                0x2E => 4,
                0x2F => 5,
                0x30 => 6,
                0x31 => 8,
                _ => 0
            };
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (actor.IsLocalPlayer && iconId is IconSuccess or IconFail)
                ClearPlayerOrder();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidResolve)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_pendingShopInit)
            {
                _shopCount = 0;
                AddShopByDataId(in world, OidGemBlue);
                AddShopByDataId(in world, OidGemRed);
                AddShopByDataId(in world, OidShell);
                _pendingShopInit = false;
            }
            if (_hasOrder && !_dropoffResolved && _dropoffEntityId != 0UL && world.TryFindActor(_dropoffEntityId, out var t))
            {
                _dropoffPosXZ = t.PosXZ;
                _dropoffResolved = true;
            }
            if (_hasOrder && _endSec > 0f && world.NowSec > _endSec + 2f)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_hasOrder)
                return;
            var delta = _requiredCoins - _currentCoins;
            var endSec = _endSec > world.NowSec ? _endSec : world.NowSec + 10f;

            for (var i = 0; i < _shopCount; i++)
            {
                var pos = _shops[i];
                if (delta <= 0 && _dropoffResolved && CeAlmostEqual(pos, _dropoffPosXZ, 1f))
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = pos,
                        RadiusYalms = 7f,
                        TargetEntityId = _dropoffEntityId,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = endSec,
                        IsMandatory = true
                    });
                }
                else
                {
                    sink.SubmitHazard(HazardSpec.Circle(pos, 7f, world.NowSec, endSec, id: 11520u + (uint)i, actionId: AidResolve));
                }
            }

            if (delta <= 0)
                return;

            var targetCoinOid = (delta & 4) != 0 ? OidFourCoins : (delta & 2) != 0 ? OidTwoCoins : OidOneCoin;
            ulong bestId = 0UL;
            var bestPos = Vector2.Zero;
            var bestDistSq = float.MaxValue;
            var playerPos = world.Player.PosXZ;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != targetCoinOid || !a.IsTargetable)
                    continue;
                var dSq = Vector2.DistanceSquared(playerPos, a.PosXZ);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestId = a.EntityId;
                    bestPos = a.PosXZ;
                }
            }

            if (bestId != 0UL)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = bestPos,
                    RadiusYalms = 2f,
                    TargetEntityId = bestId,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = endSec,
                    IsMandatory = true
                });
                sink.SubmitAffordance(new AffordanceSpec
                {
                    Id = 0x11500001u,
                    TriggerKind = AffordanceTriggerKind.InteractActor,
                    TargetEntityId = bestId,
                    TargetDataId = targetCoinOid,
                    TriggerXZ = bestPos,
                    TriggerRadiusYalms = 2.5f,
                    ForceExecute = true,
                    ValidFromSec = world.NowSec,
                    ValidUntilSec = endSec
                });
            }
        }

        private void AddShopByDataId(in EncounterWorldView world, uint dataId)
        {
            if (_shopCount >= _shops.Length)
                return;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].DataId == dataId)
                {
                    _shops[_shopCount++] = world.Actors[i].PosXZ;
                    return;
                }
            }
        }

        private void ClearPlayerOrder()
        {
            _hasOrder = false;
            _dropoffEntityId = 0UL;
            _dropoffPosXZ = Vector2.Zero;
            _dropoffResolved = false;
            _requiredCoins = 0;
            _currentCoins = 0;
        }
    }

    // =========================================================================
    // CE112 Eternal Watch
    // =========================================================================
    private sealed class CE112EternalWatchModule : EncounterModule
    {
        public CE112EternalWatchModule()
            : base(ArenaBoundsSpec.Circle(Ce112Center, 24.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE112EternalWatch.cs
            var surge = ActivatePersistentComponent(new Ce112WindStoneLightSurgeComponent(this));
            ActivatePersistentComponent(new Ce112FastConesComponent(this, surge));
            // Slow cones (41292 AncientAeroIII2, 41293 AncientStoneIII2) are 40y 60-degree cones.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41292u, HazardShape.Cone, 40f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41293u, HazardShape.Cone, 40f, 0.5235988f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41297u, HazardShape.Rect, 60f, 2.5f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 41284u, HazardShape.Circle, 26f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 41301u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41279u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41345u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class Ce112WindStoneLightSurgeComponent : EncounterComponent
    {
        private const uint OidHolySphere = 0x46CDu;
        private const uint SidSphereStatus = 2536u;
        private const ushort ExtraWind = 0x224;
        private const ushort ExtraStone = 0x225;
        private const uint AidAero1 = 41287u;
        private const uint AidAero2 = 41292u;
        private const uint AidStone1 = 41289u;
        private const uint AidStone2 = 41293u;
        private const uint AidAncientHoly1 = 41284u;
        private const uint AidLightSurge = 41294u;
        private const uint AidWindSurge = 41295u;
        private const uint AidSandSurge = 41296u;
        private const float ConeRange = 40f;
        private const float ConeHalfAngle = 30f * CeDegToRad;

        private struct SphereRef
        {
            public ulong EntityId;
            public Vector2 PosXZ;
        }

        private struct SurgeAoe
        {
            public ulong EntityId;
            public Vector2 OriginXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly SphereRef[] _unassigned = new SphereRef[16];
        private int _unassignedCount;
        private readonly SphereRef[] _wind = new SphereRef[12];
        private int _windCount;
        private readonly SphereRef[] _stone = new SphereRef[12];
        private int _stoneCount;
        private readonly SurgeAoe[] _aoes = new SurgeAoe[16];
        private int _aoeCount;
        private bool _holyCasting;
        private float _holyEndSec;

        public Ce112WindStoneLightSurgeComponent(EncounterModule module) : base(module) { }

        public bool HasActiveAoe => _aoeCount > 0;
        public float EarliestEndSec => _aoeCount > 0 ? _aoes[0].EndSec : float.MaxValue;

        public override void Reset()
        {
            Array.Clear(_unassigned, 0, _unassignedCount);
            Array.Clear(_wind, 0, _windCount);
            Array.Clear(_stone, 0, _stoneCount);
            Array.Clear(_aoes, 0, _aoeCount);
            _unassignedCount = 0;
            _windCount = 0;
            _stoneCount = 0;
            _aoeCount = 0;
            _holyCasting = false;
            _holyEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLightSurge);
            sink.RegisterOwnedActionId(AidWindSurge);
            sink.RegisterOwnedActionId(AidSandSurge);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidHolySphere && _unassignedCount < _unassigned.Length)
                _unassigned[_unassignedCount++] = new SphereRef { EntityId = actor.EntityId, PosXZ = actor.PosXZ };
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidSphereStatus)
                return;
            if (status.ExtraParam == ExtraWind)
            {
                MoveToList(_wind, ref _windCount, actor.EntityId, actor.PosXZ);
            }
            else if (status.ExtraParam == ExtraStone)
            {
                MoveToList(_stone, ref _stoneCount, actor.EntityId, actor.PosXZ);
            }
            if (_unassignedCount == 4 && _holyCasting)
            {
                var act = _holyEndSec + 2.6f;
                for (var i = 0; i < _unassignedCount; i++)
                    AddAoe(_unassigned[i].EntityId, _unassigned[i].PosXZ, nowSec, act);
                _unassignedCount = 0;
                SortByEndSec();
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            switch (cast.ActionId)
            {
                case AidAero1:
                case AidAero2:
                    TriggerMatchingSpheres(_wind, ref _windCount, loc, cast.RotationRad, nowSec, endSec + 2.4f);
                    break;
                case AidStone1:
                case AidStone2:
                    TriggerMatchingSpheres(_stone, ref _stoneCount, loc, cast.RotationRad, nowSec, endSec + 2.4f);
                    break;
                case AidAncientHoly1:
                    _holyCasting = true;
                    _holyEndSec = endSec;
                    if (_unassignedCount == 4)
                    {
                        var act = endSec + 2.4f;
                        for (var i = 0; i < _unassignedCount; i++)
                            AddAoe(_unassigned[i].EntityId, _unassigned[i].PosXZ, nowSec, act);
                        _unassignedCount = 0;
                        SortByEndSec();
                    }
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAncientHoly1)
            {
                _holyCasting = false;
                return;
            }
            if (cast.ActionId is not (AidLightSurge or AidWindSurge or AidSandSurge))
                return;
            for (var i = 0; i < _aoeCount; i++)
            {
                if (_aoes[i].EntityId == caster.EntityId)
                {
                    RemoveAoeAt(i);
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _aoeCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _aoes[i].EndSec + 1.5f)
                    RemoveAoeAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_aoeCount == 0)
                return;
            var act0 = _aoes[0].EndSec;
            var highlightTwo = _aoeCount > 3 && (_aoes[3].EndSec - act0) > 0.5f;
            var deadline = act0 + 2.4f;
            for (var i = 0; i < _aoeCount; i++)
            {
                ref readonly var a = ref _aoes[i];
                if (a.EndSec >= deadline)
                    break;
                var weight = highlightTwo && i < 2 ? 1f : 0.7f;
                sink.SubmitHazard(HazardSpec.Circle(a.OriginXZ, 15f, a.StartSec, a.EndSec, ownerEntityId: a.EntityId, id: 11200u + (uint)i, dangerWeight: weight));
            }
        }

        private void MoveToList(SphereRef[] dest, ref int destCount, ulong entityId, Vector2 pos)
        {
            if (destCount < dest.Length)
                dest[destCount++] = new SphereRef { EntityId = entityId, PosXZ = pos };
            for (var i = _unassignedCount - 1; i >= 0; i--)
            {
                if (_unassigned[i].EntityId == entityId)
                {
                    var rem = _unassignedCount - i - 1;
                    if (rem > 0)
                        Array.Copy(_unassigned, i + 1, _unassigned, i, rem);
                    _unassigned[--_unassignedCount] = default;
                    break;
                }
            }
        }

        private void TriggerMatchingSpheres(SphereRef[] list, ref int listCount, Vector2 origin, float facing, float startSec, float endSec)
        {
            for (var i = listCount - 1; i >= 0; i--)
            {
                if (!CePointInCone(list[i].PosXZ, origin, facing, ConeRange, ConeHalfAngle))
                    continue;
                AddAoe(list[i].EntityId, list[i].PosXZ, startSec, endSec);
                var rem = listCount - i - 1;
                if (rem > 0)
                    Array.Copy(list, i + 1, list, i, rem);
                list[--listCount] = default;
            }
            SortByEndSec();
        }

        private void AddAoe(ulong entityId, Vector2 origin, float startSec, float endSec)
        {
            if (_aoeCount >= _aoes.Length)
                return;
            _aoes[_aoeCount++] = new SurgeAoe { EntityId = entityId, OriginXZ = origin, StartSec = startSec, EndSec = endSec };
        }

        private void RemoveAoeAt(int index)
        {
            var rem = _aoeCount - index - 1;
            if (rem > 0)
                Array.Copy(_aoes, index + 1, _aoes, index, rem);
            _aoes[--_aoeCount] = default;
        }

        private void SortByEndSec()
        {
            for (var i = 1; i < _aoeCount; i++)
            {
                var key = _aoes[i];
                var j = i - 1;
                while (j >= 0 && _aoes[j].EndSec > key.EndSec)
                {
                    _aoes[j + 1] = _aoes[j];
                    j--;
                }
                _aoes[j + 1] = key;
            }
        }
    }

    private sealed class Ce112FastConesComponent : EncounterComponent
    {
        private const uint AidAero1 = 41287u;
        private const uint AidStone1 = 41289u;

        private struct ConeEntry
        {
            public ulong EntityId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly Ce112WindStoneLightSurgeComponent _surge;
        private readonly ConeEntry[] _cones = new ConeEntry[8];
        private int _count;

        public Ce112FastConesComponent(EncounterModule module, Ce112WindStoneLightSurgeComponent surge) : base(module)
        {
            _surge = surge;
        }

        public override void Reset()
        {
            Array.Clear(_cones, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAero1);
            sink.RegisterOwnedActionId(AidStone1);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidAero1 or AidStone1) || _count >= _cones.Length)
                return;
            _cones[_count++] = new ConeEntry
            {
                EntityId = caster.EntityId,
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidAero1 or AidStone1))
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_cones[i].EntityId == caster.EntityId)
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
                if (world.NowSec > _cones[i].EndSec + 1f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;
            // BMR suppresses fast cones while an earlier sphere surge is imminent (< 1.5s gap).
            if (_surge.HasActiveAoe && (_surge.EarliestEndSec - _cones[0].EndSec) < 1.5f)
                return;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var c = ref _cones[i];
                sink.SubmitHazard(HazardSpec.Cone(c.OriginXZ, c.FacingRad, 40f, 30f * CeDegToRad, c.StartSec, c.EndSec, ownerEntityId: c.EntityId, id: 11220u + (uint)i));
            }
        }

        private void RemoveAt(int index)
        {
            var rem = _count - index - 1;
            if (rem > 0)
                Array.Copy(_cones, index + 1, _cones, index, rem);
            _cones[--_count] = default;
        }
    }

    // =========================================================================
    // CE110 Flame of Dusk
    // =========================================================================
    private sealed class CE110FlameOfDuskModule : EncounterModule
    {
        public CE110FlameOfDuskModule()
            : base(ArenaBoundsSpec.Circle(Ce110Center, 20f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/CriticalEngagement/CE110FlameOfDusk.cs
            ActivatePersistentComponent(new Ce110MoltComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41381u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41744u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 41380u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class Ce110MoltComponent : EncounterComponent
    {
        private const uint OidAvianHusk = 0x46D2u;
        private const uint AidShadesCrossingTelegraph = 41377u;
        private const uint AidShadesNestTelegraph = 41374u;
        private const uint AidBlowoutTelegraph = 41379u;
        private const uint AidShadesCrossingBoss = 42034u;
        private const uint AidShadesNestBoss = 42032u;
        private const uint AidShadesCrossingHusk = 42035u;
        private const uint AidShadesNestHusk = 42033u;
        private const uint AidBlowout = 41397u;
        private const uint AidActivateHusk = 41371u;

        private struct PendingMech
        {
            public Vector2 PosXZ;
            public HazardShape Shape;
            public bool IsKnockback;
            public float EndSec;
        }

        private struct MoltAoe
        {
            public HazardShape Shape;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private struct PendingActivation
        {
            public Vector2 CasterPosXZ;
            public ulong TargetEntityId;
        }

        private readonly PendingMech[] _pending = new PendingMech[8];
        private int _pendingCount;
        private readonly MoltAoe[] _aoes = new MoltAoe[6];
        private int _aoeCount;
        private readonly PendingActivation[] _activations = new PendingActivation[8];
        private int _activationCount;
        private bool _first = true;
        private bool _kbActive;
        private Vector2 _kbOriginXZ;
        private float _kbEndSec;

        public Ce110MoltComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_pending, 0, _pendingCount);
            Array.Clear(_aoes, 0, _aoeCount);
            Array.Clear(_activations, 0, _activationCount);
            _pendingCount = 0;
            _aoeCount = 0;
            _activationCount = 0;
            _first = true;
            _kbActive = false;
            _kbOriginXZ = Vector2.Zero;
            _kbEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidShadesCrossingBoss);
            sink.RegisterOwnedActionId(AidShadesNestBoss);
            sink.RegisterOwnedActionId(AidShadesCrossingHusk);
            sink.RegisterOwnedActionId(AidShadesNestHusk);
            sink.RegisterOwnedActionId(AidBlowout);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.5f;

            if (id is AidShadesCrossingTelegraph or AidShadesNestTelegraph or AidBlowoutTelegraph)
            {
                if (_pendingCount >= _pending.Length)
                    return;
                var delay = (_pendingCount, _first) switch
                {
                    (0, true) => 16.1f,
                    (1, true) => 18.4f,
                    (2, true) => 20.8f,
                    (3, true) => 23.2f,
                    (0, false) => 14.9f,
                    (1, false) => 15.3f,
                    (2, false) => 22.1f,
                    (3, false) => 22.5f,
                    _ => 0f
                };
                _pending[_pendingCount++] = new PendingMech
                {
                    PosXZ = caster.PosXZ,
                    Shape = id == AidShadesCrossingTelegraph ? HazardShape.Cross : HazardShape.Donut,
                    IsKnockback = id == AidBlowoutTelegraph,
                    EndSec = castEnd + delay
                };
                if (_pendingCount == 4)
                    _first = false;
            }
            else if (id is AidShadesCrossingBoss or AidShadesNestBoss)
            {
                var shape = id == AidShadesCrossingBoss ? HazardShape.Cross : HazardShape.Donut;
                AddAoe(shape, loc, cast.RotationRad, nowSec, castEnd);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidActivateHusk || _pendingCount == 0 || _activationCount >= _activations.Length)
                return;
            _activations[_activationCount++] = new PendingActivation
            {
                CasterPosXZ = caster.PosXZ,
                TargetEntityId = cast.TargetEntityId
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var id = cast.ActionId;
            if (id is AidShadesCrossingHusk or AidShadesNestHusk or AidShadesCrossingBoss or AidShadesNestBoss)
            {
                if (_aoeCount > 0)
                    RemoveAoeAt(0);
            }
            else if (id == AidBlowout)
            {
                _kbActive = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var a = 0; a < _activationCount; a++)
            {
                var act = _activations[a];
                if (!world.TryFindActor(act.TargetEntityId, out var target))
                    continue;
                var targetPos = target.PosXZ;
                var foundIdx = -1;
                for (var i = 0; i < _pendingCount; i++)
                {
                    if (!CeAlmostEqual(_pending[i].PosXZ, act.CasterPosXZ, 1f))
                        continue;
                    _pending[i].PosXZ = targetPos;
                    if (foundIdx < 0)
                        foundIdx = i;
                }
                if (foundIdx < 0)
                    continue;

                var mech = _pending[foundIdx];
                if (mech.IsKnockback)
                {
                    _kbActive = true;
                    _kbOriginXZ = targetPos;
                    _kbEndSec = mech.EndSec;
                    RemovePendingAt(foundIdx);
                }
                else
                {
                    for (var h = 0; h < world.Actors.Length; h++)
                    {
                        ref readonly var husk = ref world.Actors[h];
                        if (husk.DataId != OidAvianHusk || !CeAlmostEqual(husk.PosXZ, targetPos, 1f))
                            continue;
                        AddAoe(mech.Shape, targetPos, husk.FacingRad, world.NowSec, mech.EndSec);
                        RemovePendingAt(foundIdx);
                        break;
                    }
                }
            }
            _activationCount = 0;

            for (var i = _aoeCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _aoes[i].EndSec + 1.5f)
                    RemoveAoeAt(i);
            }
            if (_kbActive && world.NowSec > _kbEndSec + 1.5f)
                _kbActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_aoeCount > 0)
            {
                ref readonly var a = ref _aoes[0];
                var spec = a.Shape == HazardShape.Cross
                    ? HazardSpec.Cross(a.OriginXZ, a.FacingRad, 50f, 7.5f, a.StartSec, a.EndSec, id: 11000u)
                    : HazardSpec.Donut(a.OriginXZ, 7f, 50f, a.StartSec, a.EndSec, id: 11000u);
                sink.SubmitHazard(spec);
            }
            if (_kbActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _kbOriginXZ,
                    DistanceYalms = 20f,
                    StartSec = world.NowSec,
                    EndSec = _kbEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        private void AddAoe(HazardShape shape, Vector2 origin, float facing, float startSec, float endSec)
        {
            if (_aoeCount >= _aoes.Length)
                return;
            _aoes[_aoeCount++] = new MoltAoe { Shape = shape, OriginXZ = origin, FacingRad = facing, StartSec = startSec, EndSec = endSec };
            if (_aoeCount >= 2 && _aoes[0].EndSec > _aoes[1].EndSec)
                (_aoes[0], _aoes[1]) = (_aoes[1], _aoes[0]);
        }

        private void RemoveAoeAt(int index)
        {
            var rem = _aoeCount - index - 1;
            if (rem > 0)
                Array.Copy(_aoes, index + 1, _aoes, index, rem);
            _aoes[--_aoeCount] = default;
        }

        private void RemovePendingAt(int index)
        {
            var rem = _pendingCount - index - 1;
            if (rem > 0)
                Array.Copy(_pending, index + 1, _pending, index, rem);
            _pending[--_pendingCount] = default;
        }
    }
}
