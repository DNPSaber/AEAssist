using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P1nerichthonios;

/// <summary>
/// Encounter script for Asphodelos: The First Circle Normal (p1nerichthonios, CFC 808, Territory 1002).
/// Covers Gaoler's Flail / Aetherflail (28066/28067 + shell ownership 26073/26074/26079/26080),
/// Pitiless Flail line bait (26085 + headmarker 1), True Holy stack (26087 + headmarker 62),
/// Heavy Hand tankbuster (26099 + headmarker 218), Intemperance fire/ice quadrants (26096/26097/27845/27846
/// with statuses 2739/2740 and 2y center seam cross), and raidwide hints (26089/26090/26100).
/// </summary>
public sealed class P1nerichthoniosEncounterScript : EcsEncounterModule
{
    public const string Key = "p1nerichthonios";
    public const uint MapTerritoryId = 1002u;

    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaHalfExtent = 20f;

    internal const uint OidBoss = 0x3521u; // 13601 Erichthonios (Normal)

    // Verified from FFLogs 73jqRnpmgAt4VG9L#1 + jxVL3MJfmdH1Ra6q#2 + Lumina CN.
    internal const uint AidFlailShellLeft = 26073u;
    internal const uint AidFlailShellRight = 26074u;
    internal const uint AidAetherflailShellA = 26079u;
    internal const uint AidAetherflailShellB = 26080u;
    internal const uint AidPitilessFlail = 26085u;
    internal const uint AidTrueHolyShell = 26086u;
    internal const uint AidTrueHoly = 26087u;
    internal const uint AidShiningCells = 26089u;
    internal const uint AidSlamShut = 26090u;
    internal const uint AidAetherchain = 26091u;
    internal const uint AidPyreticCell = 26092u;
    internal const uint AidShiningCell = 26093u;
    internal const uint AidIntemperance = 26094u;
    internal const uint AidIntemperateTorment = 26095u;
    internal const uint AidHotSpellFast = 26096u;
    internal const uint AidColdSpellFast = 26097u;
    internal const uint AidPainfulFlux = 26098u;
    internal const uint AidHeavyHand = 26099u;
    internal const uint AidWardersWrath = 26100u;
    internal const uint AidHotSpell = 27845u;
    internal const uint AidColdSpell = 27846u;
    internal const uint AidPitilessFlailLock = 27925u;
    internal const uint AidGaolersFlailA = 28066u;
    internal const uint AidGaolersFlailB = 28067u;

    internal const uint IconPitilessFlail = 1u;   // 0x0001 line bait on 26085
    internal const uint IconTrueHoly = 62u;       // 0x003E party stack on 26087
    internal const uint IconHeavyHand = 218u;     // 0x00DA tankbuster on 26099

    internal const uint SidColdSpell = 2739u;
    internal const uint SidHotSpell = 2740u;
    internal const uint SidAetherchainElement = 2195u;
    internal const ushort AetherchainParamFire = 332;   // 0x014C -> Pyretic Cell (26092)
    internal const ushort AetherchainParamLight = 333;  // 0x014D -> Shining Cell (26093)

    internal const ushort ModIdShiningCellsArena = 1;
    internal const short ModPrioShiningCellsArena = 10;

