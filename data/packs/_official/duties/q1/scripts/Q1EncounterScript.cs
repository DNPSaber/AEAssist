using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Q1;

/// <summary>
/// Full zero-alloc encounter script for Quantum Q1: The Final Verse (CFC 1063, Territory 1311).
/// </summary>
public sealed class Q1EncounterScript : EcsEncounterModule
{
    public const string Key = "q1";
    public const uint MapTerritoryId = 1311u;
    public static readonly Vector2 ArenaCenterXZ = new(-600f, -300f);
    public const float ArenaHalfWidthYalms = 20f;
    public const float ArenaHalfLengthYalms = 15f;

    internal const ushort ModIdPillars = 10;
    internal const short ModPrioPillars = 20;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Q1EncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfWidthYalms, ArenaHalfLengthYalms, 0f))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfWidthYalms, ArenaHalfLengthYalms, 0f));
        b.StayMoveStatus(Sid.ChainsOfCondemnation, StatusFactPolarity.NoMovement);

        b.CombatHint(CombatHintKind.Raidwide, actionId: Aid.SelfDestruct, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: Aid.UnholyDarkness1, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: Aid.UnholyDarkness2, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: Aid.BoundsOfSinPull, severity: 3, hintCode: "raidwide_pull");
        b.CombatHint(CombatHintKind.Raidwide, actionId: Aid.ChainsOfCondemnation1, severity: 3, hintCode: "raidwide_stay");
        b.CombatHint(CombatHintKind.Raidwide, actionId: Aid.ChainsOfCondemnation2, severity: 3, hintCode: "raidwide_stay");
        b.CombatHint(CombatHintKind.Raidwide, actionId: Aid.HellishEarthEnrage, severity: 5, hintCode: "enrage");
    }

    internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
    {
        SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
        TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
        MechWorld.FlushDestroyQueue();
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
    }

    internal void ClearArenaModifierSynced(ushort modifierId)
    {
        ClearArenaModifier(modifierId);
        var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
        if (idx >= 0)
        {
            MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
            MechWorld.FlushDestroyQueue();
        }
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new QuantumLevelComponent(this));
        ActivatePersistentComponent(new BasicAoeGroupComponent(this));
        ActivatePersistentComponent(new ScourgingBlazeComponent(this));
        ActivatePersistentComponent(new BoundsOfSinEndComponent(this));
        ActivatePersistentComponent(new LightAndDarkComponent(this));
        ActivatePersistentComponent(new LightDarkNeutralizeComponent(this));
        ActivatePersistentComponent(new BoundsOfSinTowersComponent(this));
        ActivatePersistentComponent(new ChainsOfCondemnationCastComponent(this));
        ActivatePersistentComponent(new BallOfFireBaitComponent(this));
        ActivatePersistentComponent(new TetherComponent(this, 9u, TetherMechanicKind.Chains, distanceYalms: 20f));
        ActivatePersistentComponent(new SearingChainCrossComponent(this));
        ActivatePersistentComponent(new SpinelashComponent(this));
        ActivatePersistentComponent(new ShacklesComponent(this));
        ActivatePersistentComponent(new ArcaneFontComponent(this));
        ActivatePersistentComponent(new HellishEarthPullComponent(this));
        ActivatePersistentComponent(new ManifoldLashingsTowerComponent(this));
        ActivatePersistentComponent(new FlamebornComponent(this));
        ActivatePersistentComponent(new CrimeAndSinComponent(this));
        ActivatePersistentComponent(new DoomComponent(this));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [Oid.VodorigaMinion, Oid.BloodguardMinion], priority: 10, reasonCode: "focus_q1_add"));
    }

    private static class Oid
    {
        public const uint EminentGrief = 0x48EEu;
        public const uint DevouredEater = 0x48EFu;
        public const uint Crystal = 0x1EBE70u;
        public const uint VodorigaMinion = 0x48F0u;
        public const uint BloodguardMinion = 0x48F1u;
        public const uint ArcaneFont = 0x48F4u;
        public const uint Flameborn = 0x48F3u;
    }

    private static class Aid
    {
        public const uint ScourgingBlazeVisualWE1 = 44797u;
        public const uint ScourgingBlazeVisualNS1 = 44798u;
        public const uint ScourgingBlazeVisualWE2 = 44799u;
        public const uint ScourgingBlazeVisualNS2 = 44800u;
        public const uint ScourgingBlazeFirst = 44118u;
        public const uint ScourgingBlazeRest = 44119u;

        public const uint BoundsOfSinPull = 44121u;
        public const uint BoundsOfSin = 44122u;
        public const uint BoundsOfSinEndCircle = 44123u;
        public const uint BoundsOfSinEndDonut = 44124u;

        public const uint BladeOfFirstLight1 = 44104u;
        public const uint BladeOfFirstLight2 = 44110u;

        public const uint BallOfFireVisual1 = 44105u;
        public const uint BallOfFireVisual2 = 44097u;
        public const uint BallOfFire = 44098u;

        public const uint SearingChains = 44144u;
        public const uint Spinelash = 45119u;
        public const uint ShacklesOfGreaterSanctity = 44801u;

        public const uint HellishEarth1 = 44152u;
        public const uint HellishEarth2 = 44153u;
        public const uint Eruption = 44156u;

        public const uint ManifoldLashingsFirst = 44159u;
        public const uint ManifoldLashingsRest = 44160u;
        public const uint ManifoldLashingsEnd = 44161u;

        public const uint UnholyDarkness1 = 44164u;
        public const uint UnholyDarkness2 = 44176u;

        public const uint CrimeAndPunishmentVisual = 44165u;

        public const uint ChainsOfCondemnation1 = 44100u;
        public const uint ChainsOfCondemnation2 = 44107u;

        public const uint TerrorEye = 45117u;
        public const uint VoidTrap = 45200u;

        public const uint DrainAether1 = 44129u;
        public const uint DrainAether2 = 44134u;
        public const uint DrainAether3 = 44132u;
        public const uint DrainAether4 = 44130u;

        public const uint SelfDestruct = 44171u;
        public const uint HellishEarthEnrage = 44174u;
    }

    private static class Sid
    {
        public const uint PhysicalDamageUp = 1018u;
        public const uint FireDamageUp = 4570u;
        public const uint DarkDamageUp = 4571u;
        public const uint HpBoost = 586u;
        public const uint LightDamageUp = 4572u;
        public const uint LightVengeance = 4560u;
        public const uint DarkVengeance = 4559u;
        public const uint SearingChains = 4563u;
        public const uint ShackledHealing = 4564u;
        public const uint HellishEarth = 4566u;
        public const uint SinBearer = 4567u;
        public const uint ChainsOfCondemnation = 4562u;
        public const uint WithoutSin = 4569u;
        public const uint Doom = 4594u;
    }

    private static class Icon
    {
        public const uint Dark = 78u;
        public const uint SearingChains = 97u;
        public const uint Spinelash = 23u;
    }

    private static class Tether
    {
        public const uint HellishEarth = 5u;
        public const uint Flameborn = 17u;
    }

    private static int FindActorIndexById(in EncounterWorldView world, ulong entityId)
    {
        if (entityId == 0UL)
            return -1;
        for (var i = 0; i < world.Actors.Length; i++)
        {
            if (world.Actors[i].EntityId == entityId)
                return i;
        }
        return -1;
    }

    private static ushort GetStatusExtra(in EncounterWorldView world, ulong entityId, uint statusId)
    {
        if (world.TryGetStatus(entityId, statusId, out var status))
            return status.ExtraParam;
        return 0;
    }

    /// <summary>
    /// Tracks Quantum difficulty level (15..40) from boss enhancement statuses.
    /// </summary>
    private sealed class QuantumLevelComponent : EncounterComponent
    {
        private ulong _griefId;
        private ulong _eaterId;
        private uint _quantumLevel;

        public QuantumLevelComponent(EncounterModule module) : base(module) { }

        public uint QuantumLevel => _quantumLevel;

        public override void Reset()
        {
            _griefId = 0UL;
            _eaterId = 0UL;
            _quantumLevel = 0u;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_quantumLevel == 40u)
                return;

            if (_griefId == 0UL || !world.TryFindActor(_griefId, out _))
            {
                _griefId = 0UL;
                if (world.HasPrimaryBoss && world.PrimaryBoss.DataId == Oid.EminentGrief)
                    _griefId = world.PrimaryBoss.EntityId;
            }
            if (_eaterId == 0UL || !world.TryFindActor(_eaterId, out _))
            {
                _eaterId = 0UL;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    if (world.Actors[i].DataId == Oid.DevouredEater)
                    {
                        _eaterId = world.Actors[i].EntityId;
                        break;
                    }
                }
            }

            if (_griefId == 0UL || _eaterId == 0UL)
                return;

            var level = 0u;
            level += GetStatusExtra(in world, _eaterId, Sid.LightDamageUp);
            level += GetStatusExtra(in world, _griefId, Sid.DarkDamageUp);
            level += GetStatusExtra(in world, _griefId, Sid.PhysicalDamageUp);
            level += GetStatusExtra(in world, _griefId, Sid.FireDamageUp);
            level += GetStatusExtra(in world, _griefId, Sid.HpBoost);
            _quantumLevel = level;
        }
    }

    /// <summary>
    /// Handles basic static-geometry AoE casts (circles and rects).
    /// </summary>
    private sealed class BasicAoeGroupComponent : EncounterComponent
    {
        private const int MaxActive = 32;

        private struct Entry
        {
            public ulong CasterId;
            public uint ActionId;
            public uint HazardId;
            public HazardShape Shape;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Param1;
            public float Param2;
            public float StartSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxActive];
        private int _count;
        private uint _nextSeq = 1u;

        public BasicAoeGroupComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(Aid.TerrorEye);
            sink.RegisterOwnedActionId(Aid.BallOfFire);
            sink.RegisterOwnedActionId(Aid.VoidTrap);
            sink.RegisterOwnedActionId(Aid.Eruption);
            sink.RegisterOwnedActionId(Aid.BoundsOfSin);
            sink.RegisterOwnedActionId(Aid.BladeOfFirstLight1);
            sink.RegisterOwnedActionId(Aid.BladeOfFirstLight2);
            sink.RegisterOwnedActionId(Aid.ManifoldLashingsEnd);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            HazardShape shape;
            float p1;
            float p2;
            bool useCastLoc;

            switch (cast.ActionId)
            {
                case Aid.TerrorEye:
                case Aid.BallOfFire:
                case Aid.VoidTrap:
                case Aid.Eruption:
                    shape = HazardShape.Circle;
                    p1 = 6f;
                    p2 = 0f;
                    useCastLoc = true;
                    break;
                case Aid.BoundsOfSin:
                    shape = HazardShape.Circle;
                    p1 = 3f;
                    p2 = 0f;
                    useCastLoc = true;
                    break;
                case Aid.BladeOfFirstLight1:
                case Aid.BladeOfFirstLight2:
                    shape = HazardShape.Rect;
                    p1 = 30f;
                    p2 = 7.5f;
                    useCastLoc = false;
                    break;
                case Aid.ManifoldLashingsEnd:
                    shape = HazardShape.Rect;
                    p1 = 42f;
                    p2 = 4.5f;
                    useCastLoc = false;
                    break;
                default:
                    return;
            }

            if (_count >= MaxActive)
                return;

            var origin = useCastLoc && cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
            _entries[_count++] = new Entry
            {
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                HazardId = 0x10000u + _nextSeq++,
                Shape = shape,
                OriginXZ = origin,
                FacingRad = cast.RotationRad,
                Param1 = p1,
                Param2 = p2,
                StartSec = nowSec,
                EndSec = endSec
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            RemoveMatching(caster.EntityId, cast.ActionId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            RemoveMatching(caster.EntityId, cast.ActionId);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.25f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var weight = e.ActionId == Aid.BoundsOfSin ? 4.0f : 1.0f;
                var hazard = e.Shape == HazardShape.Rect
                    ? HazardSpec.Rect(e.OriginXZ, e.FacingRad, e.Param1, e.Param2, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: weight, actionId: e.ActionId)
                    : HazardSpec.Circle(e.OriginXZ, e.Param1, e.StartSec, e.EndSec, id: e.HazardId, dangerWeight: weight, actionId: e.ActionId);
                sink.SubmitHazard(in hazard);
            }
        }

        private void RemoveMatching(ulong casterId, uint actionId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].CasterId == casterId && _entries[i].ActionId == actionId)
                    RemoveAt(i);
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

    /// <summary>
    /// Tracks Scourging Blaze crystal directions and propagating dual exaflare waves with +1/+2 future lookahead.
    /// </summary>
    private sealed class ScourgingBlazeComponent : EncounterComponent
    {
        private const int MaxCrystals = 16;
        private const int MaxLines = 24;
        private const float Radius = 5f;
        private const float StepDistance = 4f;
        private const float StepIntervalSec = 1.0f;

        private struct CrystalEntry
        {
            public Vector2 PosXZ;
            public Vector2 DirXZ;
        }

        private struct LineEntry
        {
            public uint LineId;
            public Vector2 NextXZ;
            public Vector2 DirXZ;
            public float FacingRad;
            public float NextExplosionSec;
            public int ExplosionsLeft;
            public int TotalExplosions;
        }

        private readonly CrystalEntry[] _crystals = new CrystalEntry[MaxCrystals];
        private int _crystalCount;
        private readonly LineEntry[] _lines = new LineEntry[MaxLines];
        private int _lineCount;
        private Vector2 _nextDir;
        private int _directionCount;
        private bool _show;
        private uint _nextLineSeq = 1u;

        public ScourgingBlazeComponent(EncounterModule module) : base(module) { }

        public int DirectionCount => _directionCount;
        public int ActiveLineCount => _lineCount;

        public override void Reset()
        {
            Array.Clear(_crystals, 0, _crystalCount);
            Array.Clear(_lines, 0, _lineCount);
            _crystalCount = 0;
            _lineCount = 0;
            _nextDir = Vector2.Zero;
            _directionCount = 0;
            _show = false;
            _nextLineSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(Aid.ScourgingBlazeFirst);
            sink.RegisterOwnedActionId(Aid.ScourgingBlazeRest);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != Oid.Crystal || _nextDir == Vector2.Zero || _crystalCount >= MaxCrystals)
                return;
            _crystals[_crystalCount++] = new CrystalEntry
            {
                PosXZ = actor.PosXZ,
                DirXZ = _nextDir
            };
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != Aid.ScourgingBlazeFirst)
                return;

            _show = true;
            var pos = caster.PosXZ;
            var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
            for (var i = 0; i < _crystalCount; i++)
            {
                var loc = _crystals[i].PosXZ;
                if ((loc - pos).LengthSquared() > 1f)
                    continue;

                var dir = _crystals[i].DirXZ;
                AddLine(loc, dir, act);
                AddLine(loc, -dir, act);
                if (_lineCount >= MaxLines)
                    _crystalCount = 0;
                return;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case Aid.ScourgingBlazeVisualWE1:
                case Aid.ScourgingBlazeVisualWE2:
                    _nextDir = new Vector2(1f, 0f);
                    _directionCount++;
                    break;
                case Aid.ScourgingBlazeVisualNS1:
                case Aid.ScourgingBlazeVisualNS2:
                    _nextDir = new Vector2(0f, 1f);
                    _directionCount++;
                    break;
                case Aid.ScourgingBlazeFirst:
                {
                    var pos = caster.PosXZ;
                    for (var i = _lineCount - 1; i >= 0; i--)
                    {
                        ref var line = ref _lines[i];
                        if ((line.NextXZ - pos).LengthSquared() <= 0.04f && (nowSec - line.NextExplosionSec) < 1f)
                        {
                            AdvanceLine(i, pos, nowSec);
                        }
                    }
                    break;
                }
                case Aid.ScourgingBlazeRest:
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    for (var i = _lineCount - 1; i >= 0; i--)
                    {
                        ref readonly var line = ref _lines[i];
                        var angleDiff = MathF.Abs(MechanicsMath.AngleDelta(caster.FacingRad, line.FacingRad));
                        if ((line.NextXZ - pos).LengthSquared() <= 0.04f && angleDiff < 0.03f)
                        {
                            AdvanceLine(i, pos, nowSec);
                            return;
                        }
                    }
                    break;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _lineCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _lines[i].NextExplosionSec + 2.5f)
                    RemoveLineAt(i);
            }
            if (_lineCount == 0 && _show)
                _show = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_show)
            {
                for (var i = 0; i < _crystalCount; i++)
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x2000u + (uint)i,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = _crystals[i].PosXZ - _crystals[i].DirXZ * 18f,
                        SecondaryXZ = _crystals[i].PosXZ + _crystals[i].DirXZ * 18f,
                        Label = "BLAZE"
                    });
                }
                return;
            }

            for (var i = 0; i < _lineCount; i++)
            {
                ref readonly var line = ref _lines[i];
                var stepAdvance = line.DirXZ * StepDistance;
                var current = HazardSpec.Circle(
                    line.NextXZ,
                    Radius,
                    world.NowSec,
                    line.NextExplosionSec,
                    id: 0x21000u + line.LineId,
                    isTrailingWave: true,
                    actionId: Aid.ScourgingBlazeFirst);
                sink.SubmitHazard(in current);

                var futureMax = Math.Min(2, line.ExplosionsLeft - 1);
                for (var f = 1; f <= futureMax; f++)
                {
                    var fStart = line.NextExplosionSec + (f - 1) * StepIntervalSec;
                    var fEnd = line.NextExplosionSec + f * StepIntervalSec;
                    var future = HazardSpec.Circle(
                        line.NextXZ + stepAdvance * f,
                        Radius,
                        fStart,
                        fEnd,
                        id: 0x22000u + line.LineId * 4u + (uint)f,
                        isTrailingWave: true,
                        actionId: Aid.ScourgingBlazeRest);
                    sink.SubmitFutureHazard(in future);
                }
            }
        }

        private void AddLine(Vector2 origin, Vector2 dir, float firstExplosionSec)
        {
            if (_lineCount >= MaxLines)
                return;
            var offset = origin - ArenaCenterXZ;
            var t = RayAabbDist(offset, dir, 18.1f, 14.1f);
            var maxExplosions = Math.Max(1, ((int)t) / 4 + 1);
            _lines[_lineCount++] = new LineEntry
            {
                LineId = _nextLineSeq++,
                NextXZ = origin,
                DirXZ = dir,
                FacingRad = MechanicsMath.FacingFromDirection(dir),
                NextExplosionSec = firstExplosionSec,
                ExplosionsLeft = maxExplosions,
                TotalExplosions = maxExplosions
            };
        }

        private static float RayAabbDist(Vector2 offset, Vector2 dir, float halfX, float halfZ)
        {
            var t = 0f;
            if (MathF.Abs(dir.X) > 0.5f)
                t = dir.X > 0f ? (halfX - offset.X) / dir.X : (-halfX - offset.X) / dir.X;
            else if (MathF.Abs(dir.Y) > 0.5f)
                t = dir.Y > 0f ? (halfZ - offset.Y) / dir.Y : (-halfZ - offset.Y) / dir.Y;
            return t > 0f ? t : 0f;
        }

        private void AdvanceLine(int index, Vector2 pos, float nowSec)
        {
            ref var line = ref _lines[index];
            line.NextXZ = pos + line.DirXZ * StepDistance;
            line.NextExplosionSec = nowSec + StepIntervalSec;
            line.ExplosionsLeft--;
            if (line.ExplosionsLeft <= 0)
                RemoveLineAt(index);
        }

        private void RemoveLineAt(int index)
        {
            var remaining = _lineCount - index - 1;
            if (remaining > 0)
                Array.Copy(_lines, index + 1, _lines, index, remaining);
            _lines[--_lineCount] = default;
        }
    }

    /// <summary>
    /// Tracks Bounds of Sin center circle/donut resolution and dynamic pillar arena cutouts from MapEffect 0x00..0x17.
    /// </summary>
    private sealed class BoundsOfSinEndComponent : EncounterComponent
    {
        private const float PillarRadius = 2.57745f;

        private static readonly Vector2[] PillarCenters =
        [
            new(-600.00000f, -306.99991f),
            new(-596.50012f, -306.06201f),
            new(-593.93793f, -303.49991f),
            new(-592.99988f, -299.99991f),
            new(-593.93781f, -296.49991f),
            new(-596.50012f, -293.93771f),
            new(-600.00000f, -293.00000f),
            new(-603.50000f, -293.93781f),
            new(-606.06219f, -296.50000f),
            new(-607.00012f, -300.00000f),
            new(-606.06219f, -303.50000f),
            new(-603.50018f, -306.06219f),
        ];

        private readonly Q1EncounterScript _script;
        private bool _active;
        private bool _isCircle;
        private float _startSec;
        private float _endSec;
        private uint _activePillarMask;

        public BoundsOfSinEndComponent(Q1EncounterScript module) : base(module)
        {
            _script = module;
        }

        public override void Reset()
        {
            _active = false;
            _isCircle = false;
            _startSec = 0f;
            _endSec = 0f;
            _activePillarMask = 0u;
            _script.ClearArenaModifierSynced(ModIdPillars);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(Aid.BoundsOfSinEndCircle);
            sink.RegisterOwnedActionId(Aid.BoundsOfSinEndDonut);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != Aid.BoundsOfSin)
                return;

            var activation = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 1.3f;
            if (!_active)
            {
                var dir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                _isCircle = Vector2.Dot(ArenaCenterXZ - caster.PosXZ, dir) > 0f;
                _startSec = nowSec;
                _endSec = activation;
                _active = true;
            }
            else if (activation > _endSec)
            {
                _endSec = activation;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == Aid.BoundsOfSinEndCircle || cast.ActionId == Aid.BoundsOfSinEndDonut)
                _active = false;
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            var index = mapEffect.Index;
            if (index > 0x17)
                return;

            if (mapEffect.State == 0x00020001u)
            {
                var ringIdx = index % 12;
                _activePillarMask |= 1u << ringIdx;
                ApplyPillarBounds();
            }
            else if ((index == 0x00 || index == 0x0C) && mapEffect.State == 0x00080004u)
            {
                _activePillarMask = 0u;
                _script.ClearArenaModifierSynced(ModIdPillars);
            }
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
            var hazard = _isCircle
                ? HazardSpec.Circle(ArenaCenterXZ, 8f, _startSec, _endSec, id: 0x30001u, actionId: Aid.BoundsOfSinEndCircle)
                : HazardSpec.Donut(ArenaCenterXZ, 8f, 30f, _startSec, _endSec, id: 0x30002u, actionId: Aid.BoundsOfSinEndDonut);
            sink.SubmitHazard(in hazard);
        }

        private void ApplyPillarBounds()
        {
            if (_activePillarMask == 0u)
            {
                _script.ClearArenaModifierSynced(ModIdPillars);
                return;
            }

            Span<ArenaCutout> cutouts = stackalloc ArenaCutout[ArenaBoundsSpec.MaxCutouts];
            var count = 0;
            for (var i = 0; i < PillarCenters.Length && count < ArenaBoundsSpec.MaxCutouts; i++)
            {
                if ((_activePillarMask & (1u << i)) != 0u)
                    cutouts[count++] = ArenaCutout.Circle(PillarCenters[i], PillarRadius);
            }
            var bounds = ArenaBoundsSpec.CustomMultiDiff(
                ArenaCenterXZ, ArenaHalfWidthYalms, ArenaHalfLengthYalms, cutouts.Slice(0, count));
            _script.SetArenaModifierSynced(ModIdPillars, ModPrioPillars, ArenaModifierOp.ReplaceOuter, in bounds);
        }
    }

    /// <summary>
    /// Tracks Light/Dark Vengeance buffs, Drain Aether requirements, Bounds of Sin forced Light window, and target priorities.
    /// </summary>
    private sealed class LightAndDarkComponent : EncounterComponent
    {
        private static readonly Vector2[] LightPuddles =
        [
            new(-604.41f, -287.33f),
            new(-587.83f, -309.59f),
            new(-581.44f, -292.28f),
            new(-596.63f, -303.44f),
            new(-610.44f, -303.37f),
        ];

        private static readonly float[] LightPuddleRadii = [1.97f, 1.97f, 1.97f, 1.47f, 1.47f];

        private static readonly Vector2[] DarkPuddles =
        [
            new(-612.17f, -290.41f),
            new(-595.59f, -312.67f),
            new(-618.56f, -307.72f),
            new(-589.56f, -296.63f),
            new(-603.37f, -296.56f),
        ];

        private static readonly float[] DarkPuddleRadii = [1.97f, 1.97f, 1.97f, 1.47f, 1.47f];

        private readonly bool[] _wantLight = new bool[2];
        private readonly float[] _activations = new float[2];
        private bool _aetherDrainActive;
        private int _drainCasts;
        private bool _boundsOfSinTowers;
        private float _forceLightBy;
        private float _hpDifference;
        private uint _griefHp;
        private uint _eaterHp;

        public LightAndDarkComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _wantLight[0] = false;
            _wantLight[1] = false;
            _activations[0] = 0f;
            _activations[1] = 0f;
            _aetherDrainActive = false;
            _drainCasts = 0;
            _boundsOfSinTowers = false;
            _forceLightBy = 0f;
            _hpDifference = 0f;
            _griefHp = 0u;
            _eaterHp = 0u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(Aid.DrainAether1);
            sink.RegisterOwnedActionId(Aid.DrainAether2);
            sink.RegisterOwnedActionId(Aid.DrainAether3);
            sink.RegisterOwnedActionId(Aid.DrainAether4);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case Aid.DrainAether1:
                    SetWant(0, true, cast.EndSec - 1f, nowSec);
                    break;
                case Aid.DrainAether2:
                    SetWant(1, false, cast.EndSec - 1f, nowSec);
                    break;
                case Aid.DrainAether3:
                    SetWant(0, false, cast.EndSec - 1f, nowSec);
                    break;
                case Aid.DrainAether4:
                    SetWant(1, true, cast.EndSec - 1f, nowSec);
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is Aid.DrainAether1 or Aid.DrainAether2 or Aid.DrainAether3 or Aid.DrainAether4)
            {
                if ((++_drainCasts & 1) == 0)
                    _aetherDrainActive = false;
                _wantLight[0] = _wantLight[1];
                _activations[0] = _activations[1];
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x1B)
                return;
            if (mapEffect.State == 0x00020001u)
            {
                _boundsOfSinTowers = true;
                _forceLightBy = mapEffect.ObservedAtSec + 11f;
            }
            else if (mapEffect.State == 0x00080004u)
            {
                _boundsOfSinTowers = false;
                _forceLightBy = 0f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (world.HasPrimaryBoss && world.PrimaryBoss.DataId == Oid.EminentGrief)
                _griefHp = world.PrimaryBoss.CurrentHp;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId == Oid.DevouredEater)
                {
                    _eaterHp = actor.CurrentHp;
                    var maxHp = world.HasPrimaryBoss && world.PrimaryBoss.MaxHp > 0u ? world.PrimaryBoss.MaxHp : 1u;
                    _hpDifference = ((long)_eaterHp - _griefHp) * 100f / maxHp;
                    break;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            var hasLight = world.HasStatus(selfId, Sid.LightVengeance);
            var hasDark = world.HasStatus(selfId, Sid.DarkVengeance);
            var hasEither = hasLight || hasDark;
            var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.IsDead || !actor.IsTargetable || !actor.IsHostile)
                    continue;

                if (actor.DataId == Oid.EminentGrief)
                {
                    var allowed = actor.CurrentHp > 1u && hasLight;
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = actor.DataId,
                        Kind = allowed ? PriorityTargetKind.FocusAdd : PriorityTargetKind.Forbidden,
                        Priority = allowed ? 20 : 0,
                        ReasonCode = allowed ? "target_grief_light" : "forbid_grief"
                    });
                }
                else if (actor.DataId == Oid.DevouredEater)
                {
                    var allowed = actor.CurrentHp > 1u && hasDark;
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = actor.DataId,
                        Kind = allowed ? PriorityTargetKind.FocusAdd : PriorityTargetKind.Forbidden,
                        Priority = allowed ? 20 : 0,
                        ReasonCode = allowed ? "target_eater_dark" : "forbid_eater"
                    });
                }
            }

            var needLight = false;
            var needDark = false;
            var deadline = world.NowSec + 4f;

            if (_boundsOfSinTowers && !hasLight)
            {
                needLight = true;
                deadline = _forceLightBy > world.NowSec ? _forceLightBy : world.NowSec + 4f;
            }
            else if (_aetherDrainActive)
            {
                var targetEnd = _activations[0] > world.NowSec ? _activations[0] : world.NowSec + 3f;
                var rem = 0f;
                var statusId = _wantLight[0] ? Sid.LightVengeance : Sid.DarkVengeance;
                if (world.TryGetStatus(selfId, statusId, out var st))
                    rem = st.RemainingSec;
                var needRefresh = world.NowSec + rem < targetEnd;
                if (_wantLight[0])
                {
                    if (!hasLight || needRefresh)
                        needLight = true;
                    EmitForbiddenPuddles(DarkPuddles, DarkPuddleRadii, world.NowSec, targetEnd, selfMask, sink, 0x41000u);
                }
                else
                {
                    if (!hasDark || needRefresh)
                        needDark = true;
                    EmitForbiddenPuddles(LightPuddles, LightPuddleRadii, world.NowSec, targetEnd, selfMask, sink, 0x42000u);
                }
                deadline = targetEnd;
            }
            else
            {
                if (_eaterHp <= 1u && !hasLight && _eaterHp != 0u)
                    needLight = true;
                else if (_griefHp <= 1u && !hasDark && _griefHp != 0u)
                    needDark = true;
                else if (MathF.Abs(_hpDifference) > 25f || !hasEither)
                {
                    if (_hpDifference > 0f)
                        needDark = true;
                    else
                        needLight = true;
                }
            }

            if (needLight)
            {
                var pos = NearestPuddle(LightPuddles, world.Player.PosXZ);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = pos,
                    RadiusYalms = 1.5f,
                    TargetPartyMask = selfMask,
                    Weight = _aetherDrainActive || _boundsOfSinTowers ? 7f : 3f,
                    StartSec = world.NowSec,
                    EndSec = deadline,
                    DeadbandYalms = 0.8f,
                    IsMandatory = _aetherDrainActive || _boundsOfSinTowers
                });
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    TargetEntityId = selfId,
                    TargetPartyMask = selfMask,
                    ActionOrStatusId = Sid.LightVengeance,
                    TriggerAtSec = deadline,
                    Severity = (byte)(_aetherDrainActive || _boundsOfSinTowers ? 4 : 2),
                    HintCode = "get_light_buff"
                });
            }
            else if (needDark)
            {
                var pos = NearestPuddle(DarkPuddles, world.Player.PosXZ);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = pos,
                    RadiusYalms = 1.5f,
                    TargetPartyMask = selfMask,
                    Weight = _aetherDrainActive ? 7f : 3f,
                    StartSec = world.NowSec,
                    EndSec = deadline,
                    DeadbandYalms = 0.8f,
                    IsMandatory = _aetherDrainActive
                });
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    TargetEntityId = selfId,
                    TargetPartyMask = selfMask,
                    ActionOrStatusId = Sid.DarkVengeance,
                    TriggerAtSec = deadline,
                    Severity = (byte)(_aetherDrainActive ? 4 : 2),
                    HintCode = "get_dark_buff"
                });
            }
        }

        private void SetWant(int slot, bool wantLight, float activation, float nowSec)
        {
            _wantLight[slot] = wantLight;
            _activations[slot] = activation > nowSec ? activation : nowSec + 4f;
            _aetherDrainActive = true;
        }

        private static Vector2 NearestPuddle(Vector2[] puddles, Vector2 from)
        {
            var best = puddles[0];
            var bestDistSq = (best - from).LengthSquared();
            for (var i = 1; i < puddles.Length; i++)
            {
                var d = (puddles[i] - from).LengthSquared();
                if (d < bestDistSq)
                {
                    bestDistSq = d;
                    best = puddles[i];
                }
            }
            return best;
        }

        private static void EmitForbiddenPuddles(
            Vector2[] puddles,
            float[] radii,
            float startSec,
            float endSec,
            PartyBitMask mask,
            IMechanicSink sink,
            uint idBase)
        {
            for (var i = 0; i < puddles.Length; i++)
            {
                var h = HazardSpec.Circle(puddles[i], radii[i], startSec, endSec, id: idBase + (uint)i, targetPartyMask: mask, actionId: Aid.DrainAether1);
                sink.SubmitHazard(in h);
            }
        }
    }

    /// <summary>
    /// Tracks Light/Dark Neutralize 2-player stack markers (IconID.Dark 78, VFX 40).
    /// </summary>
    private sealed class LightDarkNeutralizeComponent : EncounterComponent
    {
        private const int MaxStacks = 8;

        private struct StackEntry
        {
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly StackEntry[] _stacks = new StackEntry[MaxStacks];
        private int _count;

        public LightDarkNeutralizeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_stacks, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(Icon.Dark);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != Icon.Dark || _count >= MaxStacks)
                return;
            var target = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            _stacks[_count++] = new StackEntry
            {
                TargetId = target,
                StartSec = nowSec,
                EndSec = nowSec + 5.1f
            };
        }

        public override void OnEventVfx(in EncounterActor actor, uint vfxId, ulong targetEntityId, float nowSec)
        {
            if (vfxId == 40u && _count > 0)
                RemoveAt(0);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _stacks[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var stackSlots = default(SlotCandidateBuffer8);
            var stackCount = 0;
            GoalHintSpec singleGoal = default;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var s = ref _stacks[i];
                if (!world.TryFindActor(s.TargetId, out var target))
                    continue;
                singleGoal = new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = target.PosXZ,
                    TargetEntityId = target.EntityId,
                    RadiusYalms = 2f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = s.StartSec,
                    EndSec = s.EndSec,
                    DeadbandYalms = 1f,
                    IsMandatory = false
                };
                if (stackCount < 8)
                {
                    stackSlots[stackCount] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)stackCount,
                        AnchorXZ = target.PosXZ,
                        CoreRadiusYalms = 2f,
                        AllowedPositions = PartyPositionMask.All,
                        IsVitalSlot = false
                    };
                    stackCount++;
                }
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    TargetEntityId = target.EntityId,
                    TargetPartyMask = PartyBitMask.All8,
                    ActionOrStatusId = Icon.Dark,
                    TriggerAtSec = s.EndSec,
                    Severity = 3,
                    HintCode = "neutralize_stack"
                });
            }
            if (stackCount == 1)
                sink.SubmitGoal(in singleGoal);
            else if (stackCount >= 2)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = Icon.Dark,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)stackCount,
                    Slots = stackSlots,
                    ResolveAtSec = singleGoal.EndSec,
                    AllowedPartyMask = PartyBitMask.All8
                });
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_stacks, index + 1, _stacks, index, remaining);
            _stacks[--_count] = default;
        }
    }

    /// <summary>
    /// Tracks the 4 Bounds of Sin Light-only towers triggered by MapEffect 0x1B.
    /// </summary>
    private sealed class BoundsOfSinTowersComponent : EncounterComponent
    {
        private static readonly Vector2[] TowerPositions =
        [
            ArenaCenterXZ + 11f * MechanicsMath.DirectionFromFacing(MathF.PI * 0.25f),
            ArenaCenterXZ + 11f * MechanicsMath.DirectionFromFacing(MathF.PI * 0.75f),
            ArenaCenterXZ + 11f * MechanicsMath.DirectionFromFacing(MathF.PI * 1.25f),
            ArenaCenterXZ + 11f * MechanicsMath.DirectionFromFacing(MathF.PI * 1.75f),
        ];

        private bool _active;
        private float _resolveAtSec;
        private PartyBitMask _lightMask;

        public BoundsOfSinTowersComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _resolveAtSec = 0f;
            _lightMask = PartyBitMask.Empty;
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x1B)
                return;
            if (mapEffect.State == 0x00020001u)
            {
                _active = true;
                _resolveAtSec = mapEffect.ObservedAtSec + 14.2f;
            }
            else if (mapEffect.State == 0x00080004u)
            {
                _active = false;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == Sid.LightVengeance && actor.PartySlot >= 0)
                _lightMask = _lightMask.With(actor.PartySlot);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == Sid.LightVengeance && actor.PartySlot >= 0)
                _lightMask = _lightMask.Without(actor.PartySlot);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _resolveAtSec + 1.5f)
                _active = false;

            var refreshed = PartyBitMask.Empty;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var member = ref world.Party[i];
                var slot = member.PartySlot >= 0 ? member.PartySlot : i;
                if (world.HasStatus(member.EntityId, Sid.LightVengeance))
                    refreshed = refreshed.With(slot);
            }
            _lightMask = refreshed;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var forbidden = PartyBitMask.All8 & ~_lightMask;
            var slots = default(SlotCandidateBuffer8);
            for (var i = 0; i < 4; i++)
            {
                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = TowerPositions[i],
                    CoreRadiusYalms = 2f,
                    AllowedPositions = PartyPositionMask.All,
                    ForbiddenPartyMask = forbidden,
                    IsVitalSlot = true
                };
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = 0x50001u,
                StageIndex = 0,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = 4,
                Slots = slots,
                ResolveAtSec = _resolveAtSec,
                AllowedPartyMask = _lightMask.IsEmpty ? PartyBitMask.All8 : _lightMask
            });
        }
    }

    /// <summary>
    /// Arms NoMovement (Acceleration) 2s before Chains of Condemnation casts resolve; paired with StayMoveStatus(4562u, NoMovement) in BuildBlueprint.
    /// </summary>
    private sealed class ChainsOfCondemnationCastComponent : EncounterComponent
    {
        private bool _active;
        private float _startSec;
        private float _endSec;

        public ChainsOfCondemnationCastComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != Aid.ChainsOfCondemnation1 && cast.ActionId != Aid.ChainsOfCondemnation2)
                return;
            _active = true;
            var endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.1f;
            _endSec = endSec;
            _startSec = MathF.Max(nowSec, endSec - 2.1f);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == Sid.ChainsOfCondemnation && actor.IsLocalPlayer)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && (world.Player.IsDead || world.NowSec > _endSec + 0.2f))
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Acceleration,
                OriginXZ = world.Player.PosXZ,
                StartSec = _startSec,
                EndSec = _endSec,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
        }
    }

    /// <summary>
    /// Tracks Ball of Fire bait window between visual cast start and puddle cast start (matches BMR empty AddAIHints).
    /// </summary>
    private sealed class BallOfFireBaitComponent : EncounterComponent
    {
        private bool _active;
        private float _endSec;

        public BallOfFireBaitComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _endSec = 0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == Aid.BallOfFireVisual1 || cast.ActionId == Aid.BallOfFireVisual2)
            {
                _active = true;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.1f;
            }
            else if (cast.ActionId == Aid.BallOfFire)
            {
                _active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.2f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Mitigation,
                TargetEntityId = world.Player.EntityId,
                TargetPartyMask = PartyBitMask.All8,
                ActionOrStatusId = Aid.BallOfFireVisual2,
                TriggerAtSec = _endSec,
                Severity = 2,
                HintCode = "ball_of_fire_bait"
            });
        }
    }

    /// <summary>
    /// Tracks Searing Chains cross AoEs baited on chained party members (SID 4563, Icon 97, AID 44144).
    /// </summary>
    private sealed class SearingChainCrossComponent : EncounterComponent
    {
        private const int MaxBaits = 8;

        private struct BaitEntry
        {
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly BaitEntry[] _baits = new BaitEntry[MaxBaits];
        private int _count;

        public SearingChainCrossComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_baits, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(Aid.SearingChains);
            sink.RegisterOwnedHeadmarkerId(Icon.SearingChains);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != Sid.SearingChains)
                return;
            AddBait(actor.EntityId, nowSec, nowSec + 5.6f);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != Icon.SearingChains)
                return;
            var target = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            AddBait(target, nowSec, nowSec + 5.6f);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != Aid.SearingChains || _count == 0)
                return;

            // Match by target entity ID so duplicate or out-of-order 44144 resolutions do not drop active crosses early.
            if (cast.TargetEntityId != 0UL)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_baits[i].TargetId == cast.TargetEntityId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
                return;
            }
            RemoveAt(0);
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_baits[i].TargetId == actor.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _baits[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            var selfAffected = false;
            var endSec = world.NowSec + 5.6f;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var b = ref _baits[i];
                if (!world.TryFindActor(b.TargetId, out var target))
                    continue;
                endSec = b.EndSec;
                if (target.EntityId == selfId)
                {
                    selfAffected = true;
                    continue;
                }
                // Gate cross warning to 1.8s before snapshot so moving allies do not cause 5.6s of arena-wide oscillation.
                var startSec = MathF.Max(world.NowSec, b.EndSec - 1.8f);
                var cross = HazardSpec.Cross(target.PosXZ, 0f, 50f, 3f, startSec, b.EndSec, HazardCertainty.AllyOwnedDynamic, target.EntityId, id: 0x60000u + (uint)i, dangerWeight: 3.5f, actionId: Aid.SearingChains);
                sink.SubmitHazard(in cross);
            }

            if (selfAffected)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    TargetEntityId = selfId,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    ActionOrStatusId = Aid.SearingChains,
                    TriggerAtSec = endSec,
                    Severity = 3,
                    HintCode = "searing_chain_cross"
                });
            }
        }

        private void AddBait(ulong targetId, float startSec, float endSec)
        {
            if (targetId == 0UL)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_baits[i].TargetId == targetId)
                    return;
            }
            if (_count < MaxBaits)
                _baits[_count++] = new BaitEntry { TargetId = targetId, StartSec = startSec, EndSec = endSec };
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_baits, index + 1, _baits, index, remaining);
            _baits[--_count] = default;
        }
    }

    /// <summary>
    /// Tracks Spinelash wild-charge line share and intact south windows from MapEffect 0x18..0x1A.
    /// </summary>
    private sealed class SpinelashComponent : EncounterComponent
    {
        private const float WindowZ = -284f;

        private ulong _targetId;
        private float _startSec;
        private float _activationSec;
        private bool _hasLockedOrigin;
        private Vector2 _lockedOriginXZ;
        private int _intactWindows = 0b111;

        public SpinelashComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _targetId = 0UL;
            _startSec = 0f;
            _activationSec = 0f;
            _hasLockedOrigin = false;
            _lockedOriginXZ = Vector2.Zero;
            _intactWindows = 0b111;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(Aid.Spinelash);
            sink.RegisterOwnedHeadmarkerId(Icon.Spinelash);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != Icon.Spinelash)
                return;
            _targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            _startSec = nowSec;
            _activationSec = nowSec + 10.5f;
            _hasLockedOrigin = false;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != Aid.Spinelash)
                return;
            _lockedOriginXZ = caster.PosXZ;
            _hasLockedOrigin = true;
            _activationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != Aid.Spinelash)
                return;
            _targetId = 0UL;
            _hasLockedOrigin = false;
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            var window = mapEffect.Index - 0x18;
            if (window >= 0 && window <= 2 && mapEffect.State == 0x00020001u)
                _intactWindows &= ~(1 << window);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_targetId != 0UL && world.NowSec > _activationSec + 1.0f)
            {
                _targetId = 0UL;
                _hasLockedOrigin = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_targetId == 0UL || !world.TryFindActor(_targetId, out var target))
                return;

            var selfId = world.Player.EntityId;
            var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

            if (selfId == _targetId && !_hasLockedOrigin)
            {
                var bestWindowX = world.Player.PosXZ.X;
                var bestDist = float.MaxValue;
                for (var w = 0; w < 3; w++)
                {
                    if ((_intactWindows & (1 << w)) == 0)
                        continue;
                    var wx = WindowCenterX(w);
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x7000u + (uint)w,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = new Vector2(wx - 7f, WindowZ),
                        SecondaryXZ = new Vector2(wx + 7f, WindowZ),
                        Label = "WIN"
                    });
                    var d = MathF.Abs(world.Player.PosXZ.X - wx);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestWindowX = wx;
                    }
                }

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = new Vector2(bestWindowX, ArenaCenterXZ.Y + 10f),
                    RadiusYalms = 3f,
                    TargetPartyMask = selfMask,
                    Weight = 6f,
                    StartSec = _startSec,
                    EndSec = _activationSec,
                    DeadbandYalms = 1.5f,
                    IsMandatory = true
                });
            }
            else
            {
                var bossZ = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ.Y : ArenaCenterXZ.Y - 14f;
                var origin = _hasLockedOrigin ? _lockedOriginXZ : new Vector2(target.PosXZ.X, bossZ);
                var standZ = Math.Clamp(world.Player.PosXZ.Y, origin.Y + 2f, origin.Y + 16f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = new Vector2(origin.X, standZ),
                    RadiusYalms = 3.5f,
                    TargetPartyMask = selfMask,
                    Weight = 5f,
                    StartSec = _startSec,
                    EndSec = _activationSec,
                    DeadbandYalms = 1.5f,
                    IsMandatory = false
                });
            }

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Raidwide,
                TargetEntityId = _targetId,
                TargetPartyMask = PartyBitMask.All8,
                ActionOrStatusId = Aid.Spinelash,
                TriggerAtSec = _activationSec,
                Severity = 4,
                HintCode = "spinelash_share"
            });
        }

        private static float WindowCenterX(int window) => -614f + window * 14f;
    }

    /// <summary>
    /// Tracks Shackles of Greater Sanctity spreads (healers 21y, DPS 8y) and Shackled Healing healer radius.
    /// </summary>
    private sealed class ShacklesComponent : EncounterComponent
    {
        private bool _spreadActive;
        private float _spreadStartSec;
        private float _spreadEndSec;
        private ulong _shackledHealerId;

        public ShacklesComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _spreadActive = false;
            _spreadStartSec = 0f;
            _spreadEndSec = 0f;
            _shackledHealerId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(Aid.ShacklesOfGreaterSanctity);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != Aid.ShacklesOfGreaterSanctity)
                return;
            _spreadActive = true;
            _spreadStartSec = nowSec;
            _spreadEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == Sid.ShackledHealing)
            {
                _spreadActive = false;
                _shackledHealerId = actor.EntityId;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == Sid.ShackledHealing && actor.EntityId == _shackledHealerId)
                _shackledHealerId = 0UL;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_spreadActive && world.NowSec > _spreadEndSec + 0.5f)
                _spreadActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            if (_spreadActive)
            {
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var member = ref world.Party[i];
                    if (member.IsDead || member.EntityId == selfId)
                        continue;
                    if (member.Role == JobRole.Tank || member.Role == JobRole.None)
                        continue;
                    var radius = member.Role == JobRole.Healer ? 21f : 8f;
                    var spread = HazardSpec.Circle(
                        member.PosXZ,
                        radius,
                        _spreadStartSec,
                        _spreadEndSec,
                        HazardCertainty.AllyOwnedDynamic,
                        member.EntityId,
                        id: 0x80000u + (uint)i,
                        actionId: Aid.ShacklesOfGreaterSanctity);
                    sink.SubmitHazard(in spread);
                }
            }

            if (_shackledHealerId != 0UL && world.TryFindActor(_shackledHealerId, out var healer) && !healer.IsDead)
            {
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0x8100u,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = healer.PosXZ,
                    RadiusYalms = 21f,
                    Label = "SHACKLE"
                });
                if (selfId != _shackledHealerId)
                {
                    var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                    var avoid = HazardSpec.Circle(
                        healer.PosXZ,
                        21f,
                        world.NowSec,
                        world.NowSec + 1f,
                        HazardCertainty.AllyOwnedDynamic,
                        healer.EntityId,
                        id: 0x81001u,
                        dangerWeight: 0.4f,
                        targetPartyMask: selfMask,
                        actionId: Aid.ShacklesOfGreaterSanctity);
                    sink.SubmitHazard(in avoid);
                }
            }
        }
    }

    /// <summary>
    /// Prioritizes Arcane Font adds unless local player is jailed by Hellish Earth (SID 4566).
    /// </summary>
    private sealed class ArcaneFontComponent : EncounterComponent
    {
        public ArcaneFontComponent(EncounterModule module) : base(module) { }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var jailed = world.HasStatus(world.Player.EntityId, Sid.HellishEarth);
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId != Oid.ArcaneFont || actor.IsDead || !actor.IsTargetable || !actor.IsHostile)
                    continue;
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = actor.EntityId,
                    DataId = actor.DataId,
                    Kind = jailed ? PriorityTargetKind.Forbidden : PriorityTargetKind.FocusAdd,
                    Priority = jailed ? 0 : 15,
                    ReasonCode = jailed ? "forbid_font_jailed" : "focus_arcane_font"
                });
            }
        }
    }

    /// <summary>
    /// Tracks Hellish Earth draw-in pull (TetherID 5, AID 44152/44153): 60y for tethered target, 10y for party, ignores anti-KB.
    /// </summary>
    private sealed class HellishEarthPullComponent : EncounterComponent
    {
        private bool _active;
        private ulong _casterId;
        private Vector2 _originXZ;
        private ulong _tetherTargetId;
        private float _startSec;
        private float _endSec;

        public HellishEarthPullComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _casterId = 0UL;
            _originXZ = Vector2.Zero;
            _tetherTargetId = 0UL;
            _startSec = 0f;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(Aid.HellishEarth1);
            sink.RegisterOwnedActionId(Aid.HellishEarth2);
            sink.RegisterOwnedTetherId(Tether.HellishEarth);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == Tether.HellishEarth)
                _tetherTargetId = tether.TargetEntityId;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != Aid.HellishEarth1 && cast.ActionId != Aid.HellishEarth2)
                return;
            _active = true;
            _casterId = caster.EntityId;
            _originXZ = caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == Aid.HellishEarth1 || cast.ActionId == Aid.HellishEarth2)
            {
                _active = false;
                _tetherTargetId = 0UL;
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

            var origin = _originXZ;
            var casterIdx = FindActorIndexById(in world, _casterId);
            if (casterIdx >= 0)
                origin = world.Actors[casterIdx].PosXZ;

            var isTetherTarget = world.Player.EntityId == _tetherTargetId;
            var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = origin,
                DistanceYalms = isTetherTarget ? -60f : -10f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = false,
                TargetPartyMask = selfMask
            });
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Raidwide,
                SourceEntityId = _casterId,
                TargetEntityId = _tetherTargetId,
                TargetPartyMask = PartyBitMask.All8,
                ActionOrStatusId = Aid.HellishEarth2,
                TriggerAtSec = _endSec,
                Severity = 4,
                HintCode = isTetherTarget && world.Player.Role != JobRole.Tank ? "hellish_earth_bait_warn" : "hellish_earth_pull"
            });
        }
    }

    /// <summary>
    /// Tracks Manifold Lashings tank-only tower (AID 44159/44160, cleared on 44161).
    /// </summary>
    private sealed class ManifoldLashingsTowerComponent : EncounterComponent
    {
        private bool _active;
        private Vector2 _towerXZ;
        private float _resolveAtSec;

        public ManifoldLashingsTowerComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _towerXZ = Vector2.Zero;
            _resolveAtSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(Aid.ManifoldLashingsFirst);
            sink.RegisterOwnedActionId(Aid.ManifoldLashingsRest);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != Aid.ManifoldLashingsFirst)
                return;
            _active = true;
            _towerXZ = caster.PosXZ;
            _resolveAtSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.3f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == Aid.ManifoldLashingsEnd)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _resolveAtSec + 6.0f)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var tanks = PartyBitMask.Empty;
            var nonTanks = PartyBitMask.Empty;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var member = ref world.Party[i];
                var slot = member.PartySlot >= 0 ? member.PartySlot : i;
                if (member.Role == JobRole.Tank)
                    tanks = tanks.With(slot);
                else
                    nonTanks = nonTanks.With(slot);
            }

            var slots = default(SlotCandidateBuffer8);
            slots[0] = new SlotCandidateSpec
            {
                SlotIndex = 0,
                AnchorXZ = _towerXZ,
                CoreRadiusYalms = 2f,
                AllowedPositions = PartyPositionMask.Tanks,
                ForbiddenPartyMask = nonTanks,
                IsVitalSlot = true
            };
            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = 0x90001u,
                StageIndex = 0,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = 1,
                Slots = slots,
                ResolveAtSec = _resolveAtSec,
                AllowedPartyMask = tanks.IsEmpty ? PartyBitMask.All8 : tanks
            });
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.TankBuster,
                TargetPartyMask = tanks.IsEmpty ? PartyBitMask.All8 : tanks,
                ActionOrStatusId = Aid.ManifoldLashingsFirst,
                TriggerAtSec = _resolveAtSec,
                Severity = 4,
                HintCode = "manifold_lashings_tb"
            });
        }
    }

    /// <summary>
    /// Tracks Flameborn adds, tethers (TetherID 17), priority targeting, and scaled aura hazards.
    /// </summary>
    private sealed class FlamebornComponent : EncounterComponent
    {
        private const int MaxTethers = 16;

        private struct TetherEntry
        {
            public ulong SourceId;
            public ulong TargetId;
        }

        private readonly TetherEntry[] _tethers = new TetherEntry[MaxTethers];
        private int _tetherCount;

        public FlamebornComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_tethers, 0, _tetherCount);
            _tetherCount = 0;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (source.DataId != Oid.Flameborn && tether.TetherId != Tether.Flameborn)
                return;
            for (var i = 0; i < _tetherCount; i++)
            {
                if (_tethers[i].SourceId == source.EntityId)
                {
                    _tethers[i].TargetId = tether.TargetEntityId;
                    return;
                }
            }
            if (_tetherCount < MaxTethers)
                _tethers[_tetherCount++] = new TetherEntry { SourceId = source.EntityId, TargetId = tether.TargetEntityId };
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            for (var i = _tetherCount - 1; i >= 0; i--)
            {
                if (_tethers[i].SourceId == source.EntityId)
                {
                    var remaining = _tetherCount - i - 1;
                    if (remaining > 0)
                        Array.Copy(_tethers, i + 1, _tethers, i, remaining);
                    _tethers[--_tetherCount] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _tetherCount; i++)
            {
                if (world.TryFindActor(_tethers[i].SourceId, out var a) && world.TryFindActor(_tethers[i].TargetId, out var b))
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0xA000u + (uint)i,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = a.PosXZ,
                        SecondaryXZ = b.PosXZ,
                        Label = "FLAME"
                    });
                }
            }

            var auraIdx = 0u;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId != Oid.Flameborn || actor.IsDead || !actor.IsTargetable)
                    continue;

                var isTethered = HasTether(actor.EntityId);
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = actor.EntityId,
                    DataId = actor.DataId,
                    Kind = isTethered ? PriorityTargetKind.FocusAdd : PriorityTargetKind.Forbidden,
                    Priority = isTethered ? 12 : 0,
                    ReasonCode = isTethered ? "focus_flameborn_tether" : "forbid_flameborn_untethered"
                });

                var radius = 4f * (MathF.Max(0.5f, actor.HitboxRadius) / 2.6f);
                var aura = HazardSpec.Circle(actor.PosXZ, radius, world.NowSec, world.NowSec + 1f, id: 0xA1000u + auraIdx++, actionId: Oid.Flameborn);
                sink.SubmitHazard(in aura);
            }
        }

        private bool HasTether(ulong sourceId)
        {
            for (var i = 0; i < _tetherCount; i++)
            {
                if (_tethers[i].SourceId == sourceId)
                    return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Tracks Crime and Punishment cast hint (44165), Sin Bearer debuff pass (SID 4567), and Without Sin immunity (SID 4569).
    /// </summary>
    private sealed class CrimeAndSinComponent : EncounterComponent
    {
        private bool _crimeCastActive;
        private float _crimeEndSec;
        private ulong _bearerId;
        private int _stacks;
        private PartyBitMask _immuneMask;

        public CrimeAndSinComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _crimeCastActive = false;
            _crimeEndSec = 0f;
            _bearerId = 0UL;
            _stacks = 0;
            _immuneMask = PartyBitMask.Empty;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != Aid.CrimeAndPunishmentVisual)
                return;
            _crimeCastActive = true;
            _crimeEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == Aid.CrimeAndPunishmentVisual)
                _crimeCastActive = false;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == Sid.SinBearer)
            {
                _bearerId = actor.EntityId;
                _stacks = status.ExtraParam > 0 ? status.ExtraParam : status.Stacks;
            }
            else if (status.StatusId == Sid.WithoutSin && actor.PartySlot >= 0)
            {
                _immuneMask = _immuneMask.With(actor.PartySlot);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == Sid.SinBearer && actor.EntityId == _bearerId)
            {
                _bearerId = 0UL;
                _stacks = 0;
            }
            else if (status.StatusId == Sid.WithoutSin && actor.PartySlot >= 0)
            {
                _immuneMask = _immuneMask.Without(actor.PartySlot);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_crimeCastActive && world.NowSec > _crimeEndSec + 0.5f)
                _crimeCastActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_crimeCastActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    TargetEntityId = world.Player.EntityId,
                    TargetPartyMask = PartyBitMask.All8,
                    ActionOrStatusId = Aid.CrimeAndPunishmentVisual,
                    TriggerAtSec = _crimeEndSec,
                    Severity = 3,
                    HintCode = "crime_get_dark_debuff"
                });
            }

            if (_bearerId == 0UL || !world.TryFindActor(_bearerId, out var bearer))
                return;

            var selfSlot = world.PlayerSlot;
            var isImmune = selfSlot >= 0 && _immuneMask.Has(selfSlot);
            if (!isImmune)
            {
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0xB001u,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = bearer.PosXZ,
                    RadiusYalms = 4f,
                    Label = "SIN"
                });
            }

            if (world.Player.EntityId == _bearerId && _stacks >= 10)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    TargetEntityId = _bearerId,
                    TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                    ActionOrStatusId = Sid.SinBearer,
                    TriggerAtSec = world.NowSec + 3f,
                    Severity = 4,
                    HintCode = "sin_bearer_pass"
                });
            }
            else if (world.Player.EntityId != _bearerId && !isImmune && _stacks < 10)
            {
                var selfMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8;
                var avoid = HazardSpec.Circle(bearer.PosXZ, 4f, world.NowSec, world.NowSec + 1f, HazardCertainty.AllyOwnedDynamic, bearer.EntityId, id: 0xB0001u, dangerWeight: 0.5f, targetPartyMask: selfMask, actionId: Aid.CrimeAndPunishmentVisual);
                sink.SubmitHazard(in avoid);
            }
        }
    }

    /// <summary>
    /// Tracks Doom (SID 4594) victims and emits Cleanse and HealCheck combat hints.
    /// </summary>
    private sealed class DoomComponent : EncounterComponent
    {
        private const int MaxVictims = 8;

        private struct VictimEntry
        {
            public ulong EntityId;
            public float ExpireSec;
        }

        private readonly VictimEntry[] _victims = new VictimEntry[MaxVictims];
        private int _count;

        public DoomComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_victims, 0, _count);
            _count = 0;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != Sid.Doom)
                return;
            var expire = nowSec + MathF.Max(1f, status.RemainingSec);
            for (var i = 0; i < _count; i++)
            {
                if (_victims[i].EntityId == actor.EntityId)
                {
                    _victims[i].ExpireSec = expire;
                    return;
                }
            }
            if (_count < MaxVictims)
                _victims[_count++] = new VictimEntry { EntityId = actor.EntityId, ExpireSec = expire };
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != Sid.Doom)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_victims[i].EntityId == actor.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _victims[i].ExpireSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var v = ref _victims[i];
                var mask = world.TryFindPartySlot(v.EntityId, out var slot) ? PartyBitMask.FromSlot(slot) : PartyBitMask.All8;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Cleanse,
                    TargetEntityId = v.EntityId,
                    TargetPartyMask = mask,
                    ActionOrStatusId = Sid.Doom,
                    TriggerAtSec = v.ExpireSec,
                    Severity = 5,
                    HintCode = "cleanse_doom"
                });
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.HealCheck,
                    TargetEntityId = v.EntityId,
                    TargetPartyMask = mask,
                    ActionOrStatusId = Sid.Doom,
                    TriggerAtSec = v.ExpireSec,
                    Severity = 5,
                    HintCode = "doom_heal_cleanse"
                });
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_victims, index + 1, _victims, index, remaining);
            _victims[--_count] = default;
        }
    }
}
