using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Criticalengagement1252;

public sealed partial class Criticalengagement1252EncounterScript
{
    private static readonly Vector2 Ftb34Ftb3Center = new(-337f, 157f);
    private static readonly Vector2 Ftb34Ftb4Center = new(700f, -674f);

    private static readonly Vector2[] Ftb34Ftb4SquarePositions =
    [
        new(700f, -659.504f),
        new(712.554f, -681.248f),
        new(687.443f, -681.25f),
    ];

    private static readonly float[] Ftb34Ftb4SquareAngles =
    [
        -45f * (MathF.PI / 180f),
        -15f * (MathF.PI / 180f),
        105f * (MathF.PI / 180f),
    ];

    private static readonly Vector2[] Ftb34Ftb4SquareDirs =
    [
        MechanicsMath.DirectionFromFacing(-45f * (MathF.PI / 180f)),
        MechanicsMath.DirectionFromFacing(-15f * (MathF.PI / 180f)),
        MechanicsMath.DirectionFromFacing(105f * (MathF.PI / 180f)),
    ];

    private static readonly Vector2[] Ftb34BlizzardIciclePositions =
    [
        new(-343f, 141f),
        new(-319f, 173f),
        new(-331f, 173f),
        new(-331f, 141f),
        new(-355f, 141f),
        new(-343f, 173f),
        new(-319f, 141f),
        new(-355f, 173f),
    ];

    private static readonly Vector2[] Ftb34BlizzardRainPositions =
    [
        new(-353f, 173f),
        new(-321f, 141f),
        new(-337f, 133f),
        new(-337f, 181f),
        new(-321f, 173f),
        new(-353f, 141f),
        new(-337f, 157f),
    ];

    private static readonly Vector2[] Ftb34BlizzardRain4Positions =
    [
        new(-337f, 179f),
        new(-337f, 135f),
        new(-359f, 157f),
        new(-315f, 157f),
    ];