    private const float HalfPi = MathF.PI * 0.5f;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P1nerichthoniosEncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtent, ArenaHalfExtent))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtent, ArenaHalfExtent));
        b.Oid(OidBoss, 10, isBoss: true);

        // No-Omen ER=60 raidwides.
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidWardersWrath, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidShiningCells, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidSlamShut, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds)
    {
        SetArenaModifier(modifierId, priority, op, in bounds);
        TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, float.NaN);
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
        // Use explicit SimpleAoeComponent so defaultDurationSec matches the real 8.7s cast (b.SimpleAoe defaults to 4.0s).
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidGaolersFlailA, HazardShape.Cone, 60f, HalfPi, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.7f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidGaolersFlailB, HazardShape.Cone, 60f, HalfPi, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 8.7f));
        ActivatePersistentComponent(new FlailShellOwnershipComponent(this));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 3f, actionId: AidPitilessFlail, iconId: IconPitilessFlail, tetherId: 0u, isTankBuster: false, defaultDurationSec: 5.5f));
        ActivatePersistentComponent(new StackWithIconComponent(this, IconTrueHoly, AidTrueHoly, 6f, durationSec: 5.4f));
        ActivatePersistentComponent(new HeavyHandTankbusterComponent(this));
        ActivatePersistentComponent(new IntemperanceComponent(this));
        ActivatePersistentComponent(new ShiningCellsComponent(this));
    }

    /// <summary>
    /// Claims boss visual shell casts (26073/26074/26079/26080, 26086, 27925) so AutoHazardSensor
    /// does not emit duplicate or conflicting telegraphs alongside the authoritative helper casts.
    /// </summary>
    private sealed class FlailShellOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset() { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidFlailShellLeft);
            sink.RegisterOwnedActionId(AidFlailShellRight);
            sink.RegisterOwnedActionId(AidAetherflailShellA);
            sink.RegisterOwnedActionId(AidAetherflailShellB);
            sink.RegisterOwnedActionId(AidTrueHolyShell);
            sink.RegisterOwnedActionId(AidPitilessFlailLock);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink) { }
    }

    /// <summary>
    /// Tracks Heavy Hand tankbuster (26099 + headmarker 218). Claims marker 218 so AutoHazardSensor
    /// does not draw a fake 5y dodge circle on the main tank.
    /// </summary>
    private sealed class HeavyHandTankbusterComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const float DefaultDurationSec = 5.2f;

        private bool _active;
        private ulong _sourceId;
        private ulong _targetId;
        private float _endSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _active = false;
            _sourceId = 0UL;
            _targetId = 0UL;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHeavyHand);
            sink.RegisterOwnedHeadmarkerId(IconHeavyHand);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconHeavyHand || targetEntityId == 0UL)
                return;

            _active = true;
            _sourceId = actor.EntityId == targetEntityId || !actor.IsHostile ? 0UL : actor.EntityId;
            _targetId = targetEntityId;
            _endSec = nowSec + DefaultDurationSec;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidHeavyHand)
                return;

            _active = true;
            _sourceId = caster.EntityId;
            if (cast.TargetEntityId != 0UL)
                _targetId = cast.TargetEntityId;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHeavyHand)
                _active = false;
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHeavyHand)
                _active = false;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHeavyHand)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;

            if (world.NowSec > _endSec + 0.15f)
            {
                _active = false;
                return;
            }

            if (_sourceId == 0UL && world.HasPrimaryBoss && world.PrimaryBoss.IsAlive && world.PrimaryBoss.EntityId != _targetId)
                _sourceId = world.PrimaryBoss.EntityId;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var targetMask = _targetId != 0UL && world.TryFindPartySlot(_targetId, out var slot)
                ? PartyBitMask.FromSlot(slot)
                : PartyBitMask.Empty;

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.TankBuster,
                SourceEntityId = _sourceId,
                TargetEntityId = _targetId,
                TargetPartyMask = targetMask,
                ActionOrStatusId = AidHeavyHand,
                TriggerAtSec = _endSec,
                Severity = 4,
                HintCode = "heavy_hand_tb"
            });
        }
    }

    /// <summary>
    /// Tracks Intemperance quadrant fire/ice casts (26096/26097 fast 1.5s, 27845/27846 4.0s, ER=19 XA=19)
    /// plus MapEffect idx=0..11 three-wave previews (0x00020001 Hot, 0x00200010 Cold).
    /// Note: CastLocation is the north edge midpoint of each quadrant facing +Z (facingRad=0, backLength=0),
    /// while caster.PosXZ is the quadrant center. Emits matching same-element tiles as hazards, the 1y
    /// half-width center seam cross, and next-wave flipped-element tiles as future hazards.
    /// </summary>
    private sealed class IntemperanceComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxTiles = 8;
        private const int WaveCount = 3;
        private const float TileLength = 19f;
        private const float TileHalfWidth = 9.5f;
        private const float SeamHalfWidth = 1.0f;
        private const float SnapshotWindowSec = 0.35f;
        private const float PostResolveDelaySec = 0.95f;
        private const uint MapStateHot = 0x00020001u;
        private const uint MapStateCold = 0x00200010u;
        private const uint MapStateClearA = 0x00080004u;
        private const uint MapStateClearB = 0x00800004u;
        private const uint MapStateReset = 0x00040004u;

        // North-edge midpoints facing +Z (quad: 0=NW, 1=NE, 2=SE, 3=SW).
        private static readonly Vector2[] QuadOrigins =
        [
            new(89.5f, 80f),
            new(110.5f, 80f),
            new(110.5f, 101f),
            new(89.5f, 101f)
        ];

        private struct TileCast
        {
            public ulong CasterId;
            public uint ActionId;
            public bool IsHot;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly TileCast[] _tiles = new TileCast[MaxTiles];
        private readonly byte[] _grid = new byte[12]; // quad * 3 + wave; 0=None, 1=Hot, 2=Cold
        private readonly float[] _waveEndSec = new float[WaveCount];
        private int _count;
        private bool _planActive;
        private int _currentWave;
        private float _postResolveStatusDelayUntilSec;
        private bool _lastObservedHadCold;
        private bool _lastObservedHadHot;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_tiles, 0, _count);
            Array.Clear(_grid, 0, _grid.Length);
            Array.Clear(_waveEndSec, 0, _waveEndSec.Length);
            _count = 0;
            _planActive = false;
            _currentWave = 0;
            _postResolveStatusDelayUntilSec = 0f;
            _lastObservedHadCold = false;
            _lastObservedHadHot = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidIntemperance);
            sink.RegisterOwnedActionId(AidIntemperateTorment);
            sink.RegisterOwnedActionId(AidHotSpellFast);
            sink.RegisterOwnedActionId(AidColdSpellFast);
            sink.RegisterOwnedActionId(AidPainfulFlux);
            sink.RegisterOwnedActionId(AidHotSpell);
            sink.RegisterOwnedActionId(AidColdSpell);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index >= 12)
                return;

            var idx = mapEffect.Index;
            if (mapEffect.State == MapStateHot)
            {
                _grid[idx] = 1;
            }
            else if (mapEffect.State == MapStateCold)
            {
                _grid[idx] = 2;
            }
            else if (mapEffect.State is MapStateClearA or MapStateClearB or MapStateReset)
            {
                _grid[idx] = 0;
                if (mapEffect.State == MapStateReset && IsGridEmpty())
                {
                    _planActive = false;
                    _currentWave = 0;
                    _postResolveStatusDelayUntilSec = 0f;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidIntemperateTorment)
            {
                _planActive = true;
                _currentWave = 0;
                _postResolveStatusDelayUntilSec = 0f;
                var w0 = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.7f) + 2.80f;
                _waveEndSec[0] = w0;
                _waveEndSec[1] = w0 + 9.0f;
                _waveEndSec[2] = w0 + 18.0f;
                return;
            }

            if (!TryClassifyTile(cast.ActionId, out var isHot, out var defaultDur))
                return;

            var origin = cast.HasLocation
                ? cast.LocationXZ
                : new Vector2(caster.PosXZ.X, caster.PosXZ.Y - TileHalfWidth);
            var facing = cast.HasLocation ? cast.RotationRad : 0f;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + defaultDur;

            var existing = -1;
            for (var i = 0; i < _count; i++)
            {
                if (_tiles[i].CasterId == caster.EntityId)
                {
                    existing = i;
                    break;
                }
            }

            var tile = new TileCast
            {
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                IsHot = isHot,
                OriginXZ = origin,
                FacingRad = facing,
                EndSec = endSec
            };

            if (existing >= 0)
            {
                _tiles[existing] = tile;
            }
            else if (_count < MaxTiles)
            {
                _tiles[_count++] = tile;
            }

            if (_planActive && _currentWave < WaveCount)
            {
                _waveEndSec[_currentWave] = endSec;
                _postResolveStatusDelayUntilSec = 0f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidIntemperateTorment)
            {
                _planActive = true;
                _currentWave = 0;
                _postResolveStatusDelayUntilSec = 0f;
                _waveEndSec[0] = nowSec + 2.55f;
                _waveEndSec[1] = _waveEndSec[0] + 9.0f;
                _waveEndSec[2] = _waveEndSec[1] + 9.0f;
                return;
            }

            RemoveTile(caster.EntityId, cast.ActionId, nowSec);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            RemoveTile(caster.EntityId, cast.ActionId, nowSec);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            RemoveTile(caster.EntityId, cast.ActionId, nowSec);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!world.Player.InCombat || (world.HasPrimaryBoss && world.PrimaryBoss.IsDead))
            {
                Reset();
                return;
            }

            var hadTiles = _count > 0;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _tiles[i].EndSec + 0.15f)
                    RemoveAt(i);
            }
            if (hadTiles && _count == 0)
                OnWaveCompleted(world.NowSec);

            if (_planActive && _currentWave < WaveCount && _count == 0 && world.NowSec > _waveEndSec[_currentWave] + 1.5f)
            {
                _currentWave++;
                if (_currentWave >= WaveCount)
                    _planActive = false;
            }

            if (_postResolveStatusDelayUntilSec > 0f)
            {
                var hasCold = world.HasStatus(world.Player.EntityId, SidColdSpell);
                var hasHot = world.HasStatus(world.Player.EntityId, SidHotSpell);
                if (hasCold != _lastObservedHadCold || hasHot != _lastObservedHadHot)
                    _postResolveStatusDelayUntilSec = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var hasCold = world.HasStatus(world.Player.EntityId, SidColdSpell);
            var hasHot = world.HasStatus(world.Player.EntityId, SidHotSpell);
            var emittedCurrent = false;
            var currentWaveEnd = float.PositiveInfinity;

            if (_count > 0)
            {
                _lastObservedHadCold = hasCold;
                _lastObservedHadHot = hasHot;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var t = ref _tiles[i];
                    if (t.EndSec < currentWaveEnd)
                        currentWaveEnd = t.EndSec;

                    var isDangerous = (hasCold && !t.IsHot)
                        || (hasHot && t.IsHot)
                        || (!hasCold && !hasHot);
                    if (!isDangerous)
                        continue;

                    var startSec = MathF.Max(world.NowSec, t.EndSec - SnapshotWindowSec);
                    var spec = HazardSpec.Rect(
                        t.OriginXZ,
                        t.FacingRad,
                        lengthYalms: TileLength,
                        halfWidthYalms: TileHalfWidth,
                        startSec: startSec,
                        endSec: t.EndSec,
                        backLengthYalms: 0f,
                        certainty: HazardCertainty.DeterministicStatic,
                        ownerEntityId: t.CasterId,
                        id: t.ActionId ^ (uint)(i * 2654435761u),
                        dangerWeight: 6f,
                        actionId: t.ActionId);
                    sink.SubmitHazard(in spec);
                }
                emittedCurrent = true;
            }
            else if (_planActive && _currentWave < WaveCount && world.NowSec >= _postResolveStatusDelayUntilSec && HasWaveData(_currentWave))
            {
                var endSec = MathF.Max(world.NowSec + 0.1f, _waveEndSec[_currentWave]);
                var startSec = MathF.Max(world.NowSec, endSec - SnapshotWindowSec);
                currentWaveEnd = endSec;
                for (var quad = 0; quad < 4; quad++)
                {
                    var cell = _grid[(quad * WaveCount) + _currentWave];
                    if (cell == 0)
                        continue;
                    var isHot = cell == 1;
                    var isDangerous = (hasCold && !isHot)
                        || (hasHot && isHot)
                        || (!hasCold && !hasHot);
                    if (!isDangerous)
                        continue;

                    var actionId = isHot
                        ? (_currentWave == 0 ? AidHotSpellFast : AidHotSpell)
                        : (_currentWave == 0 ? AidColdSpellFast : AidColdSpell);
                    var spec = HazardSpec.Rect(
                        QuadOrigins[quad],
                        facingRad: 0f,
                        lengthYalms: TileLength,
                        halfWidthYalms: TileHalfWidth,
                        startSec: startSec,
                        endSec: endSec,
                        backLengthYalms: 0f,
                        certainty: HazardCertainty.DeterministicStatic,
                        id: AidPainfulFlux ^ (uint)(50 + quad),
                        dangerWeight: 6f,
                        actionId: actionId);
                    sink.SubmitHazard(in spec);
                }
                emittedCurrent = true;
            }

            if (emittedCurrent && float.IsFinite(currentWaveEnd))
            {
                var seamStart = MathF.Max(world.NowSec, currentWaveEnd - SnapshotWindowSec);
                var seam = HazardSpec.Cross(
                    ArenaCenterXZ,
                    facingRad: 0f,
                    lengthYalms: ArenaHalfExtent,
                    halfWidthYalms: SeamHalfWidth,
                    startSec: seamStart,
                    endSec: currentWaveEnd,
                    certainty: HazardCertainty.DeterministicStatic,
                    id: AidPainfulFlux,
                    dangerWeight: 6f,
                    actionId: AidPainfulFlux);
                sink.SubmitHazard(in seam);
            }

            if (emittedCurrent && _planActive && _currentWave + 1 < WaveCount && (hasCold ^ hasHot))
            {
                var nextWave = _currentWave + 1;
                if (HasWaveData(nextWave))
                {
                    var nextHasHot = hasCold;
                    var nextHasCold = hasHot;
                    var futEnd = MathF.Max(currentWaveEnd + 0.5f, _waveEndSec[nextWave]);
                    var futStart = MathF.Max(world.NowSec, futEnd - SnapshotWindowSec);
                    for (var quad = 0; quad < 4; quad++)
                    {
                        var cell = _grid[(quad * WaveCount) + nextWave];
                        if (cell == 0)
                            continue;
                        var isHot = cell == 1;
                        var isDangerous = (nextHasCold && !isHot) || (nextHasHot && isHot);
                        if (!isDangerous)
                            continue;

                        var futSpec = HazardSpec.Rect(
                            QuadOrigins[quad],
                            facingRad: 0f,
                            lengthYalms: TileLength,
                            halfWidthYalms: TileHalfWidth,
                            startSec: futStart,
                            endSec: futEnd,
                            backLengthYalms: 0f,
                            certainty: HazardCertainty.DeterministicStatic,
                            id: AidPainfulFlux ^ (uint)(100 + quad),
                            dangerWeight: 4f,
                            actionId: isHot ? AidHotSpell : AidColdSpell);
                        sink.SubmitFutureHazard(in futSpec);
                    }
                }
            }
        }

        private bool IsGridEmpty()
        {
            for (var i = 0; i < _grid.Length; i++)
            {
                if (_grid[i] != 0)
                    return false;
            }
            return true;
        }

        private bool HasWaveData(int wave)
        {
            for (var quad = 0; quad < 4; quad++)
            {
                if (_grid[(quad * WaveCount) + wave] != 0)
                    return true;
            }
            return false;
        }

        private static bool TryClassifyTile(uint actionId, out bool isHot, out float defaultDurationSec)
        {
            switch (actionId)
            {
                case AidHotSpellFast:
                    isHot = true;
                    defaultDurationSec = 1.5f;
                    return true;
                case AidColdSpellFast:
                    isHot = false;
                    defaultDurationSec = 1.5f;
                    return true;
                case AidHotSpell:
                    isHot = true;
                    defaultDurationSec = 4.0f;
                    return true;
                case AidColdSpell:
                    isHot = false;
                    defaultDurationSec = 4.0f;
                    return true;
                default:
                    isHot = false;
                    defaultDurationSec = 0f;
                    return false;
            }
        }

        private void RemoveTile(ulong casterId, uint actionId, float nowSec)
        {
            if (actionId != AidHotSpellFast && actionId != AidColdSpellFast && actionId != AidHotSpell && actionId != AidColdSpell)
                return;

            var removed = false;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_tiles[i].CasterId == casterId && _tiles[i].ActionId == actionId)
                {
                    RemoveAt(i);
                    removed = true;
                }
            }
            if (removed && _count == 0)
                OnWaveCompleted(nowSec);
        }

        private void OnWaveCompleted(float nowSec)
        {
            if (!_planActive)
                return;
            _currentWave++;
            if (_currentWave >= WaveCount)
            {
                _planActive = false;
                _postResolveStatusDelayUntilSec = 0f;
            }
            else
            {
                _postResolveStatusDelayUntilSec = nowSec + PostResolveDelaySec;
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_tiles, index + 1, _tiles, index, remaining);
            _tiles[--_count] = default;
        }
    }

    /// <summary>
    /// Tracks Shining Cells arena switch (MapEffect idx=15: 0x00020001 -> Circle(20), 0x00040004 -> restore Rect)
    /// and Aetherchain/Aetherflail floor detonations (Boss Status 2195: ExtraParam 332 Fire / 333 Light).
    /// Inner ring radius=12y (even octants Fire, odd octants Light); outer ring 12..20y has inverted colors.
    /// Does not clear hazards on CastFinished 26091 / CastCancelled 26079/26080 / StatusRemoved 2195 because
    /// the real floor blast (26092/26093) arrives ~0.75-0.95s later.
    /// </summary>
    private sealed class ShiningCellsComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const float InnerRadiusYalms = 12f;
        private const float OuterRadiusYalms = 20f;
        private const float OctantHalfAngle = MathF.PI / 8f;
        private const float QuarterTurn = MathF.PI * 0.5f;
        private const float SnapshotWindowSec = 0.35f;
        private const byte MapIdxCells = 15;
        private const uint MapStateCellsOn = 0x00020001u;
        private const uint MapStateCellsOff = 0x00040004u;

        private bool _cellsActive;
        private bool _detonatePending;
        private bool _detonateIsFire;
        private ulong _casterId;
        private float _detonateSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _detonatePending = false;
            _detonateIsFire = false;
            _casterId = 0UL;
            _detonateSec = 0f;
            DeactivateCellsArena();
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAetherchain);
            sink.RegisterOwnedActionId(AidPyreticCell);
            sink.RegisterOwnedActionId(AidShiningCell);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != MapIdxCells)
                return;

            if (mapEffect.State == MapStateCellsOn)
                ActivateCellsArena();
            else if (mapEffect.State == MapStateCellsOff)
                Reset();
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidAetherchainElement)
                return;
            if (status.ExtraParam is not (AetherchainParamFire or AetherchainParamLight))
                return;
            if (actor.DataId != OidBoss && !actor.IsHostile)
                return;

            ActivateCellsArena();
            _detonatePending = true;
            _detonateIsFire = status.ExtraParam == AetherchainParamFire;
            _casterId = actor.EntityId;
            _detonateSec = nowSec + 5.9f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_detonatePending)
                return;

            if (cast.ActionId == AidAetherchain)
            {
                _detonateSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.7f) + 1.15f;
            }
            else if (cast.ActionId is AidAetherflailShellA or AidAetherflailShellB)
            {
                _detonateSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 8.7f) + 0.15f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            // Keep hazard alive after 26091 finishes; actual blast resolves ~0.9s later.
            if (_detonatePending && cast.ActionId == AidAetherchain)
                _detonateSec = nowSec + 0.90f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidAetherflailShellA or AidAetherflailShellB)
            {
                if (_detonatePending)
                    _detonateSec = nowSec + 0.85f;
                return;
            }

            if (cast.ActionId is AidPyreticCell or AidShiningCell)
            {
                _detonatePending = false;
                return;
            }

            if (cast.ActionId == AidSlamShut)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!world.Player.InCombat || (world.HasPrimaryBoss && world.PrimaryBoss.IsDead))
            {
                Reset();
                return;
            }

            if (_detonatePending && world.NowSec > _detonateSec + 1.5f)
                _detonatePending = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_detonatePending)
                return;

            var actionId = _detonateIsFire ? AidPyreticCell : AidShiningCell;
            var endSec = MathF.Max(world.NowSec + 0.1f, _detonateSec);
            var startSec = MathF.Max(world.NowSec, endSec - SnapshotWindowSec);
            var innerBase = _detonateIsFire ? -OctantHalfAngle : OctantHalfAngle;
            var outerBase = -innerBase;

            for (var k = 0; k < 4; k++)
            {
                var innerFacing = MechanicsMath.NormalizeSignedAngle(innerBase + (k * QuarterTurn));
                var innerSpec = HazardSpec.Cone(
                    ArenaCenterXZ,
                    innerFacing,
                    InnerRadiusYalms,
                    OctantHalfAngle,
                    startSec,
                    endSec,
                    ownerEntityId: _casterId,
                    id: actionId ^ (uint)(k + 1),
                    dangerWeight: 5f,
                    actionId: actionId);
                sink.SubmitHazard(in innerSpec);

                var outerFacing = MechanicsMath.NormalizeSignedAngle(outerBase + (k * QuarterTurn));
                var outerSpec = new HazardSpec
                {
                    Id = actionId ^ (uint)(k + 5),
                    ActionId = actionId,
                    Shape = HazardShape.DonutSector,
                    Certainty = HazardCertainty.DeterministicStatic,
                    OriginXZ = ArenaCenterXZ,
                    FacingRad = outerFacing,
                    Param1 = OuterRadiusYalms,
                    Param2 = InnerRadiusYalms,
                    Param3 = OctantHalfAngle,
                    OwnerEntityId = _casterId,
                    TargetPartyMask = PartyBitMask.All8,
                    StartSec = startSec,
                    EndSec = endSec,
                    DangerWeight = 5f
                };
                sink.SubmitHazard(in outerSpec);
            }
        }

        private void ActivateCellsArena()
        {
            if (_cellsActive)
                return;
            _cellsActive = true;
            if (Module is P1nerichthoniosEncounterScript script)
            {
                var circle = ArenaBoundsSpec.Circle(ArenaCenterXZ, OuterRadiusYalms);
                script.SetArenaModifierSynced(ModIdShiningCellsArena, ModPrioShiningCellsArena, ArenaModifierOp.ReplaceOuter, in circle);
            }
        }

        private void DeactivateCellsArena()
        {
            if (!_cellsActive)
                return;
            _cellsActive = false;
            if (Module is P1nerichthoniosEncounterScript script)
                script.ClearArenaModifierSynced(ModIdShiningCellsArena);
        }
    }
}
