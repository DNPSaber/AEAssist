using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P12s1athena;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 943 for duty 'p12s1athena' (Territory 1154).
/// </summary>
public sealed class P12s1athenaEncounterScript : MultiBossEncounterScript
{
    public const string Key = "p12s1athena";
    public const uint MapTerritoryId = 1154u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P12s1athenaEncounterScript()
    {
        RegisterBoss(new P12S1AthenaModule(), [0x3F2Bu]);
        RegisterBoss(new P12S2PallasAthenaModule(), [0x3F35u]);
    }

    private sealed class P12S1AthenaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public P12S1AthenaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Savage/P12S1Athena/P12S1Athena.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
            b.Oid(0x3F2Bu, 10, isBoss: true);
            b.SimpleAoe(33518u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33546u, HazardShape.Cross, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33547u, HazardShape.Cross, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33539u, HazardShape.Rect, 120f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new P12S1ArenaTilesComponent(this));
            ActivatePersistentComponent(new P12S1TowerAndLimitCutComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002922u, dropActionId: 33526u));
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
        /// Tracks P12S1 2x4 destructible arena tiles (X={90,110}, Z={85,95,105,115}, each hw=10, hl=5)
        /// via Lumina SGB-verified MapEffect indices 0..7 (stateHi 0x0001/0x0002/0x0010/0x0020 disables
        /// collision; 0x0004/0x0008 restores collision) with Savage cast fallbacks (Sample 33504,
        /// PalladionDestroyPlatforms 33529, OnTheSoul 33540, TheosUltima 33530).
        /// </summary>
        private sealed class P12S1ArenaTilesComponent : EncounterComponent
        {
            private const ushort ModIdTiles = 10;
            private const short ModPrioTiles = 20;
            private const uint AidSample = 33504u;
            private const uint AidPalladionDestroyPlatforms = 33529u;
            private const uint AidTheosUltima = 33530u;
            private const uint AidOnTheSoul = 33540u;

            private static readonly Vector2 BaseCenter = new(100f, 100f);
            private static readonly Vector2[] TileCenters =
            [
                new(90f, 85f), new(110f, 85f),
                new(90f, 95f), new(110f, 95f),
                new(90f, 105f), new(110f, 105f),
                new(90f, 115f), new(110f, 115f)
            ];

            private readonly ArenaCutout[] _cutoutScratch = new ArenaCutout[8];
            private byte _brokenMask;

            public P12S1ArenaTilesComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _brokenMask = 0;
                if (Module is P12S1AthenaModule ecs)
                    ecs.ClearArenaModifierSynced(ModIdTiles);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSample);
                sink.RegisterOwnedActionId(AidPalladionDestroyPlatforms);
                sink.RegisterOwnedActionId(AidTheosUltima);
                sink.RegisterOwnedActionId(AidOnTheSoul);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index > 7)
                    return;

                var stateHi = mapEffect.State >> 16;
                var bit = (byte)(1 << mapEffect.Index);
                byte nextMask;
                if ((stateHi & 0x0033u) != 0u)
                    nextMask = (byte)(_brokenMask | bit);
                else if ((stateHi & 0x000Cu) != 0u)
                    nextMask = (byte)(_brokenMask & ~bit);
                else
                    return;

                if (nextMask == _brokenMask)
                    return;
                _brokenMask = nextMask;
                ApplyBounds();
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
                HandleTileEvent(in caster, in cast);

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
                HandleTileEvent(in caster, in cast);

            public override void Update(in EncounterWorldView world)
            {
                if (_brokenMask != 0 && (!world.HasPrimaryBoss || world.PrimaryBoss.IsDead || !world.Player.InCombat))
                    Reset();
            }

            private void HandleTileEvent(in EncounterActor caster, in ActorCastInfo cast)
            {
                switch (cast.ActionId)
                {
                    case AidSample:
                    {
                        var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        if (MathF.Abs(loc.X - BaseCenter.X) > 22f || MathF.Abs(loc.Y - BaseCenter.Y) > 22f)
                            return;
                        var col = loc.X < BaseCenter.X ? 0 : 1;
                        var row = Math.Clamp((int)MathF.Floor((loc.Y - 80f) / 10f), 0, 3);
                        var nextMask = (byte)(_brokenMask | (1 << (row * 2 + col)));
                        if (nextMask == 0xFF || nextMask == _brokenMask)
                            return;
                        _brokenMask = nextMask;
                        ApplyBounds();
                        break;
                    }
                    case AidPalladionDestroyPlatforms:
                    {
                        var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                        var slamMask = loc.Y < BaseCenter.Y ? (byte)0x0F : (byte)0xF0;
                        var nextMask = (byte)(_brokenMask | slamMask);
                        if (nextMask == 0xFF || nextMask == _brokenMask)
                            return;
                        _brokenMask = nextMask;
                        ApplyBounds();
                        break;
                    }
                    case AidOnTheSoul:
                    case AidTheosUltima:
                        if (_brokenMask != 0)
                            Reset();
                        break;
                }
            }

            private void ApplyBounds()
            {
                if (Module is not P12S1AthenaModule ecs)
                    return;

                if (_brokenMask == 0 || _brokenMask == 0xFF)
                {
                    ecs.ClearArenaModifierSynced(ModIdTiles);
                    return;
                }

                var count = 0;
                for (var i = 0; i < 8; i++)
                {
                    if ((_brokenMask & (1 << i)) != 0)
                        _cutoutScratch[count++] = ArenaCutout.Rect(TileCenters[i], 10f, 5f);
                }

                var spec = ArenaBoundsSpec.CustomMultiDiff(BaseCenter, 20f, 20f, _cutoutScratch.AsSpan(0, count));
                ecs.SetArenaModifierSynced(ModIdTiles, ModPrioTiles, ArenaModifierOp.ReplaceOuter, in spec);
            }
        }

        private sealed class P12S1TowerAndLimitCutComponent : EncounterComponent
        {
            private const uint AidTower = 33554u;
            private const uint IconLimitCutBase = 79u;

            private readonly Vector2[] _towerPos = new Vector2[4];
            private readonly float[] _towerEnd = new float[4];
            private int _towerCount;
            private readonly ulong[] _lcTargetIds = new ulong[8];
            private readonly byte[] _lcOrderBySlot = new byte[8];
            private float _lcEndSec;

            public P12S1TowerAndLimitCutComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _towerCount = 0;
                Array.Clear(_lcTargetIds, 0, 8);
                Array.Clear(_lcOrderBySlot, 0, 8);
                _lcEndSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTower);
                for (uint i = 0; i < 8u; i++)
                    sink.RegisterOwnedHeadmarkerId(IconLimitCutBase + i);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId is < IconLimitCutBase or > (IconLimitCutBase + 7u))
                    return;
                var resolved = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                if (resolved == 0UL)
                    return;
                _lcTargetIds[iconId - IconLimitCutBase] = resolved;
                _lcEndSec = nowSec + 32f;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTower && _towerCount < _towerPos.Length)
                {
                    _towerPos[_towerCount] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _towerEnd[_towerCount] = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
                    _towerCount++;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTower)
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    for (var i = _towerCount - 1; i >= 0; i--)
                    {
                        if (Vector2.DistanceSquared(_towerPos[i], pos) < 4f)
                        {
                            _towerCount--;
                            _towerPos[i] = _towerPos[_towerCount];
                            _towerEnd[i] = _towerEnd[_towerCount];
                            break;
                        }
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                var now = world.NowSec;
                if (_lcEndSec > 0f && now > _lcEndSec)
                {
                    Array.Clear(_lcTargetIds, 0, 8);
                    Array.Clear(_lcOrderBySlot, 0, 8);
                    _lcEndSec = 0f;
                }
                for (var i = 0; i < 8; i++)
                {
                    if (_lcTargetIds[i] != 0UL && world.TryFindPartySlot(_lcTargetIds[i], out var slot) && (uint)slot < 8u)
                        _lcOrderBySlot[slot] = (byte)(i + 1);
                }
                for (var i = _towerCount - 1; i >= 0; i--)
                {
                    if (now > _towerEnd[i] + 0.3f)
                    {
                        _towerCount--;
                        _towerPos[i] = _towerPos[_towerCount];
                        _towerEnd[i] = _towerEnd[_towerCount];
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                if (_towerCount > 0)
                {
                    var slots = default(SlotCandidateBuffer8);
                    var count = (byte)Math.Min(_towerCount, 4);
                    var earliestEnd = _towerEnd[0];
                    // Prefer Support/DPS light-party role separation for Paradigma towers (MinSoakers=1, MaxSoakers=1).
                    for (var i = 0; i < count; i++)
                    {
                        if (_towerEnd[i] < earliestEnd) earliestEnd = _towerEnd[i];
                        var isWest = _towerPos[i].X < 100f;
                        slots[i] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)i,
                            AnchorXZ = _towerPos[i],
                            CoreRadiusYalms = 3.0f,
                            AllowedPositions = count == 2 ? (isWest ? ChoreographyParsing.Group1Mask : ChoreographyParsing.Group2Mask) : PartyPositionMask.All,
                            IsVitalSlot = true,
                            MinSoakers = 1,
                            MaxSoakers = 1
                        };
                    }
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidTower,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = count,
                        Slots = slots,
                        ResolveAtSec = earliestEnd,
                        AllowedPartyMask = PartyBitMask.All8,
                        IsSingleSoakerTowerSet = true
                    });
                }

                if (_lcEndSec > now && (uint)world.PlayerSlot < 8u && _lcOrderBySlot[world.PlayerSlot] != 0)
                {
                    // Emit Limit Cut spread spacing around other marked players so odd/even baits stay separated.
                    for (var s = 0; s < 8; s++)
                    {
                        if (s == world.PlayerSlot || _lcOrderBySlot[s] == 0 || !world.TryGetPartyMember(s, out var pm) || !pm.IsAlive)
                            continue;
                        if ((_lcOrderBySlot[s] & 1) == (_lcOrderBySlot[world.PlayerSlot] & 1))
                        {
                            sink.SubmitHazard(HazardSpec.Circle(pm.PosXZ, 4f, now, MathF.Min(_lcEndSec, now + 2.5f),
                                HazardCertainty.AllyOwnedDynamic, pm.EntityId, IconLimitCutBase + (uint)s, dangerWeight: 1.5f, actionId: AidTower));
                        }
                    }
                }
            }
        }
    }

    private sealed class P12S2PallasAthenaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public P12S2PallasAthenaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 95f), 20f, 15f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Savage/P12S2PallasAthena/P12S2PallasAthena.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 95f), 20f, 15f, 0f));
            b.Oid(0x3F35u, 10, isBoss: true);
            b.SimpleAoe(33569u, HazardShape.Circle, 19f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34435u, HazardShape.Circle, 19f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33613u, HazardShape.Donut, 30f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33584u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33576u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33587u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33596u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new P12S2GaiaochosArenaComponent(this));
            ActivatePersistentComponent(new TetherComponent(this, 9u, TetherMechanicKind.Chains, distanceYalms: 20f));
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
        /// Tracks P12S2 Gaiaochos small circular arena transition (Circle at (100,90) r=7y vs normal
        /// Rect at (100,95) 20x15y) via Lumina SGB-verified MapEffect index 11 (sgbg_n5rc_a1_gmc06.sgb:
        /// stateHi 0x0010/0x0020/0x0400 enables cbox_19 r=7 circle; 0x0001/0x0002/0x0040/0x0080/0x0100/0x0200
        /// restores cbox_18 40x30 rect), MapEffect index 9 state 0x02000001 restore, and Gaiaochos cast 33574.
        /// </summary>
        private sealed class P12S2GaiaochosArenaComponent : EncounterComponent
        {
            private const ushort ModIdGaiaochos = 10;
            private const short ModPrioGaiaochos = 20;
            private const uint AidGaiaochos = 33574u;

            private static readonly ArenaBoundsSpec SmallCircleArena =
                ArenaBoundsSpec.Circle(new Vector2(100f, 90f), 7f);

            public P12S2GaiaochosArenaComponent(EncounterModule module) : base(module) { }

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                if (Module is P12S2PallasAthenaModule ecs)
                    ecs.ClearArenaModifierSynced(ModIdGaiaochos);
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidGaiaochos);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (Module is not P12S2PallasAthenaModule ecs)
                    return;

                if (mapEffect.Index == 9 && mapEffect.State == 0x02000001u)
                {
                    ecs.ClearArenaModifierSynced(ModIdGaiaochos);
                    return;
                }

                if (mapEffect.Index != 11)
                    return;

                var stateHi = mapEffect.State >> 16;
                if ((stateHi & 0x0430u) != 0u)
                    ecs.SetArenaModifierSynced(ModIdGaiaochos, ModPrioGaiaochos, ArenaModifierOp.ReplaceOuter, in SmallCircleArena);
                else if ((stateHi & 0x03C3u) != 0u)
                    ecs.ClearArenaModifierSynced(ModIdGaiaochos);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidGaiaochos && Module is P12S2PallasAthenaModule ecs)
                    ecs.SetArenaModifierSynced(ModIdGaiaochos, ModPrioGaiaochos, ArenaModifierOp.ReplaceOuter, in SmallCircleArena);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidGaiaochos && Module is P12S2PallasAthenaModule ecs)
                    ecs.SetArenaModifierSynced(ModIdGaiaochos, ModPrioGaiaochos, ArenaModifierOp.ReplaceOuter, in SmallCircleArena);
            }
        }
    }
}
