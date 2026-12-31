using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M01nbiackcat;

/// <summary>
/// Hand-verified encounter script for AAC Light-heavyweight M1 Normal ('m01nbiackcat', T1225 / CFC 985).
/// Built from local Lumina geometry, FFLogs v2 normal kill logs (diff=100), and community cross-checks.
/// </summary>
public sealed class M01nbiackcatEncounterScript : EcsEncounterModule
{
    public const string Key = "m01nbiackcat";
    public const uint MapTerritoryId = 1225u;

    // Boss & shared engine action IDs (strictly M1N normal; zero M1S IDs).
    public const uint OidBoss = 0x429Cu;                  // 17052 Black Cat (Normal)
    public const uint AidOvershadowHelper = 26708u;       // SE shared invisible line-stack/target-select helper
    public const uint AidOvershadowResolve = 37658u;      // Line stack resolve (60y x 5y)
    public const uint AidShockwaveCast = 37662u;          // Radial knockback 18y (Omen 350)
    public const uint AidClawfulStack = 37693u;           // Party stack resolve (5y)
    public const uint AidGrimalkinGaleSpread = 37695u;    // 8-player spread resolve (5y)
    public const uint AidBloodyScratch = 37696u;          // Raidwide
    public const uint AidBiscuitMaker = 37706u;           // Single-target tankbuster

    // Mouser (4x4 breakable tile grid, 10x10y each over [80..120] x [80..120]).
    public const uint AidMouserShell = 37651u;
    public const uint AidMouserTelegraphWave1 = 37653u;   // CastType=12, 10x10y, Omen 464
    public const uint AidMouserTelegraphWave2 = 39275u;   // CastType=12, 10x10y, Omen 464
    public const uint AidMouserCrackPulse = 37654u;       // Pre-impact crack pulse (do not double-count)
    public const uint AidMouserResolve = 38053u;          // Authoritative tile hit / break (10x10y)

    // Elevate and Eviscerate (tethered player slam + 3.7s delayed 10x10y impact).
    public const uint AidElevateAndEviscerate = 37655u;
    public const uint AidImpactResolve = 39250u;

    // Verified headmarker IDs (from FFLogs z7Lw2TkPtg8mGqYZ#1 & Ym1RJhaCgjtM4cVG#2).
    public const uint IconClawfulStack = 93u;             // 0x005D
    public const uint IconBiscuitMakerTb = 218u;          // 0x00DA
    public const uint IconGrimalkinGaleSpread = 376u;     // 0x0178

