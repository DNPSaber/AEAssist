using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D10anamnesisAnyder;

/// <summary>
/// Hand-refined encounter script from BossModReborn CFC 714 for duty 'd10anamnesis_anyder' (Territory 898).
/// </summary>
public sealed class D10anamnesisAnyderEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d10anamnesis_anyder";
    public const uint MapTerritoryId = 898u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D10anamnesisAnyderEncounterScript()
    {
        RegisterBoss(new D102KyklopsModule(), [0x2CFEu]);
        RegisterBoss(new D103RukshsDheemModule(), [0x2CFFu]);
        RegisterBoss(new D101UnknownModule(), [0x2CD9u, 0x2CDAu]);
    }

    private sealed class D102KyklopsModule : EncounterModule
    {
        private const float DegToRad = MathF.PI / 180f;

        public D102KyklopsModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(20f, -80.1f), 14.5f, 14.4f, 0f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D10AnamnesisAnyder/D102Kyklops.cs
            ActivatePersistentComponent(new TerribleBladeHammerComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 19284u, HazardShape.Cone, 12f, 60f * DegToRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 19285u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 19286u, HazardShape.Rect, 45f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 19287u, HazardShape.Donut, 25f, 8f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 19296u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 62u, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 19295u, 5f, suppressHeadmarkerId: 96u, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 19288u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Tracks Terrible Hammer / Terrible Blade checkerboard 10x10 square patterns from MapEffect 0x0D/0x0E.</summary>
        private sealed class TerribleBladeHammerComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidTerribleHammer = 19293u;
            private const uint AidTerribleBlade = 19294u;
            private const float PrimaryDelaySec = 16f;
            private const float SecondaryDelaySec = 18.2f;
            private const int MaxAoes = 9;

            private static readonly Vector2[] XPattern =
            [
                new(10f, -70f),
                new(30f, -70f),
                new(20f, -80f),
                new(10f, -90f),
                new(30f, -90f)
            ];

            private static readonly Vector2[] CrossPattern =
            [
                new(20f, -70f),
                new(10f, -80f),
                new(30f, -80f),
                new(20f, -90f)
            ];

            private struct TileEntry
            {
                public Vector2 OriginXZ;
                public float EndSec;
                public uint HazardId;
                public uint ActionId;
            }

            private readonly TileEntry[] _aoes = new TileEntry[MaxAoes];
            private int _count;

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTerribleHammer);
                sink.RegisterOwnedActionId(AidTerribleBlade);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                // 0x0D: 0x08000400 hammer X first, 0x20001000 hammer cross first
                // 0x0E: 0x00800040 blade cross first, 0x02000100 blade X first
                if (_count > 0 || mapEffect.Index is not ((byte)0x0D or (byte)0x0E))
                    return;

                var nowSec = mapEffect.ObservedAtSec;
                if (mapEffect.State is 0x08000400u or 0x02000100u)
                {
                    AddPattern(XPattern, nowSec + PrimaryDelaySec, mapEffect.Index == 0x0D ? AidTerribleHammer : AidTerribleBlade);
                    AddPattern(CrossPattern, nowSec + SecondaryDelaySec, mapEffect.Index == 0x0D ? AidTerribleHammer : AidTerribleBlade);
                }
                else if (mapEffect.State is 0x20001000u or 0x00800040u)
                {
                    AddPattern(CrossPattern, nowSec + PrimaryDelaySec, mapEffect.Index == 0x0D ? AidTerribleHammer : AidTerribleBlade);
                    AddPattern(XPattern, nowSec + SecondaryDelaySec, mapEffect.Index == 0x0D ? AidTerribleHammer : AidTerribleBlade);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count > 0 && cast.ActionId is AidTerribleHammer or AidTerribleBlade)
                    RemoveFirst();
            }

            public override void Update(in EncounterWorldView world)
            {
                while (_count > 0 && world.NowSec > _aoes[0].EndSec + 1.5f)
                    RemoveFirst();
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
                    ref readonly var aoe = ref _aoes[i];
                    if (aoe.EndSec < world.NowSec - 0.1f || aoe.EndSec >= deadline)
                        continue;

                    var spec = HazardSpec.Rect(
                        aoe.OriginXZ,
                        facingRad: 0f,
                        lengthYalms: 5f,
                        halfWidthYalms: 5f,
                        startSec: MathF.Max(world.NowSec, aoe.EndSec - 0.5f),
                        endSec: aoe.EndSec,
                        backLengthYalms: 5f,
                        id: aoe.HazardId,
                        dangerWeight: 2f,
                        actionId: aoe.ActionId);
                    sink.SubmitHazard(in spec);
                }
            }

            private void AddPattern(Vector2[] pattern, float endSec, uint actionId)
            {
                for (var i = 0; i < pattern.Length && _count < MaxAoes; i++)
                {
                    _aoes[_count] = new TileEntry
                    {
                        OriginXZ = pattern[i],
                        EndSec = endSec,
                        HazardId = 0x102000u + (uint)_count,
                        ActionId = actionId
                    };
                    _count++;
                }
            }

            private void RemoveFirst()
            {
                _count--;
                if (_count > 0)
                    Array.Copy(_aoes, 1, _aoes, 0, _count);
                _aoes[_count] = default;
            }
        }
    }

    private sealed class D103RukshsDheemModule : EncounterModule
    {
        private const float DegToRad = MathF.PI / 180f;
        private const uint OidQueensHarpooner = 0x2D01u;
        private const float HalfX = 15.5f;
        private const float HalfZ = 19.5f;

        private static readonly Vector2 ArenaCenterXZ = new(0f, -450f);
        private static readonly ArenaBoundsSpec DefaultArenaBounds = ArenaBoundsSpec.Rect(ArenaCenterXZ, HalfX, HalfZ);
        private static readonly ArenaBoundsSpec NarrowArenaBounds = ArenaBoundsSpec.Rect(ArenaCenterXZ, HalfX - 7.5f, HalfZ);
        private static readonly ArenaBoundsSpec SplitArenaBounds = ArenaBoundsSpec.CustomDiff(ArenaCenterXZ, HalfX, HalfZ, ArenaCenterXZ, HalfX, 4f);

        private enum ArenaMode : byte
        {
            Default = 0,
            Narrow = 1,
            Split = 2
        }

        public D103RukshsDheemModule()
            : base(DefaultArenaBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D10AnamnesisAnyder/D103RukshsDheem.cs
            var arenaChanges = ActivatePersistentComponent(new ArenaChangesComponent(this));
            ActivatePersistentComponent(new WavebreakerComponent(this, arenaChanges));
            ActivatePersistentComponent(new DrainsComponent(this));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidQueensHarpooner], priority: 1, reasonCode: "queens_harpooner"));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 19339u, HazardShape.Cross, 50f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 19337u, HazardShape.Cone, 6f, 45f * DegToRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 19330u, HazardShape.Cone, 40f, 15f * DegToRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 19328u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: 62u, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 19326u, 8f, suppressHeadmarkerId: 135u, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 19340u, HeadmarkerId = 198u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 19336u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 19324u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Tracks arena geometry transitions (Default, Narrow, Split) from MapEffect 0x17/0x18.</summary>
        private sealed class ArenaChangesComponent(EncounterModule module) : EncounterComponent(module)
        {
            public ArenaMode Mode { get; private set; }

            public override void Reset()
            {
                Mode = ArenaMode.Default;
                Module.ClearArenaModifier(10);
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.State == 0x00020001u)
                {
                    if (mapEffect.Index == 0x17)
                    {
                        Mode = ArenaMode.Narrow;
                        Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, NarrowArenaBounds);
                    }
                    else if (mapEffect.Index == 0x18)
                    {
                        Mode = ArenaMode.Split;
                        Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, SplitArenaBounds);
                    }
                }
                else if (mapEffect.State == 0x00080004u && mapEffect.Index is 0x17 or 0x18)
                {
                    Mode = ArenaMode.Default;
                    Module.SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, DefaultArenaBounds);
                }
            }
        }

        /// <summary>Tracks queued Depth Grip Wavebreaker rectangular blasts adapting to active arena mode.</summary>
        private sealed class WavebreakerComponent(EncounterModule module, ArenaChangesComponent arenaChanges) : EncounterComponent(module)
        {
            private const uint AidArise = 19333u;
            private const uint AidWavebreaker1 = 13268u;
            private const uint AidWavebreaker2 = 13269u;
            private const int MaxAoes = 16;

            private struct WaveEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float LengthYalms;
                public float HalfWidthYalms;
                public float EndSec;
                public uint HazardId;
            }

            private readonly WaveEntry[] _aoes = new WaveEntry[MaxAoes];
            private int _count;
            private uint _seq = 1u;

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _count);
                _count = 0;
                _seq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWavebreaker1);
                sink.RegisterOwnedActionId(AidWavebreaker2);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidArise)
                {
                    if (_count >= MaxAoes)
                        return;

                    float length;
                    float halfWidth;
                    float delay;
                    switch (arenaChanges.Mode)
                    {
                        case ArenaMode.Narrow:
                            length = 36f;
                            halfWidth = 4f;
                            delay = _count > 3 ? 11.6f : 8f;
                            break;
                        case ArenaMode.Split:
                            length = 36f;
                            halfWidth = 4f;
                            delay = 7.6f;
                            break;
                        default:
                            length = 21f;
                            halfWidth = 5f;
                            delay = 9.8f;
                            break;
                    }

                    _aoes[_count++] = new WaveEntry
                    {
                        OriginXZ = caster.PosXZ,
                        FacingRad = caster.FacingRad,
                        LengthYalms = length,
                        HalfWidthYalms = halfWidth,
                        EndSec = nowSec + delay,
                        HazardId = 0x103000u + (_seq++ * 17u)
                    };
                }
                else if (cast.ActionId is AidWavebreaker1 or AidWavebreaker2 && _count > 0)
                {
                    RemoveFirst();
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                while (_count > 0 && world.NowSec > _aoes[0].EndSec + 3f)
                    RemoveFirst();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var mode = arenaChanges.Mode;
                var limit = mode == ArenaMode.Narrow ? Math.Min(_count, 4) : _count;
                var refFacing = _aoes[0].FacingRad;

                for (var i = 0; i < limit; i++)
                {
                    ref readonly var aoe = ref _aoes[i];
                    if (mode == ArenaMode.Narrow && MathF.Abs(MechanicsMath.AngleDelta(refFacing, aoe.FacingRad)) > 0.05f)
                        continue;

                    var weight = i == 0 && _count > 1 ? 2.5f : 1.5f;
                    var spec = HazardSpec.Rect(
                        aoe.OriginXZ,
                        aoe.FacingRad,
                        aoe.LengthYalms,
                        aoe.HalfWidthYalms,
                        MathF.Max(world.NowSec, aoe.EndSec - 0.5f),
                        aoe.EndSec,
                        id: aoe.HazardId,
                        dangerWeight: weight);
                    sink.SubmitHazard(in spec);
                }
            }

            private void RemoveFirst()
            {
                _count--;
                if (_count > 0)
                    Array.Copy(_aoes, 1, _aoes, 0, _count);
                _aoes[_count] = default;
            }
        }

        /// <summary>Tracks the 8 floor drains from MapEffect 0x0F..0x16 and guides player to block an open drain.</summary>
        private sealed class DrainsComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const float DrainHalfSize = 1.25f;
            private const byte DrainInactive = 0;
            private const byte DrainActive = 1;
            private const byte DrainSolved = 2;

            private static readonly Vector2[] DrainPositions =
            [
                new(-11f, -465f),
                new(-11f, -455f),
                new(-11f, -445f),
                new(-11f, -435f),
                new(11f, -465f),
                new(11f, -455f),
                new(11f, -445f),
                new(11f, -435f)
            ];

            private readonly byte[] _states = new byte[8];
            private float _endSec;

            public override void Reset()
            {
                Array.Clear(_states, 0, _states.Length);
                _endSec = 0f;
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index is < (byte)0x0F or > (byte)0x16)
                    return;

                var slot = mapEffect.Index - 0x0F;
                switch (mapEffect.State)
                {
                    case 0x00020001u:
                        _states[slot] = DrainActive;
                        if (_endSec <= 0f)
                            _endSec = mapEffect.ObservedAtSec + 12f;
                        break;
                    case 0x00080004u:
                        _states[slot] = DrainSolved;
                        break;
                    case 0x00200004u:
                        Array.Clear(_states, 0, _states.Length);
                        _endSec = 0f;
                        break;
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidQueensHarpooner)
                    _endSec = 0f;
            }

            public override void OnActorDeath(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId == OidQueensHarpooner)
                    _endSec = 0f;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_endSec <= 0f)
                    return;

                var playerPos = world.Player.PosXZ;

                // Keep holding a solved drain if the player is already standing inside it.
                for (var i = 0; i < 8; i++)
                {
                    if (_states[i] != DrainSolved)
                        continue;

                    var pos = DrainPositions[i];
                    if (MathF.Abs(playerPos.X - pos.X) <= DrainHalfSize && MathF.Abs(playerPos.Y - pos.Y) <= DrainHalfSize)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.SoakDisk,
                            TargetXZ = pos,
                            RadiusYalms = DrainHalfSize,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 6f,
                            StartSec = world.NowSec,
                            EndSec = _endSec,
                            IsMandatory = true
                        });
                        return;
                    }
                }

                // Otherwise select the closest open drain as the mandatory soak goal and mark all open drains on radar.
                var bestIdx = -1;
                var bestDistSq = float.PositiveInfinity;
                for (var i = 0; i < 8; i++)
                {
                    if (_states[i] != DrainActive)
                        continue;

                    var pos = DrainPositions[i];
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x103D00u + (uint)i,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = pos,
                        RadiusYalms = DrainHalfSize,
                        Label = "DRAIN"
                    });

                    var distSq = Vector2.DistanceSquared(playerPos, pos);
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestIdx = i;
                    }
                }

                if (bestIdx >= 0)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = DrainPositions[bestIdx],
                        RadiusYalms = DrainHalfSize,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 6f,
                        StartSec = world.NowSec,
                        EndSec = _endSec,
                        IsMandatory = true
                    });
                }
            }
        }
    }

    private sealed class D101UnknownModule : EncounterModule
    {
        private const float DegToRad = MathF.PI / 180f;

        private static readonly ArenaCutout[] DoorwayCutouts =
        [
            ArenaCutout.Rect(new Vector2(-40f, 310.534f), 20f, 1.2f),
            ArenaCutout.Rect(new Vector2(-40f, 269.5f), 20f, 2f)
        ];

        public D101UnknownModule()
            : base(ArenaBoundsSpec.CustomMultiDiff(new Vector2(-40f, 290f), 19.5f, 0f, DoorwayCutouts))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Dungeon/D10AnamnesisAnyder/D101Unknown.cs
            ActivatePersistentComponent(new EctoplasmicRayComponent(this));
            ActivatePersistentComponent(new ReflectionComponent(this));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20006u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20007u, HazardShape.Rect, 50f, 4f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 19310u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 14.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 19308u, HazardShape.Cone, 9f, 60f * DegToRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 19317u, HazardShape.Cone, 9f, 60f * DegToRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 19316u, HazardShape.Cone, 9f, 60f * DegToRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 19307u, HazardShape.Cone, 9f, 60f * DegToRad, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 19305u, HeadmarkerId = 198u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 19314u, HeadmarkerId = 198u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 19306u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 19315u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Tracks both Ectoplasmic Ray line stacks (19319->19320 and 19312->19313) triggered by EventCast markers.</summary>
        private sealed class EctoplasmicRayComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint OidUnknown1 = 0x2CD9u;
            private const uint OidUnknown2 = 0x2CDAu;
            private const uint AidMarker1 = 19319u;
            private const uint AidVisual1 = 19322u;
            private const uint AidResolve1 = 19320u;
            private const uint AidMarker2 = 19312u;
            private const uint AidVisual2 = 19321u;
            private const uint AidResolve2 = 19313u;
            private const float LengthYalms = 50f;
            private const float HalfWidthYalms = 4f;
            private const float DurationSec = 5.2f;

            private struct RayState
            {
                public bool Active;
                public ulong SourceId;
                public ulong TargetId;
                public float StartSec;
                public float EndSec;
            }

            private RayState _ray1;
            private RayState _ray2;

            public override void Reset()
            {
                _ray1 = default;
                _ray2 = default;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidMarker1);
                sink.RegisterOwnedActionId(AidResolve1);
                sink.RegisterOwnedActionId(AidMarker2);
                sink.RegisterOwnedActionId(AidResolve2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidVisual1)
                    _ray1.SourceId = caster.EntityId;
                else if (cast.ActionId == AidVisual2)
                    _ray2.SourceId = caster.EntityId;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidMarker1:
                        _ray1.Active = cast.TargetEntityId != 0UL;
                        _ray1.TargetId = cast.TargetEntityId;
                        _ray1.StartSec = nowSec;
                        _ray1.EndSec = nowSec + DurationSec;
                        break;
                    case AidResolve1:
                        _ray1 = default;
                        break;
                    case AidMarker2:
                        _ray2.Active = cast.TargetEntityId != 0UL;
                        _ray2.TargetId = cast.TargetEntityId;
                        _ray2.StartSec = nowSec;
                        _ray2.EndSec = nowSec + DurationSec;
                        break;
                    case AidResolve2:
                        _ray2 = default;
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_ray1.Active && world.NowSec > _ray1.EndSec + 0.5f)
                    _ray1 = default;
                if (_ray2.Active && world.NowSec > _ray2.EndSec + 0.5f)
                    _ray2 = default;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                EmitRay(in world, sink, in _ray1, OidUnknown2);
                EmitRay(in world, sink, in _ray2, OidUnknown1);
            }

            private static void EmitRay(in EncounterWorldView world, IMechanicSink sink, in RayState ray, uint fallbackSourceDataId)
            {
                if (!ray.Active || ray.TargetId == 0UL || ray.TargetId == world.Player.EntityId)
                    return;
                if (!world.TryFindActor(ray.TargetId, out var target) || target.IsDead)
                    return;

                Vector2 sourcePos;
                if (ray.SourceId != 0UL && world.TryFindActor(ray.SourceId, out var src) && !src.IsDead)
                {
                    sourcePos = src.PosXZ;
                }
                else
                {
                    var found = false;
                    sourcePos = target.PosXZ;
                    for (var i = 0; i < world.Actors.Length; i++)
                    {
                        ref readonly var a = ref world.Actors[i];
                        if (a.DataId == fallbackSourceDataId && !a.IsDead)
                        {
                            sourcePos = a.PosXZ;
                            found = true;
                            break;
                        }
                    }
                    if (!found && world.HasPrimaryBoss)
                        sourcePos = world.PrimaryBoss.PosXZ;
                }

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.LineStack,
                    OriginXZ = sourcePos,
                    TargetXZ = target.PosXZ,
                    RadiusYalms = MathF.Max(1f, HalfWidthYalms * 0.75f),
                    LengthYalms = LengthYalms,
                    MinAlongYalms = 1.5f,
                    TargetEntityId = ray.TargetId,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = ray.StartSec,
                    EndSec = ray.EndSec,
                    IsMandatory = true
                });
            }
        }

        /// <summary>Tracks the clock-triggered Reflection 45-degree cone from EAnim state.</summary>
        private sealed class ReflectionComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint AidReflection = 19311u;
            private const float ConeRangeYalms = 40f;
            private const float ConeHalfAngleRad = 22.5f * DegToRad;
            private const float ActivationDelaySec = 14.4f;

            private bool _active;
            private Vector2 _originXZ;
            private float _facingRad;
            private float _endSec;

            public override void Reset()
            {
                _active = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidReflection);

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                float facingRad;
                switch (state)
                {
                    case 0x00041000u:
                        facingRad = -135.005f * DegToRad;
                        break;
                    case 0x00042000u:
                        facingRad = 134.999f * DegToRad;
                        break;
                    case 0x00044000u:
                        facingRad = -0.003f * DegToRad;
                        break;
                    default:
                        return;
                }

                _active = true;
                _originXZ = actor.PosXZ;
                _facingRad = facingRad;
                _endSec = nowSec + ActivationDelaySec;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidReflection)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var endSec = _endSec;
                if (endSec <= world.NowSec || !_active)
                    return;

                var spec = HazardSpec.Cone(
                    _originXZ,
                    _facingRad,
                    ConeRangeYalms,
                    ConeHalfAngleRad,
                    MathF.Max(world.NowSec, endSec - 0.5f),
                    endSec,
                    id: AidReflection, actionId: AidReflection,
                    dangerWeight: 2f);
                sink.SubmitHazard(in spec);
            }
        }
    }
}
