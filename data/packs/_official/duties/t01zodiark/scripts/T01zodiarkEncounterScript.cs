using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T01zodiark;

/// <summary>
/// Encounter script for duty 't01zodiark' (Territory 992, CFC 802).
/// Handles Paradigm (26568/26559), Astral Flow arena rotation (26159/28361 CW, 26160 CCW),
/// Behemoth meteor (26566) and Snake line (26567) MapEffect previews, Ania tankbuster (27490/Icon 218),
/// Styx stack (26588/Icon 316), Adikia (25512/26585), Algedon (26579), Phlegethon (26574), and Kokytos raidwides.
/// </summary>
public sealed class T01zodiarkEncounterScript : EcsEncounterModule
{
    public const string Key = "t01zodiark";
    public const uint MapTerritoryId = 992u;

    private static readonly Vector2 ArenaCenter = new(100f, 100f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T01zodiarkEncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenter, 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Trial/T01Zodiark/T01Zodiark.cs + verified T992 combat log forensics
        b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenter, 20f, 20f));
        b.Oid(0x324Cu, 10, isBoss: true);
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27687u, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 27743u, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ParadigmAstralFlowComponent(this));
        // Verified against CN Lumina (26579/25512/26585 ta=false -> SourceActor; 26574 ta=true -> CastLocation).
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26579u, HazardShape.Rect, 60f, 15f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 8f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 25512u, HazardShape.Circle, 21f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 6.9f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26585u, HazardShape.Circle, 21f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 7.7f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 26574u, HazardShape.Circle, 5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.5f));
        ActivatePersistentComponent(new BaitAwayComponent(
            this,
            HazardShape.Circle,
            3f,
            0f,
            actionId: 27490u,
            iconId: 218u,
            tetherId: 0u,
            isTankBuster: true,
            defaultDurationSec: 5f));
        ActivatePersistentComponent(new StackWithIconComponent(
            this,
            iconId: 316u,
            resolveActionId: 26588u,
            radiusYalms: 6f,
            durationSec: 6f,
            repeatCount: 5));
    }

    /// <summary>
    /// Tracks Paradigm Behemoth (MapEffect 9..12, r=15 circle) and Snake (MapEffect 13..20, 42x11 rect)
    /// previews, applies Astral Flow +/-90deg arena rotation idempotently, and clears per-hazard on resolve.
    /// Zero heap allocations in hot paths.
    /// </summary>
    private sealed class ParadigmAstralFlowComponent : EncounterComponent
    {
        private const int MaxEntries = 8;
        private const float SnapshotWindowSec = 0.35f;
        private const float UnrotatedSpawnLeadSec = 11.1f;
        private const float UnrotatedChargeLeadSec = 5.1f;
        private const float UnrotatedResolveHoldSec = 0.65f;
        private const float RotatedDirKnownLeadSec = 15.8f;
        private const float RotatedStepLeadSec = 5.8f;
        private const float RotatedResolveHoldSec = 0.70f;
        private const float ExpiryGraceSec = 1.5f;
        private const float MatchToleranceSq = 4.0f;

        private const float BehemothOffset = 10.5f;
        private const float BehemothRadius = 15f;
        private const float SnakeEdgeOffset = 21f;
        private const float SnakeLength = 42f;
        private const float SnakeHalfWidth = 5.5f;
        private const float SnakeLaneInner = 5.5f;
        private const float SnakeLaneOuter = 15.5f;

        // Core Paradigm / Astral Flow / summon resolve action IDs
        private const uint AidParadigmRotated = 26559u;
        private const uint AidParadigmUnrotated = 26568u;
        private const uint AidAstralFlowCw1 = 26159u;
        private const uint AidAstralFlowCw2 = 28361u;
        private const uint AidAstralFlowCcw = 26160u;
        private const uint AidBehemothVisual = 26191u;
        private const uint AidSnakeVisual = 26192u;
        private const uint AidBehemothResolve = 26566u;
        private const uint AidSnakeResolve = 26567u;

        // Visual-only/parent casts (ct=1, r=0) and tethers to claim clean ownership without blocking Esoteric/Eclipse auto-dodge
        private const uint AidExoterikos1 = 26561u;
        private const uint AidTrimorphosExoterikos = 26562u;
        private const uint AidExoterikos2 = 27702u;
        private const uint AidAstralEclipseParent = 26563u;
        private const uint AidTriEsotericRayParent = 26564u;
        private const uint AidPhlegethonParent1 = 26575u;
        private const uint AidPhlegethonParent2 = 26576u;
        private const uint AidAlgedonParent1 = 26577u;
        private const uint AidAlgedonParent2 = 26578u;
        private const uint AidAniaParent1 = 26580u;
        private const uint AidAniaParent2 = 26581u;
        private const uint AidAdikiaParent = 26584u;
        private const uint AidStyxParent1 = 26586u;
        private const uint AidStyxParent2 = 26587u;
        private const uint AidCompleteControl = 26420u;

        private const uint TetherEsotericSect = 164u;
        private const uint TetherEsotericDyad = 171u;

        // MapEffect indices and states observed in T992 combat log
        private const byte MapIdxRotationDir = 2;
        private const byte MapIdxBehemothMin = 9;
        private const byte MapIdxBehemothMax = 12;
        private const byte MapIdxSnakeMin = 13;
        private const byte MapIdxSnakeMax = 20;

        private const uint StateDirCw = 0x00020001u;
        private const uint StateDirCcw = 0x00200010u;

        private const uint StateSpawn = 0x00200010u;
        private const uint StateChargeUnrotated = 0x20001000u;
        private const uint StateRotateCw = 0x00400080u;
        private const uint StateRotateCcw = 0x01000200u;
        private const uint StateResolveUnrotated = 0x40000004u;
        private const uint StateResolveCw = 0x00080004u;
        private const uint StateResolveCcw = 0x04000004u;

        private struct ParadigmHazardEntry
        {
            public byte MapEffectIndex;
            public byte LaneIndex;
            public bool IsSnake;
            public bool HasTiming;
            public bool IsFallbackCast;
            public int AppliedRotationDir; // 0 = none, +1 = CW (+90deg), -1 = CCW (-90deg)
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
            public uint HazardId;
        }

        private readonly ParadigmHazardEntry[] _entries = new ParadigmHazardEntry[MaxEntries];
        private int _entryCount;
        private bool _expectRotation;
        private int _rotationDir;
        private uint _waveSeq;

        public ParadigmAstralFlowComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _entryCount);
            _entryCount = 0;
            _expectRotation = false;
            _rotationDir = 0;
            _waveSeq = 0u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidParadigmRotated);
            sink.RegisterOwnedActionId(AidParadigmUnrotated);
            sink.RegisterOwnedActionId(AidAstralFlowCw1);
            sink.RegisterOwnedActionId(AidAstralFlowCw2);
            sink.RegisterOwnedActionId(AidAstralFlowCcw);
            sink.RegisterOwnedActionId(AidBehemothVisual);
            sink.RegisterOwnedActionId(AidSnakeVisual);
            sink.RegisterOwnedActionId(AidBehemothResolve);
            sink.RegisterOwnedActionId(AidSnakeResolve);

            sink.RegisterOwnedActionId(AidExoterikos1);
            sink.RegisterOwnedActionId(AidTrimorphosExoterikos);
            sink.RegisterOwnedActionId(AidExoterikos2);
            sink.RegisterOwnedActionId(AidAstralEclipseParent);
            sink.RegisterOwnedActionId(AidTriEsotericRayParent);
            sink.RegisterOwnedActionId(AidPhlegethonParent1);
            sink.RegisterOwnedActionId(AidPhlegethonParent2);
            sink.RegisterOwnedActionId(AidAlgedonParent1);
            sink.RegisterOwnedActionId(AidAlgedonParent2);
            sink.RegisterOwnedActionId(AidAniaParent1);
            sink.RegisterOwnedActionId(AidAniaParent2);
            sink.RegisterOwnedActionId(AidAdikiaParent);
            sink.RegisterOwnedActionId(AidStyxParent1);
            sink.RegisterOwnedActionId(AidStyxParent2);
            sink.RegisterOwnedActionId(AidCompleteControl);

            sink.RegisterOwnedTetherId(TetherEsotericSect);
            sink.RegisterOwnedTetherId(TetherEsotericDyad);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidParadigmUnrotated:
                    PruneExpired(nowSec);
                    _expectRotation = false;
                    _rotationDir = 0;
                    _waveSeq++;
                    break;

                case AidParadigmRotated:
                    PruneExpired(nowSec);
                    _expectRotation = true;
                    _rotationDir = 0;
                    _waveSeq++;
                    break;

                case AidAstralFlowCw1:
                case AidAstralFlowCw2:
                    SetRotationDirection(1, nowSec, RotatedDirKnownLeadSec);
                    break;

                case AidAstralFlowCcw:
                    SetRotationDirection(-1, nowSec, RotatedDirKnownLeadSec);
                    break;

                case AidBehemothResolve:
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 0.55f;
                    SyncOrAddBehemothFallback(pos, endSec, nowSec);
                    break;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBehemothResolve)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                RemoveMatching(isSnake: false, pos);
            }
            else if (cast.ActionId == AidSnakeResolve)
            {
                RemoveMatching(isSnake: true, caster.PosXZ);
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            var nowSec = mapEffect.ObservedAtSec;
            var idx = mapEffect.Index;
            var state = mapEffect.State;

            if (idx == MapIdxRotationDir)
            {
                if (state == StateDirCw)
                    SetRotationDirection(1, nowSec, RotatedDirKnownLeadSec);
                else if (state == StateDirCcw)
                    SetRotationDirection(-1, nowSec, RotatedDirKnownLeadSec);
                return;
            }

            var isBehemoth = idx is >= MapIdxBehemothMin and <= MapIdxBehemothMax;
            var isSnake = idx is >= MapIdxSnakeMin and <= MapIdxSnakeMax;
            if (!isBehemoth && !isSnake)
                return;

            switch (state)
            {
                case StateSpawn:
                    AddOrRefreshFromMapEffect(idx, isSnake, nowSec);
                    break;

                case StateChargeUnrotated:
                    UpdateTimingForIndex(idx, isSnake, rotDir: 0, nowSec + UnrotatedChargeLeadSec, keepLonger: false);
                    break;

                case StateRotateCw:
                    _expectRotation = true;
                    _rotationDir = 1;
                    UpdateTimingForIndex(idx, isSnake, rotDir: 1, nowSec + RotatedStepLeadSec, keepLonger: false);
                    break;

                case StateRotateCcw:
                    _expectRotation = true;
                    _rotationDir = -1;
                    UpdateTimingForIndex(idx, isSnake, rotDir: -1, nowSec + RotatedStepLeadSec, keepLonger: false);
                    break;

                case StateResolveUnrotated:
                    UpdateTimingForIndex(idx, isSnake, rotDir: 0, nowSec + UnrotatedResolveHoldSec, keepLonger: true);
                    break;

                case StateResolveCw:
                    UpdateTimingForIndex(idx, isSnake, rotDir: 1, nowSec + RotatedResolveHoldSec, keepLonger: true);
                    break;

                case StateResolveCcw:
                    UpdateTimingForIndex(idx, isSnake, rotDir: -1, nowSec + RotatedResolveHoldSec, keepLonger: true);
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            PruneExpired(world.NowSec);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            for (var i = 0; i < _entryCount; i++)
            {
                ref readonly var e = ref _entries[i];
                if (!e.HasTiming || nowSec > e.EndSec + ExpiryGraceSec)
                    continue;

                var startSec = MathF.Max(nowSec, e.EndSec - SnapshotWindowSec);
                if (e.IsSnake)
                {
                    sink.SubmitHazard(HazardSpec.Rect(
                        e.OriginXZ,
                        e.FacingRad,
                        SnakeLength,
                        SnakeHalfWidth,
                        startSec,
                        e.EndSec,
                        backLengthYalms: 0f,
                        HazardCertainty.DeterministicStatic,
                        ownerEntityId: 0UL,
                        id: e.HazardId,
                        dangerWeight: 2f,
                        actionId: AidSnakeResolve));
                }
                else
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        e.OriginXZ,
                        BehemothRadius,
                        startSec,
                        e.EndSec,
                        HazardCertainty.DeterministicStatic,
                        ownerEntityId: 0UL,
                        id: e.HazardId,
                        dangerWeight: 2f,
                        actionId: AidBehemothResolve));
                }
            }
        }

        private void AddOrRefreshFromMapEffect(byte mapEffectIndex, bool isSnake, float nowSec)
        {
            PruneExpired(nowSec);
            var laneCount = isSnake ? 2 : 1;
            var hasTiming = !_expectRotation || _rotationDir != 0;
            var rotDir = _expectRotation ? _rotationDir : 0;
            var endSec = hasTiming
                ? nowSec + (_expectRotation ? RotatedDirKnownLeadSec : UnrotatedSpawnLeadSec)
                : 0f;

            for (byte lane = 0; lane < laneCount; lane++)
            {
                var found = FindByMapEffect(mapEffectIndex, lane);
                if (found >= 0)
                {
                    ApplyGeometry(ref _entries[found], rotDir);
                    if (hasTiming)
                    {
                        _entries[found].HasTiming = true;
                        _entries[found].EndSec = endSec;
                    }
                    continue;
                }

                if (_entryCount >= MaxEntries)
                    continue;

                var baseId = isSnake ? AidSnakeResolve : AidBehemothResolve;
                var entry = new ParadigmHazardEntry
                {
                    MapEffectIndex = mapEffectIndex,
                    LaneIndex = lane,
                    IsSnake = isSnake,
                    HasTiming = hasTiming,
                    IsFallbackCast = false,
                    EndSec = endSec,
                    HazardId = baseId ^ (((uint)mapEffectIndex << 4) | lane) ^ (_waveSeq << 12)
                };
                ApplyGeometry(ref entry, rotDir);
                _entries[_entryCount++] = entry;
            }
        }

        private void SetRotationDirection(int rotDir, float nowSec, float leadSec)
        {
            _expectRotation = true;
            _rotationDir = rotDir;
            for (var i = 0; i < _entryCount; i++)
            {
                if (_entries[i].IsFallbackCast)
                    continue;

                var wasPending = !_entries[i].HasTiming || _entries[i].AppliedRotationDir != rotDir;
                ApplyGeometry(ref _entries[i], rotDir);
                if (wasPending)
                {
                    _entries[i].HasTiming = true;
                    _entries[i].EndSec = nowSec + leadSec;
                }
            }
        }

        private void UpdateTimingForIndex(byte mapEffectIndex, bool isSnake, int rotDir, float targetEndSec, bool keepLonger)
        {
            var foundAny = false;
            for (var i = 0; i < _entryCount; i++)
            {
                if (_entries[i].MapEffectIndex != mapEffectIndex || _entries[i].IsSnake != isSnake)
                    continue;

                foundAny = true;
                ApplyGeometry(ref _entries[i], rotDir);
                _entries[i].HasTiming = true;
                _entries[i].EndSec = keepLonger ? MathF.Max(_entries[i].EndSec, targetEndSec) : targetEndSec;
            }

            if (!foundAny)
            {
                var laneCount = isSnake ? 2 : 1;
                var baseId = isSnake ? AidSnakeResolve : AidBehemothResolve;
                for (byte lane = 0; lane < laneCount && _entryCount < MaxEntries; lane++)
                {
                    var entry = new ParadigmHazardEntry
                    {
                        MapEffectIndex = mapEffectIndex,
                        LaneIndex = lane,
                        IsSnake = isSnake,
                        HasTiming = true,
                        IsFallbackCast = false,
                        EndSec = targetEndSec,
                        HazardId = baseId ^ (((uint)mapEffectIndex << 4) | lane) ^ (_waveSeq << 12)
                    };
                    ApplyGeometry(ref entry, rotDir);
                    _entries[_entryCount++] = entry;
                }
            }
        }

        private void SyncOrAddBehemothFallback(Vector2 originXZ, float endSec, float nowSec)
        {
            for (var i = 0; i < _entryCount; i++)
            {
                if (_entries[i].IsSnake)
                    continue;
                if (Vector2.DistanceSquared(_entries[i].OriginXZ, originXZ) <= MatchToleranceSq)
                {
                    _entries[i].HasTiming = true;
                    _entries[i].EndSec = MathF.Max(_entries[i].EndSec, endSec);
                    return;
                }
            }

            if (_entryCount >= MaxEntries)
                return;

            _entries[_entryCount++] = new ParadigmHazardEntry
            {
                MapEffectIndex = 0,
                LaneIndex = 0,
                IsSnake = false,
                HasTiming = true,
                IsFallbackCast = true,
                AppliedRotationDir = 0,
                OriginXZ = originXZ,
                FacingRad = 0f,
                EndSec = MathF.Max(nowSec + 0.55f, endSec),
                HazardId = AidBehemothResolve ^ (uint)_entryCount ^ (_waveSeq << 12)
            };
        }

        private void RemoveMatching(bool isSnake, Vector2 pos)
        {
            for (var i = _entryCount - 1; i >= 0; i--)
            {
                if (_entries[i].IsSnake != isSnake)
                    continue;
                if (Vector2.DistanceSquared(_entries[i].OriginXZ, pos) <= MatchToleranceSq)
                    RemoveAt(i);
            }
        }

        private void PruneExpired(float nowSec)
        {
            for (var i = _entryCount - 1; i >= 0; i--)
            {
                if (_entries[i].HasTiming && nowSec > _entries[i].EndSec + ExpiryGraceSec)
                    RemoveAt(i);
            }

            if (_entryCount == 0 && !_expectRotation)
                _rotationDir = 0;
        }

        private int FindByMapEffect(byte mapEffectIndex, byte laneIndex)
        {
            for (var i = 0; i < _entryCount; i++)
            {
                if (!_entries[i].IsFallbackCast
                    && _entries[i].MapEffectIndex == mapEffectIndex
                    && _entries[i].LaneIndex == laneIndex)
                {
                    return i;
                }
            }
            return -1;
        }

        private void RemoveAt(int index)
        {
            _entryCount--;
            if (index < _entryCount)
                _entries[index] = _entries[_entryCount];
            _entries[_entryCount] = default;
        }

        private static void ApplyGeometry(ref ParadigmHazardEntry entry, int rotDir)
        {
            var dx = 0f;
            var dz = 0f;
            var baseFacing = 0f;

            if (!entry.IsSnake)
            {
                switch (entry.MapEffectIndex)
                {
                    case 9: dx = -BehemothOffset; dz = -BehemothOffset; break;  // NW
                    case 10: dx = BehemothOffset; dz = -BehemothOffset; break;  // NE
                    case 11: dx = -BehemothOffset; dz = BehemothOffset; break;  // SW
                    default: dx = BehemothOffset; dz = BehemothOffset; break;   // SE (12)
                }
            }
            else
            {
                var isOdd = (entry.MapEffectIndex & 1) == 1;
                var laneOffset = entry.LaneIndex == 0
                    ? (isOdd ? -SnakeLaneOuter : -SnakeLaneInner)
                    : (isOdd ? SnakeLaneInner : SnakeLaneOuter);

                switch (entry.MapEffectIndex)
                {
                    case 13:
                    case 14: // North edge shooting South (+Z)
                        dx = laneOffset;
                        dz = -SnakeEdgeOffset;
                        baseFacing = 0f;
                        break;
                    case 15:
                    case 16: // South edge shooting North (-Z)
                        dx = laneOffset;
                        dz = SnakeEdgeOffset;
                        baseFacing = MathF.PI;
                        break;
                    case 17:
                    case 18: // West edge shooting East (+X)
                        dx = -SnakeEdgeOffset;
                        dz = laneOffset;
                        baseFacing = MathF.PI * 0.5f;
                        break;
                    default: // East edge (19, 20) shooting West (-X)
                        dx = SnakeEdgeOffset;
                        dz = laneOffset;
                        baseFacing = -MathF.PI * 0.5f;
                        break;
                }
            }

            // Idempotent +/-90deg rotation in FFXIV XZ plane (North=-Z, East=+X, South=+Z, West=-X).
            float rx;
            float rz;
            float facing;
            if (rotDir > 0)
            {
                // CW +90deg: (dx, dz) -> (-dz, dx), facing -= pi/2
                rx = -dz;
                rz = dx;
                facing = baseFacing - MathF.PI * 0.5f;
            }
            else if (rotDir < 0)
            {
                // CCW -90deg: (dx, dz) -> (dz, -dx), facing += pi/2
                rx = dz;
                rz = -dx;
                facing = baseFacing + MathF.PI * 0.5f;
            }
            else
            {
                rx = dx;
                rz = dz;
                facing = baseFacing;
            }

            entry.OriginXZ = new Vector2(ArenaCenter.X + rx, ArenaCenter.Y + rz);
            entry.FacingRad = WrapAngleRad(facing);
            entry.AppliedRotationDir = rotDir;
        }

        private static float WrapAngleRad(float angle)
        {
            while (angle > MathF.PI)
                angle -= MathF.PI * 2f;
            while (angle <= -MathF.PI)
                angle += MathF.PI * 2f;
            return angle;
        }
    }
}