    // Verified tether IDs (from FFLogs z7Lw2TkPtg8mGqYZ#1 & Ym1RJhaCgjtM4cVG#2).
    public const uint TetherCopycat = 12u;                // 0x000C NPC->NPC copycat clone link
    public const uint TetherElevateA = 267u;              // 0x010B Elevate and Eviscerate player tether
    public const uint TetherElevateB = 268u;              // 0x010C Elevate and Eviscerate player tether

    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaHalfExtentYalms = 20f;
    private const ushort ModIdTileCutouts = 10;
    private const short ModPrioTileCutouts = 20;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M01nbiackcatEncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms));
        b.Oid(OidBoss, 10, isBoss: true);
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidBiscuitMaker, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBloodyScratch, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Retain shared helper 26708u on Overshadow line stack.
        ActivatePersistentComponent(new LineStackComponent(this, 0u, AidOvershadowResolve, lengthYalms: 60f, halfWidthYalms: 2.5f, durationSec: 5.3f, castActionId: AidOvershadowHelper));
        // Grimalkin Gale: 8-player 5y spread with Headmarker 376 (0x0178).
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidGrimalkinGaleSpread, 5f, suppressHeadmarkerId: IconGrimalkinGaleSpread));
        // Clawful: party 5y stack with Headmarker 93 (0x005D).
        ActivatePersistentComponent(new StackWithCastComponent(this, AidClawfulStack, 5f, suppressHeadmarkerId: IconClawfulStack, isDonutStack: false, donutInnerRadiusYalms: 0f));
        // Biscuit Maker: single-target tankbuster with Headmarker 218 (0x00DA).
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 4f, actionId: AidBiscuitMaker, iconId: IconBiscuitMakerTb, isTankBuster: true, defaultDurationSec: 5.0f));
        // Shockwave: radial knockback 18y stopped by outer wall.
        ActivatePersistentComponent(new KnockbackComponent(this, AidShockwaveCast, 18f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAfterWall: true));
        // Mouser: 4x4 tile durability tracking + wave telegraphs + broken-tile pitfall obstacles.
        ActivatePersistentComponent(new MouserTileComponent(this));
        // Elevate and Eviscerate: owns tethers 267/268/12 + delayed Impact 39250 hazard on ally target.
        ActivatePersistentComponent(new ElevateAndCloneTetherComponent(this));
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

    /// <summary>
    /// Tracks the 4x4 breakable tile arena (10x10y per tile over [80..120] x [80..120]) via both
    /// Lumina-verified MapEffect indices 0x00..0x0F (shared ManagedSG=170 with M1S, carving real
    /// ArenaBoundsSpec.CustomMultiDiff cutouts and handling tile repair) and verified Mouser action
    /// events (37653/39275 telegraphs, 38053 authoritative hit/break).
    /// </summary>
    private sealed class MouserTileComponent : EncounterComponent
    {
        private const int GridSize = 4;
        private const int TileCount = GridSize * GridSize;
        private const float ArenaMinXZ = 80f;
        private const float TileSize = 10f;
        private const float TileHalfSize = 5f;
        private const float SnapshotWindowSec = 0.35f;
        private const int MaxActiveCasts = 32;

        private const uint StateDamaged = 0x00020001u;
        private const uint StateDestroyed = 0x00200010u;
        private const uint StateRepairDestroyed = 0x01000004u;
        private const uint StateRepairDamaged = 0x00800004u;
        private const uint StateRepairShort = 0x00080004u;

        private struct CastSlot
        {
            public bool Active;
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly byte[] _tileDamage = new byte[TileCount];
        private readonly CastSlot[] _casts = new CastSlot[MaxActiveCasts];
        private ushort _destroyedMask;

        public MouserTileComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_tileDamage);
            Array.Clear(_casts);
            _destroyedMask = 0;
            if (Module is M01nbiackcatEncounterScript ecs)
                ecs.ClearArenaModifierSynced(ModIdTileCutouts);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index > 0x0Fu)
                return;

            var idx = mapEffect.Index;
            var bit = (ushort)(1u << idx);
            switch (mapEffect.State)
            {
                case StateDamaged:
                    if (_tileDamage[idx] < 1)
                        _tileDamage[idx] = 1;
                    break;
                case StateDestroyed:
                    _tileDamage[idx] = 2;
                    _destroyedMask |= bit;
                    UpdateBounds();
                    break;
                case StateRepairDestroyed:
                case StateRepairDamaged:
                case StateRepairShort:
                    _tileDamage[idx] = 0;
                    _destroyedMask &= (ushort)~bit;
                    UpdateBounds();
                    break;
            }
        }

        private void UpdateBounds()
        {
            if (Module is not M01nbiackcatEncounterScript ecs)
                return;

            if (_destroyedMask == 0 || _destroyedMask == 0xFFFF)
            {
                ecs.ClearArenaModifierSynced(ModIdTileCutouts);
                return;
            }

            Span<ArenaCutout> cutouts = stackalloc ArenaCutout[ArenaBoundsSpec.MaxCutouts];
            var count = 0;
            for (var i = 0; i < TileCount; i++)
            {
                if ((_destroyedMask & (1u << i)) != 0u)
                {
                    var x = -15f + 10f * (i & 3);
                    var z = -15f + 10f * (i >> 2);
                    cutouts[count++] = ArenaCutout.Rect(new Vector2(ArenaCenterXZ.X + x, ArenaCenterXZ.Y + z), TileHalfSize, TileHalfSize);
                }
            }

            var bounds = ArenaBoundsSpec.CustomMultiDiff(
                ArenaCenterXZ,
                ArenaHalfExtentYalms,
                ArenaHalfExtentYalms,
                cutouts[..count],
                rotationRad: 0f,
                edgeInsetYalms: ArenaBoundsSpec.DefaultEdgeInsetYalms);
            ecs.SetArenaModifierSynced(ModIdTileCutouts, ModPrioTileCutouts, ArenaModifierOp.ReplaceOuter, in bounds);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidMouserShell);
            sink.RegisterOwnedActionId(AidMouserTelegraphWave1);
            sink.RegisterOwnedActionId(AidMouserTelegraphWave2);
            sink.RegisterOwnedActionId(AidMouserCrackPulse);
            sink.RegisterOwnedActionId(AidMouserResolve);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidMouserTelegraphWave1 or AidMouserTelegraphWave2))
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.0f;
            var freeIdx = -1;
            for (var i = 0; i < MaxActiveCasts; i++)
            {
                if (_casts[i].Active && _casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                {
                    _casts[i].OriginXZ = origin;
                    _casts[i].FacingRad = cast.RotationRad;
                    _casts[i].EndSec = endSec;
                    return;
                }
                if (freeIdx < 0 && !_casts[i].Active)
                    freeIdx = i;
            }
            if (freeIdx >= 0)
            {
                _casts[freeIdx] = new CastSlot
                {
                    Active = true,
                    CasterId = caster.EntityId,
                    ActionId = cast.ActionId,
                    OriginXZ = origin,
                    FacingRad = cast.RotationRad,
                    EndSec = endSec
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidMouserTelegraphWave1 or AidMouserTelegraphWave2)
                ClearCast(caster.EntityId, cast.ActionId);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidMouserTelegraphWave1 or AidMouserTelegraphWave2)
                ClearCast(caster.EntityId, cast.ActionId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidMouserResolve)
                return;

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var center = origin + new Vector2(MathF.Sin(cast.RotationRad), MathF.Cos(cast.RotationRad)) * TileHalfSize;
            var tileIdx = ToTileIndex(center);
            if ((uint)tileIdx < TileCount && _tileDamage[tileIdx] < 2)
                _tileDamage[tileIdx]++;
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxActiveCasts; i++)
            {
                if (_casts[i].Active && world.NowSec > _casts[i].EndSec + 0.5f)
                    _casts[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            // Emit active 10x10y Mouser telegraphs with delayed snapshot StartSec.
            for (var i = 0; i < MaxActiveCasts; i++)
            {
                if (!_casts[i].Active)
                    continue;
                ref readonly var slot = ref _casts[i];
                var startSec = MathF.Max(world.NowSec, slot.EndSec - SnapshotWindowSec);
                var endSec = MathF.Max(startSec + 0.1f, slot.EndSec);
                sink.SubmitHazard(HazardSpec.Rect(
                    originXZ: slot.OriginXZ,
                    facingRad: slot.FacingRad,
                    lengthYalms: TileSize,
                    halfWidthYalms: TileHalfSize,
                    startSec: startSec,
                    endSec: endSec,
                    ownerEntityId: slot.CasterId,
                    dangerWeight: 2f,
                    actionId: slot.ActionId));
            }

            // Emit persistent pitfall voidzones for any tile struck twice (broken).
            for (var idx = 0; idx < TileCount; idx++)
            {
                if (_tileDamage[idx] < 2)
                    continue;
                var row = idx / GridSize;
                var col = idx % GridSize;
                var backCenter = new Vector2(
                    ArenaMinXZ + col * TileSize + TileHalfSize,
                    ArenaMinXZ + row * TileSize);
                sink.SubmitHazard(HazardSpec.Rect(
                    originXZ: backCenter,
                    facingRad: 0f,
                    lengthYalms: TileSize,
                    halfWidthYalms: TileHalfSize,
                    startSec: world.NowSec,
                    endSec: world.NowSec + 10f,
                    dangerWeight: 100f,
                    actionId: AidMouserResolve));
            }
        }

        private void ClearCast(ulong casterId, uint actionId)
        {
            for (var i = 0; i < MaxActiveCasts; i++)
            {
                if (_casts[i].Active && _casts[i].CasterId == casterId && _casts[i].ActionId == actionId)
                    _casts[i].Active = false;
            }
        }

        private static int ToTileIndex(Vector2 centerXZ)
        {
            var col = (int)MathF.Floor((centerXZ.X - ArenaMinXZ) / TileSize);
            var row = (int)MathF.Floor((centerXZ.Y - ArenaMinXZ) / TileSize);
            if (col < 0 || col >= GridSize || row < 0 || row >= GridSize)
                return -1;
            return row * GridSize + col;
        }
    }

    /// <summary>
    /// Owns Copycat NPC tether (12) and Elevate and Eviscerate tethers (267/268) so AutoHazardSensor
    /// never emits spurious 4y capsule walls. Tracks the targeted player across cast 37655 and emits
    /// a delayed 10x10y Impact (39250) hazard around an allied target 3.7s after cast finish.
    /// </summary>
    private sealed class ElevateAndCloneTetherComponent : EncounterComponent
    {
        private const float ImpactDelayAfterCastSec = 3.7f;
        private const float SnapshotWindowSec = 0.35f;
        private const float TileSize = 10f;
        private const float TileHalfSize = 5f;

        private ulong _tetheredPlayerId;
        private ulong _impactTargetId;
        private float _impactEndSec;
        private bool _impactActive;

        public ElevateAndCloneTetherComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _tetheredPlayerId = 0UL;
            _impactTargetId = 0UL;
            _impactEndSec = 0f;
            _impactActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidElevateAndEviscerate);
            sink.RegisterOwnedActionId(AidImpactResolve);
            sink.RegisterOwnedTetherId(TetherCopycat);
            sink.RegisterOwnedTetherId(TetherElevateA);
            sink.RegisterOwnedTetherId(TetherElevateB);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId is not (TetherElevateA or TetherElevateB))
                return;
            _tetheredPlayerId = source.DataId == OidBoss ? tether.TargetEntityId : source.EntityId;
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId is not (TetherElevateA or TetherElevateB))
                return;
            var otherId = source.DataId == OidBoss ? tether.TargetEntityId : source.EntityId;
            if (otherId == _tetheredPlayerId
                || (tether.TetherId == 0u && tether.TargetEntityId == 0UL && (source.DataId == OidBoss || source.EntityId == _tetheredPlayerId)))
                _tetheredPlayerId = 0UL;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidElevateAndEviscerate)
                return;
            var targetId = cast.TargetEntityId != 0UL && cast.TargetEntityId != caster.EntityId
                ? cast.TargetEntityId
                : _tetheredPlayerId;
            if (targetId != 0UL)
            {
                _impactTargetId = targetId;
                var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8.0f;
                _impactEndSec = castEnd + ImpactDelayAfterCastSec;
                _impactActive = true;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidElevateAndEviscerate)
                return;
            var targetId = cast.TargetEntityId != 0UL && cast.TargetEntityId != caster.EntityId
                ? cast.TargetEntityId
                : (_impactTargetId != 0UL ? _impactTargetId : _tetheredPlayerId);
            if (targetId != 0UL)
            {
                _impactTargetId = targetId;
                _impactEndSec = nowSec + ImpactDelayAfterCastSec;
                _impactActive = true;
            }
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidElevateAndEviscerate)
                Reset();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidImpactResolve)
            {
                _impactActive = false;
                _impactTargetId = 0UL;
                _impactEndSec = 0f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_impactActive && world.NowSec > _impactEndSec + 0.5f)
            {
                _impactActive = false;
                _impactTargetId = 0UL;
                _impactEndSec = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_impactActive || _impactTargetId == 0UL || _impactTargetId == world.Player.EntityId)
                return;
            if (!world.TryFindActor(_impactTargetId, out var target))
                return;

            var startSec = MathF.Max(world.NowSec, _impactEndSec - SnapshotWindowSec);
            var endSec = MathF.Max(startSec + 0.1f, _impactEndSec);
            // Back edge at target.Z - 5f facing +Z centers a 10x10y tile rect on target.
            sink.SubmitHazard(HazardSpec.Rect(
                originXZ: new Vector2(target.PosXZ.X, target.PosXZ.Y - TileHalfSize),
                facingRad: 0f,
                lengthYalms: TileSize,
                halfWidthYalms: TileHalfSize,
                startSec: startSec,
                endSec: endSec,
                ownerEntityId: _impactTargetId,
                dangerWeight: 2f,
                actionId: AidImpactResolve));
        }
    }
}