    private static ArenaBoundsSpec Ftb34BuildFtb3StartingBounds() =>
        ArenaBoundsSpec.CustomMultiDiff(
            Ftb34Ftb3Center,
            39.5f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(-337f, 116.853f), 11f, 1.25f),
                ArenaCutout.Rect(new Vector2(-337f, 197.413f), 11f, 1.25f),
            ]);

    private static ArenaBoundsSpec Ftb34BuildFtb3DefaultBounds() =>
        ArenaBoundsSpec.Circle(Ftb34Ftb3Center, 30f);

    private static ArenaBoundsSpec Ftb34BuildFtb4Bounds() =>
        ArenaBoundsSpec.CustomMultiDiff(
            Ftb34Ftb4Center,
            31.5f,
            0f,
            [
                ArenaCutout.Rect(new Vector2(700f, -705.916f), 7.5f, 1.25f),
                ArenaCutout.Rect(new Vector2(700f, -641.5f), 7.5f, 1.25f),
            ]);

    // BMR WDir.OrthoR(): new(-Z, X)
    private static Vector2 Ftb34OrthoR(Vector2 v) => new(-v.Y, v.X);

    private static bool Ftb34InRect(Vector2 point, Vector2 origin, Vector2 dir, float lenFront, float lenBack, float halfWidth)
    {
        var offset = point - origin;
        var par = Vector2.Dot(offset, dir);
        var perp = Vector2.Dot(offset, Ftb34OrthoR(dir));
        return par >= -lenBack && par <= lenFront && MathF.Abs(perp) <= halfWidth;
    }

    private static bool Ftb34InSquare(Vector2 point, Vector2 origin, float halfWidth, Vector2 dir) =>
        Ftb34InRect(point, origin, dir, halfWidth, halfWidth, halfWidth);

    private static int Ftb34FindSquareIndex(Vector2 pos)
    {
        for (var i = 0; i < 3; i++)
        {
            if (Ftb34InSquare(pos, Ftb34Ftb4SquarePositions[i], 10f, Ftb34Ftb4SquareDirs[i]))
                return i;
        }
        return -1;
    }

    private static Vector2 Ftb34ClampToSquare(Vector2 point, int squareIndex, float halfWidth)
    {
        var origin = Ftb34Ftb4SquarePositions[squareIndex];
        var dir = Ftb34Ftb4SquareDirs[squareIndex];
        var right = Ftb34OrthoR(dir);
        var offset = point - origin;
        var par = Math.Clamp(Vector2.Dot(offset, dir), -halfWidth, halfWidth);
        var perp = Math.Clamp(Vector2.Dot(offset, right), -halfWidth, halfWidth);
        return origin + dir * par + right * perp;
    }

    private static Vector2 Ftb34NearestPointInSquares(Vector2 pos, float margin)
    {
        var hw = MathF.Max(1f, 10f - margin);
        var best = Ftb34Ftb4SquarePositions[0];
        var bestDistSq = float.MaxValue;
        for (var i = 0; i < 3; i++)
        {
            var p = Ftb34ClampToSquare(pos, i, hw);
            var d = Vector2.DistanceSquared(pos, p);
            if (d < bestDistSq)
            {
                bestDistSq = d;
                best = p;
            }
        }
        return best;
    }

    private static Vector2 Ftb34NearestOuterSquareCorner(Vector2 pos, Vector2 bossPos, float minBossDist)
    {
        var minDistSq = minBossDist * minBossDist;
        var best = pos;
        var bestDistSq = float.MaxValue;
        var found = false;

        for (var i = 0; i < 3; i++)
        {
            var center = Ftb34Ftb4SquarePositions[i];
            var dir = Ftb34Ftb4SquareDirs[i];
            var right = Ftb34OrthoR(dir);
            var hw = 8.5f;
            for (var sx = -1; sx <= 1; sx += 2)
            {
                for (var sz = -1; sz <= 1; sz += 2)
                {
                    var corner = center + dir * (sz * hw) + right * (sx * hw);
                    if (Vector2.DistanceSquared(corner, bossPos) < minDistSq)
                        continue;
                    var d = Vector2.DistanceSquared(pos, corner);
                    if (d < bestDistSq)
                    {
                        bestDistSq = d;
                        best = corner;
                        found = true;
                    }
                }
            }
        }

        if (found)
            return best;

        var sq = Ftb34NearestPointInSquares(pos, 1.5f);
        var outDir = MechanicsMath.NormalizeOrDefault(sq - bossPos, new Vector2(0f, 1f));
        return bossPos + outDir * minBossDist;
    }

    private static bool Ftb34IsInsideAnySquareExpanded(Vector2 point, float expand)
    {
        var hw = 10f + expand;
        for (var i = 0; i < 3; i++)
        {
            if (Ftb34InSquare(point, Ftb34Ftb4SquarePositions[i], hw, Ftb34Ftb4SquareDirs[i]))
                return true;
        }
        return false;
    }

    private static Vector2 Ftb34NearestPointOutsideSquaresOffset(Vector2 playerPos, float offset)
    {
        var best = playerPos;
        var bestDistSq = float.MaxValue;
        var found = false;
        const int rings = 3;
        const int samples = 24;

        for (var r = 0; r < rings; r++)
        {
            var rad = 24f + r * 3f;
            for (var k = 0; k < samples; k++)
            {
                var ang = k * (MechanicsMath.TwoPi / samples);
                var cand = Ftb34Ftb4Center + MechanicsMath.DirectionFromFacing(ang) * rad;
                if (Ftb34IsInsideAnySquareExpanded(cand, offset))
                    continue;
                var d = Vector2.DistanceSquared(playerPos, cand);
                if (d < bestDistSq)
                {
                    bestDistSq = d;
                    best = cand;
                    found = true;
                }
            }
        }

        if (found)
            return best;

        var fromCenter = MechanicsMath.NormalizeOrDefault(playerPos - Ftb34Ftb4Center, new Vector2(0f, -1f));
        return Ftb34Ftb4Center + fromCenter * 29.5f;
    }

    private static Vector2 Ftb34NearestOutsideStackSpot(int excludeSquareIndex, Vector2 playerPos)
    {
        var best = playerPos;
        var bestDistSq = float.MaxValue;
        var found = false;
        var hw = 10f + 6f;

        for (var r = 0; r < 3; r++)
        {
            var rad = 22f + r * 3.5f;
            for (var k = 0; k < 24; k++)
            {
                var ang = k * (MechanicsMath.TwoPi / 24f);
                var cand = Ftb34Ftb4Center + MechanicsMath.DirectionFromFacing(ang) * rad;
                var blocked = false;
                for (var sq = 0; sq < 3; sq++)
                {
                    if (sq == excludeSquareIndex)
                        continue;
                    if (Ftb34InSquare(cand, Ftb34Ftb4SquarePositions[sq], hw, Ftb34Ftb4SquareDirs[sq]))
                    {
                        blocked = true;
                        break;
                    }
                }
                if (blocked)
                    continue;
                var d = Vector2.DistanceSquared(playerPos, cand);
                if (d < bestDistSq)
                {
                    bestDistSq = d;
                    best = cand;
                    found = true;
                }
            }
        }

        if (found)
            return best;

        var sqDir = MechanicsMath.NormalizeOrDefault(Ftb34Ftb4SquarePositions[excludeSquareIndex] - Ftb34Ftb4Center, new Vector2(0f, 1f));
        return Ftb34Ftb4Center + sqDir * 29f;
    }

    private static void Ftb34AddUniquePlayer(in EncounterActor actor, EncounterActor[] buffer, ref int count)
    {
        if (actor.EntityId == 0UL || actor.IsDead || !actor.IsPlayer)
            return;
        for (var i = 0; i < count; i++)
        {
            if (buffer[i].EntityId == actor.EntityId)
                return;
        }
        if (count < buffer.Length)
            buffer[count++] = actor;
    }

    private static int Ftb34CollectAlivePlayers(in EncounterWorldView world, EncounterActor[] buffer)
    {
        var count = 0;
        var player = world.Player;
        Ftb34AddUniquePlayer(in player, buffer, ref count);
        for (var i = 0; i < world.Party.Length; i++)
            Ftb34AddUniquePlayer(in world.Party[i], buffer, ref count);
        for (var i = 0; i < world.Actors.Length; i++)
            Ftb34AddUniquePlayer(in world.Actors[i], buffer, ref count);
        return count;
    }

    private static PartyBitMask Ftb34PlayerMask(in EncounterWorldView world) =>
        world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

    private static ulong Ftb34PickHintTarget(in EncounterWorldView world, ReadOnlySpan<ulong> entityIds)
    {
        for (var i = 0; i < entityIds.Length; i++)
        {
            if (entityIds[i] == world.Player.EntityId)
                return world.Player.EntityId;
        }
        return entityIds.Length > 0 ? entityIds[0] : 0UL;
    }

    private static PartyBitMask Ftb34BuildTargetMask(in EncounterWorldView world, ReadOnlySpan<ulong> entityIds)
    {
        var mask = PartyBitMask.Empty;
        for (var i = 0; i < entityIds.Length; i++)
        {
            if (world.TryFindPartySlot(entityIds[i], out var slot))
                mask = mask.With(slot);
        }
        return mask;
    }

    // --------------------------- FTB3: Marble Dragon ---------------------------

    private sealed class FTB3MarbleDragonModule : EncounterModule
    {
        private Ftb3DraconiformMotionBaitComponent? _bait;
        private Ftb3ImitationBlizzardComponent? _blizzard;
        private Ftb3ImitationBlizzardTowersComponent? _towers;

        public FTB3MarbleDragonModule()
            : base(Ftb34BuildFtb3StartingBounds())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerBlood/FTB3MarbleDragon/FTB3MarbleDragon.cs
            ActivatePersistentComponent(new Ftb3ArenaChangeComponent(this));
            _bait = ActivatePersistentComponent(new Ftb3DraconiformMotionBaitComponent(this));
            _blizzard = ActivatePersistentComponent(new Ftb3ImitationBlizzardComponent(this));
            _towers = ActivatePersistentComponent(new Ftb3ImitationBlizzardTowersComponent(this));
            ActivatePersistentComponent(new Ftb3ImitationRainComponent(this));
            ActivatePersistentComponent(new Ftb3FrigidTwisterComponent(this));
            ActivatePersistentComponent(new Ftb3BallOfIceComponent(this));
            ActivatePersistentComponent(new Ftb3IceSpritePriorityComponent(this));
            ActivatePersistentComponent(new Ftb3DamageUpHintComponent(this));
            ActivatePersistentComponent(new Ftb3LifelessLegacyComponent(this));
            ActivatePersistentComponent(new InvincibleStatusComponent(this, 4410u, "invincible_status"));
            ActivatePersistentComponent(new Ftb3PhaseTrackerComponent(this, _bait, _blizzard, _towers));

            ActivatePersistentComponent(new SimpleAoeComponent(this, 30694u, HazardShape.Cone, 60f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30693u, HazardShape.Cone, 60f, MathF.PI * 0.25f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 30180u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x398Au], priority: 10));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 37819u, HazardShape.Rect, 60f, 10f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x39D9u], priority: 10));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 30705u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 30704u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 30419u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Dispel, ActionId = 0u, StatusId = 2198u, Severity = 3, HintCode = "dispel" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 30695u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class Ftb3ArenaChangeComponent : EncounterComponent
    {
        private const uint AidImitationStarVisual = 30705u;
        private const uint AidDeathwall = 30786u;
        private const uint OidDeathwall = 0x1EBD51u;

        private bool _donutActive;
        private bool _shrunk;
        private float _donutStartSec;
        private float _donutEndSec;

        public Ftb3ArenaChangeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _donutActive = false;
            _shrunk = false;
            _donutStartSec = 0f;
            _donutEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDeathwall);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidImitationStarVisual && !_shrunk)
            {
                _donutActive = true;
                _donutStartSec = nowSec;
                _donutEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 2.3f;
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidDeathwall)
            {
                _shrunk = true;
                _donutActive = false;
                Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, Ftb34BuildFtb3DefaultBounds());
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_shrunk)
                return;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].DataId == OidDeathwall)
                {
                    _shrunk = true;
                    _donutActive = false;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, Ftb34BuildFtb3DefaultBounds());
                    return;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_donutActive || _shrunk)
                return;
            sink.SubmitHazard(HazardSpec.Donut(
                Ftb34Ftb3Center,
                30f,
                40f,
                _donutStartSec,
                MathF.Max(_donutEndSec, world.NowSec + 0.5f),
                id: 0xF3010001u,
                dangerWeight: 2f,
                actionId: AidDeathwall));
        }
    }

    private sealed class Ftb3DraconiformMotionBaitComponent : EncounterComponent
    {
        private const uint AidDraconiformMotionVisual = 30657u;
        private float _activationSec;

        public Ftb3DraconiformMotionBaitComponent(EncounterModule module) : base(module) { }

        public void Arm(float activationSec) => _activationSec = activationSec;

        public override void Reset() => _activationSec = 0f;

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDraconiformMotionVisual)
                _activationSec = 0f;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_activationSec > 0f && world.NowSec > _activationSec + 1.5f)
                _activationSec = 0f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_activationSec <= 0f || !world.HasPrimaryBoss)
                return;

            var bossPos = world.PrimaryBoss.PosXZ;
            var playerPos = world.Player.PosXZ;
            var southStart = bossPos + new Vector2(0f, 7.6f);
            var northStart = bossPos + new Vector2(0f, -7.6f);

            var useSouth = playerPos.Y >= bossPos.Y;
            var zOff = Math.Clamp(MathF.Abs(playerPos.Y - bossPos.Y), 7.6f, 22f);
            var target = useSouth
                ? new Vector2(bossPos.X, MathF.Min(southStart.Y + (zOff - 7.6f), Ftb34Ftb3Center.Y + 28f))
                : new Vector2(bossPos.X, MathF.Max(northStart.Y - (zOff - 7.6f), Ftb34Ftb3Center.Y - 28f));

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = target,
                RadiusYalms = 2f,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 2.5f,
                StartSec = world.NowSec,
                EndSec = _activationSec,
                IsMandatory = false,
            });
        }
    }

    private sealed class Ftb3ImitationBlizzardComponent : EncounterComponent
    {
        private const int MaxAoes = 16;
        private const uint AidDraconiformMotion1 = 30694u;
        private const uint AidFrigidDive = 37819u;
        private const uint AidImitationIcicle = 30180u;
        private const uint AidImitationBlizzardCross = 30228u;
        private const uint AidImitationBlizzardCircle = 30210u;
        private const uint OidIcewind = 0x3976u;
        private const uint OidWaterPuddleCross = 0x1EBD53u;
        private const uint SidWickedWater = 4334u;
        private const uint SidGelidGaol = 4335u;

        private struct BlizzardAoe
        {
            public bool IsCross;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float ActSec;
        }

        private readonly BlizzardAoe[] _aoes = new BlizzardAoe[MaxAoes];
        private int _count;
        private ulong _refIcewindId;
        private Vector2 _prevIcewindPos;
        private bool _hasPrevIcewindPos;
        private bool _isPattern1;
        private bool _aoesAdded;
        private bool _playerWickedWater;
        private bool _playerGelidGaol;
        private Vector2 _crossPuddlePos;
        private float _crossPuddleRot;
        private bool _hasCrossPuddle;

        public bool IsRain4;
        public bool Show;
        public int NumCasts;

        public Ftb3ImitationBlizzardComponent(EncounterModule module) : base(module) { }

        public void ResetForNextRain(bool isRain4)
        {
            _count = 0;
            _refIcewindId = 0UL;
            _hasPrevIcewindPos = false;
            _isPattern1 = false;
            _aoesAdded = false;
            _hasCrossPuddle = false;
            IsRain4 = isRain4;
            Show = false;
            NumCasts = 0;
        }

        public override void Reset() => ResetForNextRain(false);

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidImitationBlizzardCircle);
            sink.RegisterOwnedActionId(AidImitationBlizzardCross);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidIcewind && _refIcewindId == 0UL)
            {
                _refIcewindId = actor.EntityId;
                _prevIcewindPos = actor.PosXZ;
                _hasPrevIcewindPos = true;
            }
            else if (actor.DataId == OidWaterPuddleCross)
            {
                var p = actor.PosXZ;
                _crossPuddlePos = p;
                _crossPuddleRot = actor.FacingRad;
                _hasCrossPuddle = true;
                if (Vector2.DistanceSquared(p, new Vector2(-321f, 141f)) < 0.25f ||
                    Vector2.DistanceSquared(p, new Vector2(-359f, 157f)) < 0.25f)
                {
                    _isPattern1 = true;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDraconiformMotion1)
            {
                Show = true;
            }
            else if (cast.ActionId == AidFrigidDive)
            {
                if (_hasCrossPuddle)
                {
                    AddAoe(true, _crossPuddlePos, _crossPuddleRot, (cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f) + 4.1f);
                }
            }
            else if (cast.ActionId == AidImitationIcicle)
            {
                var pos = caster.PosXZ;
                if (MathF.Abs(pos.Y - 161f) > 0.5f)
                    return;

                var pattern = -1;
                if (MathF.Abs(pos.X + 319f) < 0.5f) pattern = 0;
                else if (MathF.Abs(pos.X + 331f) < 0.5f) pattern = 1;
                else if (MathF.Abs(pos.X + 343f) < 0.5f) pattern = 2;
                else if (MathF.Abs(pos.X + 355f) < 0.5f) pattern = 3;
                if (pattern < 0)
                    return;

                Span<bool> isCross = stackalloc bool[8];
                Span<int> order = stackalloc int[8];
                switch (pattern)
                {
                    case 0: // -319
                        isCross[0] = true; isCross[1] = false; isCross[2] = true; isCross[3] = false;
                        isCross[4] = false; isCross[5] = false; isCross[6] = false; isCross[7] = false;
                        order[0] = 0; order[1] = 1; order[2] = 2; order[3] = 3;
                        order[4] = 4; order[5] = 5; order[6] = 6; order[7] = 7;
                        break;
                    case 1: // -331
                        isCross[0] = false; isCross[1] = false; isCross[2] = false; isCross[3] = false;
                        isCross[4] = true; isCross[5] = true; isCross[6] = false; isCross[7] = false;
                        order[0] = 2; order[1] = 4; order[2] = 1; order[3] = 0;
                        order[4] = 5; order[5] = 3; order[6] = 7; order[7] = 6;
                        break;
                    case 2: // -343
                        isCross[0] = false; isCross[1] = false; isCross[2] = true; isCross[3] = false;
                        isCross[4] = false; isCross[5] = true; isCross[6] = false; isCross[7] = false;
                        order[0] = 5; order[1] = 6; order[2] = 2; order[3] = 3;
                        order[4] = 7; order[5] = 0; order[6] = 1; order[7] = 4;
                        break;
                    case 3: // -355
                        isCross[0] = true; isCross[1] = false; isCross[2] = true; isCross[3] = false;
                        isCross[4] = false; isCross[5] = false; isCross[6] = false; isCross[7] = false;
                        order[0] = 3; order[1] = 7; order[2] = 5; order[3] = 0;
                        order[4] = 6; order[5] = 2; order[6] = 4; order[7] = 1;
                        break;
                }

                var baseAct = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f) + 4.6f;
                for (var i = 0; i < 8; i++)
                {
                    var delay = i < 2 ? 0f : i < 5 ? 1f : i < 7 ? 2f : 3f;
                    AddAoe(isCross[i], Ftb34BlizzardIciclePositions[order[i]], 0f, baseAct + delay);
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidImitationBlizzardCircle or AidImitationBlizzardCross)
            {
                NumCasts++;
                if (_count > 0)
                {
                    for (var i = 1; i < _count; i++)
                        _aoes[i - 1] = _aoes[i];
                    _count--;
                }
            }
            else if (cast.ActionId == AidFrigidDive)
            {
                Show = true;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            _playerWickedWater = world.HasStatus(world.Player.EntityId, SidWickedWater);
            _playerGelidGaol = world.HasStatus(world.Player.EntityId, SidGelidGaol);

            if (!_hasCrossPuddle)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidWaterPuddleCross)
                        continue;
                    _crossPuddlePos = a.PosXZ;
                    _crossPuddleRot = a.FacingRad;
                    _hasCrossPuddle = true;
                    if (Vector2.DistanceSquared(a.PosXZ, new Vector2(-321f, 141f)) < 0.25f ||
                        Vector2.DistanceSquared(a.PosXZ, new Vector2(-359f, 157f)) < 0.25f)
                    {
                        _isPattern1 = true;
                    }
                    break;
                }
            }

            if (_refIcewindId == 0UL)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == OidIcewind)
                    {
                        _refIcewindId = a.EntityId;
                        _prevIcewindPos = a.PosXZ;
                        _hasPrevIcewindPos = true;
                        break;
                    }
                }
            }

            if (_aoesAdded || !Show || _refIcewindId == 0UL)
                return;

            if (!world.TryFindActor(_refIcewindId, out var wind))
                return;

            var curPos = wind.PosXZ;
            if (!_hasPrevIcewindPos)
            {
                _prevIcewindPos = curPos;
                _hasPrevIcewindPos = true;
                return;
            }

            var mov = curPos - _prevIcewindPos;
            _prevIcewindPos = curPos;
            if (mov.LengthSquared() <= 1e-5f)
                return;

            var isCcw = Vector2.Dot(Ftb34OrthoR(curPos - Ftb34Ftb3Center), mov) < 0f;
            if (!IsRain4)
            {
                Span<bool> isCross = stackalloc bool[7];
                Span<int> order = stackalloc int[7];
                bool pattern241;
                if (_isPattern1 && isCcw)
                {
                    isCross[0] = true; isCross[1] = true; isCross[2] = false; isCross[3] = false;
                    isCross[4] = false; isCross[5] = false; isCross[6] = true;
                    order[0] = 0; order[1] = 1; order[2] = 2; order[3] = 3;
                    order[4] = 4; order[5] = 5; order[6] = 6;
                    pattern241 = true;
                }
                else if (_isPattern1)
                {
                    isCross[0] = false; isCross[1] = false; isCross[2] = false; isCross[3] = false;
                    isCross[4] = true; isCross[5] = true; isCross[6] = true;
                    order[0] = 5; order[1] = 4; order[2] = 2; order[3] = 3;
                    order[4] = 6; order[5] = 0; order[6] = 1;
                    pattern241 = false;
                }
                else if (isCcw)
                {
                    isCross[0] = false; isCross[1] = false; isCross[2] = true; isCross[3] = false;
                    isCross[4] = false; isCross[5] = true; isCross[6] = true;
                    order[0] = 0; order[1] = 1; order[2] = 6; order[3] = 2;
                    order[4] = 3; order[5] = 4; order[6] = 5;
                    pattern241 = false;
                }
                else
                {
                    isCross[0] = true; isCross[1] = true; isCross[2] = false; isCross[3] = false;
                    isCross[4] = false; isCross[5] = false; isCross[6] = true;
                    order[0] = 4; order[1] = 5; order[2] = 3; order[3] = 2;
                    order[4] = 1; order[5] = 0; order[6] = 6;
                    pattern241 = true;
                }

                var baseAct = world.NowSec + 5.8f;
                for (var i = 0; i < 7; i++)
                {
                    var delay = i < 2 ? 0f : (i < (pattern241 ? 6 : 5) ? 4f : 8f);
                    AddAoe(isCross[i], Ftb34BlizzardRainPositions[order[i]], 0f, baseAct + delay);
                }
                _aoesAdded = true;
            }
            else
            {
                var circlesFirst = _isPattern1 == isCcw;
                Span<bool> isCross = stackalloc bool[4];
                Span<int> order = stackalloc int[4];
                isCross[0] = !circlesFirst; isCross[1] = !circlesFirst;
                isCross[2] = circlesFirst; isCross[3] = circlesFirst;
                if (isCcw)
                {
                    order[0] = 0; order[1] = 1; order[2] = 2; order[3] = 3;
                }
                else
                {
                    order[0] = 2; order[1] = 3; order[2] = 0; order[3] = 1;
                }

                var baseAct = world.NowSec + 5.5f;
                for (var i = 0; i < 4; i++)
                {
                    AddAoe(isCross[i], Ftb34BlizzardRain4Positions[order[i]], 0f, baseAct + (i < 2 ? 0f : 10f));
                }
                _aoesAdded = true;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!Show || _count == 0 || _playerGelidGaol)
                return;

            var act0 = _aoes[0].ActSec;
            var deadline1 = act0 + 5f;
            var deadline2 = act0 + 1f;
            var actLast = _aoes[_count - 1].ActSec;

            var bestSoakDistSq = float.MaxValue;
            var bestSoakPos = Vector2.Zero;
            var foundSoak = false;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var aoe = ref _aoes[i];
                if (aoe.ActSec >= deadline1)
                    break;

                var isSafeForWater = !IsRain4 && _playerWickedWater && aoe.ActSec < deadline2;
                if (isSafeForWater)
                {
                    var d = Vector2.DistanceSquared(world.Player.PosXZ, aoe.OriginXZ);
                    if (d < bestSoakDistSq)
                    {
                        bestSoakDistSq = d;
                        bestSoakPos = aoe.OriginXZ;
                        foundSoak = true;
                    }
                    continue;
                }

                var weight = (!IsRain4 && aoe.ActSec < deadline2 && aoe.ActSec != actLast) ? 2f : 1f;
                var start = MathF.Max(world.NowSec, aoe.ActSec - 5f);
                var end = MathF.Max(aoe.ActSec, world.NowSec + 0.1f);
                var id = 0xF3020000u + (uint)i;
                if (aoe.IsCross)
                    sink.SubmitHazard(HazardSpec.Cross(aoe.OriginXZ, aoe.FacingRad, 60f, 8f, start, end, id: id, dangerWeight: weight, actionId: AidImitationBlizzardCross));
                else
                    sink.SubmitHazard(HazardSpec.Circle(aoe.OriginXZ, 20f, start, end, id: id, dangerWeight: weight, actionId: AidImitationBlizzardCircle));
            }

            if (foundSoak)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = bestSoakPos,
                    RadiusYalms = 6f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 4f,
                    StartSec = world.NowSec,
                    EndSec = act0,
                    IsMandatory = true,
                });
            }
        }

        private void AddAoe(bool isCross, Vector2 origin, float facing, float actSec)
        {
            if (_count >= MaxAoes)
                return;
            _aoes[_count++] = new BlizzardAoe
            {
                IsCross = isCross,
                OriginXZ = origin,
                FacingRad = facing,
                ActSec = actSec,
            };
        }
    }

    private sealed class Ftb3ImitationRainComponent : EncounterComponent
    {
        private const uint AidImitationRain = 30615u;
        private const uint AidWitheringEternity = 30419u;
        private const uint AidWickedWater = 30695u;

        private bool _active;
        private float _triggerAtSec;

        public Ftb3ImitationRainComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _triggerAtSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidImitationRain);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWitheringEternity)
            {
                _active = true;
                _triggerAtSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 2.6f;
            }
            else if (cast.ActionId == AidWickedWater)
            {
                _active = true;
                _triggerAtSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f) + 2.7f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidImitationRain)
            {
                _active = false;
                _triggerAtSec = 0f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _triggerAtSec + 0.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Raidwide,
                ActionOrStatusId = AidImitationRain,
                TriggerAtSec = _triggerAtSec,
                Severity = 3,
                HintCode = "raidwide",
            });
        }
    }

    private sealed class Ftb3FrigidTwisterComponent : EncounterComponent
    {
        private const int MaxWinds = 16;
        private const uint OidIcewind = 0x3976u;

        private struct WindState
        {
            public ulong EntityId;
            public Vector2 PosXZ;
            public Vector2 PrevPosXZ;
            public float FacingRad;
            public float LastMovedAtSec;
            public bool IsMoving;
            public bool SeenThisFrame;
        }

        private readonly WindState[] _winds = new WindState[MaxWinds];
        private int _count;

        public Ftb3FrigidTwisterComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < _count; i++)
                _winds[i].SeenThisFrame = false;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != OidIcewind || a.IsDead)
                    continue;

                var idx = -1;
                for (var j = 0; j < _count; j++)
                {
                    if (_winds[j].EntityId == a.EntityId)
                    {
                        idx = j;
                        break;
                    }
                }

                if (idx < 0)
                {
                    if (_count >= MaxWinds)
                        continue;
                    idx = _count++;
                    _winds[idx] = new WindState
                    {
                        EntityId = a.EntityId,
                        PosXZ = a.PosXZ,
                        PrevPosXZ = a.PosXZ,
                        FacingRad = a.FacingRad,
                        LastMovedAtSec = -10f,
                        IsMoving = false,
                        SeenThisFrame = true,
                    };
                }
                else
                {
                    var prev = _winds[idx].PosXZ;
                    var mov = a.PosXZ - prev;
                    _winds[idx].PrevPosXZ = prev;
                    _winds[idx].PosXZ = a.PosXZ;
                    _winds[idx].FacingRad = a.FacingRad;
                    if (mov.LengthSquared() > 1e-6f)
                        _winds[idx].LastMovedAtSec = world.NowSec;
                    _winds[idx].IsMoving = (world.NowSec - _winds[idx].LastMovedAtSec) < 0.25f;
                    _winds[idx].SeenThisFrame = true;
                }
            }

            var write = 0;
            for (var i = 0; i < _count; i++)
            {
                if (_winds[i].SeenThisFrame)
                    _winds[write++] = _winds[i];
            }
            _count = write;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var now = world.NowSec;
            var a15 = 15f * (MathF.PI / 180f);
            var a25 = 25f * (MathF.PI / 180f);
            var a35 = 35f * (MathF.PI / 180f);

            for (var i = 0; i < _count; i++)
            {
                ref readonly var w = ref _winds[i];
                var pos = w.PosXZ;
                var baseId = 0xF3030000u + (uint)(i * 8);

                // Temporary obstacle at current position (5f moving, 6f stationary)
                sink.SubmitHazard(HazardSpec.Circle(pos, w.IsMoving ? 5f : 6f, now, now + 10f, id: baseId, dangerWeight: 3f));

                if (!w.IsMoving)
                    continue;

                var rel = pos - Ftb34Ftb3Center;
                var radius = rel.Length();
                if (radius < 0.1f)
                    continue;

                var facingDir = MechanicsMath.DirectionFromFacing(w.FacingRad);
                var ccw = Vector2.Dot(Ftb34OrthoR(facingDir), rel) < 0f;
                var mult = ccw ? -1f : 1f;
                var theta0 = MechanicsMath.FacingFromDirection(rel);

                var p15 = Ftb34Ftb3Center + MechanicsMath.DirectionFromFacing(theta0 + mult * a15) * radius;
                var p25 = Ftb34Ftb3Center + MechanicsMath.DirectionFromFacing(theta0 + mult * a25) * radius;
                var p35 = Ftb34Ftb3Center + MechanicsMath.DirectionFromFacing(theta0 + mult * a35) * radius;

                sink.SubmitHazard(new HazardSpec
                {
                    Id = baseId + 1u,
                    Shape = HazardShape.Capsule,
                    OriginXZ = pos,
                    SecondaryXZ = p15,
                    Param1 = 5f,
                    StartSec = now,
                    EndSec = now + 1.1f,
                    DangerWeight = 2f,
                    TargetPartyMask = PartyBitMask.All8,
                });
                sink.SubmitHazard(new HazardSpec
                {
                    Id = baseId + 2u,
                    Shape = HazardShape.Capsule,
                    OriginXZ = p15,
                    SecondaryXZ = p25,
                    Param1 = 5f,
                    StartSec = now,
                    EndSec = now + 3f,
                    DangerWeight = 2f,
                    TargetPartyMask = PartyBitMask.All8,
                });
                sink.SubmitHazard(new HazardSpec
                {
                    Id = baseId + 3u,
                    Shape = HazardShape.Capsule,
                    OriginXZ = p25,
                    SecondaryXZ = p35,
                    Param1 = 5f,
                    StartSec = now,
                    EndSec = now + 6f,
                    DangerWeight = 2f,
                    TargetPartyMask = PartyBitMask.All8,
                });
            }
        }
    }

    private sealed class Ftb3ImitationBlizzardTowersComponent : EncounterComponent
    {
        private const int MaxTowers = 12;
        private const uint AidFrigidDive = 37819u;
        private const uint AidDraconiformMotion1 = 30694u;
        private const uint AidImitationBlizzardTower = 30229u;
        private const uint OidWaterPuddleTower = 0x1EBD54u;

        private readonly TowerSpec[] _towers = new TowerSpec[MaxTowers];
        private readonly Vector2[] _cachedPuddles = new Vector2[MaxTowers];
        private int _towerCount;
        private int _puddleCount;

        public int NumCasts;

        public Ftb3ImitationBlizzardTowersComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _towerCount = 0;
            _puddleCount = 0;
            NumCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidImitationBlizzardTower);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidWaterPuddleTower && _puddleCount < MaxTowers)
                _cachedPuddles[_puddleCount++] = actor.PosXZ;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidFrigidDive || _puddleCount == 0)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var dir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
            var act0 = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f) + 4.1f;
            var act1 = act0 + 4f;

            for (var i = _puddleCount - 1; i >= 0; i--)
            {
                var pos = _cachedPuddles[i];
                var inDive = Ftb34InRect(pos, origin, dir, 60f, 0f, 10f);
                var tower = new TowerSpec
                {
                    PosXZ = pos,
                    RadiusYalms = 4f,
                    MinSoakers = 4,
                    MaxSoakers = 8,
                    ResolveAtSec = inDive ? act0 : act1,
                };
                if (inDive)
                    InsertTowerFront(in tower);
                else
                    AddTowerBack(in tower);
            }
            _puddleCount = 0;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidImitationBlizzardTower)
            {
                NumCasts++;
                if (_towerCount > 0)
                {
                    for (var i = 1; i < _towerCount; i++)
                        _towers[i - 1] = _towers[i];
                    _towerCount--;
                }
            }
            else if (cast.ActionId == AidDraconiformMotion1 && _puddleCount > 0)
            {
                var act = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.8f) + 5.7f;
                for (var i = _puddleCount - 1; i >= 0; i--)
                {
                    AddTowerBack(new TowerSpec
                    {
                        PosXZ = _cachedPuddles[i],
                        RadiusYalms = 4f,
                        MinSoakers = 4,
                        MaxSoakers = 8,
                        ResolveAtSec = act,
                    });
                }
                _puddleCount = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            while (_towerCount > 0 && world.NowSec > _towers[0].ResolveAtSec + 1.5f)
            {
                for (var i = 1; i < _towerCount; i++)
                    _towers[i - 1] = _towers[i];
                _towerCount--;
            }

            // Refresh puddle positions if actor creation was missed
            if (_puddleCount == 0 && _towerCount == 0)
            {
                for (var i = 0; i < world.Actors.Length && _puddleCount < MaxTowers; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == OidWaterPuddleTower)
                        _cachedPuddles[_puddleCount++] = a.PosXZ;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_towerCount == 0)
                return;

            var deadline = _towers[0].ResolveAtSec + 1f;
            var activeCount = 0;
            while (activeCount < _towerCount && _towers[activeCount].ResolveAtSec < deadline)
                activeCount++;

            if (activeCount == 1)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = _towers[0].PosXZ,
                    RadiusYalms = 4f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 4f,
                    StartSec = world.NowSec,
                    EndSec = _towers[0].ResolveAtSec,
                    IsMandatory = true,
                });
                return;
            }

            var slotCount = Math.Min(activeCount, 8);
            var slots = default(SlotCandidateBuffer8);
            for (var i = 0; i < slotCount; i++)
            {
                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = _towers[i].PosXZ,
                    CoreRadiusYalms = 4f,
                    IsVitalSlot = true,
                };
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = 0xF3040001u,
                StageIndex = 0,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = (byte)slotCount,
                Slots = slots,
                ResolveAtSec = _towers[0].ResolveAtSec,
                AllowedPartyMask = PartyBitMask.All8,
            });
        }

        private void InsertTowerFront(in TowerSpec tower)
        {
            if (_towerCount >= MaxTowers)
                return;
            for (var i = _towerCount; i > 0; i--)
                _towers[i] = _towers[i - 1];
            _towers[0] = tower;
            _towerCount++;
        }

        private void AddTowerBack(in TowerSpec tower)
        {
            if (_towerCount >= MaxTowers)
                return;
            _towers[_towerCount++] = tower;
        }
    }

    private sealed class Ftb3BallOfIceComponent : EncounterComponent
    {
        private const int MaxBalls = 16;
        private const uint OidWaterPuddleCircle = 0x1EBD52u;
        private const uint OidWaterPuddleCross = 0x1EBD53u;
        private const uint OidWaterPuddleTower = 0x1EBD54u;
        private const uint AidBallOfIce = 42773u;
        private const uint AidBallOfIceTower = 42774u;

        private struct IceBall
        {
            public Vector2 PosXZ;
            public float Radius;
            public float StartSec;
            public float EndSec;
        }

        private readonly IceBall[] _balls = new IceBall[MaxBalls];
        private int _count;

        public Ftb3BallOfIceComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBallOfIce);
            sink.RegisterOwnedActionId(AidBallOfIceTower);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            var radius = actor.DataId switch
            {
                OidWaterPuddleCircle or OidWaterPuddleCross => 8f,
                OidWaterPuddleTower => 4f,
                _ => 0f,
            };
            if (radius <= 0f || _count >= MaxBalls)
                return;

            _balls[_count++] = new IceBall
            {
                PosXZ = actor.PosXZ,
                Radius = radius,
                StartSec = nowSec,
                EndSec = nowSec + 12.6f,
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidBallOfIce or AidBallOfIceTower))
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_balls[i].PosXZ, pos) <= 1f)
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
                if (world.NowSec > _balls[i].StartSec + 30f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var b = ref _balls[i];
                sink.SubmitHazard(HazardSpec.Circle(
                    b.PosXZ,
                    b.Radius,
                    b.StartSec,
                    MathF.Max(b.EndSec, world.NowSec + 0.5f),
                    id: 0xF3050000u + (uint)i,
                    actionId: AidBallOfIce));
            }
        }

        private void RemoveAt(int idx)
        {
            for (var i = idx + 1; i < _count; i++)
                _balls[i - 1] = _balls[i];
            _count--;
        }
    }

    private sealed class Ftb3IceSpritePriorityComponent : EncounterComponent
    {
        private const uint OidIceSprite = 0x39C2u;
        private const uint SidInvincibility = 4410u;

        public Ftb3IceSpritePriorityComponent(EncounterModule module) : base(module) { }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != OidIceSprite || a.IsDead || !a.IsTargetable || !a.IsHostile)
                    continue;

                if (world.HasStatus(a.EntityId, SidInvincibility))
                    continue;

                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = a.EntityId,
                    DataId = a.DataId,
                    Kind = PriorityTargetKind.FocusAdd,
                    Priority = 15,
                    ReasonCode = "ice_sprite",
                });
            }
        }
    }

    private sealed class Ftb3DamageUpHintComponent : EncounterComponent
    {
        private const uint AidFrozenHeart = 37823u;
        private bool _active;
        private ulong _casterId;
        private float _endSec;

        public Ftb3DamageUpHintComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _casterId = 0UL;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFrozenHeart);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidFrozenHeart)
            {
                _active = true;
                _casterId = caster.EntityId;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidFrozenHeart)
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
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Raidwide,
                SourceEntityId = _casterId,
                ActionOrStatusId = AidFrozenHeart,
                TriggerAtSec = _endSec,
                Severity = 5,
                HintCode = "add_enrage",
            });
        }
    }

    private sealed class Ftb3LifelessLegacyComponent : EncounterComponent
    {
        private const uint AidLifelessLegacyVisual = 30616u;
        private const uint AidLifelessLegacy = 37818u;

        private bool _active;
        private float _endSec;

        public Ftb3LifelessLegacyComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLifelessLegacyVisual);
            sink.RegisterOwnedActionId(AidLifelessLegacy);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidLifelessLegacyVisual)
            {
                _active = true;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 36.6f) + 1.8f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidLifelessLegacy)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || (_endSec - world.NowSec) >= 6f)
                return;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Raidwide,
                ActionOrStatusId = AidLifelessLegacy,
                TriggerAtSec = _endSec,
                Severity = 4,
                HintCode = "raidwide",
            });
        }
    }

    private sealed class Ftb3PhaseTrackerComponent : EncounterComponent
    {
        private const uint AidImitationStar = 40652u;
        private const uint AidImitationRain = 30615u;
        private const uint AidWitheringEternity = 30419u;
        private const uint AidWickedWater = 30695u;
        private const uint AidLifelessLegacy = 37818u;

        private readonly Ftb3DraconiformMotionBaitComponent? _bait;
        private readonly Ftb3ImitationBlizzardComponent? _blizzard;
        private readonly Ftb3ImitationBlizzardTowersComponent? _towers;

        private int _starCount;
        private int _rainCount;
        private bool _postLifeless;
        private bool _rain5SecondArmed;

        public Ftb3PhaseTrackerComponent(
            EncounterModule module,
            Ftb3DraconiformMotionBaitComponent? bait,
            Ftb3ImitationBlizzardComponent? blizzard,
            Ftb3ImitationBlizzardTowersComponent? towers)
            : base(module)
        {
            _bait = bait;
            _blizzard = blizzard;
            _towers = towers;
        }

        public override void Reset()
        {
            _starCount = 0;
            _rainCount = 0;
            _postLifeless = false;
            _rain5SecondArmed = false;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidImitationStar)
            {
                _starCount++;
                if (_starCount == 1)
                    _bait?.Arm(nowSec + 8.6f);
            }
            else if (cast.ActionId == AidLifelessLegacy)
            {
                _postLifeless = true;
                _blizzard?.ResetForNextRain(false);
            }
            else if (cast.ActionId == AidImitationRain)
            {
                _rainCount++;
                if (!_postLifeless)
                {
                    if (_rainCount == 1)
                    {
                        _blizzard?.ResetForNextRain(false);
                        _bait?.Arm(nowSec + 11.2f);
                    }
                    else if (_rainCount == 2)
                    {
                        _blizzard?.ResetForNextRain(false);
                        _bait?.Arm(nowSec + 9.8f);
                    }
                    else
                    {
                        _blizzard?.ResetForNextRain(false);
                    }
                }
                else
                {
                    _blizzard?.ResetForNextRain(true);
                    if (!_rain5SecondArmed)
                    {
                        _rain5SecondArmed = true;
                        _bait?.Arm(nowSec + 9.7f);
                    }
                    else
                    {
                        _bait?.Arm(nowSec + 3.8f);
                    }
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWitheringEternity)
                _blizzard?.ResetForNextRain(false);
            else if (cast.ActionId == AidWickedWater)
                _blizzard?.ResetForNextRain(false);
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWickedWater)
                _bait?.Arm(nowSec + 2.7f + 11f);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_blizzard is null || _towers is null)
                return;

            // In ImitationRain5, hide blizzard AOEs between cast 2 and 6 towers, then re-show.
            if (_blizzard.IsRain4 && _blizzard.NumCasts == 2 && _towers.NumCasts < 6)
                _blizzard.Show = false;
            else if (_blizzard.IsRain4 && _towers.NumCasts >= 6 && _blizzard.NumCasts < 4)
                _blizzard.Show = true;
        }
    }

    // --------------------------- FTB4: Magitaur ---------------------------

    private sealed class FTB4MagitaurModule : EncounterModule
    {
        private Ftb4RuneAxeComponent? _runeAxe;
        private Ftb4HolyLanceComponent? _holyLance;
        private Ftb4CriticalAxeLanceBlowComponent? _critBlow;

        public FTB4MagitaurModule()
            : base(Ftb34BuildFtb4Bounds())
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Dawntrail/Foray/ForkedTowerBlood/FTB4Magitaur/FTB4Magitaur.cs
            ActivatePersistentComponent(new Ftb4UnsealComponent(this));
            ActivatePersistentComponent(new Ftb4AssassinsDaggerComponent(this));
            ActivatePersistentComponent(new Ftb4ForkedFuryComponent(this));
            ActivatePersistentComponent(new Ftb4AuraBurstHolyComponent(this));
            ActivatePersistentComponent(new Ftb4ArcaneReactionComponent(this));
            ActivatePersistentComponent(new Ftb4ArcaneRecoilComponent(this));
            _critBlow = ActivatePersistentComponent(new Ftb4CriticalAxeLanceBlowComponent(this));
            ActivatePersistentComponent(new Ftb4SagesStaffComponent(this));
            _runeAxe = ActivatePersistentComponent(new Ftb4RuneAxeComponent(this));
            _holyLance = ActivatePersistentComponent(new Ftb4HolyLanceComponent(this));
            ActivatePersistentComponent(new Ftb4PhaseTrackerComponent(this, _runeAxe, _holyLance, _critBlow));

            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 39911u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class Ftb4UnsealComponent : EncounterComponent
    {
        private const uint AidUnseal1 = 41538u; // lance, far
        private const uint AidUnseal2 = 41537u; // axe, close
        private const uint AidAttack1 = 41542u;
        private const uint AidAttack2 = 41540u;
        private const uint AidForkedFury = 41574u;
        private const uint SidUnsealed = 4339u; // extra 0x353 = axe(close), 0x354 = lance(far)

        private readonly EncounterActor[] _players = new EncounterActor[64];
        private readonly ulong[] _targetIds = new ulong[6];
        private int _targetCount;
        private bool? _isClose;
        private float _activationSec;
        private int _numCasts;

        public Ftb4UnsealComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _targetCount = 0;
            _isClose = null;
            _activationSec = 0f;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAttack1);
            sink.RegisterOwnedActionId(AidAttack2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidUnseal1 or AidUnseal2)
            {
                _isClose = cast.ActionId == AidUnseal2;
                _activationSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 8f;
                _numCasts = 0;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_isClose.HasValue && cast.ActionId == AidForkedFury)
            {
                _activationSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 0.5f) + 6.2f;
                _numCasts = 0;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidAttack1 or AidAttack2)
            {
                _numCasts++;
                if (_numCasts >= 18)
                {
                    _isClose = null;
                    _targetCount = 0;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_isClose.HasValue && _activationSec > 0f && world.HasPrimaryBoss)
            {
                if (world.TryGetStatus(world.PrimaryBoss.EntityId, SidUnsealed, out var st))
                    _isClose = st.ExtraParam == 0x353;
            }

            if (!_isClose.HasValue)
                return;

            if (world.NowSec > _activationSec + 10f)
            {
                _isClose = null;
                _targetCount = 0;
                return;
            }

            var close = _isClose.Value;
            var bossPos = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : Ftb34Ftb4Center;
            var pCount = Ftb34CollectAlivePlayers(in world, _players);
            _targetCount = 0;

            for (var sq = 0; sq < 3; sq++)
            {
                var best0Idx = -1;
                var best1Idx = -1;
                var best0Dist = close ? float.MaxValue : float.MinValue;
                var best1Dist = close ? float.MaxValue : float.MinValue;

                for (var i = 0; i < pCount; i++)
                {
                    if (!Ftb34InSquare(_players[i].PosXZ, Ftb34Ftb4SquarePositions[sq], 10f, Ftb34Ftb4SquareDirs[sq]))
                        continue;

                    var d = Vector2.DistanceSquared(_players[i].PosXZ, bossPos);
                    var better0 = close ? d < best0Dist : d > best0Dist;
                    var better1 = close ? d < best1Dist : d > best1Dist;
                    if (better0)
                    {
                        best1Idx = best0Idx;
                        best1Dist = best0Dist;
                        best0Idx = i;
                        best0Dist = d;
                    }
                    else if (better1)
                    {
                        best1Idx = i;
                        best1Dist = d;
                    }
                }

                if (best0Idx >= 0 && _targetCount < 6)
                    _targetIds[_targetCount++] = _players[best0Idx].EntityId;
                if (best1Idx >= 0 && _targetCount < 6)
                    _targetIds[_targetCount++] = _players[best1Idx].EntityId;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_isClose.HasValue)
                return;

            var close = _isClose.Value;
            var safeSqPoint = Ftb34NearestPointInSquares(world.Player.PosXZ, 1.5f);
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = safeSqPoint,
                RadiusYalms = 2f,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 3f,
                StartSec = world.NowSec,
                EndSec = MathF.Max(_activationSec, world.NowSec + 0.5f),
                IsMandatory = true,
            });

            if (_targetCount == 0)
                return;

            var targetSpan = _targetIds.AsSpan(0, _targetCount);
            var mask = Ftb34BuildTargetMask(in world, targetSpan);
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.TankBuster,
                TargetEntityId = Ftb34PickHintTarget(in world, targetSpan),
                TargetPartyMask = mask,
                ActionOrStatusId = close ? AidAttack2 : AidAttack1,
                TriggerAtSec = _activationSec,
                Severity = 4,
                HintCode = close ? "unseal_close" : "unseal_far",
            });
        }
    }

    private sealed class Ftb4AssassinsDaggerComponent : EncounterComponent
    {
        private const int MaxAoes = 18;
        private const uint AidFirst = 41569u;
        private const uint AidRepeat = 41570u;
        private const uint AidLast = 41571u;

        private struct DaggerAoe
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public float StartSec;
            public float EndSec;
        }

        private readonly DaggerAoe[] _aoes = new DaggerAoe[MaxAoes];
        private int _count;
        private int _numCasts;

        public Ftb4AssassinsDaggerComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFirst);
            sink.RegisterOwnedActionId(AidRepeat);
            sink.RegisterOwnedActionId(AidLast);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidFirst)
                return;

            var target = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var dir = target - caster.PosXZ;
            var len = dir.Length();
            if (len < 0.1f)
                return;

            var angle = MechanicsMath.FacingFromDirection(dir);
            var step = -50f * (MathF.PI / 180f);
            var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;

            for (var i = 0; i < 6 && _count < MaxAoes; i++)
            {
                var end = act + i * 3.9f;
                _aoes[_count++] = new DaggerAoe
                {
                    OriginXZ = caster.PosXZ,
                    FacingRad = angle + i * step,
                    Length = len,
                    StartSec = end - 5f,
                    EndSec = end,
                };
            }

            if (_count == MaxAoes)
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

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidFirst or AidRepeat or AidLast))
                return;

            _numCasts++;
            if (_numCasts % 6 == 0 && _count >= 3)
            {
                for (var i = 3; i < _count; i++)
                    _aoes[i - 3] = _aoes[i];
                _count -= 3;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var max = _count > 6 ? 6 : _count;
            for (var i = 0; i < max; i++)
            {
                ref readonly var a = ref _aoes[i];
                var weight = (_count > 3 && i < 3) ? 2f : 1f;
                sink.SubmitHazard(HazardSpec.Rect(
                    a.OriginXZ,
                    a.FacingRad,
                    a.Length,
                    3f,
                    MathF.Max(world.NowSec, a.StartSec),
                    MathF.Max(a.EndSec, world.NowSec + 0.1f),
                    id: 0xF4010000u + (uint)i,
                    dangerWeight: weight,
                    actionId: AidFirst));
            }
        }
    }

    private sealed class Ftb4ForkedFuryComponent : EncounterComponent
    {
        private const uint AidForkedFuryVisual = 41573u;
        private const uint AidForkedFury = 41574u;

        private readonly EncounterActor[] _players = new EncounterActor[64];
        private readonly ulong[] _targetIds = new ulong[6];
        private int _targetCount;
        private bool _active;
        private float _activationSec;
        private int _numCasts;

        public Ftb4ForkedFuryComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _targetCount = 0;
            _active = false;
            _activationSec = 0f;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidForkedFury);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidForkedFuryVisual)
            {
                _active = true;
                _activationSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.6f;
                _numCasts = 0;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidForkedFury)
            {
                _numCasts++;
                if (_numCasts >= 6)
                {
                    _active = false;
                    _targetCount = 0;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;

            if (world.NowSec > _activationSec + 2.5f)
            {
                _active = false;
                _targetCount = 0;
                return;
            }

            var bossPos = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : Ftb34Ftb4Center;
            var pCount = Ftb34CollectAlivePlayers(in world, _players);
            _targetCount = 0;

            for (var sq = 0; sq < 3; sq++)
            {
                var minIdx = -1;
                var maxIdx = -1;
                var minDist = float.MaxValue;
                var maxDist = float.MinValue;

                for (var i = 0; i < pCount; i++)
                {
                    if (!Ftb34InSquare(_players[i].PosXZ, Ftb34Ftb4SquarePositions[sq], 10f, Ftb34Ftb4SquareDirs[sq]))
                        continue;

                    var d = Vector2.DistanceSquared(_players[i].PosXZ, bossPos);
                    if (d < minDist)
                    {
                        minDist = d;
                        minIdx = i;
                    }
                    if (d > maxDist)
                    {
                        maxDist = d;
                        maxIdx = i;
                    }
                }

                if (minIdx >= 0 && _targetCount < 6)
                    _targetIds[_targetCount++] = _players[minIdx].EntityId;
                if (maxIdx >= 0 && maxIdx != minIdx && _targetCount < 6)
                    _targetIds[_targetCount++] = _players[maxIdx].EntityId;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var safePt = Ftb34NearestPointInSquares(world.Player.PosXZ, 1.5f);
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = safePt,
                RadiusYalms = 2f,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 3f,
                StartSec = world.NowSec,
                EndSec = MathF.Max(_activationSec, world.NowSec + 0.5f),
                IsMandatory = true,
            });

            if (_targetCount == 0)
                return;

            var targetSpan = _targetIds.AsSpan(0, _targetCount);
            var mask = Ftb34BuildTargetMask(in world, targetSpan);
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.TankBuster,
                TargetEntityId = Ftb34PickHintTarget(in world, targetSpan),
                TargetPartyMask = mask,
                ActionOrStatusId = AidForkedFury,
                TriggerAtSec = _activationSec,
                Severity = 4,
                HintCode = "forked_fury",
            });
        }
    }

    private sealed class Ftb4AuraBurstHolyComponent : EncounterComponent
    {
        private const uint AidHolyVisual = 41563u;
        private const uint AidAuraBurstVisual = 41562u;
        private const uint AidHoly = 39910u;
        private const uint AidAuraBurst = 39909u;
        private const uint OidLanceConduit = 0x46EBu;
        private const uint OidAxeConduit = 0x46ECu;

        private bool? _isHoly;
        private float _raidwideEndSec;

        public Ftb4AuraBurstHolyComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _isHoly = null;
            _raidwideEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHoly);
            sink.RegisterOwnedActionId(AidAuraBurst);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidHolyVisual or AidAuraBurstVisual)
            {
                _isHoly = cast.ActionId == AidHolyVisual;
                _raidwideEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 20f) + 1f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidHoly or AidAuraBurst)
            {
                _isHoly = null;
                _raidwideEndSec = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_isHoly.HasValue)
                return;

            var holy = _isHoly.Value;
            var targetOid = holy ? OidLanceConduit : OidAxeConduit;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != targetOid || a.IsDead || !a.IsTargetable)
                    continue;

                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = a.EntityId,
                    DataId = a.DataId,
                    Kind = a.CurrentHp > 1u ? PriorityTargetKind.FocusAdd : PriorityTargetKind.Forbidden,
                    Priority = a.CurrentHp > 1u ? 15 : 100,
                    ReasonCode = a.CurrentHp > 1u ? "conduit_priority" : "conduit_done",
                });
            }

            if (_raidwideEndSec > 0f && (_raidwideEndSec - world.NowSec) < 6f)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = holy ? AidHoly : AidAuraBurst,
                    TriggerAtSec = _raidwideEndSec,
                    Severity = 4,
                    HintCode = "raidwide",
                });
            }
        }
    }

    private sealed class Ftb4ArcaneReactionComponent : EncounterComponent
    {
        private const uint OidUniversalConduit = 0x46F9u;
        private const uint AidArcaneReaction = 41565u;
        private const uint SidPhantomBerserker = 4359u;

        private readonly EncounterActor[] _players = new EncounterActor[64];
        private ulong _conduitId;
        private Vector2 _conduitPos;
        private ulong _baitTargetId;
        private float _facingRad;
        private bool _hasBait;

        public Ftb4ArcaneReactionComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _conduitId = 0UL;
            _baitTargetId = 0UL;
            _hasBait = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidArcaneReaction);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidUniversalConduit)
                _conduitId = actor.EntityId;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidArcaneReaction)
            {
                _conduitId = 0UL;
                _baitTargetId = 0UL;
                _hasBait = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            _hasBait = false;
            if (_conduitId == 0UL)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    if (world.Actors[i].DataId == OidUniversalConduit && !world.Actors[i].IsDead)
                    {
                        _conduitId = world.Actors[i].EntityId;
                        break;
                    }
                }
            }
            if (_conduitId == 0UL || !world.TryFindActor(_conduitId, out var conduit))
                return;

            _conduitPos = conduit.PosXZ;
            var pCount = Ftb34CollectAlivePlayers(in world, _players);
            var minDistSq = float.MaxValue;
            var bestIdx = -1;
            for (var i = 0; i < pCount; i++)
            {
                var d = Vector2.DistanceSquared(_players[i].PosXZ, _conduitPos);
                if (d < minDistSq)
                {
                    minDistSq = d;
                    bestIdx = i;
                }
            }

            if (bestIdx >= 0)
            {
                _baitTargetId = _players[bestIdx].EntityId;
                _facingRad = MechanicsMath.FacingBetween(_conduitPos, _players[bestIdx].PosXZ);
                _hasBait = true;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_hasBait)
                return;

            var isSelf = _baitTargetId == world.Player.EntityId;
            var certainty = isSelf ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic;
            sink.SubmitHazard(HazardSpec.Rect(
                _conduitPos,
                _facingRad,
                55f,
                3f,
                world.NowSec,
                world.NowSec + 5f,
                certainty: certainty,
                ownerEntityId: _baitTargetId,
                id: 0xF4020001u,
                actionId: AidArcaneReaction));

            var isBerserker = world.HasStatus(world.Player.EntityId, SidPhantomBerserker);
            var targetIsBerserker = world.HasStatus(_baitTargetId, SidPhantomBerserker);
            if (!isBerserker && isSelf)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StayOutside,
                    TargetXZ = _conduitPos,
                    RadiusYalms = 10f,
                    TargetPartyMask = Ftb34PlayerMask(in world),
                    Weight = 3f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 3f,
                });
            }
            else if (isBerserker && !isSelf && !targetIsBerserker)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = _conduitPos,
                    RadiusYalms = 2f,
                    TargetPartyMask = Ftb34PlayerMask(in world),
                    Weight = 4f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 3f,
                    IsMandatory = true,
                });
            }
        }
    }

    private sealed class Ftb4ArcaneRecoilComponent : EncounterComponent
    {
        private const int MaxConduits = 6;
        private const int MaxTargets = 12;
        private const uint AidHolyVisual = 41563u;
        private const uint AidAuraBurstVisual = 41562u;
        private const uint AidHoly = 39910u;
        private const uint AidAuraBurst = 39909u;
        private const uint AidArcaneRecoil = 41564u;
        private const uint OidLanceConduit = 0x46EBu;
        private const uint OidAxeConduit = 0x46ECu;

        private readonly EncounterActor[] _players = new EncounterActor[64];
        private readonly ulong[] _conduitIds = new ulong[MaxConduits];
        private readonly Vector2[] _conduitPos = new Vector2[MaxConduits];
        private readonly ulong[] _targetIds = new ulong[MaxTargets];
        private readonly bool[] _targetIsTank = new bool[MaxTargets];
        private int _conduitCount;
        private int _targetCount;
        private bool? _isHoly;

        public Ftb4ArcaneRecoilComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _conduitCount = 0;
            _targetCount = 0;
            _isHoly = null;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidArcaneRecoil);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidHolyVisual or AidAuraBurstVisual)
            {
                _isHoly = cast.ActionId == AidHolyVisual;
                _conduitCount = 0;
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (!_isHoly.HasValue)
                return;
            var expectedOid = _isHoly.Value ? OidLanceConduit : OidAxeConduit;
            if (actor.DataId != expectedOid)
                return;
            AddConduitIfMissing(actor.EntityId, actor.PosXZ);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidArcaneRecoil)
            {
                for (var i = 0; i < _conduitCount; i++)
                {
                    if (Vector2.DistanceSquared(_conduitPos[i], caster.PosXZ) <= 1f)
                    {
                        for (var j = i + 1; j < _conduitCount; j++)
                        {
                            _conduitIds[j - 1] = _conduitIds[j];
                            _conduitPos[j - 1] = _conduitPos[j];
                        }
                        _conduitCount--;
                        return;
                    }
                }
            }
            else if (cast.ActionId is AidHoly or AidAuraBurst)
            {
                Reset();
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            _targetCount = 0;
            if (!_isHoly.HasValue)
                return;

            var expectedOid = _isHoly.Value ? OidLanceConduit : OidAxeConduit;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == expectedOid && !a.IsDead)
                    AddConduitIfMissing(a.EntityId, a.PosXZ);
            }

            if (_conduitCount == 0)
                return;

            var pCount = Ftb34CollectAlivePlayers(in world, _players);
            for (var c = 0; c < _conduitCount; c++)
            {
                if (world.TryFindActor(_conduitIds[c], out var cActor))
                    _conduitPos[c] = cActor.PosXZ;

                var best0 = -1;
                var best1 = -1;
                var d0 = float.MaxValue;
                var d1 = float.MaxValue;

                for (var p = 0; p < pCount; p++)
                {
                    var d = Vector2.DistanceSquared(_players[p].PosXZ, _conduitPos[c]);
                    if (d < d0)
                    {
                        best1 = best0;
                        d1 = d0;
                        best0 = p;
                        d0 = d;
                    }
                    else if (d < d1)
                    {
                        best1 = p;
                        d1 = d;
                    }
                }

                if (best0 >= 0 && _targetCount < MaxTargets)
                {
                    _targetIds[_targetCount] = _players[best0].EntityId;
                    _targetIsTank[_targetCount] = _players[best0].Role == JobRole.Tank;
                    _targetCount++;
                }
                if (best1 >= 0 && _targetCount < MaxTargets)
                {
                    _targetIds[_targetCount] = _players[best1].EntityId;
                    _targetIsTank[_targetCount] = _players[best1].Role == JobRole.Tank;
                    _targetCount++;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_targetCount == 0)
                return;

            var targetSpan = _targetIds.AsSpan(0, _targetCount);
            var mask = Ftb34BuildTargetMask(in world, targetSpan);
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.TankBuster,
                TargetEntityId = Ftb34PickHintTarget(in world, targetSpan),
                TargetPartyMask = mask,
                ActionOrStatusId = AidArcaneRecoil,
                TriggerAtSec = world.NowSec + 1f,
                Severity = 4,
                HintCode = "arcane_recoil",
            });

            var selfIsTarget = false;
            var anyNonTankTarget = false;
            for (var i = 0; i < _targetCount; i++)
            {
                if (_targetIds[i] == world.Player.EntityId)
                    selfIsTarget = true;
                else if (!_targetIsTank[i])
                    anyNonTankTarget = true;
            }

            if (world.Player.Role == JobRole.Tank && !selfIsTarget && anyNonTankTarget && _conduitCount > 0)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = _conduitPos[0],
                    RadiusYalms = 2f,
                    TargetPartyMask = Ftb34PlayerMask(in world),
                    Weight = 3f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 2f,
                });
            }
        }

        private void AddConduitIfMissing(ulong entityId, Vector2 pos)
        {
            for (var i = 0; i < _conduitCount; i++)
            {
                if (_conduitIds[i] == entityId)
                    return;
            }
            if (_conduitCount < MaxConduits)
            {
                _conduitIds[_conduitCount] = entityId;
                _conduitPos[_conduitCount] = pos;
                _conduitCount++;
            }
        }
    }

    private sealed class Ftb4CriticalAxeLanceBlowComponent : EncounterComponent
    {
        private const uint AidLanceVisual = 41547u;
        private const uint AidLanceDonut = 41550u;
        private const uint AidLanceRect = 41549u;
        private const uint AidAxeVisual = 41543u;
        private const uint AidAxe1 = 41545u;
        private const uint AidAxe2 = 41544u;

        private bool _active;
        private bool _isLance;
        private Vector2 _originXZ;
        private float _endSec;

        public int NumCasts;

        public Ftb4CriticalAxeLanceBlowComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _isLance = false;
            _endSec = 0f;
            NumCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLanceDonut);
            sink.RegisterOwnedActionId(AidLanceRect);
            sink.RegisterOwnedActionId(AidAxe1);
            sink.RegisterOwnedActionId(AidAxe2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidLanceVisual or AidAxeVisual)
            {
                _active = true;
                _isLance = cast.ActionId == AidLanceVisual;
                _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.4f) + 1.2f;
                NumCasts = 0;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidLanceDonut or AidLanceRect or AidAxe1 or AidAxe2)
            {
                NumCasts++;
                if ((_isLance && NumCasts >= 4) || (!_isLance && NumCasts >= 2))
                    _active = false;
            }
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

            var start = world.NowSec;
            var end = MathF.Max(_endSec, start + 0.2f);
            if (_isLance)
            {
                sink.SubmitHazard(HazardSpec.Donut(_originXZ, 10f, 32f, start, end, id: 0xF4030001u, dangerWeight: 2f, actionId: AidLanceDonut));
                for (var i = 0; i < 3; i++)
                {
                    sink.SubmitHazard(HazardSpec.Rect(
                        Ftb34Ftb4SquarePositions[i],
                        Ftb34Ftb4SquareAngles[i],
                        10f,
                        10f,
                        start,
                        end,
                        backLengthYalms: 10f,
                        id: 0xF4030002u + (uint)i,
                        dangerWeight: 2f,
                        actionId: AidLanceRect));
                }
            }
            else
            {
                sink.SubmitHazard(HazardSpec.Circle(_originXZ, 20f, start, end, id: 0xF4030010u, dangerWeight: 2f, actionId: AidAxe1));
                var safeCorner = Ftb34NearestOuterSquareCorner(world.Player.PosXZ, _originXZ, 20.5f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = safeCorner,
                    RadiusYalms = 2f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 4f,
                    StartSec = start,
                    EndSec = end,
                    IsMandatory = true,
                });
            }
        }
    }

    private sealed class Ftb4SagesStaffComponent : EncounterComponent
    {
        private const int MaxStaves = 6;
        private const uint OidSagesStaff = 0x46E5u;
        private const uint AidManaExpulsion = 41567u;
        private const ushort TimelineShowStaff = 0x11D4;

        private struct StaffBait
        {
            public ulong StaffId;
            public Vector2 StaffPosXZ;
            public ulong TargetId;
            public Vector2 TargetPosXZ;
            public float EndSec;
        }

        private readonly EncounterActor[] _players = new EncounterActor[64];
        private readonly StaffBait[] _baits = new StaffBait[MaxStaves];
        private int _count;

        public Ftb4SagesStaffComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidManaExpulsion);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (timelineId == TimelineShowStaff && actor.DataId == OidSagesStaff && _count < MaxStaves)
            {
                _baits[_count++] = new StaffBait
                {
                    StaffId = actor.EntityId,
                    StaffPosXZ = actor.PosXZ,
                    EndSec = nowSec + 11.4f,
                };
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidManaExpulsion)
                return;

            for (var i = 0; i < _count; i++)
            {
                if (_baits[i].StaffId == caster.EntityId || Vector2.DistanceSquared(_baits[i].StaffPosXZ, caster.PosXZ) <= 1f)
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
                if (world.NowSec > _baits[i].EndSec + 1f)
                    RemoveAt(i);
            }

            if (_count == 0)
                return;

            var pCount = Ftb34CollectAlivePlayers(in world, _players);
            for (var i = 0; i < _count; i++)
            {
                if (world.TryFindActor(_baits[i].StaffId, out var staff))
                    _baits[i].StaffPosXZ = staff.PosXZ;

                var bestIdx = -1;
                var bestDist = float.MaxValue;
                for (var p = 0; p < pCount; p++)
                {
                    var d = Vector2.DistanceSquared(_players[p].PosXZ, _baits[i].StaffPosXZ);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestIdx = p;
                    }
                }
                if (bestIdx >= 0)
                {
                    _baits[i].TargetId = _players[bestIdx].EntityId;
                    _baits[i].TargetPosXZ = _players[bestIdx].PosXZ;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var bestIdx = -1;
            var bestDist = float.MaxValue;
            for (var i = 0; i < _count; i++)
            {
                if (_baits[i].TargetId == 0UL)
                    continue;
                var d = Vector2.DistanceSquared(world.Player.PosXZ, _baits[i].TargetPosXZ);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0)
                return;

            ref readonly var b = ref _baits[bestIdx];
            if (b.TargetId == world.Player.EntityId)
                return;
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.LineStack,
                OriginXZ = b.StaffPosXZ,
                TargetXZ = b.TargetPosXZ,
                RadiusYalms = 2f,
                LengthYalms = 40f,
                MinAlongYalms = 1.5f,
                TargetEntityId = b.TargetId,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 2.5f,
                StartSec = world.NowSec,
                EndSec = MathF.Max(b.EndSec, world.NowSec + 0.5f),
            });
        }

        private void RemoveAt(int idx)
        {
            for (var i = idx + 1; i < _count; i++)
                _baits[i - 1] = _baits[i];
            _count--;
        }
    }

    private sealed class Ftb4RuneAxeComponent : EncounterComponent
    {
        private const int MaxEntries = 32;
        private const uint AidRuneAxe = 41551u;
        private const uint AidBigSpread = 41553u;
        private const uint AidSmallSpread = 41552u;
        private const uint SidBig = 4337u;
        private const uint SidSmall = 4336u;

        private struct RuneEntry
        {
            public ulong EntityId;
            public int Order;
            public float ExpireSec;
        }

        private readonly RuneEntry[] _big = new RuneEntry[MaxEntries];
        private readonly RuneEntry[] _small = new RuneEntry[MaxEntries];
        private int _bigCount;
        private int _smallCount;
        private bool _prepare;
        private float _prepareEndSec;
        private int _currentOrder;
        private bool _hidForCritBlow;

        public bool Show = true;
        public int NumCasts;

        public Ftb4RuneAxeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _bigCount = 0;
            _smallCount = 0;
            _prepare = false;
            _prepareEndSec = 0f;
            _currentOrder = 0;
            _hidForCritBlow = false;
            Show = true;
            NumCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBigSpread);
            sink.RegisterOwnedActionId(AidSmallSpread);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidRuneAxe)
            {
                _prepare = true;
                _prepareEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                _currentOrder = 0;
                _hidForCritBlow = false;
                NumCasts = 0;
                Show = true;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId is not (SidBig or SidSmall))
                return;

            _prepare = false;
            var order = status.RemainingSec < 10f ? 0 : status.RemainingSec < 15f ? 1 : 2;
            var expire = nowSec + status.RemainingSec;
            if (status.StatusId == SidBig)
                AddOrUpdate(_big, ref _bigCount, actor.EntityId, order, expire);
            else
                AddOrUpdate(_small, ref _smallCount, actor.EntityId, order, expire);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidBig)
                Remove(_big, ref _bigCount, actor.EntityId);
            else if (status.StatusId == SidSmall)
                Remove(_small, ref _smallCount, actor.EntityId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidBigSpread or AidSmallSpread)
            {
                NumCasts++;
                var cur = 3;
                for (var i = 0; i < _smallCount; i++)
                    if (_small[i].Order < cur) cur = _small[i].Order;
                for (var i = 0; i < _bigCount; i++)
                    if (_big[i].Order < cur) cur = _big[i].Order;
                _currentOrder = cur;
                if (NumCasts > 2 && !_hidForCritBlow)
                {
                    _hidForCritBlow = true;
                    Show = false;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _bigCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _big[i].ExpireSec + 1f)
                    RemoveAt(_big, ref _bigCount, i);
            }
            for (var i = _smallCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _small[i].ExpireSec + 1f)
                    RemoveAt(_small, ref _smallCount, i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!Show)
                return;

            if (_prepare)
            {
                var safe = Ftb34NearestPointInSquares(world.Player.PosXZ, 1.5f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = safe,
                    RadiusYalms = 2f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 3.5f,
                    StartSec = world.NowSec,
                    EndSec = MathF.Max(_prepareEndSec, world.NowSec + 0.5f),
                    IsMandatory = true,
                });
                return;
            }

            if (_bigCount == 0 && _smallCount == 0)
                return;

            var selfId = world.Player.EntityId;
            var selfOrder = -1;
            var selfIsSmall = false;
            var selfIsBig = false;
            var selfExpire = world.NowSec + 5f;

            for (var i = 0; i < _smallCount; i++)
            {
                if (_small[i].EntityId == selfId)
                {
                    selfIsSmall = true;
                    selfOrder = _small[i].Order;
                    selfExpire = _small[i].ExpireSec;
                    break;
                }
            }
            if (!selfIsSmall)
            {
                for (var i = 0; i < _bigCount; i++)
                {
                    if (_big[i].EntityId == selfId)
                    {
                        selfIsBig = true;
                        selfOrder = _big[i].Order;
                        selfExpire = _big[i].ExpireSec;
                        break;
                    }
                }
            }

            if (selfIsBig && selfOrder == _currentOrder)
            {
                var farSpot = Ftb34NearestPointOutsideSquaresOffset(world.Player.PosXZ, 11f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = farSpot,
                    RadiusYalms = 2f,
                    TargetPartyMask = Ftb34PlayerMask(in world),
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = MathF.Max(selfExpire, world.NowSec + 0.5f),
                    IsMandatory = true,
                });
            }
            else if (selfIsSmall && selfOrder == _currentOrder)
            {
                var sqSpot = Ftb34NearestPointInSquares(world.Player.PosXZ, 4f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = sqSpot,
                    RadiusYalms = 2f,
                    TargetPartyMask = Ftb34PlayerMask(in world),
                    Weight = 4f,
                    StartSec = world.NowSec,
                    EndSec = MathF.Max(selfExpire, world.NowSec + 0.5f),
                    IsMandatory = true,
                });

                for (var i = 0; i < _smallCount; i++)
                {
                    if (_small[i].Order != selfOrder || _small[i].EntityId == selfId)
                        continue;
                    if (!world.TryFindActor(_small[i].EntityId, out var other))
                        continue;
                    var sq = Ftb34FindSquareIndex(other.PosXZ);
                    if (sq >= 0)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(
                            Ftb34Ftb4SquarePositions[sq],
                            Ftb34Ftb4SquareAngles[sq],
                            5f,
                            5f,
                            world.NowSec,
                            MathF.Max(_small[i].ExpireSec, world.NowSec + 0.5f),
                            backLengthYalms: 5f,
                            id: 0xF4040000u + (uint)i,
                            actionId: AidSmallSpread));
                    }
                }
            }
            else if (!selfIsBig && !selfIsSmall && (_currentOrder is 0 or 2))
            {
                var sqSpot = Ftb34NearestPointInSquares(world.Player.PosXZ, 1.5f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = sqSpot,
                    RadiusYalms = 2f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 3.5f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 5f,
                    IsMandatory = true,
                });

                for (var i = 0; i < _smallCount; i++)
                {
                    if (_small[i].Order != _currentOrder)
                        continue;
                    if (!world.TryFindActor(_small[i].EntityId, out var other))
                        continue;
                    var sq = Ftb34FindSquareIndex(other.PosXZ);
                    if (sq >= 0)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(
                            Ftb34Ftb4SquarePositions[sq],
                            Ftb34Ftb4SquareAngles[sq],
                            10f,
                            10f,
                            world.NowSec,
                            MathF.Max(_small[i].ExpireSec, world.NowSec + 0.5f),
                            backLengthYalms: 10f,
                            id: 0xF4040100u + (uint)i,
                            actionId: AidBigSpread));
                    }
                }
            }
        }

        private static void AddOrUpdate(RuneEntry[] arr, ref int count, ulong id, int order, float expire)
        {
            for (var i = 0; i < count; i++)
            {
                if (arr[i].EntityId == id)
                {
                    arr[i].Order = order;
                    arr[i].ExpireSec = expire;
                    return;
                }
            }
            if (count < arr.Length)
                arr[count++] = new RuneEntry { EntityId = id, Order = order, ExpireSec = expire };
        }

        private static void Remove(RuneEntry[] arr, ref int count, ulong id)
        {
            for (var i = 0; i < count; i++)
            {
                if (arr[i].EntityId == id)
                {
                    RemoveAt(arr, ref count, i);
                    return;
                }
            }
        }

        private static void RemoveAt(RuneEntry[] arr, ref int count, int idx)
        {
            for (var j = idx + 1; j < count; j++)
                arr[j - 1] = arr[j];
            count--;
        }
    }

    private sealed class Ftb4HolyLanceComponent : EncounterComponent
    {
        private const int MaxLances = 12;
        private const int MaxStatuses = 12;
        private const uint OidLuminousLance = 0x46E4u;
        private const uint AidRuneAxe = 41551u;
        private const uint AidHolyLance = 41557u;
        private const uint AidLuminousLanceVisual = 41558u;
        private const uint AidHolyIV = 41559u;
        private const uint AidLancelightRect = 41560u;
        private const uint AidLancelightCircle = 41561u;
        private const uint SidPreyLancepoint = 4338u;

        private struct LanceAoe
        {
            public int SquareIndex; // 0..2 or -1 for outside
            public float ActSec;
        }

        private struct LanceStatus
        {
            public ulong EntityId;
            public int Order;
            public float ExpireSec;
            public int SquareIndex;
        }

        private readonly LanceAoe[] _lances = new LanceAoe[MaxLances];
        private readonly LanceStatus[] _statuses = new LanceStatus[MaxStatuses];
        private int _lanceCount;
        private int _statusCount;
        private int _playerInitialSquare = -1;
        private bool _prepare;
        private float _prepareEndSec;
        private bool _stackActive;
        private float _stackEndSec;

        public bool Show;
        public int NumCasts;
        public int LanceCount => _lanceCount;

        public Ftb4HolyLanceComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _lanceCount = 0;
            _statusCount = 0;
            _playerInitialSquare = -1;
            _prepare = false;
            _prepareEndSec = 0f;
            _stackActive = false;
            _stackEndSec = 0f;
            Show = false;
            NumCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLuminousLanceVisual);
            sink.RegisterOwnedActionId(AidHolyIV);
            sink.RegisterOwnedActionId(AidLancelightRect);
            sink.RegisterOwnedActionId(AidLancelightCircle);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidRuneAxe or AidHolyLance)
            {
                _prepare = true;
                _prepareEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidLuminousLance || _lanceCount >= MaxLances)
                return;

            var sq = Ftb34FindSquareIndex(actor.PosXZ);
            var act = _lanceCount == 0 ? nowSec + 13f : _lances[0].ActSec + 2f * _lanceCount;
            _lances[_lanceCount++] = new LanceAoe { SquareIndex = sq, ActSec = act };
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidPreyLancepoint)
                return;

            _prepare = false;
            var order = status.RemainingSec < 20f ? 0 : status.RemainingSec < 30f ? 1 : 2;
            var expire = nowSec + status.RemainingSec;
            for (var i = 0; i < _statusCount; i++)
            {
                if (_statuses[i].EntityId == actor.EntityId)
                    return;
            }

            if (_statusCount < MaxStatuses)
            {
                _statuses[_statusCount++] = new LanceStatus
                {
                    EntityId = actor.EntityId,
                    Order = order,
                    ExpireSec = expire,
                    SquareIndex = Ftb34FindSquareIndex(actor.PosXZ),
                };
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidPreyLancepoint || !actor.IsDead)
                return;

            for (var i = 0; i < _statusCount; i++)
            {
                if (_statuses[i].EntityId == actor.EntityId)
                {
                    for (var j = i + 1; j < _statusCount; j++)
                        _statuses[j - 1] = _statuses[j];
                    _statusCount--;
                    return;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHolyIV)
            {
                _stackActive = false;
            }
            else if (cast.ActionId == AidLuminousLanceVisual)
            {
                if (_lanceCount > 0)
                {
                    for (var i = 1; i < _lanceCount; i++)
                        _lances[i - 1] = _lances[i];
                    _lanceCount--;
                }
                NumCasts++;
                var order = NumCasts switch { 1 => 0, 5 => 1, 9 => 2, _ => -1 };
                if (order >= 0)
                {
                    _stackActive = false;
                    for (var i = 0; i < _statusCount; i++)
                    {
                        if (_statuses[i].Order == order)
                        {
                            _stackActive = true;
                            _stackEndSec = _statuses[i].ExpireSec;
                            break;
                        }
                    }
                }
                if (NumCasts >= 12)
                {
                    Show = false;
                    _stackActive = false;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_playerInitialSquare < 0 && _statusCount > 0)
                _playerInitialSquare = Ftb34FindSquareIndex(world.Player.PosXZ);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!Show)
                return;

            if (_prepare)
            {
                var safe = Ftb34NearestPointInSquares(world.Player.PosXZ, 1.5f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = safe,
                    RadiusYalms = 2f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 3.5f,
                    StartSec = world.NowSec,
                    EndSec = MathF.Max(_prepareEndSec, world.NowSec + 0.5f),
                    IsMandatory = true,
                });
                return;
            }

            if (_lanceCount > 0)
            {
                ref readonly var cur = ref _lances[0];
                var end = MathF.Max(cur.ActSec, world.NowSec + 0.2f);
                if (cur.SquareIndex >= 0)
                {
                    sink.SubmitHazard(HazardSpec.Rect(
                        Ftb34Ftb4SquarePositions[cur.SquareIndex],
                        Ftb34Ftb4SquareAngles[cur.SquareIndex],
                        10f,
                        10f,
                        world.NowSec,
                        end,
                        backLengthYalms: 10f,
                        id: 0xF4050001u,
                        dangerWeight: 2f));
                }
                else
                {
                    var safe = Ftb34NearestPointInSquares(world.Player.PosXZ, 1.5f);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = safe,
                        RadiusYalms = 2f,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 4f,
                        StartSec = world.NowSec,
                        EndSec = end,
                        IsMandatory = true,
                    });
                }
            }

            if (_stackActive && _playerInitialSquare >= 0)
            {
                var idx = _playerInitialSquare;
                var hasSquareStatus = false;
                for (var i = 0; i < _statusCount; i++)
                {
                    if (_statuses[i].SquareIndex == idx)
                    {
                        hasSquareStatus = true;
                        break;
                    }
                }
                if (!hasSquareStatus)
                    return;

                var isOutside = (idx == 1 && NumCasts < 3) || (idx == 0 && NumCasts is > 3 and < 7) || (idx == 2 && NumCasts is > 7 and < 11);
                var targetPos = isOutside
                    ? Ftb34NearestOutsideStackSpot(idx, world.Player.PosXZ)
                    : Ftb34Ftb4SquarePositions[idx];

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = targetPos,
                    RadiusYalms = isOutside ? 3f : 4f,
                    TargetPartyMask = Ftb34PlayerMask(in world),
                    Weight = 4.5f,
                    StartSec = world.NowSec,
                    EndSec = MathF.Max(_stackEndSec, world.NowSec + 0.5f),
                    IsMandatory = true,
                });
            }
        }
    }

    private sealed class Ftb4PhaseTrackerComponent : EncounterComponent
    {
        private const uint AidLanceDonut = 41550u;
        private const uint AidLanceRect = 41549u;
        private const uint AidAxe1 = 41545u;
        private const uint AidAxe2 = 41544u;

        private readonly Ftb4RuneAxeComponent? _runeAxe;
        private readonly Ftb4HolyLanceComponent? _holyLance;
        private readonly Ftb4CriticalAxeLanceBlowComponent? _critBlow;

        public Ftb4PhaseTrackerComponent(
            EncounterModule module,
            Ftb4RuneAxeComponent? runeAxe,
            Ftb4HolyLanceComponent? holyLance,
            Ftb4CriticalAxeLanceBlowComponent? critBlow)
            : base(module)
        {
            _runeAxe = runeAxe;
            _holyLance = holyLance;
            _critBlow = critBlow;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidLanceDonut or AidLanceRect or AidAxe1 or AidAxe2))
                return;

            if (_runeAxe is not null && !_runeAxe.Show && _critBlow is not null && _critBlow.NumCasts >= 4)
                _runeAxe.Show = true;

            if (_holyLance is not null && _holyLance.LanceCount > 0 && _critBlow is not null && _critBlow.NumCasts >= 2)
                _holyLance.Show = true;
        }
    }
}
